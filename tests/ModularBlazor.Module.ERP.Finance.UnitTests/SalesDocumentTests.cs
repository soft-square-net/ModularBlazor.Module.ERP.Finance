using soft.square.net.WebApi.SharedKernel;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public sealed class SalesDocumentTests
{
    private static readonly DateOnly Day = new(2027, 3, 15);
    private static readonly PartySnapshot Customer = new("C001", "Acme", "أكمي", "123-456-789");
    private static readonly Dictionary<string, decimal> Rates = new() { ["VAT14"] = 14m, ["EXEMPT"] = 0m };

    private static SalesLineInput Line(decimal quantity, decimal price, string? tax = "VAT14", decimal? discount = null, string account = "4101") =>
        new("Consulting", quantity, price, discount, tax, account);

    private static SalesDocument Invoice(params SalesLineInput[] lines) =>
        SalesDocument.Create(SalesKind.Invoice, "HQ", "EGP", Customer, Day, Day.AddDays(30), "NET30", null, null, null, null, lines, Rates, "mona");

    [Fact]
    public void ALineIsRoundedAndThenAddedUp()
    {
        // 3 x 33.335 = 100.005 -> 100.01 (half away from zero); 14% of it = 14.0014 -> 14.00
        var document = Invoice(Line(3, 33.335m), Line(1, 0.10m, tax: null));

        document.Lines[0].Net.ShouldBe(100.01m);
        document.Lines[0].Tax.ShouldBe(14.00m);
        document.Lines[1].Total.ShouldBe(0.10m);
        (document.NetTotal, document.TaxTotal, document.GrossTotal).ShouldBe((100.11m, 14.00m, 114.11m));
    }

    [Fact]
    public void ADiscountTakesAPercentOffBeforeTax()
    {
        var line = Invoice(Line(2, 500m, discount: 10m)).Lines[0];

        (line.Net, line.Tax, line.Total).ShouldBe((900m, 126m, 1026m));
        line.TaxRate.ShouldBe(14m);
    }

    [Fact]
    public void ATaxCodeNotInTheListIsRefused()
    {
        Should.Throw<DomainException>(() => Invoice(Line(1, 10m, tax: "NOPE"))).Message.ShouldContain("Line 1");
    }

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(-1, 10, 0)]
    [InlineData(1, -5, 0)]
    [InlineData(1, 10, 101)]
    [InlineData(1, 10, -1)]
    public void NonsenseAmountsAreRefused(double quantity, double price, double discount)
    {
        Should.Throw<DomainException>(() => Invoice(Line((decimal)quantity, (decimal)price, discount: (decimal)discount)));
    }

    [Fact]
    public void ADocumentNeedsALineAndADueDateNotBeforeItsDate()
    {
        Should.Throw<DomainException>(() => Invoice());
        Should.Throw<DomainException>(() => SalesDocument.Create(SalesKind.Invoice, "HQ", "EGP", Customer, Day, Day.AddDays(-1), null, null, null,
            null, null, [Line(1, 1m)], Rates, "mona"));
    }

    [Fact]
    public void ACreditNoteNamesItsInvoiceAndAnInvoiceDoesNot()
    {
        Should.Throw<DomainException>(() => SalesDocument.Create(SalesKind.CreditNote, "HQ", "EGP", Customer, Day, Day, null, null, null,
            null, null, [Line(1, 1m)], Rates, "mona"));
        Should.Throw<DomainException>(() => SalesDocument.Create(SalesKind.Invoice, "HQ", "EGP", Customer, Day, Day, null, null, null,
            7, "INV-2027-000001", [Line(1, 1m)], Rates, "mona"));
    }

    [Fact]
    public void WhatETADecidedIsKeptOnAPostedDocumentOnlyAndAnOlderAnswerIsIgnored()
    {
        var document = Invoice(Line(1, 100m));
        Should.Throw<DomainException>(() => document.RecordEta("valid", "u", "l", "https://x", null, DateTimeOffset.UnixEpoch)).Message.ShouldContain("posted");
        document.Approve("sara", DateTimeOffset.UnixEpoch);
        document.Post("INV-2027-000001", "JV-2027-000001", "mona", DateTimeOffset.UnixEpoch);
        var version = document.Version;

        document.RecordEta("rejected", null, null, null, "Bad total", DateTimeOffset.UnixEpoch.AddHours(2)).ShouldBeTrue();
        document.RecordEta("valid", "uuid", "long", "https://eta/x", null, DateTimeOffset.UnixEpoch.AddHours(1)).ShouldBeFalse(); // older: ignored
        (document.EtaStatus, document.EtaReasons, document.EtaShareUrl).ShouldBe(("rejected", "Bad total", null));

        document.RecordEta("cancelled", "uuid", "long", null, "Wrong customer", DateTimeOffset.UnixEpoch.AddHours(3)).ShouldBeTrue();
        (document.EtaStatus, document.EtaUuid, document.Version).ShouldBe(("cancelled", "uuid", version)); // an annotation: the document itself is unchanged
        Should.Throw<DomainException>(() => document.RecordEta("maybe", null, null, null, null, DateTimeOffset.UnixEpoch.AddDays(1))).Message.ShouldContain("not an ETA status");
    }

    [Fact]
    public void ADraftIsApprovedThenPostedAndThenItNeverChanges()
    {
        var document = Invoice(Line(1, 100m));

        Should.Throw<DomainException>(() => document.Post("INV-2027-000001", "JV-2027-000001", "mona", DateTimeOffset.UnixEpoch));
        document.Approve("sara", DateTimeOffset.UnixEpoch);
        document.ApprovedBy.ShouldBe("sara");
        Should.Throw<DomainException>(() => document.Update(Customer, Day, Day, null, null, null, [Line(1, 1m)], Rates));

        document.Post("INV-2027-000001", "JV-2027-000001", "mona", DateTimeOffset.UnixEpoch);

        (document.Status, document.Number, document.EntryNumber).ShouldBe((SalesStatus.Posted, "INV-2027-000001", "JV-2027-000001"));
        Should.Throw<DomainException>(() => document.ReturnToDraft());
        Should.Throw<DomainException>(() => document.RequireDraftToDelete());
        Should.Throw<DomainException>(() => document.Approve("sara", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void AnApprovedDocumentGoesBackToADraftWithoutItsApproval()
    {
        var document = Invoice(Line(1, 100m));
        document.Approve("sara", DateTimeOffset.UnixEpoch);

        document.ReturnToDraft();

        (document.Status, document.ApprovedBy, document.ApprovedAt).ShouldBe((SalesStatus.Draft, null, null));
        document.Update(Customer, Day, Day, null, null, null, [Line(2, 100m)], Rates);
        document.GrossTotal.ShouldBe(228m);
    }

    [Fact]
    public void ADocumentWorthNothingIsNotApproved()
    {
        Should.Throw<DomainException>(() => Invoice(Line(1, 0m)).Approve("sara", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void OnlyAnAssetAccountOfAPostingKindIsTheReceivablesControlAccount()
    {
        var asset = Account.Create("HQ", "1201", "Receivables", null, AccountType.Asset, false);
        asset.Update("Receivables", null, false, true, null, AccountControl.Receivables);
        asset.Control.ShouldBe(AccountControl.Receivables);

        var revenue = Account.Create("HQ", "4101", "Sales", null, AccountType.Revenue, false);
        Should.Throw<DomainException>(() => revenue.Update("Sales", null, false, true, null, AccountControl.Receivables));
        Should.Throw<DomainException>(() => asset.Update("Receivables", null, true, true, null, AccountControl.Receivables));

        asset.Update("Receivables", null, false, true, null);
        asset.Control.ShouldBe(AccountControl.None);
    }

    [Fact]
    public void ALineCarriesItsPartyAndReversalKeepsIt()
    {
        var entry = JournalEntry.Create("HQ", "EGP", Day, "Sale",
            [new LineInput("1201", "", 114m, null, null, "c001"), new LineInput("4101", "", null, 114m)], "mona",
            sourceType: DocumentTypes.SalesInvoice, sourceId: 5);
        entry.Post("JV-1", "mona", DateTimeOffset.UnixEpoch);

        entry.Lines[0].PartyCode.ShouldBe("C001");
        entry.IsDocumentEntry.ShouldBeTrue();
        entry.Reversal(Day, null, "mona").Lines[0].PartyCode.ShouldBe("C001");
    }

    [Fact]
    public void EveryYearNumbersEachKindOfDocument()
    {
        var year = FiscalYear.Create("HQ", "2027", new DateOnly(2027, 1, 1), 12);

        year.Numbering.Select(n => (n.DocumentType, n.Prefix)).ShouldBe(
            [(DocumentTypes.Journal, "JV"), (DocumentTypes.SalesInvoice, "INV"), (DocumentTypes.CreditNote, "CN"),
             (DocumentTypes.PurchaseBill, "BILL"), (DocumentTypes.DebitNote, "DN"),
             (DocumentTypes.Receipt, "RCT"), (DocumentTypes.Payment, "PAY")], ignoreOrder: true);
    }

    private static SalesLineInput Matched(decimal quantity, decimal price, decimal? orderPrice = 5m, int? orderLine = 1) =>
        new("Pen", quantity, price, null, "VAT14", "4101", "so-1", orderLine, orderPrice);

    [Fact]
    public void AMatchedLineKeepsItsOrderAndInvoicesAtTheOrdersPrice()
    {
        var line = Invoice(Matched(4, 5m)).Lines[0];

        (line.IsMatched, line.OrderNumber, line.OrderLine, line.OrderUnitPrice, line.Net).ShouldBe((true, "SO-1", 1, 5m, 20m));
    }

    [Fact]
    public void AMatchedLineIsAtTheOrdersPriceNotAnother() =>
        Should.Throw<DomainException>(() => Invoice(Matched(4, 6m))).Message.ShouldContain("order's price");

    [Fact]
    public void AMatchedLineNeedsItsOrderLineAndPrice()
    {
        Should.Throw<DomainException>(() => Invoice(Matched(1, 5m, orderLine: null))).Message.ShouldContain("choose the order line");
        Should.Throw<DomainException>(() => Invoice(Matched(1, 5m, orderPrice: null))).Message.ShouldContain("price is missing");
        Should.Throw<DomainException>(() => Invoice(Line(1, 5m) with { OrderLine = 2 })).Message.ShouldContain("goes with an order");
    }

    [Fact]
    public void ALineMayNameAnItemAndTheCodeIsCheckedAndKeptUpperCase()
    {
        var invoice = Invoice(Line(1, 10m) with { ItemCode = " pen-1 " });

        invoice.Lines.Single().ItemCode.ShouldBe("PEN-1");
        Should.Throw<DomainException>(() => Invoice(Line(1, 10m) with { ItemCode = "bad code" })).Message.ShouldContain("item code");
        Invoice(Line(1, 10m)).Lines.Single().ItemCode.ShouldBeNull();
    }

    [Fact]
    public void ACreditNoteLineMayNameAnOrderLineToo()
    {
        var note = SalesDocument.Create(SalesKind.CreditNote, "HQ", "EGP", Customer, Day, Day, null, null, null, 1, "INV-1", [Matched(1, 5m)], Rates, "mona");

        note.Lines.Single().IsMatched.ShouldBeTrue();
        Should.Throw<DomainException>(() => SalesDocument.Create(SalesKind.CreditNote, "HQ", "EGP", Customer, Day, Day, null, null, null, 1, "INV-1",
            [Matched(1, 5m, orderLine: null)], Rates, "mona")).Message.ShouldContain("choose the order line this credits");
    }

    [Fact]
    public void ANewYearNeedsNoCountersAdded()
    {
        var year = FiscalYear.Create("HQ", "2027", new DateOnly(2027, 1, 1), 12);

        year.EnsureNumbering().ShouldBeFalse();
        year.Numbering.Count.ShouldBe(7);
    }
}

public sealed class EtaQrTests
{
    [Fact]
    public void TheQrCodeIsPlainSvgForTheDocumentAddress()
    {
        var svg = ModularBlazor.Module.ERP.Finance.UseCases.Sales.EtaQr.Svg("https://preprod.invoicing.eta.gov.eg/documents/uuid-1/share/long-1");

        svg.ShouldStartWith("<svg");
        svg.ShouldContain("<rect");
        svg.ShouldNotContain("<script");
        svg.ShouldNotContain("<image");
    }
}
