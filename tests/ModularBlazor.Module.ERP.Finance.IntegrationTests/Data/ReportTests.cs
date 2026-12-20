using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>The trial balance and the ledger over posted entries on PostgreSQL. Each test uses a tenant of its own.</summary>
public sealed class ReportTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateOnly Start = new(2027, 1, 1);
    private static readonly DateOnly End = new(2027, 12, 31);

    /// <summary>A sale of 100 in 2026; in 2027 sales of 40 (January, cost centre CC-1) and 60 (March), and a draft.</summary>
    private async Task SeedAsync(string tenant)
    {
        await using var context = database.For(tenant);
        context.Add(Account.Create("HQ", "1101", "Cash", "النقدية", AccountType.Asset, false));
        context.Add(Account.Create("HQ", "4103", "Sales", "المبيعات", AccountType.Revenue, false));
        context.Add(FiscalYear.Create("HQ", "2026", new DateOnly(2026, 1, 1), 12));
        context.Add(FiscalYear.Create("HQ", "2027", Start, 12));
        context.Add(Sale(new DateOnly(2026, 6, 1), 100, "JV-2026-000001"));
        context.Add(Sale(new DateOnly(2027, 1, 10), 40, "JV-2027-000001", "CC-1"));
        context.Add(Sale(new DateOnly(2027, 3, 5), 60, "JV-2027-000002"));
        context.Add(Sale(new DateOnly(2027, 3, 6), 999, number: null));
        await context.SaveChangesAsync(Ct);
    }

    private static JournalEntry Sale(DateOnly date, decimal amount, string? number, string? costCentre = null)
    {
        var entry = JournalEntry.Create("HQ", "EGP", date, "Sale",
            [new("1101", "", amount, null, costCentre), new("4103", "Goods", null, amount, costCentre)], "test");
        if (number is not null) entry.Post(number, "test", DateTimeOffset.UnixEpoch);
        return entry;
    }

    private static Reports ReportsOn(FinanceDbContext context) =>
        new(new EfRepository<Account>(context), new EfRepository<FiscalYear>(context), new LedgerData(context));

    [Fact]
    public async Task TheTrialBalanceBalancesAndKeepsEarlierProfitApart()
    {
        await SeedAsync("trial");
        await using var context = database.For("trial");

        var report = (await ReportsOn(context).TrialBalanceAsync("hq", new DateOnly(2027, 3, 1), End, null, Ct)).Value;

        report.Rows.Select(r => (r.Account, r.Opening, r.Debit, r.Credit, r.Closing)).ShouldBe(
        [
            ("1101", 140m, 60m, 0m, 200m),
            ("4103", -40m, 0m, 60m, -100m),
            ("", -100m, 0m, 0m, -100m)
        ]);
        report.Totals.ShouldBe(new TrialBalanceTotals(140, 140, 60, 60, 200, 200));
        report.CostCentres.ShouldBe(["CC-1"]);
    }

    [Fact]
    public async Task ACostCentreSeesOnlyItsLines()
    {
        await SeedAsync("centre");
        await using var context = database.For("centre");

        var report = (await ReportsOn(context).TrialBalanceAsync("HQ", Start, End, "CC-1", Ct)).Value;

        report.Rows.Select(r => (r.Account, r.Closing)).ShouldBe([("1101", 40m), ("4103", -40m)]);
    }

    [Fact]
    public async Task ALaterPageOfTheLedgerCarriesTheBalanceOn()
    {
        await SeedAsync("ledger");
        await using var context = database.For("ledger");

        var page = (await ReportsOn(context).LedgerAsync("HQ", "1101", Start, End, null, 1, 1, Ct)).Value;

        (page.Opening, page.Debit, page.Credit, page.Closing, page.Count).ShouldBe((100, 100, 0, 200, 2));
        var row = page.Rows.ShouldHaveSingleItem();
        (row.Number, row.Description, row.Debit, row.Balance).ShouldBe(("JV-2027-000002", "Sale", 60, 200));
    }

    [Fact]
    public async Task RevenueStartsEachYearAtZeroAndShowsTheLinesText()
    {
        await SeedAsync("revenue");
        await using var context = database.For("revenue");

        var ledger = (await ReportsOn(context).LedgerAsync("HQ", "4103", Start, End, null, 0, 50, Ct)).Value;

        ledger.Opening.ShouldBe(0);
        ledger.Rows.Select(r => (r.Description, r.Balance)).ShouldBe([("Goods", -40m), ("Goods", -100m)]);
    }
}
