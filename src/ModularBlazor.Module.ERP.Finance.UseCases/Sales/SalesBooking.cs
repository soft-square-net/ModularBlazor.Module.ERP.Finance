using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Sales;

/// <summary>What the lookups and the chart say about a document that is being written, ready for the aggregate.</summary>
public sealed record PreparedSales(PartySnapshot Party, DateOnly DueDate, string? PaymentTermCode, IReadOnlyDictionary<string, decimal> Rates);

/// <summary>Checks a document against MasterData (customer, tax codes, payment term) and the company's chart.</summary>
public sealed class SalesInputs(
    IPartyLookup parties, ITaxCodeLookup taxes, IPaymentTermLookup terms, IReadRepository<Account> accounts)
{
    public async Task<Result<PreparedSales>> PrepareAsync(
        string companyCode, string partyCode, DateOnly date, DateOnly? dueDate, string? paymentTermCode,
        IReadOnlyList<SalesLineInput> lines, CancellationToken ct)
    {
        try
        {
            var code = partyCode?.Trim().ToUpperInvariant() ?? "";
            if (code.Length == 0) return Result<PreparedSales>.Invalid(new ValidationError("partyCode", "Choose the customer."));
            if (await parties.FindAsync(code, ct) is not { } party) return Result<PreparedSales>.NotFound($"There is no customer {code}.");
            if (!party.IsCustomer) return Result<PreparedSales>.Invalid(new ValidationError("partyCode", $"{party.Code} is not a customer."));
            if (!party.IsActive) return Result<PreparedSales>.Conflict($"The customer {party.Code} is not active.");

            var chart = (await accounts.ListAsync(new ChartSpec(companyCode), ct)).ToDictionary(a => a.Code);
            for (var i = 0; i < lines.Count; i++)
            {
                var account = lines[i].RevenueAccount?.Trim().ToUpperInvariant() ?? "";
                var wrong = !chart.TryGetValue(account, out var found) ? "there is no such account"
                    : found.IsGroup || !found.IsActive ? "choose an active posting account"
                    : found.Type != AccountType.Revenue ? "the account is not a revenue account"
                    : null;
                if (wrong is not null)
                    return Result<PreparedSales>.Invalid(new ValidationError("lines", $"Line {i + 1}: {wrong} ({account})."));
            }

            // Only the codes the lines use are looked up. Withholding is taken at payment, not on an invoice.
            var rates = new Dictionary<string, decimal>();
            if (lines.Any(l => !string.IsNullOrWhiteSpace(l.TaxCode)))
            {
                foreach (var tax in await taxes.ListAsync(ct))
                    if (tax.IsActive && !string.Equals(tax.Kind, "Withholding", StringComparison.OrdinalIgnoreCase))
                        rates[tax.Code.ToUpperInvariant()] = tax.Rate;
                for (var i = 0; i < lines.Count; i++)
                    if (!string.IsNullOrWhiteSpace(lines[i].TaxCode) && !rates.ContainsKey(lines[i].TaxCode!.Trim().ToUpperInvariant()))
                        return Result<PreparedSales>.Invalid(new ValidationError("lines", $"Line {i + 1}: there is no active tax code {lines[i].TaxCode!.Trim().ToUpperInvariant()}."));
            }

            var termCode = string.IsNullOrWhiteSpace(paymentTermCode) ? party.PaymentTermCode : paymentTermCode.Trim().ToUpperInvariant();
            var due = dueDate;
            if (due is null)
            {
                var term = termCode is null ? null : await terms.FindAsync(termCode, ct);
                if (termCode is not null && term is null)
                    return Result<PreparedSales>.Invalid(new ValidationError("paymentTermCode", $"There is no payment term {termCode}."));
                due = term?.DueDate(date) ?? date;
            }

            return new PreparedSales(new PartySnapshot(party.Code, party.NameEn, party.NameAr, party.TaxRegistrationNumber), due.Value, termCode, rates);
        }
        catch (MasterDataUnavailableException)
        {
            return Result<PreparedSales>.Unavailable("MasterData cannot be reached, so the customer and tax codes cannot be checked. Try again later.");
        }
    }
}

/// <summary>Turns a document into its journal entry and checks what only the books can tell.</summary>
public sealed class SalesBooking(IReadRepository<PostingRule> rules, IReadRepository<Account> accounts, IReadRepository<SalesDocument> documents)
{
    /// <summary>Invoices and credit notes share the posting rules of this document type.</summary>
    public const string RuleType = DocumentTypes.SalesInvoice;
    public const string ReceivableRole = "receivable";

    /// <summary>The role of the account a tax code's amount goes to, such as <c>tax-vat14</c>.</summary>
    public static string TaxRole(string taxCode) => "tax-" + taxCode.ToLowerInvariant();

    /// <param name="number">The document's number once it has one; null when only checking.</param>
    public async Task<(JournalEntry? Entry, Refusal? Refusal)> BuildAsync(SalesDocument document, string? number, string? user, CancellationToken ct)
    {
        (JournalEntry?, Refusal?) No(string code, string reason) => (null, Refusal.Invalid(code, reason));

        var company = document.CompanyCode;
        var byRole = (await rules.ListAsync(new PostingRulesSpec(company), ct)).Where(r => r.DocumentType == RuleType).ToDictionary(r => r.Role);
        var chart = (await accounts.ListAsync(new ChartSpec(company), ct)).ToDictionary(a => a.Code);

        if (!byRole.TryGetValue(ReceivableRole, out var receivable))
            return No("missing-rule", $"There is no posting rule for '{ReceivableRole}' of '{RuleType}' in {company}.");
        if (!chart.TryGetValue(receivable.AccountCode, out var control) || control.Control != AccountControl.Receivables)
            return No("receivable-not-control", $"{receivable.AccountCode} is not marked as the receivables control account; mark it in the chart of accounts.");

        var sign = document.Kind == SalesKind.Invoice ? 1m : -1m;
        var label = $"{number ?? document.Kind.ToString()} {document.PartyCode}";
        var lines = new List<LineInput>();

        static LineInput Line(string account, string description, decimal amount, EntrySide side, string? party)
        {
            var debit = (side == EntrySide.Debit) == (amount > 0);
            return new LineInput(account, description, debit ? Math.Abs(amount) : null, debit ? null : Math.Abs(amount), null, party);
        }

        var receivableLine = Line(receivable.AccountCode, label, sign * document.GrossTotal, receivable.Side, document.PartyCode);
        // A document in another currency keeps it on the control account's line, for the foreign balance of the customer.
        lines.Add(document.ForeignCurrency is null ? receivableLine
            : receivableLine with { ForeignCurrency = document.ForeignCurrency, ForeignAmount = document.ForeignGrossTotal, Rate = document.ExchangeRate });

        foreach (var tax in document.Lines.Where(l => l.TaxCode is not null && l.Tax != 0).GroupBy(l => l.TaxCode!).OrderBy(g => g.Key))
        {
            if (!byRole.TryGetValue(TaxRole(tax.Key), out var rule))
                return No("missing-rule", $"There is no posting rule for '{TaxRole(tax.Key)}' of '{RuleType}' in {company}.");
            lines.Add(Line(rule.AccountCode, label, sign * tax.Sum(l => l.Tax), rule.Side, null));
        }

        // Revenue is booked where each line says; an invoice credits it, a credit note debits it.
        foreach (var revenue in document.Lines.Where(l => l.Net != 0).GroupBy(l => l.RevenueAccount).OrderBy(g => g.Key))
            lines.Add(Line(revenue.Key, label, sign * revenue.Sum(l => l.Net), EntrySide.Credit, null));

        try
        {
            var entry = JournalEntry.Create(company, document.Currency, document.Date, label, lines, user,
                sourceType: document.Kind == SalesKind.Invoice ? DocumentTypes.SalesInvoice : DocumentTypes.CreditNote, sourceId: document.Id, documentRounding: true);
            return (entry, null);
        }
        catch (DomainException e)
        {
            return No("invalid-document", e.Message);
        }
    }

    /// <summary>A credit note takes back from a posted invoice of the same customer, and not more than it billed.</summary>
    public async Task<Refusal?> CheckCreditAsync(SalesDocument document, CancellationToken ct)
    {
        if (document.Kind != SalesKind.CreditNote) return null;

        var original = document.OriginalId is { } id
            ? await documents.FirstOrDefaultAsync(new SalesDocumentSpec(document.CompanyCode, id), ct)
            : null;
        if (original is null || original.Kind != SalesKind.Invoice || original.Status != SalesStatus.Posted || original.PartyCode != document.PartyCode)
            return Refusal.Conflict("original-invalid", "A credit note takes back from a posted invoice of the same customer.");

        if (original.ForeignCurrency != document.ForeignCurrency)
            return Refusal.Conflict("original-currency", "A credit note is in the currency of the invoice it takes back from.");

        var credited = (await documents.ListAsync(new CreditsAgainstSpec(document.CompanyCode, original.Id), ct))
            .Where(c => c.Id != document.Id).Sum(c => c.GrossTotal);
        return credited + document.GrossTotal > original.GrossTotal
            ? Refusal.Conflict("credit-too-large",
                $"Credit notes of {original.Number} would reach {credited + document.GrossTotal:0.00}, more than the invoice's {original.GrossTotal:0.00}.")
            : null;
    }
}
