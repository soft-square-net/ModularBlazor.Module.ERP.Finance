using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class TreasuryPageTests : FinanceTestContext
{
    private const string Treasury = "/api/erp-finance/treasury/HQ";

    private void Answer(string items, string? document = null)
    {
        Api.Answers["/api/erp-masterdata/currencies"] = """[ { "code": "EGP", "decimals": 2 } ]""";
        Api.Answers["/api/erp-finance/bank-accounts/HQ"] = """
            [ { "code": "CIB", "nameEn": "CIB current", "nameAr": "الأهلي", "kind": "Bank", "accountCode": "1101", "isActive": true, "version": 1 } ]
            """;
        Api.Answers["/api/erp-finance/treasury/lookups/withholding-codes"] = """[ { "code": "WHT5", "nameEn": "Withholding 5%", "nameAr": "خصم 5%", "rate": 5 } ]""";
        Api.Answers["/api/erp-finance/treasury/lookups/customers"] = """[ { "code": "C001", "nameEn": "Acme", "nameAr": "أكمي" } ]""";
        Api.Answers["/api/erp-finance/treasury/HQ/lookups/open-items"] = """
            [ { "id": 5, "number": "INV-2027-000001", "date": "2027-03-15", "dueDate": "2027-04-14", "gross": 1140, "open": 1140 },
              { "id": 6, "number": "INV-2027-000002", "date": "2027-03-20", "dueDate": "2027-04-19", "gross": 570, "open": 570 } ]
            """;
        Api.Answers[Treasury] = items;
        if (document is not null) Api.Answers[$"{Treasury}/9"] = document;
    }

    private const string Two = """
        { "total": 2, "items": [
          { "id": 9, "kind": "Receipt", "number": "RCT-2027-000001", "status": "Posted", "date": "2027-03-16", "partyCode": "C001", "partyNameEn": "Acme",
            "partyNameAr": "أكمي", "currency": "EGP", "bankAccountCode": "CIB", "amount": 1090, "withholdingAmount": 50, "advance": 0 },
          { "id": 10, "kind": "Payment", "number": null, "status": "Draft", "date": "2027-03-20", "partyCode": "S001", "partyNameEn": "Paper Co",
            "partyNameAr": "شركة الورق", "currency": "EGP", "bankAccountCode": "CIB", "amount": 100, "withholdingAmount": 0, "advance": 100 } ] }
        """;

    private static string Document(string status, string? number = "RCT-2027-000001") => $$"""
        { "id": 9, "kind": "Receipt", "number": {{(number is null ? "null" : $"\"{number}\"")}}, "status": "{{status}}", "date": "2027-03-16",
          "partyCode": "C001", "partyNameEn": "Acme", "partyNameAr": "أكمي", "currency": "EGP", "bankAccountCode": "CIB", "amount": 1090,
          "withholdingCode": "WHT5", "withholdingRate": 5, "withholdingBase": 1000, "withholdingAmount": 50, "settled": 1140, "allocated": 1140, "advance": 0,
          "entryNumber": "JV-2027-000009", "version": 3,
          "allocations": [ { "documentId": 5, "documentNumber": "INV-2027-000001", "amount": 1140 } ] }
        """;

    [Fact]
    public void ListsTheDocumentsAndShowsAPaymentAsANegativeAmount()
    {
        Answer(Two);

        var page = Render<Treasury>();

        page.WaitForAssertion(() => page.Find("tr[data-document='9']"));
        page.Find("tr[data-document='9']").TextContent.ShouldContain("1,090.00 EGP");
        page.Find("tr[data-document='10']").TextContent.ShouldContain("-100.00 EGP");
        page.Find("tr[data-document='10']").TextContent.ShouldContain("Draft payment");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ANewReceiptShowsTheWithholdingAndTheAdvanceItLeaves()
    {
        Answer("""{ "total": 0, "items": [] }""");
        var page = Render<Treasury>();
        page.WaitForAssertion(() => page.Find("#fn-new-receipt"));
        page.Find("#fn-new-receipt").Click();

        page.Find("#fn-amount").Change("950");
        page.Find("#fn-withholding").Change("WHT5");
        page.WaitForAssertion(() => page.Find("#fn-withholding-base"));
        page.Find("#fn-withholding-base").Change("1000");

        var totals = page.Find("#fn-settle-totals").TextContent;
        totals.ShouldContain("50.00");
        totals.ShouldContain("1,000.00");
        page.FindAll("#fn-approve").ShouldBeEmpty();
        page.FindAll("#fn-post").ShouldBeEmpty();
    }

    [Fact]
    public void ChoosingTheCustomerListsItsOpenInvoicesAndTheOldestIsSettledFirst()
    {
        Answer("""{ "total": 0, "items": [] }""");
        var page = Render<Treasury>();
        page.WaitForAssertion(() => page.Find("#fn-new-receipt"));
        page.Find("#fn-new-receipt").Click();
        page.Find("#fn-amount").Change("1300");

        page.Find("#fn-party").Change("C001");
        page.WaitForAssertion(() => page.Find("tr[data-open='5']"));
        page.Find("#fn-fill").Click();

        page.FindAll("input.fn-settle")[0].GetAttribute("value").ShouldBe("1140");
        page.FindAll("input.fn-settle")[1].GetAttribute("value").ShouldBe("160");
        page.Find("#fn-settle-totals").TextContent.ShouldContain("1,300.00");
    }

    [Fact]
    public void APostedReceiptIsReadOnlyAndListsWhatItSettled()
    {
        Answer(Two, Document("Posted"));
        var page = Render<Treasury>();
        page.WaitForAssertion(() => page.Find("tr[data-document='9']"));

        page.Find("tr[data-document='9'] .fn-open-document").Click();

        page.WaitForAssertion(() => page.Find("#fn-allocations"));
        page.Find("#fn-allocations").TextContent.ShouldContain("INV-2027-000001");
        page.FindAll("#fn-save").ShouldBeEmpty();
        page.FindAll("#fn-post").ShouldBeEmpty();
        page.FindAll("#fn-delete").ShouldBeEmpty();
        page.Find("#fn-amount").HasAttribute("disabled").ShouldBeTrue();
        page.Markup.ShouldContain("JV-2027-000009");
    }

    [Fact]
    public void AnApprovedDocumentCanBePostedOrReturned()
    {
        Answer(Two, Document("Approved", number: null));
        var page = Render<Treasury>();
        page.WaitForAssertion(() => page.Find("tr[data-document='9']"));

        page.Find("tr[data-document='9'] .fn-open-document").Click();

        page.WaitForAssertion(() => page.Find("#fn-post"));
        page.Find("#fn-return");
        page.FindAll("#fn-approve").ShouldBeEmpty();
    }

    [Fact]
    public void SpeaksArabic() => InCulture("ar", () =>
    {
        Answer("""{ "total": 0, "items": [] }""");

        var page = Render<Treasury>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("لا توجد إيصالات أو مدفوعات بعد"));
        page.Markup.ShouldContain("إيصال قبض جديد");
        page.Markup.ShouldContain("دفعة جديدة");
    });
}
