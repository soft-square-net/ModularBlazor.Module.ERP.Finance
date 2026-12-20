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
    public void SpeaksArabic() => InCulture("ar", () =>
    {
        Answer("""{ "total": 0, "items": [] }""");

        var page = Render<Journal>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("لا توجد قيود بعد"));
        page.Markup.ShouldContain("قيد جديد");
    });
}
