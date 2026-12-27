using Ardalis.Result;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Purchases;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>A supplier's bill matched to the received goods of a Purchasing order: goods received not invoiced, and the price variance.</summary>
public sealed partial class PurchaseTests
{
    private async Task SeedOrderAsync(string tenant, bool rules = true, string supplier = "S001")
    {
        await SeedAsync(tenant);
        await using var context = database.For(tenant);
        context.Add(Account.Create("HQ", "2201", "Goods received not invoiced", null, AccountType.Liability, false));
        context.Add(Account.Create("HQ", "5201", "Purchase price variance", null, AccountType.Expense, false));
        if (rules)
        {
            context.Add(PostingRule.Create("HQ", "purchase-bill", "goods-received", EntrySide.Debit, "2201"));
            context.Add(PostingRule.Create("HQ", "purchase-bill", "price-variance", EntrySide.Debit, "5201"));
        }
        context.Add(OrderCopy.Create("HQ", "PO-2027-000001", "PartlyReceived", supplier, "EGP", [(1, "PEN", 10m, 5m, 6m), (2, "INK", 4m, 2m, 4m)], 1));
        await context.SaveChangesAsync(Ct);
    }

    private static PurchaseLineInput Matched(decimal quantity, decimal price, int line = 1) =>
        new("Pen", quantity, price, null, null, null, "po-2027-000001", line, OrderPrice: 999m); // the price sent is replaced

    private async Task<OrderCopy> OrderAsync(string tenant)
    {
        await using var context = database.For(tenant);
        return (await new EfRepository<OrderCopy>(context).FirstOrDefaultAsync(new OrderCopyByNumberSpec("HQ", "PO-2027-000001"), Ct))!;
    }

    [Fact]
    public async Task AMatchedBillClearsGoodsReceivedAtTheOrdersPriceAndBooksTheDifferenceToTheVariance()
    {
        await SeedOrderAsync("m1");
        var draft = await DraftAsync("m1", lines: [Matched(4, 5.5m)]);
        draft.IsSuccess.ShouldBeTrue(Why(draft));
        (draft.Value.Lines[0].OrderNumber, draft.Value.Lines[0].OrderUnitPrice, draft.Value.Lines[0].MatchedValue, draft.Value.Lines[0].PriceVariance)
            .ShouldBe(("PO-2027-000001", 5m, 20m, 2m));

        var approved = await ApproveAsync("m1", draft.Value);
        approved.IsSuccess.ShouldBeTrue(Why(approved));
        await using var context = database.For("m1");
        var books = new Books(context, "sara");
        var posted = await books.Post.Handle(new PostPurchaseCommand("HQ", approved.Value.Id, approved.Value.Version), Ct);
        posted.IsSuccess.ShouldBeTrue(Why(posted));

        var entry = await EntryAsync("m1", posted.Value.EntryNumber!);
        entry.Lines.Single(l => l.AccountCode == "2101").Credit.ShouldBe(22m);
        entry.Lines.Single(l => l.AccountCode == "2201").Debit.ShouldBe(20m);
        entry.Lines.Single(l => l.AccountCode == "5201").Debit.ShouldBe(2m);
        entry.Lines.ShouldNotContain(l => l.AccountCode == "5101");
        entry.Lines.Sum(l => l.Debit).ShouldBe(entry.Lines.Sum(l => l.Credit));

        var billed = (OrderBilled)books.Published.Single(e => e.Type == FinanceEvents.OrderBilled).Data;
        (billed.BillNumber, billed.Lines.Single().OrderNumber, billed.Lines.Single().Quantity, billed.Lines.Single().Net, billed.Lines.Single().MatchedValue)
            .ShouldBe((posted.Value.Number!, "PO-2027-000001", 4m, 22m, 20m));
        (await OrderAsync("m1")).Lines.Single(l => l.LineNumber == 1).BilledQuantity.ShouldBe(4m);

        var tax = (TaxPosted)books.Published.Single(e => e.Type == FinanceEvents.TaxPosted).Data;
        (tax.Kind, tax.Number, tax.Withholding, tax.Replayed).ShouldBe(("bill", posted.Value.Number!, null, (bool?)null));
        (tax.Lines.Sum(l => l.Net), tax.Lines.Sum(l => l.Tax)).ShouldBe((posted.Value.Net, posted.Value.Tax));
    }

    [Fact]
    public async Task ABillBelowTheOrdersPriceCreditsTheVariance()
    {
        await SeedOrderAsync("m2");

        var posted = await IssueAsync("m2", lines: [Matched(2, 4m)]);

        var entry = await EntryAsync("m2", posted.EntryNumber!);
        entry.Lines.Single(l => l.AccountCode == "2201").Debit.ShouldBe(10m);
        entry.Lines.Single(l => l.AccountCode == "5201").Credit.ShouldBe(2m);
        entry.Lines.Single(l => l.AccountCode == "2101").Credit.ShouldBe(8m);
    }

    [Fact]
    public async Task AnOrdinaryLineOnTheSameBillStillGoesToItsExpenseAccount()
    {
        await SeedOrderAsync("m3");

        var posted = await IssueAsync("m3", lines: [Matched(3, 5m), Item(1, 10m, tax: null)]);

        var entry = await EntryAsync("m3", posted.EntryNumber!);
        entry.Lines.Single(l => l.AccountCode == "2201").Debit.ShouldBe(15m);
        entry.Lines.Single(l => l.AccountCode == "5101").Debit.ShouldBe(10m);
        entry.Lines.ShouldNotContain(l => l.AccountCode == "5201"); // billed at the order's price: no variance
    }

    [Fact]
    public async Task ABillCannotClaimMoreThanWasReceivedAndNotYetBilled()
    {
        await SeedOrderAsync("m4"); // 10 ordered, 6 received

        var draft = await DraftAsync("m4", lines: [Matched(7, 5m)]);

        draft.IsSuccess.ShouldBeFalse();
        Why(draft).ShouldContain("6 received and not yet billed");
    }

    [Fact]
    public async Task TwoDraftsCannotTogetherBillMoreThanWasReceived()
    {
        await SeedOrderAsync("m5");
        var first = await DraftAsync("m5", "SUP-1", lines: [Matched(4, 5m)]);
        var second = await DraftAsync("m5", "SUP-2", lines: [Matched(4, 5m)]); // each fits alone
        first.IsSuccess.ShouldBeTrue(Why(first));
        second.IsSuccess.ShouldBeTrue(Why(second));
        var secondApproved = await ApproveAsync("m5", second.Value); // approved while the goods are still unbilled
        secondApproved.IsSuccess.ShouldBeTrue(Why(secondApproved));
        var firstApproved = await ApproveAsync("m5", first.Value);
        (await PostAsync("m5", firstApproved.Value)).IsSuccess.ShouldBeTrue();

        var late = await PostAsync("m5", secondApproved.Value);

        late.IsSuccess.ShouldBeFalse();
        Why(late).ShouldContain("2 received and not yet billed");
        (await OrderAsync("m5")).Lines.Single(l => l.LineNumber == 1).BilledQuantity.ShouldBe(4m);
    }

    [Fact]
    public async Task TheOrderMustBeThisSuppliersAndKnownAndHaveTheLine()
    {
        await SeedOrderAsync("m6", supplier: "S002");
        Why(await DraftAsync("m6", lines: [Matched(1, 5m)])).ShouldContain("is for supplier S002");

        await SeedOrderAsync("m7");
        Why(await DraftAsync("m7", lines: [Matched(1, 5m, line: 9)])).ShouldContain("has no line 9");
        Why(await DraftAsync("m7", lines: [new PurchaseLineInput("x", 1, 1m, null, null, null, "PO-NONE", 1)])).ShouldContain("there is no order PO-NONE");
    }

    [Fact]
    public async Task ABillWithoutTheRulesForGoodsReceivedCannotBeApproved()
    {
        await SeedOrderAsync("m8", rules: false);
        var draft = await DraftAsync("m8", lines: [Matched(1, 5m)]);
        draft.IsSuccess.ShouldBeTrue(Why(draft));

        var approved = await ApproveAsync("m8", draft.Value);

        approved.IsSuccess.ShouldBeFalse();
        Why(approved).ShouldContain("goods-received");
    }

    [Fact]
    public async Task OnlyABillIsMatchedToAnOrder()
    {
        await SeedOrderAsync("m9");
        var bill = await IssueAsync("m9", lines: [Matched(1, 5m)]);

        var note = await DraftAsync("m9", "DN-1", PurchaseKind.DebitNote, bill.Id, lines: [Matched(1, 5m)]);

        note.IsSuccess.ShouldBeFalse();
    }
}
