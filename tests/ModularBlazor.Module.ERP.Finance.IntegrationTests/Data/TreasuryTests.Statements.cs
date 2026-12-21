using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Balance sheet, profit and loss, and the year-end closing entry, on entries written straight to the books.</summary>
public sealed partial class TreasuryTests
{
    /// <summary>
    /// Two years. 2026: capital 1,000, a sale of 300 and a cost of 80, so bank 1,220 and a result of 220.
    /// 2027: a cost of 100, so bank 1,120 and a result of -100.
    /// </summary>
    private async Task SeedYearsAsync(string tenant)
    {
        await SeedAsync(tenant);
        await using var context = database.For(tenant);
        context.Add(Account.Create("HQ", "3101", "Capital", null, AccountType.Equity, false));
        context.Add(Account.Create("HQ", "3201", "Retained earnings", null, AccountType.Equity, false));
        context.Add(FiscalYear.Create("HQ", "2026", new DateOnly(2026, 1, 1), 12));
        var n = 0;
        void Post(DateOnly date, string debit, string credit, decimal amount)
        {
            var entry = JournalEntry.Create("HQ", "EGP", date, "test", [new(debit, "", amount, null), new(credit, "", null, amount)], "test");
            entry.Post($"JV-{date.Year}-{++n:000000}", "test", DateTimeOffset.UnixEpoch);
            context.Add(entry);
        }
        Post(new(2026, 2, 1), "1101", "3101", 1000m);
        Post(new(2026, 6, 1), "1101", "4101", 300m);
        Post(new(2026, 9, 1), "5101", "1101", 80m);
        Post(new(2027, 3, 1), "5101", "1101", 100m);
        await context.SaveChangesAsync(Ct);
    }

    private async Task<FinancialStatements> StatementsAsync(FinanceDbContext context) =>
        await Task.FromResult(new FinancialStatements(new EfRepository<Account>(context), new LedgerData(context)));

    private async Task<BalanceSheetDto> SheetAsync(string tenant, DateOnly asOf)
    {
        await using var context = database.For(tenant);
        return (await (await StatementsAsync(context)).BalanceSheetAsync("HQ", asOf, Ct)).Value;
    }

    private async Task<ProfitLossDto> ResultAsync(string tenant, DateOnly from, DateOnly to)
    {
        await using var context = database.For(tenant);
        return (await (await StatementsAsync(context)).ProfitLossAsync("HQ", from, to, Ct)).Value;
    }

    private static IReadOnlyList<(string Account, decimal Current, decimal Previous)> Rows(StatementSection section) =>
        [.. section.Rows.Select(r => (r.Account, r.Current, r.Previous))];

    [Fact]
    public async Task TheBalanceSheetBalancesAndShowsTheYearBefore()
    {
        await SeedYearsAsync("sheet");

        var sheet = await SheetAsync("sheet", new DateOnly(2027, 12, 31));

        sheet.Balanced.ShouldBeTrue();
        sheet.PreviousAsOf.ShouldBe(new DateOnly(2026, 12, 31));
        var (assets, liabilities, equity) = (sheet.Sections[0], sheet.Sections[1], sheet.Sections[2]);
        Rows(assets).ShouldBe([("1101", 1120m, 1220m)]);
        liabilities.Rows.ShouldBeEmpty();
        // Capital, and what the books earned that no closing entry has moved yet: 220 - 100, and 220 a year earlier.
        Rows(equity).ShouldBe([("3101", 1000m, 1000m), ("", 120m, 220m)]);
        (assets.Current, equity.Current, assets.Previous, equity.Previous).ShouldBe((1120m, 1120m, 1220m, 1220m));
    }

    [Fact]
    public async Task ProfitAndLossShowsTheRangeAndTheSameRangeAYearEarlier()
    {
        await SeedYearsAsync("result");

        var result = await ResultAsync("result", new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31));

        Rows(result.Sections[0]).ShouldBe([("4101", 0m, 300m)]); // no revenue in 2027, 300 in 2026
        Rows(result.Sections[1]).ShouldBe([("5101", 100m, 80m)]);
        (result.Net, result.PreviousNet).ShouldBe((-100m, 220m));
        (await ResultAsync("result", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))).Sections[0].Current.ShouldBe(300m);
    }

    [Fact]
    public async Task ClosingAYearMovesItsResultToEquityAndLeavesItsProfitAndLossAlone()
    {
        await SeedYearsAsync("closing");

        EntryDtoShape entry;
        await using (var context = database.For("closing"))
        {
            var made = await new Books(context, "mona").CloseYear.Handle(new CreateClosingEntryCommand("HQ", "2026", "3201"), Ct);
            made.IsSuccess.ShouldBeTrue(Why(made));
            entry = new(made.Value.Date, [.. made.Value.Lines.Select(l => (l.Account, l.Debit, l.Credit))]);
        }
        entry.Date.ShouldBe(new DateOnly(2026, 12, 31));
        entry.Lines.ShouldBe([("4101", 300m, 0m), ("5101", 0m, 80m), ("3201", 0m, 220m)]);

        // A draft closes nothing; once posted, the result is in equity and no longer "not yet closed".
        (await SheetAsync("closing", new DateOnly(2026, 12, 31))).Sections[2].Rows.Select(r => r.Account).ShouldBe(["3101", ""]);
        await using (var context = database.For("closing"))
        {
            var draft = await context.JournalEntries.SingleAsync(e => e.SourceType == JournalEntry.YearEndClosing, Ct);
            draft.Post("JV-2026-000099", "sara", DateTimeOffset.UnixEpoch);
            await context.SaveChangesAsync(Ct);
        }

        var sheet = await SheetAsync("closing", new DateOnly(2026, 12, 31));
        sheet.Balanced.ShouldBeTrue();
        Rows(sheet.Sections[2]).ShouldBe([("3101", 1000m, 0m), ("3201", 220m, 0m)]); // nothing yet at the end of 2025
        var later = await SheetAsync("closing", new DateOnly(2027, 12, 31));
        later.Balanced.ShouldBeTrue();
        Rows(later.Sections[2]).ShouldBe([("3101", 1000m, 1000m), ("3201", 220m, 220m), ("", -100m, 0m)]);
        // The year's own profit and loss still shows what the year earned.
        (await ResultAsync("closing", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))).Net.ShouldBe(220m);

        await using var again = database.For("closing");
        (await new Books(again, "mona").CloseYear.Handle(new CreateClosingEntryCommand("HQ", "2026", "3201"), Ct)).Status.ShouldBe(ResultStatus.Conflict);
    }

    private sealed record EntryDtoShape(DateOnly Date, IReadOnlyList<(string Account, decimal Debit, decimal Credit)> Lines);

    [Fact]
    public async Task AClosingEntryNeedsAnEquityAccountAndAYearWithResults()
    {
        await SeedYearsAsync("refused");
        await using var context = database.For("refused");
        var books = new Books(context, "mona");

        (await books.CloseYear.Handle(new CreateClosingEntryCommand("HQ", "2026", "4101"), Ct)).IsSuccess.ShouldBeFalse(); // revenue, not equity
        (await books.CloseYear.Handle(new CreateClosingEntryCommand("HQ", "2026", "9999"), Ct)).IsSuccess.ShouldBeFalse();
        (await books.CloseYear.Handle(new CreateClosingEntryCommand("HQ", "2031", "3201"), Ct)).Status.ShouldBe(ResultStatus.NotFound);

        // A year with nothing booked has nothing to close.
        context.Add(FiscalYear.Create("HQ", "2028", new DateOnly(2028, 1, 1), 12));
        await context.SaveChangesAsync(Ct);
        (await books.CloseYear.Handle(new CreateClosingEntryCommand("HQ", "2028", "3201"), Ct)).Status.ShouldBe(ResultStatus.Conflict);
    }
}
