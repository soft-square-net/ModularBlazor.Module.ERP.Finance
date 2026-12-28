using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class JournalPageTests : FinanceTestContext
{
    private const string Journal = "/api/erp-finance/journal/HQ";

    private void Answer(string items)
    {
        Api.Answers["/api/erp-masterdata/currencies"] = """[ { "code": "EGP", "decimals": 2 } ]""";
        Api.Answers[Journal] = items;
    }

    private const string OnePosted = """
        { "total": 1, "items": [ { "id": 7, "number": "JV-2027-000001", "date": "2027-03-15", "description": "Sale",
          "status": "Posted", "total": 1500.5, "currency": "EGP", "reversesNumber": null, "reversedByNumber": null } ] }
        """;

    [Fact]
    public void ListsTheEntries()
    {
        Answer(OnePosted);

        var page = Render<Journal>();

        page.WaitForAssertion(() => page.Find("tr[data-entry='7']"));
        page.Markup.ShouldContain("JV-2027-000001");
        page.Markup.ShouldContain("1,500.50 EGP");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ANewEntryOpensInTheGrid()
    {
        Answer("""{ "total": 0, "items": [] }""");
        var page = Render<Journal>();
        page.WaitForAssertion(() => page.Find("#fn-new-entry"));

        page.Find("#fn-new-entry").Click();

        page.Find(".mud-tail-journal-grid");
        page.FindAll("#fn-reverse").ShouldBeEmpty();
        page.FindAll("#fn-delete-draft").ShouldBeEmpty();
    }

    [Fact]
    public void ALineInAnotherCurrencyIsAddedWithTheRateOfTheDayAndSavedWithTheDraft()
    {
        Api.Answers["/api/erp-finance/currencies/HQ"] = """[ { "code": "USD", "nameEn": "US dollar", "nameAr": "دولار", "decimals": 2 } ]""";
        Api.Answers["/api/erp-finance/currencies/HQ/rate"] = """{ "currency": "USD", "baseCurrency": "EGP", "date": "2027-03-15", "rate": 49.5, "rateDate": "2027-03-14", "inverted": false }""";
        Api.Answers["/api/erp-finance/accounts/HQ"] = """[ { "code": "1201", "nameEn": "Receivables", "nameAr": "العملاء", "type": "Asset", "isGroup": false, "isActive": true, "version": 0 } ]""";
        Api.Statuses["POST " + Journal] = System.Net.HttpStatusCode.Created;
        // One answer serves the list and the created entry.
        Answer("""
            { "total": 0, "items": [], "id": 1, "number": null, "date": "2027-03-15", "description": "", "status": "Draft", "currency": "EGP", "version": 0, "opening": false,
              "lines": [ { "account": "1201", "description": "", "debit": 4950.0, "credit": 0, "foreignCurrency": "USD", "foreignAmount": 100, "rate": 49.5 } ] }
            """);
        var page = Render<Journal>();
        page.WaitForAssertion(() => page.Find("#fn-new-entry"));
        page.Find("#fn-new-entry").Click();

        page.Find("#fn-fx-currency").Change("USD");
        page.WaitForAssertion(() => page.Find("#fn-fx-rate").GetAttribute("value").ShouldBe("49.5"));
        page.Find("#fn-fx-account").Change(page.FindAll("#fn-fx-account option").Last().GetAttribute("value")!);
        page.Find("#fn-fx-amount").Input("100");
        page.WaitForAssertion(() => page.Find("#fn-fx-base").TextContent.ShouldContain("4,950.00"));
        page.Find("#fn-fx-add").Click();

        page.WaitForAssertion(() => Api.Bodies.ShouldContainKey("POST " + Journal));
        var body = Api.Bodies["POST " + Journal];
        body.ShouldContain("\"foreignCurrency\":\"USD\"");
        body.ShouldContain("\"debit\":4950");
        page.WaitForAssertion(() => page.Find(".fn-foreign-lines").TextContent.ShouldContain("USD"));
    }

    [Fact]
    public void SpeaksArabic() => InCulture("ar", () =>
    {
        Answer("""{ "total": 0, "items": [] }""");

        var page = Render<Journal>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("لا توجد قيود بعد"));
        page.Markup.ShouldContain("قيد جديد");
    });
}
