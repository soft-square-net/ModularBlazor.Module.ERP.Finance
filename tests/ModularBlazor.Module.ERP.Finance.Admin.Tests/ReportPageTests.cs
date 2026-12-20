using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class ReportPageTests : FinanceTestContext
{
    private const string TrialBalanceJson = """
        { "from": "2027-01-01", "to": "2027-12-31",
          "rows": [ { "account": "1106", "nameEn": "Inventory", "nameAr": "المخزون", "opening": 0, "debit": 1250, "credit": 0, "closing": 1250 } ],
          "totals": { "openingDebit": 0, "openingCredit": 0, "debit": 1250, "credit": 1250, "closingDebit": 1250, "closingCredit": 1250 },
          "costCentres": [] }
        """;

    [Fact]
    public void ShowsTheTrialBalanceWithTotalsAndOffersTheFile()
    {
        Api.Answers["/api/erp-finance/reports/HQ/trial-balance"] = TrialBalanceJson;
        Api.Answers["/api/erp-finance/reports/HQ/trial-balance/export"] = """{ "fileName": "tb.xlsx", "content": "UEs=" }""";

        var page = Render<TrialBalance>();

        page.WaitForAssertion(() => page.Find("tr[data-account='1106']"));
        page.Find(".fn-totals").TextContent.ShouldContain("1,250.00");
        page.Find("a.mud-link").GetAttribute("href")!.ShouldStartWith("erp-finance/ledger?company=HQ&account=1106&from=");

        page.Find(".fn-export-button").Click();

        page.WaitForAssertion(() => page.Find("a.fn-download").GetAttribute("download").ShouldBe("tb.xlsx"));
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void TheLedgerAsksForAnAccount() => InCulture("ar", () =>
    {
        Api.Answers["/api/erp-finance/reports/HQ/trial-balance"] = TrialBalanceJson;

        var page = Render<Ledger>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("اختر حساباً"));
        page.FindAll("table").ShouldBeEmpty();
    });
}
