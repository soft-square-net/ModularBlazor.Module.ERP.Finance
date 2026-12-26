using soft.square.net.WebApi.SharedKernel;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public sealed class PurchaseDocumentTests
{
    private static readonly DateOnly Day = new(2027, 3, 15);
    private static readonly PartySnapshot Supplier = new("S001", "Paper Co", "شركة الورق", "987-654-321");
    private static readonly Dictionary<string, decimal> Rates = new() { ["VAT14"] = 14m };

    private static PurchaseLineInput Line(decimal quantity, decimal price, string? tax = "VAT14") => new("Paper", quantity, price, null, tax, "5101");

    private static PurchaseDocument Bill(string? supplierNumber = "SUP-1") =>
        PurchaseDocument.Create(PurchaseKind.Bill, "HQ", "EGP", Supplier, supplierNumber, Day, Day.AddDays(30), null, null, null, null, null, [Line(3, 33.335m)], Rates, "mona");

    [Fact]
    public void ALineKeepsItsProjectCodeInCapitalsAndAMatchedLineTakesNone()
    {
        var document = PurchaseDocument.Create(PurchaseKind.Bill, "HQ", "EGP", Supplier, "SUP-1", Day, Day, null, null, null, null, null,
            [new PurchaseLineInput("Paper", 1, 10m, null, null, "5101", ProjectCode: " web-1 "), Line(1, 5m)], Rates, "mona");

        document.Lines.Select(l => l.ProjectCode).ToArray().ShouldBe(["WEB-1", null]);
        Should.Throw<DomainException>(() => PurchaseDocument.Create(PurchaseKind.Bill, "HQ", "EGP", Supplier, "SUP-1", Day, Day, null, null, null, null, null,
            [new PurchaseLineInput("Paper", 1, 10m, null, null, "5101", ProjectCode: "bad code!")], Rates, "mona")).Message.ShouldContain("not a project code");
        Should.Throw<DomainException>(() => PurchaseDocument.Create(PurchaseKind.Bill, "HQ", "EGP", Supplier, "SUP-1", Day, Day, null, null, null, null, null,
            [new PurchaseLineInput("Pen", 1, 5m, null, null, null, "PO-1", 1, 5m, "WEB-1")], Rates, "mona")).Message.ShouldContain("takes no project");
    }

    [Fact]
    public void ALineIsRoundedLikeAnInvoiceLine()
    {
        var document = Bill();

        (document.NetTotal, document.TaxTotal, document.GrossTotal).ShouldBe((100.01m, 14.00m, 114.01m));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void TheSuppliersNumberIsRequired(string? number) =>
        Should.Throw<DomainException>(() => Bill(number)).Message.ShouldContain("supplier's number");

    [Fact]
    public void TheSuppliersNumberIsTrimmed() => Bill("  SUP-1 ").SupplierNumber.ShouldBe("SUP-1");

    [Fact]
    public void ADebitNoteNeedsABillAndABillHasNone()
    {
        Should.Throw<DomainException>(() => PurchaseDocument.Create(PurchaseKind.DebitNote, "HQ", "EGP", Supplier, "DN-1", Day, Day, null, null, null, null, null, [Line(1, 10m)], Rates, "mona"));
        Should.Throw<DomainException>(() => PurchaseDocument.Create(PurchaseKind.Bill, "HQ", "EGP", Supplier, "SUP-1", Day, Day, null, null, null, 5, "BILL-1", [Line(1, 10m)], Rates, "mona"));
    }

    [Fact]
    public void TheWriterCannotApproveTheirOwnDocument()
    {
        var document = Bill();

        Should.Throw<DomainException>(() => document.Approve("mona", DateTimeOffset.UtcNow));
        document.Approve("sara", DateTimeOffset.UtcNow);
        document.Status.ShouldBe(PurchaseStatus.Approved);
    }

    private static PurchaseDocument Matched(PurchaseLineInput line, PurchaseKind kind = PurchaseKind.Bill) =>
        PurchaseDocument.Create(kind, "HQ", "EGP", Supplier, "SUP-1", Day, Day, null, null, null, kind == PurchaseKind.DebitNote ? 5 : null,
            kind == PurchaseKind.DebitNote ? "BILL-1" : null, [line], Rates, "mona");

    [Fact]
    public void AMatchedLineTakesNoExpenseAccountAndKnowsWhatItClearsAndTheVariance()
    {
        var line = Matched(new PurchaseLineInput("Pen", 4, 5.5m, null, null, null, "po-1", 2, OrderPrice: 5m)).Lines[0];

        (line.OrderNumber, line.OrderLine, line.ExpenseAccount, line.IsMatched).ShouldBe(("PO-1", 2, "", true));
        (line.Net, line.MatchedValue, line.PriceVariance).ShouldBe((22m, 20m, 2m));
    }

    [Fact]
    public void ADiscountShowsUpInTheVarianceBecauseGoodsAreClearedAtTheOrdersPrice()
    {
        var line = Matched(new PurchaseLineInput("Pen", 10, 5m, 10m, null, null, "PO-1", 1, OrderPrice: 5m)).Lines[0];

        (line.Net, line.MatchedValue, line.PriceVariance).ShouldBe((45m, 50m, -5m));
    }

    [Fact]
    public void AnOrdinaryLineIsNotMatched()
    {
        var line = Bill().Lines[0];

        (line.IsMatched, line.MatchedValue, line.PriceVariance).ShouldBe((false, 0m, 0m));
    }

    [Fact]
    public void AMatchedLineNeedsItsOrderLineAndPriceAndOnlyABillIsMatched()
    {
        Should.Throw<DomainException>(() => Matched(new PurchaseLineInput("Pen", 1, 5m, null, null, null, "PO-1", null, OrderPrice: 5m))).Message.ShouldContain("order line");
        Should.Throw<DomainException>(() => Matched(new PurchaseLineInput("Pen", 1, 5m, null, null, null, "PO-1", 1))).Message.ShouldContain("order's price");
        Should.Throw<DomainException>(() => Matched(new PurchaseLineInput("Pen", 1, 5m, null, null, null, "PO-1", 1, 5m), PurchaseKind.DebitNote)).Message.ShouldContain("only a bill");
        Should.Throw<DomainException>(() => Matched(new PurchaseLineInput("Pen", 1, 5m, null, null, "5101", null, 1))).Message.ShouldContain("goes with an order");
    }
}
