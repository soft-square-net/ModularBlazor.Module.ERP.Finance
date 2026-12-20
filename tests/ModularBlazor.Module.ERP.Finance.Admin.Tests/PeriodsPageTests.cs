using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class PeriodsPageTests : FinanceTestContext
{
    private const string Years = "/api/erp-finance/fiscal-years/HQ";

    private const string OneYear = """
        [ { "code": "2027", "startDate": "2027-01-01", "endDate": "2027-12-31", "version": 3,
            "periods": [
              { "number": 1, "startDate": "2027-01-01", "endDate": "2027-01-31", "status": "Closed", "reopenReason": null },
              { "number": 2, "startDate": "2027-02-01", "endDate": "2027-02-28", "status": "Open", "reopenReason": null } ],
            "numbering": [ { "documentType": "journal", "prefix": "JV", "issued": 0, "next": "JV-2027-000001" } ] } ]
        """;

    [Fact]
    public void ShowsThePeriodsAndTheNextNumber()
    {
        Api.Answers[Years] = OneYear;

        var page = Render<FiscalYears>();

        page.WaitForAssertion(() => page.FindAll("tr[data-period]").Count.ShouldBe(2));
        page.Markup.ShouldContain("JV-2027-000001");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ReopeningAClosedPeriodAsksWhyFirst()
    {
        Api.Answers[Years] = OneYear;
        var page = Render<FiscalYears>();
        page.WaitForAssertion(() => page.Find("tr[data-period='1'] .fn-open"));

        page.Find("tr[data-period='1'] .fn-open").Click();

        page.Find("#fn-reason");
        Api.Calls.ShouldAllBe(c => c.Method == "GET");
    }

    [Fact]
    public void SpeaksArabic() => InCulture("ar", () =>
    {
        Api.Answers[Years] = "[]";

        var page = Render<FiscalYears>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("لا توجد سنة مالية"));
        page.Markup.ShouldContain("سنة مالية جديدة");
    });
}
