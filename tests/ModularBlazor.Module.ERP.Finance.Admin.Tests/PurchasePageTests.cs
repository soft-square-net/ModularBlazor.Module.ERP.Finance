using soft.square.net.ModularBlazor.Abstractions.MudTail;
using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class PurchasePageTests : FinanceTestContext
{
    private const string Purchases = "/api/erp-finance/purchases/HQ";

    private void Answer(string items, string? document = null)
    {
        Api.Answers["/api/erp-masterdata/currencies"] = """[ { "code": "EGP", "decimals": 2 } ]""";
        Api.Answers["/api/erp-finance/purchases/lookups/tax-codes"] = """[ { "code": "VAT14", "nameEn": "VAT 14%", "nameAr": "ضريبة 14%", "kind": "Vat", "rate": 14 } ]""";
        Api.Answers[Purchases] = items;
        Api.Answers["/api/erp-finance/orders/HQ"] = """[ { "number": "PO-2027-000001", "status": "PartlyReceived", "supplierCode": "S001", "currency": "EGP", "hasBillable": true } ]""";
        Api.Answers["/api/erp-finance/orders/HQ/PO-2027-000001"] = """
            { "number": "PO-2027-000001", "status": "PartlyReceived", "supplierCode": "S001", "currency": "EGP",
              "lines": [ { "lineNumber": 1, "itemCode": "PEN", "quantity": 10, "unitPrice": 5, "receivedQuantity": 6, "billedQuantity": 2, "billable": 4 } ] }
            """;
        if (document is not null) Api.Answers[$"{Purchases}/7"] = document;
    }

    private const string Two = """
        { "total": 2, "items": [
          { "id": 7, "kind": "Bill", "number": "BILL-2027-000001", "status": "Posted", "date": "2027-03-15", "dueDate": "2027-04-14",
            "partyCode": "S001", "partyNameEn": "Acme", "partyNameAr": "أكمي", "currency": "EGP", "net": 1000, "tax": 140, "gross": 1140 },
          { "id": 8, "kind": "DebitNote", "number": null, "status": "Draft", "date": "2027-03-20", "dueDate": "2027-03-20",
            "partyCode": "S001", "partyNameEn": "Acme", "partyNameAr": "أكمي", "currency": "EGP", "net": 100, "tax": 14, "gross": 114, "originalNumber": "BILL-2027-000001" } ] }
        """;

    private static string Document(string status, string? number = "BILL-2027-000001", string? entry = "JV-2027-000009") => $$"""
        { "id": 7, "kind": "Bill", "number": {{(number is null ? "null" : $"\"{number}\"")}}, "status": "{{status}}", "date": "2027-03-15", "dueDate": "2027-04-14",
          "partyCode": "S001", "partyNameEn": "Acme", "partyNameAr": "أكمي", "currency": "EGP", "net": 1000, "tax": 140, "gross": 1140,
          "entryNumber": {{(entry is null ? "null" : $"\"{entry}\"")}}, "version": 3,
          "lines": [ { "lineNumber": 1, "description": "Consulting", "quantity": 10, "unitPrice": 100, "discountPercent": 0, "taxCode": "VAT14",
                       "taxRate": 14, "expenseAccount": "4101", "net": 1000, "tax": 140, "total": 1140 } ] }
        """;

    [Fact]
    public void ListsTheDocumentsAndShowsADebitNoteAsANegativeAmount()
    {
        Answer(Two);

        var page = Render<Purchases>();

        page.WaitForAssertion(() => page.Find("tr[data-document='7']"));
        page.Markup.ShouldContain("BILL-2027-000001");
        page.Markup.ShouldContain("1,140.00 EGP");
        page.Find("tr[data-document='8']").TextContent.ShouldContain("-114.00 EGP");
        page.Find("tr[data-document='8']").TextContent.ShouldContain("Draft debit note");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ANewBillOpensTheLinesGridWithoutApprovalYet()
    {
        Answer("""{ "total": 0, "items": [] }""");
        var page = Render<Purchases>();
        page.WaitForAssertion(() => page.Find("#fn-new-bill"));

        page.Find("#fn-new-bill").Click();

        page.Find("#fn-party");
        page.Find("#fn-save");
        page.FindAll("#fn-approve").ShouldBeEmpty();
        page.FindAll("#fn-post").ShouldBeEmpty();
        page.FindAll("#fn-original").ShouldBeEmpty();
    }

    [Fact]
    public void ABillCanBillGoodsOfAnOrderAndTheDebitNoteCannot()
    {
        Answer("""{ "total": 0, "items": [] }""");
        var page = Render<Purchases>();
        page.WaitForAssertion(() => page.Find("#fn-new-bill"));
        page.Find("#fn-new-bill").Click();
        page.WaitForAssertion(() => page.Find("#fn-order"));
        page.Find("#fn-order").InnerHtml.ShouldContain("PO-2027-000001");

        page.Find("#fn-order").Change("PO-2027-000001");

        page.WaitForAssertion(() => Api.Calls.ShouldContain(("GET", "/api/erp-finance/orders/HQ/PO-2027-000001")));
        page.Find("#fn-party").GetAttribute("value").ShouldBe("S001");
        page.FindComponent<MudTailLinesGrid>().Instance.Columns.Select(c => c.Key).ShouldContain("orderLine");
        page.Find("#fn-order-note");
    }

    [Fact]
    public void ADebitNoteHasNoOrderPicker()
    {
        Answer(Two);
        var page = Render<Purchases>();
        page.WaitForAssertion(() => page.Find("#fn-new-debit"));

        page.Find("#fn-new-debit").Click();

        page.Find("#fn-original");
        page.FindAll("#fn-order").ShouldBeEmpty();
    }

    [Fact]
    public void ANewDebitNoteAsksWhichBillItTakesBackFrom()
    {
        Answer(Two);
        var page = Render<Purchases>();
        page.WaitForAssertion(() => page.Find("#fn-new-debit"));

        page.Find("#fn-new-debit").Click();

        page.WaitForAssertion(() => page.Find("#fn-original"));
        page.Find("#fn-party").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public void AnApprovedDocumentCanBePostedOrReturnedButNotChanged()
    {
        Answer(Two, Document("Approved", number: null, entry: null));
        var page = Render<Purchases>();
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
    public void APostedBillIsReadOnlyAndOffersADebitNote()
    {
        Answer(Two, Document("Posted"));
        var page = Render<Purchases>();
        page.WaitForAssertion(() => page.Find("tr[data-document='7']"));

        page.Find("tr[data-document='7'] .fn-open-document").Click();

        page.WaitForAssertion(() => page.Find("#fn-debit-this"));
        page.FindAll("#fn-save").ShouldBeEmpty();
        page.FindAll("#fn-post").ShouldBeEmpty();
        page.FindAll("#fn-delete").ShouldBeEmpty();
        page.Markup.ShouldContain("JV-2027-000009");
    }

    [Fact]
    public void SpeaksArabic() => InCulture("ar", () =>
    {
        Answer("""{ "total": 0, "items": [] }""");

        var page = Render<Purchases>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("لا توجد فواتير موردين بعد"));
        page.Markup.ShouldContain("فاتورة مورد جديدة");
        page.Markup.ShouldContain("إشعار مدين جديد");
    });
}
