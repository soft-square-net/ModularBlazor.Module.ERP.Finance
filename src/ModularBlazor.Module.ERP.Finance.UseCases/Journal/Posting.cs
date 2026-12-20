using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Journal;

/// <summary>The checks that need more than the entry, then the number. Call it inside <see cref="ITransactions"/>.</summary>
public sealed class Poster(
    IReadRepository<Account> accounts, IPostingPeriods periods, IDocumentNumbers numbers, IAccessScopes access,
    IIntegrationEvents events, TimeProvider clock)
{
    public async Task<Result> PostAsync(JournalEntry entry, CancellationToken ct)
    {
        if (entry.Unbalanced() is { } unbalanced) return Result.Invalid(new ValidationError("lines", unbalanced));

        var chart = (await accounts.ListAsync(new ChartSpec(entry.CompanyCode), ct)).ToDictionary(a => a.Code);
        foreach (var line in entry.Lines.OrderBy(l => l.LineNumber))
        {
            var wrong = !chart.TryGetValue(line.AccountCode, out var account) ? "there is no account"
                : account.IsGroup ? "a group takes no entries:"
                : !account.IsActive ? "the account is not active:"
                : null;
            if (wrong is not null)
                return Result.Invalid(new ValidationError("lines", $"Line {line.LineNumber}: {wrong} {line.AccountCode}."));
        }

        // The year stays locked until the transaction ends, so the period cannot be closed under this entry.
        if (await periods.LockAsync(entry.CompanyCode, entry.Date, ct) is not { } period)
            return Result.Conflict($"There is no fiscal period for {entry.Date:yyyy-MM-dd}.");
        if (period.Status == PeriodStatus.Closed)
            return Result.Conflict($"Period {period.Number} of {period.Year} is closed.");
        if (period.Status == PeriodStatus.SoftClosed && !await access.HasPermissionAsync(FinancePermissions.PeriodsClose, ct))
            return Result.Forbidden($"Period {period.Number} of {period.Year} is soft closed: only those who close periods post into it.");

        entry.Post(await numbers.NextAsync(entry.CompanyCode, DocumentTypes.Journal, entry.Date, ct), access.UserId, clock.GetUtcNow());
        events.Publish(FinanceEvents.JournalPosted,
            new JournalPosted(entry.CompanyCode, entry.Number!, entry.Date, entry.Currency, entry.ReversesNumber,
                [.. entry.Lines.OrderBy(l => l.LineNumber).Select(l => new JournalPostedLine(l.AccountCode, l.Debit, l.Credit))]),
            $"journal:{entry.CompanyCode}:{entry.Number}");
        return Result.Success();
    }
}
