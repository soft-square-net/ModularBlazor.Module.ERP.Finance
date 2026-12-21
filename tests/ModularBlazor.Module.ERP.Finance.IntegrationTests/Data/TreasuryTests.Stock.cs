using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Periods;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Inventory's answer for the close check: nothing asked for, a fixed answer, or no answer.</summary>
public sealed class NoStock : IStockValueSource
{
    public Task<StockTotals?> TotalsAsync(string company, DateOnly asOf, CancellationToken ct) => throw new InvalidOperationException("Inventory should not be asked.");
}

public sealed class FixedStock(StockTotals? answer, bool unreachable = false) : IStockValueSource
{
    public int Asked { get; private set; }

    public Task<StockTotals?> TotalsAsync(string company, DateOnly asOf, CancellationToken ct)
    {
        Asked++;
        return unreachable ? throw new InventoryUnavailableException("down") : Task.FromResult(answer);
    }
}

/// <summary>The period close against Inventory's stock value, through the inventory and goods received control accounts.</summary>
public sealed partial class TreasuryTests
{
    private async Task<IReadOnlyList<CloseProblem>> StockProblemsAsync(string tenant, IStockValueSource stock, bool controls = true)
    {
        await using var context = database.For(tenant);
        if (controls)
        {
            var inventory = Account.Create("HQ", "1401", "Stock", null, AccountType.Asset, false);
            inventory.Update("Stock", null, false, true, null, AccountControl.Inventory);
            var received = Account.Create("HQ", "2102", "Goods received, not invoiced", null, AccountType.Liability, false);
            received.Update("Goods received, not invoiced", null, false, true, null, AccountControl.GoodsReceived);
            context.AddRange(inventory, received);
            // What Inventory's receipt against an order books: stock in, goods received against it.
            var entry = JournalEntry.Create("HQ", "EGP", Day, "receipt", [new("1401", "", 100m, null), new("2102", "", null, 100m)], "erp-inventory");
            entry.Post("JV-2027-000050", "erp-inventory", DateTimeOffset.UnixEpoch);
            context.Add(entry);
            await context.SaveChangesAsync(Ct);
        }
        var year = await context.FiscalYears.Include(y => y.Periods).SingleAsync(Ct);
        var checks = new CloseChecks(new EfRepository<FiscalYear>(context), new EfRepository<JournalEntry>(context), new EfRepository<PostingRecord>(context),
            new EfRepository<Account>(context), new LedgerData(context), new Subledgers(new SubledgerData(context)), new EfRepository<PurchaseDocument>(context), stock);
        return await checks.RunAsync("HQ", year.Periods.Single(p => p.Number == 3), Ct);
    }

    [Fact]
    public async Task AgreeingStockAndGoodsReceivedLeaveThePeriodOpenToClose()
    {
        await SeedAsync("stock-agree");

        var problems = await StockProblemsAsync("stock-agree", new FixedStock(new StockTotals(100m, 100m)));

        problems.Select(p => p.Code).ShouldNotContain("stock-differ");
        problems.Select(p => p.Code).ShouldNotContain("grni-differ");
    }

    [Fact]
    public async Task AStockValueThatDiffersFromTheInventoryAccountsHoldsThePeriodOpenAndShowsBothAmounts()
    {
        await SeedAsync("stock-differ");

        var problems = await StockProblemsAsync("stock-differ", new FixedStock(new StockTotals(90m, 100m)));

        problems.Single(p => p.Code == "stock-differ").Reason.ShouldBe("Stock: the inventory control accounts hold 100.00, Inventory's stock is worth 90.00.");
        problems.Select(p => p.Code).ShouldNotContain("grni-differ");
    }

    [Fact]
    public async Task ReceiptsNotInTheGoodsReceivedAccountHoldThePeriodOpen()
    {
        await SeedAsync("grni-differ");

        var problems = await StockProblemsAsync("grni-differ", new FixedStock(new StockTotals(100m, 120m)));

        problems.Single(p => p.Code == "grni-differ").Reason.ShouldBe(
            "Goods received, not invoiced: the control accounts hold 100.00, receipts against orders (120.00) less matched bills (0.00) leave 120.00.");
    }

    [Fact]
    public async Task InventoryThatCannotBeAskedOrDoesNotKnowTheCompanyIsAProblemNotASilentPass()
    {
        await SeedAsync("stock-down");
        (await StockProblemsAsync("stock-down", new FixedStock(null, unreachable: true))).Select(p => p.Code).ShouldContain("inventory-unreachable");

        await SeedAsync("stock-unknown");
        (await StockProblemsAsync("stock-unknown", new FixedStock(null))).Select(p => p.Code).ShouldContain("inventory-unknown");
    }

    [Fact]
    public async Task WithoutControlAccountsInventoryIsNotAsked()
    {
        await SeedAsync("stock-none");
        var stock = new FixedStock(new StockTotals(1m, 1m));

        var problems = await StockProblemsAsync("stock-none", stock, controls: false);

        stock.Asked.ShouldBe(0);
        problems.Select(p => p.Code).ShouldNotContain("stock-differ");
    }
}
