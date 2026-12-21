using soft.square.net.WebApi.Data;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases.Periods;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;
using ModularBlazor.Module.ERP.Finance.UseCases.Treasury;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Ageing, statements and the close check against the control accounts, built on what receipts and payments post.</summary>
public sealed partial class TreasuryTests
{
    private async Task<Result<AgeingDto>> AgeingAsync(string tenant, string kind, DateOnly asOf)
    {
        await using var context = database.For(tenant);
        return await new Subledgers(new SubledgerData(context)).AgeingAsync("HQ", kind, asOf, Ct);
    }

    private async Task<Result<StatementDto>> StatementAsync(string tenant, string kind, string party, DateOnly from, DateOnly to)
    {
        await using var context = database.For(tenant);
        return await new Subledgers(new SubledgerData(context)).StatementAsync("HQ", kind, party, from, to, Ct);
    }

    private async Task<IReadOnlyList<CloseProblem>> CloseProblemsAsync(string tenant, int period)
    {
        await using var context = database.For(tenant);
        var year = await context.FiscalYears.Include(y => y.Periods).SingleAsync(Ct);
        var checks = new CloseChecks(new EfRepository<FiscalYear>(context), new EfRepository<JournalEntry>(context), new EfRepository<PostingRecord>(context),
            new EfRepository<Account>(context), new LedgerData(context), new Subledgers(new SubledgerData(context)), new EfRepository<PurchaseDocument>(context), new NoStock());
        return await checks.RunAsync("HQ", year.Periods.Single(p => p.Number == period), Ct);
    }

    [Fact]
    public async Task AnInvoiceAgesFromItsDueDate()
    {
        await SeedAsync("ageing");
        await InvoiceAsync("ageing"); // 114.00, due the day it is dated

        (await AgeingAsync("ageing", "customers", Day.AddDays(-1))).Value.Rows.ShouldBeEmpty(); // not posted yet on that date
        (await AgeingAsync("ageing", "customers", Day)).Value.Totals.NotDue.ShouldBe(114m);
        (await AgeingAsync("ageing", "customers", Day.AddDays(30))).Value.Totals.Days1To30.ShouldBe(114m);
        (await AgeingAsync("ageing", "customers", Day.AddDays(31))).Value.Totals.Days31To60.ShouldBe(114m);
        (await AgeingAsync("ageing", "customers", Day.AddDays(61))).Value.Totals.Days61To90.ShouldBe(114m);
        var late = (await AgeingAsync("ageing", "customers", Day.AddDays(91))).Value;
        (late.Totals.Over90, late.Totals.Total, late.Rows.Single().PartyCode).ShouldBe((114m, 114m, "C001"));
    }

    [Fact]
    public async Task APartPaymentLeavesTheRestAndAnAdvanceShowsAsUnapplied()
    {
        await SeedAsync("part-age");
        var invoice = await InvoiceAsync("part-age");
        await SettleAsync("part-age", TreasuryKind.Receipt, 50m, parts: new AllocationLine(invoice.Id, 50m));
        await SettleAsync("part-age", TreasuryKind.Receipt, 200m); // on account

        var row = (await AgeingAsync("part-age", "customers", Day)).Value.Rows.Single();

        (row.NotDue, row.Unapplied, row.Total).ShouldBe((64m, -200m, -136m));
    }

    [Fact]
    public async Task ASettledInvoiceLeavesTheAgeing()
    {
        await SeedAsync("settled");
        var bill = await BillAsync("settled");
        (await AgeingAsync("settled", "suppliers", Day)).Value.Totals.Total.ShouldBe(114m);

        await SettleAsync("settled", TreasuryKind.Payment, 114m, parts: new AllocationLine(bill.Id, 114m));

        (await AgeingAsync("settled", "suppliers", Day)).Value.Rows.ShouldBeEmpty();
        (await AgeingAsync("settled", "customers", Day)).Value.Rows.ShouldBeEmpty();
        (await AgeingAsync("settled", "nobody", Day)).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task AStatementListsTheMovementsWithARunningBalanceAndWhatIsLeftOnEachInvoice()
    {
        await SeedAsync("statement");
        var invoice = await InvoiceAsync("statement");
        await SettleAsync("statement", TreasuryKind.Receipt, 50m, parts: new AllocationLine(invoice.Id, 50m));

        var statement = (await StatementAsync("statement", "customers", "c001", new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31))).Value;

        statement.PartyCode.ShouldBe("C001");
        statement.Opening.ShouldBe(0m);
        statement.Rows.Select(r => (r.Type, r.Debit, r.Credit, r.Balance, r.Open)).ShouldBe(
        [
            ("invoice", 114m, 0m, 114m, (decimal?)64m),
            ("receipt", 0m, 50m, 64m, null)
        ]);
        (statement.Debit, statement.Credit, statement.Closing).ShouldBe((114m, 50m, 64m));

        var later = (await StatementAsync("statement", "customers", "C001", Day.AddDays(1), new DateOnly(2027, 12, 31))).Value;
        (later.Opening, later.Rows.Count, later.Closing).ShouldBe((64m, 0, 64m));
        (await StatementAsync("statement", "customers", "C999", Day, Day)).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task ASupplierStatementShowsWhatIsOwed()
    {
        await SeedAsync("supplier-statement");
        var bill = await BillAsync("supplier-statement");
        await SettleAsync("supplier-statement", TreasuryKind.Payment, 100m, parts: new AllocationLine(bill.Id, 100m));

        var statement = (await StatementAsync("supplier-statement", "suppliers", "S001", Day, Day)).Value;

        statement.Rows.Select(r => (r.Type, r.Balance)).ShouldBe([("bill", 114m), ("payment", 14m)]);
        statement.Closing.ShouldBe(14m);
    }

    [Fact]
    public async Task APeriodClosesWhileControlAccountsAndBalancesAgree()
    {
        await SeedAsync("agree");
        var invoice = await InvoiceAsync("agree");
        await BillAsync("agree");
        await SettleAsync("agree", TreasuryKind.Receipt, 50m, "WHT5", 20m, new AllocationLine(invoice.Id, 51m));
        await SettleAsync("agree", TreasuryKind.Receipt, 30m); // an advance

        (await CloseProblemsAsync("agree", 3)).Select(p => p.Code).ShouldNotContain("receivables-differ");
        (await CloseProblemsAsync("agree", 3)).Select(p => p.Code).ShouldNotContain("payables-differ");
    }

    [Fact]
    public async Task AnEntryThatSkippedTheDocumentsHoldsThePeriodOpen()
    {
        await SeedAsync("differ");
        await InvoiceAsync("differ");
        await using (var context = database.For("differ"))
        {
            // Booked straight on the control account, as no handler lets anyone do.
            var entry = JournalEntry.Create("HQ", "EGP", Day, "stray", [new("1201", "", 10m, null), new("4101", "", null, 10m)], "test");
            entry.Post("JV-2027-000099", "test", DateTimeOffset.UnixEpoch);
            context.Add(entry);
            await context.SaveChangesAsync(Ct);
        }

        var problems = await CloseProblemsAsync("differ", 3);

        problems.Single(p => p.Code == "receivables-differ").Reason.ShouldBe("Receivables: the control accounts hold 124.00, the customer balances add up to 114.00.");
        problems.Select(p => p.Code).ShouldNotContain("payables-differ");
    }
}
