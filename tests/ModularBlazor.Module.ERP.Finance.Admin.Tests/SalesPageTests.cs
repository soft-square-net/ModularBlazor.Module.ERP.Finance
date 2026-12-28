using soft.square.net.ModularBlazor.Abstractions.MudTail;
using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class SalesPageTests : FinanceTestContext
{
    private const string Sales = "/api/erp-finance/sales/HQ";

    private void Answer(string items, string? document = null)
    {
        Api.Answers["/api/erp-masterdata/currencies"] = """[ { "code": "EGP", "decimals": 2 } ]""";
        Api.Answers["/api/erp-finance/sales/lookups/tax-codes"] = """[ { "code": "VAT14", "nameEn": "VAT 14%", "nameAr": "ضريبة 14%", "kind": "Vat", "rate": 14 } ]""";
        Api.Answers[Sales] = items;
        Api.Answers["/api/erp-finance/sales-orders/HQ"] = """[ { "number": "SO-2027-000001", "status": "Approved", "customerCode": "C001", "currency": "EGP", "hasInvoiceable": true, "hasInvoiced": true } ]""";
        Api.Answers["/api/erp-finance/sales-orders/HQ/SO-2027-000001"] = """
            { "number": "SO-2027-000001", "status": "Approved", "customerCode": "C001", "currency": "EGP",
              "lines": [ { "lineNumber": 1, "itemCode": "PEN", "quantity": 10, "unitPrice": 5, "deliveredQuantity": 6, "invoicedQuantity": 2, "invoiceable": 4 } ] }
            """;
        if (document is not null) Api.Answers[$"{Sales}/7"] = document;
    }

    private const string Two = """
        { "total": 2, "items": [
          { "id": 7, "kind": "Invoice", "number": "INV-2027-000001", "status": "Posted", "date": "2027-03-15", "dueDate": "2027-04-14",
            "partyCode": "C001", "partyNameEn": "Acme", "partyNameAr": "أكمي", "currency": "EGP", "net": 1000, "tax": 140, "gross": 1140 },
          { "id": 8, "kind": "CreditNote", "number": null, "status": "Draft", "date": "2027-03-20", "dueDate": "2027-03-20",
            "partyCode": "C001", "partyNameEn": "Acme", "partyNameAr": "أكمي", "currency": "EGP", "net": 100, "tax": 14, "gross": 114, "originalNumber": "INV-2027-000001" } ] }
        """;

    private static string Document(string status, string? number = "INV-2027-000001", string? entry = "JV-2027-000009") => $$"""
        { "id": 7, "kind": "Invoice", "number": {{(number is null ? "null" : $"\"{number}\"")}}, "status": "{{status}}", "date": "2027-03-15", "dueDate": "2027-04-14",
          "partyCode": "C001", "partyNameEn": "Acme", "partyNameAr": "أكمي", "currency": "EGP", "net": 1000, "tax": 140, "gross": 1140,
          "entryNumber": {{(entry is null ? "null" : $"\"{entry}\"")}}, "version": 3,
          "lines": [ { "lineNumber": 1, "description": "Consulting", "quantity": 10, "unitPrice": 100, "discountPercent": 0, "taxCode": "VAT14",
                       "taxRate": 14, "revenueAccount": "4101", "net": 1000, "tax": 140, "total": 1140 } ] }
        """;

    [Fact]
    public void AnInvoiceCanInvoiceDeliveredGoodsOfAnOrderAndACreditNoteCannot()
    {
        Answer("""{ "total": 0, "items": [] }""");
        var page = Render<Sales>();
        page.WaitForAssertion(() => page.Find("#fn-new-invoice"));
        page.Find("#fn-new-invoice").Click();
        page.WaitForAssertion(() => page.Find("#fn-order"));
        page.Find("#fn-order").InnerHtml.ShouldContain("SO-2027-000001");

        page.Find("#fn-order").Change("SO-2027-000001");

        page.WaitForAssertion(() => Api.Calls.ShouldContain(("GET", "/api/erp-finance/sales-orders/HQ/SO-2027-000001")));
        page.Find("#fn-party").GetAttribute("value").ShouldBe("C001");
        page.FindComponent<MudTailLinesGrid>().Instance.Columns.Select(c => c.Key).ShouldContain("orderLine");
        page.Find("#fn-order-note");
    }

    [Fact]
    public void AnInvoiceOffersTheCompanysOtherCurrenciesAndAsksForTheRateOnlyWhenOneIsChosen()
    {
        Api.Answers["/api/erp-finance/currencies/HQ"] = """[ { "code": "USD", "nameEn": "US dollar", "nameAr": "دولار", "decimals": 2 } ]""";
        Answer("""{ "total": 0, "items": [] }""");
        var page = Render<Sales>();
        page.WaitForAssertion(() => page.Find("#fn-new-invoice"));
        page.Find("#fn-new-invoice").Click();
        page.WaitForAssertion(() => page.Find("#fn-currency"));
        page.FindAll("#fn-rate").ShouldBeEmpty();
        page.Find("#fn-currency").InnerHtml.ShouldContain("USD");

        page.Find("#fn-currency").Change("USD");

        page.Find("#fn-rate").GetAttribute("placeholder").ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void ACreditNoteOffersTheOrdersWithInvoicedGoods()
    {
        Answer(Two);
        var page = Render<Sales>();
        page.WaitForAssertion(() => page.Find("#fn-new-credit"));

        page.Find("#fn-new-credit").Click();

        page.Find("#fn-original");
        page.WaitForAssertion(() => page.Find("#fn-order").InnerHtml.ShouldContain("SO-2027-000001"));
    }

    [Fact]
    public void ListsTheDocumentsAndShowsACreditNoteAsANegativeAmount()
    {
        Answer(Two);

        var page = Render<Sales>();

        page.WaitForAssertion(() => page.Find("tr[data-document='7']"));
        page.Markup.ShouldContain("INV-2027-000001");
        page.Markup.ShouldContain("1,140.00 EGP");
        page.Find("tr[data-document='8']").TextContent.ShouldContain("-114.00 EGP");
        page.Find("tr[data-document='8']").TextContent.ShouldContain("Draft credit note");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ANewInvoiceOpensTheLinesGridWithoutApprovalYet()
    {
        Answer("""{ "total": 0, "items": [] }""");
        var page = Render<Sales>();
        page.WaitForAssertion(() => page.Find("#fn-new-invoice"));

        page.Find("#fn-new-invoice").Click();

        page.Find("#fn-party");
        page.Find("#fn-save");
        page.FindAll("#fn-approve").ShouldBeEmpty();
        page.FindAll("#fn-post").ShouldBeEmpty();
        page.FindAll("#fn-original").ShouldBeEmpty();
    }

    [Fact]
    public void ANewCreditNoteAsksWhichInvoiceItTakesBackFrom()
    {
        Answer(Two);
        var page = Render<Sales>();
        page.WaitForAssertion(() => page.Find("#fn-new-credit"));

        page.Find("#fn-new-credit").Click();

        page.WaitForAssertion(() => page.Find("#fn-original"));
        page.Find("#fn-party").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void AnApprovedDocumentCanBePostedOrReturnedButNotChanged()
    {
        Answer(Two, Document("Approved", number: null, entry: null));
        var page = Render<Sales>();
        page.WaitForAssertion(() => page.Find("tr[data-document='7']"));

        page.Find("tr[data-document='7'] .fn-open-document").Click();

        page.WaitForAssertion(() => page.Find("#fn-post"));
        page.Find("#fn-return");
        page.FindAll("#fn-save").ShouldBeEmpty();
        page.FindAll("#fn-approve").ShouldBeEmpty();
        page.Find("#fn-date").HasAttribute("disabled").ShouldBeTrue();
        page.Markup.ShouldContain("1,140.00 EGP");
    }

    [Fact]
    public void APostedInvoiceIsReadOnlyAndOffersACreditNote()
    {
        Answer(Two, Document("Posted"));
        var page = Render<Sales>();
        page.WaitForAssertion(() => page.Find("tr[data-document='7']"));

        page.Find("tr[data-document='7'] .fn-open-document").Click();

        page.WaitForAssertion(() => page.Find("#fn-credit-this"));
        page.FindAll("#fn-save").ShouldBeEmpty();
        page.FindAll("#fn-post").ShouldBeEmpty();
        page.FindAll("#fn-delete").ShouldBeEmpty();
        page.Markup.ShouldContain("JV-2027-000009");
    }

    [Fact]
    public void SpeaksArabic() => InCulture("ar", () =>
    {
        Answer("""{ "total": 0, "items": [] }""");

        var page = Render<Sales>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("لا توجد فواتير بعد"));
        page.Markup.ShouldContain("فاتورة جديدة");
        page.Markup.ShouldContain("إشعار دائن جديد");
    });
}
