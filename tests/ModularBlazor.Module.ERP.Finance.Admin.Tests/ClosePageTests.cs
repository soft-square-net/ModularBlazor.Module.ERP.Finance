using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class ClosePageTests : FinanceTestContext
{
    [Fact]
    public void ClosingShowsWhatStopsItInsteadOfClosing()
    {
        Api.Answers["/api/erp-finance/fiscal-years/HQ"] = """
            [ { "code": "2027", "startDate": "2027-01-01", "endDate": "2027-01-31", "version": 0, "numbering": [],
                "periods": [ { "number": 1, "startDate": "2027-01-01", "endDate": "2027-01-31", "status": "Open", "reopenReason": null } ] } ]
            """;
        Api.Answers["/api/erp-finance/fiscal-years/HQ/2027/periods/1/close-checks"] =
            """[ { "code": "drafts", "count": 2, "reason": "Draft entries dated in the period: 2." } ]""";

        var page = Render<FiscalYears>();
        page.WaitForAssertion(() => page.Find(".fn-close"));
        page.Find(".fn-close").Click();

        page.WaitForAssertion(() => page.Find("li[data-problem='drafts']").TextContent.ShouldContain("2 draft entries"));
        page.FindAll("[role=alert].fn-error").ShouldBeEmpty();
    }
}
