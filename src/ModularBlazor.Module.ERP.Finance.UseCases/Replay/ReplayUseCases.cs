using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Banking;
using soft.square.net.WebApi.SharedKernel;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Replay;

/// <summary>The events a replay can send again, by the name an admin gives them (the event type without its module prefix and version).</summary>
public static class ReplayKinds
{
    public const string Accounts = "account-changed";
    public const string BankAccounts = "bank-account-changed";
    public const string Sales = "sales-posted";
    public const string Purchases = "purchase-posted";
    public const string Treasury = "treasury-posted";
    public const string Journal = "journal-posted";
    public const string Tax = "tax-posted";
    public const string Reconciliations = "bank-reconciled";

    public static IReadOnlyList<string> All { get; } = [Accounts, BankAccounts, Sales, Purchases, Treasury, Journal, Tax, Reconciliations];

    /// <summary>
    /// What a replay sends when the admin names nothing: all but <see cref="Sales"/>. A module that queues a new invoice for the tax authority (EInvoicing) reads
    /// <c>sales-posted</c>, so sending invoices again is a choice made by name (each event carries <c>replayed: true</c>, for a module that must not act on it).
    /// </summary>
    public static IReadOnlyList<string> Default { get; } = [Accounts, BankAccounts, Purchases, Treasury, Journal, Tax, Reconciliations];

    public static string? Normalize(string? name)
    {
        var n = (name ?? "").Trim().ToLowerInvariant();
        if (n.StartsWith("erp-finance.")) n = n["erp-finance.".Length..];
        if (n.EndsWith(".v1")) n = n[..^3];
        return All.Contains(n) ? n : null;
    }
}

public sealed record ReplayCount(string Event, int Sent);

/// <param name="Sent">One count per event kind that was replayed, in the order they were sent.</param>
/// <param name="NotSent">The kinds this call did not replay.</param>
public sealed record ReplayResultDto(string Company, IReadOnlyList<ReplayCount> Sent, IReadOnlyList<string> NotSent);

/// <summary>
/// Sends the company's current state again as the events it sent when it was posted or saved, for a module that joined later or lost its copy (Reporting).
/// Outbox rows are deleted a week after they are sent, so the events cannot be read back: they are built again from what is stored, by the code that posts.
/// A receiver keeps one copy of a document (by its number) and takes an account or a bank account only if newer, so sending what it already holds changes nothing.
/// </summary>
public sealed record ReplayCommand(string Company, IReadOnlyList<string>? Events) : ICommand<Result<ReplayResultDto>>;

public sealed class ReplayHandler(
    CompanyDirectory companies,
    IReadRepository<Account> chart, IReadRepository<BankAccount> banks, IReadRepository<SalesDocument> sales, IReadRepository<PurchaseDocument> purchases,
    IReadRepository<TreasuryDocument> treasury, IReadRepository<JournalEntry> entries, IReadRepository<BankStatement> statements,
    IRepository<BankAccount> saver, IIntegrationEvents events)
    : ICommandHandler<ReplayCommand, Result<ReplayResultDto>>
{
    /// <summary>Documents sent, then saved, in one go: the outbox rows are written by the save.</summary>
    public const int PageSize = 200;

    public async ValueTask<Result<ReplayResultDto>> Handle(ReplayCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, ReplayResultDto>();
        var company = found.Value.Code;

        var wanted = new List<string>();
        foreach (var name in command.Events is { Count: > 0 } ? command.Events : ReplayKinds.Default)
        {
            if (ReplayKinds.Normalize(name) is not { } kind)
                return Result<ReplayResultDto>.Invalid(new ValidationError("events", $"There is no event {name}. Choose from: {string.Join(", ", ReplayKinds.All)}."));
            if (!wanted.Contains(kind)) wanted.Add(kind);
        }

        var sent = new List<ReplayCount>();
        foreach (var kind in ReplayKinds.All.Where(wanted.Contains)) // the same order every time
        {
            var count = kind switch
            {
                ReplayKinds.Accounts => await AccountsAsync(company, ct),
                ReplayKinds.BankAccounts => await BankAccountsAsync(company, ct),
                ReplayKinds.Sales => await PagesAsync(sales, (id, take) => new PostedSalesAfterSpec(company, id, take), d => d.Id, d => PostedEvents.Sales(events, d, replayed: true), ct),
                ReplayKinds.Purchases => await PagesAsync(purchases, (id, take) => new PostedPurchasesAfterSpec(company, id, take), d => d.Id, d => PostedEvents.Purchase(events, d), ct),
                ReplayKinds.Treasury => await PagesAsync(treasury, (id, take) => new PostedTreasuryAfterSpec(company, id, take), d => d.Id, d => PostedEvents.Treasury(events, d), ct),
                ReplayKinds.Tax => await PagesAsync(purchases, (id, take) => new PostedPurchasesAfterSpec(company, id, take), d => d.Id, d => PostedEvents.Tax(events, d, replayed: true), ct)
                    + await PagesAsync(treasury, (id, take) => new PostedTreasuryAfterSpec(company, id, take), d => d.Id, d => PostedEvents.Tax(events, d, replayed: true), ct),
                ReplayKinds.Reconciliations => await ReconciliationsAsync(company, ct),
                _ => await PagesAsync(entries, (id, take) => new PostedEntriesAfterSpec(company, id, take), e => e.Id, e => PostedEvents.Journal(events, e), ct)
            };
            sent.Add(new ReplayCount(kind, count));
        }
        return new ReplayResultDto(company, sent, [.. ReplayKinds.All.Where(k => !wanted.Contains(k))]);
    }

    private async Task<int> AccountsAsync(string company, CancellationToken ct)
    {
        var all = await chart.ListAsync(new ChartSpec(company), ct);
        foreach (var account in all) AccountEvents.Publish(events, account);
        if (all.Count > 0) await saver.SaveChangesAsync(ct); // the save writes the outbox rows
        return all.Count;
    }

    /// <summary>The latest state of every statement that was ever signed off or reopened: signed, or reopened and not signed again. A reader keeps the newest version.</summary>
    private async Task<int> ReconciliationsAsync(string company, CancellationToken ct)
    {
        var all = await statements.ListAsync(new SignedStatementsSpec(company), ct);
        foreach (var s in all)
        {
            if (s.IsSigned) StatementEvents.Publish(events, s, s.SignedDifference ?? 0m, true, s.SignedAt!.Value, s.SignedNote);
            else StatementEvents.Publish(events, s, 0m, false, s.ReopenedAt!.Value, s.ReopenedReason);
        }
        if (all.Count > 0) await saver.SaveChangesAsync(ct); // the save writes the outbox rows
        return all.Count;
    }

    private async Task<int> BankAccountsAsync(string company, CancellationToken ct)
    {
        var all = await banks.ListAsync(new BankAccountsSpec(company), ct);
        foreach (var bank in all) BankAccountEvents.Publish(events, bank);
        if (all.Count > 0) await saver.SaveChangesAsync(ct); // the save writes the outbox rows
        return all.Count;
    }

    private async Task<int> PagesAsync<T>(IReadRepository<T> source, Func<int, int, ISpecification<T>> page, Func<T, int> id, Action<T> publish, CancellationToken ct)
        where T : class, IAggregateRoot
    {
        var total = 0;
        var after = 0;
        while (true)
        {
            var batch = await source.ListAsync(page(after, PageSize), ct);
            if (batch.Count == 0) return total;
            foreach (var item in batch) publish(item);
            await saver.SaveChangesAsync(ct);
            total += batch.Count;
            after = batch.Max(id);
            if (batch.Count < PageSize) return total;
        }
    }
}
