using System.Text.Json;
using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Posting;

// The messages between a module with something to book and Finance, as Finance reads and writes them. A module sends
// facts (amounts by role), never accounts: the company's posting rules give the account and the side.

public sealed record DocumentRef(string SourceModule, string DocumentType, string DocumentId, int Version);

/// <param name="Amount">In the request's currency; negative takes back.</param>
public sealed record PostingLine(string Role, decimal Amount, string? CostCentre = null);

/// <summary><c>{module}.posting-requested.v1</c>.</summary>
public sealed record PostingRequested(
    DocumentRef Document, string CompanyCode, DateOnly Date, string Currency, IReadOnlyList<PostingLine> Lines,
    string? Description = null);

/// <summary><c>erp-finance.entry-posted.v1</c>.</summary>
public sealed record EntryPosted(DocumentRef Document, string CompanyCode, string EntryNumber, DateOnly Date);

/// <summary><c>erp-finance.posting-rejected.v1</c>. <paramref name="Code"/> is stable, for code and translation.</summary>
public sealed record PostingRejected(DocumentRef Document, string CompanyCode, string Code, string Reason);

/// <summary>
/// What the handler writes. It runs inside the platform's transaction, which saves afterwards, so nothing here saves.
/// </summary>
public interface IPostingStore
{
    void Add(JournalEntry entry);
    void Add(PostingRecord record);
}

/// <summary>Turns a request into a posted entry, or says why not. Call it inside a transaction.</summary>
public sealed class RequestProcessor(
    IReadRepository<CompanyCopy> companies, IReadRepository<PostingRule> rules, IRepository<PostingRecord> records,
    IPostingStore store, Poster poster, IIntegrationEvents events, TimeProvider clock)
{
    public async Task ProcessAsync(PostingRequested request, CancellationToken ct)
    {
        var document = request.Document;
        var company = request.CompanyCode.Trim().ToUpperInvariant();
        var record = await records.FirstOrDefaultAsync(
            new PostingRecordSpec(document.SourceModule, document.DocumentType, document.DocumentId), ct);

        if (record is not null)
        {
            if (document.Version < record.DocumentVersion) return; // out of order: an older version changes nothing
            if (record.Status == RequestStatus.Posted)
            {
                // The same request again: say it once more. A newer version would book the document twice.
                if (document.Version == record.DocumentVersion)
                    Publish(new EntryPosted(document, record.CompanyCode, record.EntryNumber!, record.Date));
                else
                    Publish(new PostingRejected(document, company, "already-posted",
                        $"Version {record.DocumentVersion} of this document is booked as {record.EntryNumber}; send the difference as its own document."));
                return;
            }
            if (record.Status == RequestStatus.Dismissed && document.Version == record.DocumentVersion)
            {
                Publish(new PostingRejected(document, record.CompanyCode, record.RejectionCode!, record.Reason!));
                return;
            }
        }
        else
        {
            record = PostingRecord.Create(document.SourceModule, document.DocumentType, document.DocumentId);
            store.Add(record);
        }

        record.Received(document.Version, company, request.Date, JsonSerializer.Serialize(request, IntegrationEnvelope.JsonOptions), clock.GetUtcNow());

        var (entry, refusal) = await BuildAsync(request, company, ct);
        refusal ??= await poster.PostAsync(entry!, ct, by: document.SourceModule);
        if (refusal is not null)
        {
            record.Rejected(refusal.Code, refusal.Reason);
            Publish(new PostingRejected(document, company, refusal.Code, refusal.Reason));
            return;
        }

        store.Add(entry!);
        record.Posted(entry!.Number!);
        Publish(new EntryPosted(document, company, entry.Number!, entry.Date));
    }

    private async Task<(JournalEntry?, Refusal?)> BuildAsync(PostingRequested request, string companyCode, CancellationToken ct)
    {
        (JournalEntry?, Refusal?) No(string code, string reason) => (null, Refusal.Invalid(code, reason));

        // Only the module's own copy: a company without one has no chart and no rules here yet.
        if (await companies.FirstOrDefaultAsync(new CompanyByCodeSpec(companyCode), ct) is not { } company)
            return No("unknown-company", $"Finance has no accounts for the company {companyCode}.");
        if (!company.IsActive) return No("company-inactive", $"The company {companyCode} is not active.");
        if (!string.Equals(request.Currency, company.BaseCurrency, StringComparison.OrdinalIgnoreCase))
            return No("currency-not-supported", $"The company books in {company.BaseCurrency}; {request.Currency} is not supported yet.");

        var byKey = (await rules.ListAsync(new PostingRulesSpec(companyCode), ct)).ToDictionary(r => (r.DocumentType, r.Role));
        var lines = new List<LineInput>();
        foreach (var line in request.Lines.Where(l => l.Amount != 0))
        {
            var type = request.Document.DocumentType.Trim().ToLowerInvariant();
            var role = line.Role.Trim().ToLowerInvariant();
            if (!byKey.TryGetValue((type, role), out var rule))
                return No("missing-rule", $"There is no posting rule for '{role}' of '{type}' in {companyCode}.");
            var debit = (rule.Side == EntrySide.Debit) == (line.Amount > 0);
            var amount = Math.Abs(line.Amount);
            lines.Add(new LineInput(rule.AccountCode, "", debit ? amount : null, debit ? null : amount, line.CostCentre));
        }

        try
        {
            var description = request.Description ?? $"{request.Document.DocumentType} {request.Document.DocumentId}";
            return (JournalEntry.Create(companyCode, company.BaseCurrency, request.Date, description, lines, request.Document.SourceModule), null);
        }
        catch (DomainException e)
        {
            return No("invalid-request", e.Message);
        }
    }

    private void Publish(EntryPosted posted) =>
        events.Publish(FinanceEvents.EntryPosted, posted, $"{posted.Document.DocumentType}:{posted.Document.DocumentId}");

    private void Publish(PostingRejected rejected) =>
        events.Publish(FinanceEvents.PostingRejected, rejected, $"{rejected.Document.DocumentType}:{rejected.Document.DocumentId}");
}

/// <summary>Takes <c>erp-*.posting-requested.v1</c>. A refusal is an answer (an event), never an exception.</summary>
public sealed class PostingRequestedHandler(RequestProcessor processor) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var request = envelope.DataAs<PostingRequested>();
        var document = request.Document;

        // These can be neither recorded nor answered: fail, so the event is kept as a dead letter for an administrator.
        if (document is null || document.SourceModule != envelope.Source
            || document.SourceModule.Length is 0 or > PostingRecord.SourceMaxLength
            || string.IsNullOrWhiteSpace(document.DocumentType) || document.DocumentType.Length > PostingRule.KeyMaxLength
            || string.IsNullOrWhiteSpace(document.DocumentId) || document.DocumentId.Length > PostingRecord.DocumentIdMaxLength
            || string.IsNullOrWhiteSpace(request.CompanyCode) || request.CompanyCode.Length > Core.Rules.CompanyCodeMaxLength
            || request.Lines is null || request.Currency is null)
            throw new InvalidOperationException($"The posting request {envelope.Id} from {envelope.Source} is not well formed.");

        await processor.ProcessAsync(request, ct);
    }
}
