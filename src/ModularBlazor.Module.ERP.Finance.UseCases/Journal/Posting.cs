using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Journal;

/// <summary>Why an entry is not posted. <see cref="Code"/> is stable, for the module that asked.</summary>
public sealed record Refusal(string Code, string Reason, ResultStatus Status)
{
    public static Refusal Invalid(string code, string reason) => new(code, reason, ResultStatus.Invalid);
    public static Refusal Conflict(string code, string reason) => new(code, reason, ResultStatus.Conflict);

    public Result<T> ToResult<T>() => Status switch
    {
        ResultStatus.Invalid => Result<T>.Invalid(new ValidationError("lines", Reason)),
        ResultStatus.Forbidden => Result<T>.Forbidden([Reason]),
        _ => Result<T>.Conflict(Reason)
    };
}

/// <summary>The checks that need more than the entry, then the number. Call it inside <see cref="ITransactions"/>.</summary>
public sealed class Poster(
    IReadRepository<Account> accounts, IPostingPeriods periods, IDocumentNumbers numbers, IAccessScopes access,
    IIntegrationEvents events, TimeProvider clock)
{
    /// <param name="by">Who posted, when it is not the caller: the module that asked.</param>
    public async Task<Refusal?> PostAsync(JournalEntry entry, CancellationToken ct, string? by = null)
    {
        if (entry.Unbalanced() is { } unbalanced) return Refusal.Invalid("unbalanced", unbalanced);

        var chart = (await accounts.ListAsync(new ChartSpec(entry.CompanyCode), ct)).ToDictionary(a => a.Code);
        foreach (var line in entry.Lines.OrderBy(l => l.LineNumber))
        {
            var wrong = !chart.TryGetValue(line.AccountCode, out var account) ? "there is no account"
                : account.IsGroup ? "a group takes no entries:"
                : !account.IsActive ? "the account is not active:"
                : null;
            if (wrong is not null)
                return Refusal.Invalid("invalid-account", $"Line {line.LineNumber}: {wrong} {line.AccountCode}.");

            // A control account is the total of what customers owe: only documents post to it, and each line says whose.
            if (account!.Control is AccountControl.Receivables or AccountControl.Payables)
            {
                if (!entry.IsDocumentEntry)
                    return Refusal.Invalid("control-account",
                        $"Line {line.LineNumber}: {line.AccountCode} is a control account; only its own documents (invoices, bills, credit and debit notes) post to it.");
                if (string.IsNullOrEmpty(line.PartyCode))
                    return Refusal.Invalid("party-missing", $"Line {line.LineNumber}: a line on {line.AccountCode} needs a customer.");
            }
            // The stock and goods received accounts hold what other modules know (Inventory's moves, the bills that match them): no party, but nothing typed by hand.
            else if (account.Control is AccountControl.Inventory or AccountControl.GoodsReceived && !entry.IsDocumentEntry && by is null)
                return Refusal.Invalid("control-account",
                    $"Line {line.LineNumber}: {line.AccountCode} is a control account; only Inventory's postings and the bills that match its receipts post to it.");
        }

        // The year stays locked until the transaction ends, so the period cannot be closed under this entry.
        if (await periods.LockAsync(entry.CompanyCode, entry.Date, ct) is not { } period)
            return Refusal.Conflict("no-period", $"There is no fiscal period for {entry.Date:yyyy-MM-dd}.");
        if (period.Status == PeriodStatus.Closed)
            return Refusal.Conflict("period-closed", $"Period {period.Number} of {period.Year} is closed.");
        if (period.Status == PeriodStatus.SoftClosed && !await access.HasPermissionAsync(FinancePermissions.PeriodsClose, ct))
            return new Refusal("period-soft-closed", $"Period {period.Number} of {period.Year} is soft closed: only those who close periods post into it.", ResultStatus.Forbidden);

        entry.Post(await numbers.NextAsync(entry.CompanyCode, DocumentTypes.Journal, entry.Date, ct), by ?? access.UserId, clock.GetUtcNow());
        events.Publish(FinanceEvents.JournalPosted,
            new JournalPosted(entry.CompanyCode, entry.Number!, entry.Date, entry.Currency, entry.ReversesNumber,
                [.. entry.Lines.OrderBy(l => l.LineNumber).Select(l => new JournalPostedLine(l.AccountCode, l.Debit, l.Credit))]),
            $"journal:{entry.CompanyCode}:{entry.Number}");
        return null;
    }
}
