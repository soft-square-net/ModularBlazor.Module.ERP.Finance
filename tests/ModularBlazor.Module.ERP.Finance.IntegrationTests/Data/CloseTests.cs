using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases.Periods;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Period close checks and opening balances on PostgreSQL. Each test uses a tenant of its own.</summary>
public sealed class CloseTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateOnly Start = new(2027, 1, 1);

    private async Task SeedAsync(string tenant)
    {
        await using var context = database.For(tenant);
        context.Add(Account.Create("HQ", "1101", "Cash", null, AccountType.Asset, false));
        context.Add(Account.Create("HQ", "3101", "Capital", null, AccountType.Equity, false));
        context.Add(FiscalYear.Create("HQ", "2027", Start, 12));
        await context.SaveChangesAsync(Ct);
    }

    private static JournalEntry Entry(DateOnly date, decimal amount, string? number, bool opening = false)
    {
        var entry = JournalEntry.Create("HQ", "EGP", date, "", [new("1101", "", amount, null), new("3101", "", null, amount)], "test", opening);
        if (number is not null) entry.Post(number, "test", DateTimeOffset.UnixEpoch);
        return entry;
    }

    private async Task<IReadOnlyList<CloseProblem>> CheckAsync(string tenant, int period)
    {
        await using var context = database.For(tenant);
        var year = await context.FiscalYears.SingleAsync(Ct);
        var checks = new CloseChecks(new EfRepository<FiscalYear>(context), new EfRepository<JournalEntry>(context),
            new EfRepository<PostingRecord>(context), new EfRepository<Account>(context), new LedgerData(context),
            new Subledgers(new SubledgerData(context)), new EfRepository<PurchaseDocument>(context), new NoStock());
        return await checks.RunAsync("HQ", year.Periods.Single(p => p.Number == period), Ct);
    }

    [Fact]
    public async Task DraftsRejectionsAndOpenEarlierPeriodsHoldAPeriodOpen()
    {
        await SeedAsync("checks");
        await using (var context = database.For("checks"))
        {
            context.Add(Entry(new DateOnly(2027, 2, 3), 10, number: null));
            var rejected = PostingRecord.Create("erp-sales", "invoice", "1");
            rejected.Received(1, "HQ", new DateOnly(2027, 2, 28), "{}", DateTimeOffset.UnixEpoch);
            rejected.Rejected("missing-rule", "No rule.");
            context.Add(rejected);
            await context.SaveChangesAsync(Ct);
        }

        (await CheckAsync("checks", 1)).ShouldBeEmpty();
        (await CheckAsync("checks", 2)).Select(p => (p.Code, p.Count))
            .ShouldBe([("earlier-open", 1), ("drafts", 1), ("rejected-requests", 1)]);

        await using (var context = database.For("checks"))
        {
            var record = await context.PostingRecords.SingleAsync(Ct);
            record.Dismiss();
            await context.SaveChangesAsync(Ct);
        }

        (await CheckAsync("checks", 2)).Select(p => p.Code).ShouldBe(["earlier-open", "drafts"]);
    }

    [Fact]
    public async Task OpeningBalancesCountAsOpeningEvenInTheirOwnPeriod()
    {
        await SeedAsync("opening");
        await using var context = database.For("opening");
        context.Add(Entry(Start, 500, "JV-2027-000001", opening: true));
        context.Add(Entry(new DateOnly(2027, 1, 5), 20, "JV-2027-000002"));
        await context.SaveChangesAsync(Ct);
        var reports = new Reports(new EfRepository<Account>(context), new EfRepository<FiscalYear>(context), new LedgerData(context));

        var trial = (await reports.TrialBalanceAsync("HQ", Start, new DateOnly(2027, 1, 31), null, Ct)).Value;
        var ledger = (await reports.LedgerAsync("HQ", "1101", Start, new DateOnly(2027, 1, 31), null, 0, 50, Ct)).Value;

        trial.Rows.Select(r => (r.Account, r.Opening, r.Debit, r.Credit, r.Closing))
            .ShouldBe([("1101", 500m, 20m, 0m, 520m), ("3101", -500m, 0m, 20m, -520m)]);
        (ledger.Opening, ledger.Debit, ledger.Closing, ledger.Count).ShouldBe((500, 20, 520, 1));
    }

    [Fact]
    public void OpeningBalancesAreReversedOnTheirOwnDateAsOpening()
    {
        var entry = Entry(Start, 500, "JV-2027-000001", opening: true);

        Should.Throw<soft.square.net.WebApi.SharedKernel.DomainException>(() => entry.Reversal(Start.AddDays(1), null, "test"));
        entry.Reversal(Start, null, "test").IsOpening.ShouldBeTrue();
    }
}
