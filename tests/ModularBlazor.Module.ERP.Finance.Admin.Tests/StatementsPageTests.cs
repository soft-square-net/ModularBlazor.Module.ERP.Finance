using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class StatementsPageTests : FinanceTestContext
{
    private const string Sheet = """
        { "asOf": "2027-12-31", "previousAsOf": "2026-12-31", "balanced": true,
          "sections": [
            { "key": "assets", "rows": [ { "account": "11", "nameEn": "Cash", "nameAr": "النقدية", "level": 0, "isGroup": true, "current": 1120, "previous": 1220 },
                                         { "account": "1101", "nameEn": "Bank", "nameAr": "البنك", "level": 1, "isGroup": false, "current": 1120, "previous": 1220 } ], "current": 1120, "previous": 1220 },
            { "key": "liabilities", "rows": [], "current": 0, "previous": 0 },
            { "key": "equity", "rows": [ { "account": "", "nameEn": "Profit or loss not yet closed to equity", "nameAr": "x", "level": 0, "isGroup": false, "current": 1120, "previous": 1220 } ], "current": 1120, "previous": 1220 } ] }
        """;

    private const string Result = """
        { "from": "2027-01-01", "to": "2027-12-31", "previousFrom": "2026-01-01", "previousTo": "2026-12-31", "net": -100, "previousNet": 220,
          "sections": [
            { "key": "revenue", "rows": [], "current": 0, "previous": 300 },
            { "key": "expenses", "rows": [ { "account": "5101", "nameEn": "Supplies", "nameAr": "مستلزمات", "level": 0, "isGroup": false, "current": 100, "previous": 80 } ], "current": 100, "previous": 80 } ] }
        """;

    [Fact]
    public void TheBalanceSheetShowsTheTreeWithTheYearBeforeAndTheChange()
    {
        Api.Answers["/api/erp-finance/reports/HQ/balance-sheet"] = Sheet;
        Api.Answers["/api/erp-finance/reports/HQ/balance-sheet/export"] = """{ "fileName": "bs.xlsx", "content": "UEs=" }""";

        var page = Render<BalanceSheet>();

        page.WaitForAssertion(() => page.Find("tr[data-account='1101']"));
        page.Find("tr[data-account='1101']").TextContent.ShouldContain("-100.00"); // 1,120 against 1,220
        page.Find("tr[data-account='1101']").TextContent.ShouldContain("-8.2%");
        page.Find("tr[data-total='assets']").TextContent.ShouldContain("1,120.00");
        page.FindAll(".fn-unbalanced").ShouldBeEmpty();

        page.Find(".fn-export-button").Click();

        page.WaitForAssertion(() => page.Find("a.fn-download").GetAttribute("download").ShouldBe("bs.xlsx"));
    }

    [Fact]
    public void ProfitAndLossShowsTheNetBesideTheYearBefore()
    {
        Api.Answers["/api/erp-finance/reports/HQ/profit-loss"] = Result;

        var page = Render<ProfitLoss>();

        page.WaitForAssertion(() => page.Find("tr.fn-net"));
        var net = page.Find("tr.fn-net").TextContent;
        net.ShouldContain("-100.00");
        net.ShouldContain("220.00");
        net.ShouldContain("-145.5%");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void AClosingEntryIsMadeFromTheYearsPageAndLinksToTheJournal()
    {
        Api.Answers["/api/erp-finance/fiscal-years/HQ"] = """
            [ { "code": "2027", "startDate": "2027-01-01", "endDate": "2027-12-31", "version": 3,
                "periods": [ { "number": 1, "startDate": "2027-01-01", "endDate": "2027-01-31", "status": "Open", "reopenReason": null } ],
                "numbering": [ { "documentType": "journal", "prefix": "JV", "issued": 0, "next": "JV-2027-000001" } ] } ]
            """;
        Api.Answers["/api/erp-finance/reports/HQ/closing-entry/2027"] = """{ "id": 42, "number": null, "date": "2027-12-31", "description": "Year-end closing 2027", "status": "Draft", "currency": "EGP", "reversesNumber": null, "reversedByNumber": null, "version": 1, "lines": [], "opening": false }""";

        var page = Render<FiscalYears>();
        page.WaitForAssertion(() => page.Find("#fn-retained"));
        page.Find("#fn-retained").Change("3201");

        page.Find("form.fn-closing-form").Submit();

        page.WaitForAssertion(() => page.Find(".fn-closing-made a.mud-link").GetAttribute("href").ShouldBe("erp-finance/journal?entry=42"));
        Api.Calls.Last().Method.ShouldBe("POST");
    }
}
