using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>An invoice matched to the delivered goods of a Sales order: at the order's price, at most what was delivered and not yet invoiced.</summary>
public sealed partial class SalesTests
{
    private async Task SeedOrderAsync(string tenant, string customer = "C001")
    {
        await SeedAsync(tenant);
        await using var context = database.For(tenant);
        context.Add(SalesOrderCopy.Create("HQ", "SO-2027-000001", "Approved", customer, "EGP", [(1, "PEN", 10m, 5m, 6m), (2, "INK", 4m, 2m, 0m)], 1));
        await context.SaveChangesAsync(Ct);
    }

    private static SalesLineInput Matched(decimal quantity, int line = 1, decimal price = 999m) =>
        new("Pen", quantity, price, null, "VAT14", "4101", "so-2027-000001", line, OrderPrice: 999m); // the price sent is replaced

    private async Task<SalesOrderCopy> OrderAsync(string tenant)
    {
        await using var context = database.For(tenant);
        return (await new EfRepository<SalesOrderCopy>(context).FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec("HQ", "SO-2027-000001"), Ct))!;
    }

    [Fact]
    public async Task AMatchedInvoiceBooksTheDeliveredGoodsAtTheOrdersPriceAndTellsSales()
    {
        await SeedOrderAsync("o1");
        var draft = await DraftAsync("o1", lines: [Matched(4)]);
        draft.IsSuccess.ShouldBeTrue(Why(draft));
        (draft.Value.Lines[0].OrderNumber, draft.Value.Lines[0].OrderLine, draft.Value.Lines[0].UnitPrice, draft.Value.Net).ShouldBe(("SO-2027-000001", 1, 5m, 20m));

        var approved = await ApproveAsync("o1", draft.Value);
        approved.IsSuccess.ShouldBeTrue(Why(approved));
        await using var context = database.For("o1");
        var books = new Books(context);
        var posted = await books.Post.Handle(new PostSalesCommand("HQ", approved.Value.Id, approved.Value.Version), Ct);
        posted.IsSuccess.ShouldBeTrue(Why(posted));

        var entry = await EntryAsync("o1", posted.Value.EntryNumber!);
        entry.Lines.Single(l => l.AccountCode == "4101").Credit.ShouldBe(20m);
        entry.Lines.Sum(l => l.Debit).ShouldBe(entry.Lines.Sum(l => l.Credit));

        var invoiced = (OrderInvoiced)books.Published.Single(e => e.Type == FinanceEvents.OrderInvoiced).Data;
        (invoiced.InvoiceNumber, invoiced.PartyCode, invoiced.Lines.Single().OrderNumber, invoiced.Lines.Single().OrderLine, invoiced.Lines.Single().Quantity, invoiced.Lines.Single().Net)
            .ShouldBe((posted.Value.Number!, "C001", "SO-2027-000001", 1, 4m, 20m));
        (await OrderAsync("o1")).Lines.Single(l => l.LineNumber == 1).InvoicedQuantity.ShouldBe(4m);
    }

    private static soft.square.net.WebApi.Contracts.Messaging.IntegrationEnvelope Decision(string number, string status, DateTimeOffset at, string? reasons = null) =>
        new(Guid.NewGuid(), FinanceEvents.EtaDocumentDecided, "acme", "doc", at, "test", "erp-einvoicing",
            System.Text.Json.JsonSerializer.SerializeToElement(new EtaDocumentDecided("hq", number, "invoice", status, "uuid-1", "long-1",
                status == "valid" ? "https://preprod.invoicing.eta.gov.eg/documents/uuid-1/share/long-1" : null, reasons, at),
                soft.square.net.WebApi.Contracts.Messaging.IntegrationEnvelope.JsonOptions));

    [Fact]
    public async Task EInvoicingsAnswerIsKeptOnThePostedDocumentAndShownInTheDto()
    {
        await SeedOrderAsync("e1");
        var approved = await ApproveAsync("e1", (await DraftAsync("e1", lines: [Matched(2)])).Value);
        var posted = (await PostAsync("e1", approved.Value)).Value;

        var at = DateTimeOffset.UtcNow;
        await Decide("e1", Decision(posted.Number!, "rejected", at, "Bad total"));
        (await ReadAsync("e1", posted.Id)).ShouldBe(("rejected", null, "Bad total"));

        await Decide("e1", Decision(posted.Number!, "valid", at.AddMinutes(-5))); // older: ignored
        (await ReadAsync("e1", posted.Id)).ShouldBe(("rejected", null, "Bad total"));

        await Decide("e1", Decision(posted.Number!, "valid", at.AddMinutes(5)));
        (await ReadAsync("e1", posted.Id)).ShouldBe(("valid", "https://preprod.invoicing.eta.gov.eg/documents/uuid-1/share/long-1", null));
        var dto = (await new GetSalesHandler(new EfRepository<SalesDocument>(database.For("e1"))).Handle(new GetSalesQuery("HQ", posted.Id), Ct)).Value;
        (dto.EtaStatus, dto.EtaUuid, dto.EtaLongId).ShouldBe(("valid", "uuid-1", "long-1"));
    }

    [Fact]
    public async Task ADecisionForADraftOrAnUnknownDocumentChangesNothing()
    {
        await SeedOrderAsync("e2");
        var draft = (await DraftAsync("e2", lines: [Matched(1)])).Value;

        await Decide("e2", Decision("INV-NOPE", "valid", DateTimeOffset.UtcNow));
        await Decide("e2", Decision(draft.Number ?? "x", "valid", DateTimeOffset.UtcNow));

        (await ReadAsync("e2", draft.Id)).Status.ShouldBeNull();
    }

    private async Task Decide(string tenant, soft.square.net.WebApi.Contracts.Messaging.IntegrationEnvelope envelope)
    {
        await using var context = database.For(tenant);
        await new EtaDocumentDecidedHandler(new EfRepository<SalesDocument>(context)).HandleAsync(envelope, Ct);
        await context.SaveChangesAsync(Ct);
    }

    private async Task<(string? Status, string? Url, string? Reasons)> ReadAsync(string tenant, int id)
    {
        await using var context = database.For(tenant);
        var d = await context.Set<SalesDocument>().AsNoTracking().SingleAsync(x => x.Id == id, Ct);
        return (d.EtaStatus, d.EtaShareUrl, d.EtaReasons);
    }

    [Fact]
    public async Task PostingTellsEInvoicingTheWholeDocumentWithItsLinesAndItems()
    {
        await SeedOrderAsync("o1e");
        var draft = await DraftAsync("o1e", lines: [Matched(4), new SalesLineInput("Delivery", 1, 10m, null, null, "4101", ItemCode: "svc-ship")]);
        draft.IsSuccess.ShouldBeTrue(Why(draft));
        (draft.Value.Lines[0].ItemCode, draft.Value.Lines[1].ItemCode).ShouldBe(("PEN", "SVC-SHIP")); // the order line's item; the typed one, upper case

        var approved = await ApproveAsync("o1e", draft.Value);
        await using var context = database.For("o1e");
        var books = new Books(context);
        (await books.Post.Handle(new PostSalesCommand("HQ", approved.Value.Id, approved.Value.Version), Ct)).IsSuccess.ShouldBeTrue();

        var posted = (SalesPosted)books.Published.Single(e => e.Type == FinanceEvents.SalesPosted).Data;
        posted.Lines!.Select(l => (l.LineNumber, l.ItemCode, l.Quantity, l.UnitPrice, l.Net)).ShouldBe([(1, "PEN", 4m, 5m, 20m), (2, "SVC-SHIP", 1m, 10m, 10m)]);
        (posted.PartyNameEn, posted.PostedAt.HasValue).ShouldBe((draft.Value.PartyNameEn, true));
    }

    [Fact]
    public async Task AnInvoiceCannotClaimMoreThanWasDeliveredAndNotYetInvoiced()
    {
        await SeedOrderAsync("o2"); // 10 ordered, 6 delivered

        var draft = await DraftAsync("o2", lines: [Matched(7)]);

        draft.IsSuccess.ShouldBeFalse();
        Why(draft).ShouldContain("6 delivered and not yet invoiced");
    }

    [Fact]
    public async Task GoodsNotYetDeliveredCannotBeInvoiced()
    {
        await SeedOrderAsync("o3"); // line 2 has nothing delivered

        var draft = await DraftAsync("o3", lines: [Matched(1, line: 2)]);

        draft.IsSuccess.ShouldBeFalse();
        Why(draft).ShouldContain("0 delivered and not yet invoiced");
    }

    [Fact]
    public async Task TwoApprovedInvoicesCannotTogetherClaimMoreThanWasDelivered()
    {
        await SeedOrderAsync("o4");
        var first = (await DraftAsync("o4", lines: [Matched(4)])).Value;
        var second = (await DraftAsync("o4", lines: [Matched(4)])).Value; // each fits alone
        var secondApproved = (await ApproveAsync("o4", second)).Value;
        var firstApproved = (await ApproveAsync("o4", first)).Value;
        (await PostAsync("o4", firstApproved)).IsSuccess.ShouldBeTrue();

        var late = await PostAsync("o4", secondApproved);

        late.IsSuccess.ShouldBeFalse();
        Why(late).ShouldContain("2 delivered and not yet invoiced");
        (await OrderAsync("o4")).Lines.Single(l => l.LineNumber == 1).InvoicedQuantity.ShouldBe(4m);
    }

    [Fact]
    public async Task TheOrderMustBeThisCustomersAndKnownAndHaveTheLine()
    {
        await SeedOrderAsync("o5", customer: "C002");
        Why(await DraftAsync("o5", lines: [Matched(1)])).ShouldContain("is for customer C002");

        await SeedOrderAsync("o6");
        Why(await DraftAsync("o6", lines: [Matched(1, line: 9)])).ShouldContain("has no line 9");
        Why(await DraftAsync("o6", lines: [new SalesLineInput("x", 1, 1m, null, null, "4101", "SO-NONE", 1)])).ShouldContain("there is no sales order SO-NONE");
    }

    [Fact]
    public async Task ACreditNoteNamingOrderLinesLowersTheInvoicedQuantityAndTellsSalesWithNegativeQuantities()
    {
        await SeedOrderAsync("o7");
        var invoice = await IssueAsync("o7", lines: [Matched(4), Service(2, 100m)]); // 4 pens invoiced at 5

        var note = await DraftAsync("o7", SalesKind.CreditNote, invoice.Id, Matched(3));
        note.IsSuccess.ShouldBeTrue(Why(note));
        note.Value.Lines[0].UnitPrice.ShouldBe(5m); // the order's price, whatever was sent
        var approved = await ApproveAsync("o7", note.Value);
        approved.IsSuccess.ShouldBeTrue(Why(approved));
        await using var context = database.For("o7");
        var books = new Books(context);
        var posted = await books.Post.Handle(new PostSalesCommand("HQ", approved.Value.Id, approved.Value.Version), Ct);
        posted.IsSuccess.ShouldBeTrue(Why(posted));

        var told = (OrderInvoiced)books.Published.Single(e => e.Type == FinanceEvents.OrderInvoiced).Data;
        (told.Lines.Single().Quantity, told.Lines.Single().Net).ShouldBe((-3m, -15m));
        var line = (await OrderAsync("o7")).Lines.Single(l => l.LineNumber == 1);
        (line.InvoicedQuantity, line.Invoiceable).ShouldBe((1m, 5m)); // 6 delivered, 1 still invoiced
    }

    [Fact]
    public async Task ACreditNoteCannotTakeBackMoreThanWasInvoicedOfTheOrderLine()
    {
        await SeedOrderAsync("o7b");
        var invoice = await IssueAsync("o7b", lines: [Matched(4), Service(2, 100m)]);

        var note = await DraftAsync("o7b", SalesKind.CreditNote, invoice.Id, Matched(5));

        note.IsSuccess.ShouldBeFalse();
        Why(note).ShouldContain("has 4 invoiced");
    }

    [Fact]
    public async Task ACustomersOpenBalanceIsWhatTheirPostedInvoicesLeaveUnsettled()
    {
        await SeedAsync("o8");
        await IssueAsync("o8", lines: [Service(1, 100m, tax: null)]); // 100
        await IssueAsync("o8", lines: [Service(2, 50m, tax: null)]); // 100

        await using var context = database.For("o8");
        var balance = await new GetCustomerBalanceHandler(new OpenItems(context)).Handle(new GetCustomerBalanceQuery("HQ", "c001"), Ct);

        balance.IsSuccess.ShouldBeTrue(Why(balance));
        (balance.Value.Customer, balance.Value.Open).ShouldBe(("C001", 200m));
    }
}
