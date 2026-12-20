using Microsoft.EntityFrameworkCore;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Posting;

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data;

public sealed class Transactions(FinanceDbContext db) : ITransactions
{
    public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct) where T : Ardalis.Result.IResult =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            db.ChangeTracker.Clear(); // a retry reads everything again
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            var result = await work(token);
            if (result.Status is Ardalis.Result.ResultStatus.Ok) await transaction.CommitAsync(token);
            return result;
        }, ct);
}

public sealed class PostingPeriods(FinanceDbContext db) : IPostingPeriods
{
    public async Task<PostingPeriod?> LockAsync(string companyCode, DateOnly date, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A period is locked inside the transaction that posts.");

        var years = db.FiscalYears.Where(y => y.CompanyCode == companyCode && y.StartDate <= date && y.EndDate >= date);
        // An update that changes nothing locks the row, on every engine.
        if (await years.ExecuteUpdateAsync(s => s.SetProperty(y => y.Version, y => y.Version), ct) == 0) return null;

        var year = await years.AsNoTracking().SingleAsync(ct);
        return year.PeriodOf(date) is { } period ? new PostingPeriod(year.Code, period.Number, period.Status) : null;
    }
}

public sealed class PostingStore(FinanceDbContext db) : IPostingStore
{
    public void Add(JournalEntry entry) => db.Add(entry);
    public void Add(PostingRecord record) => db.Add(record);
}
