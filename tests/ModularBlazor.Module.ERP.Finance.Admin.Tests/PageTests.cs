using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class PageTests : FinanceTestContext
{
    [Fact]
    public void AnEmptyChartOffersTheStarterCharts()
    {
        var page = Render<ChartOfAccounts>();

        page.WaitForAssertion(() => page.Find("#fn-starter-services"));
        Api.Calls.Select(c => c.Path).ShouldBe(["/api/erp-masterdata/companies", "/api/erp-finance/accounts/HQ"]);
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ANewTopAccountAsksForItsType()
    {
        var page = Render<ChartOfAccounts>();
        page.WaitForAssertion(() => page.Find("#fn-new"));

        page.Find("#fn-new").Click();

        page.Find("#fn-type").InnerHtml.ShouldContain("Liability");
    }

    [Fact]
    public void SpeaksArabic() => InCulture("ar", () =>
    {
        var page = Render<ChartOfAccounts>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("دليل شركة خدمات"));
        page.Markup.ShouldContain("حساب جديد");
    });
}
