using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class SubledgerPageTests : FinanceTestContext
{
    private const string AgeingJson = """
        { "kind": "customers", "asOf": "2027-04-30",
          "rows": [ { "partyCode": "C001", "nameEn": "Nile Trading", "nameAr": "النيل للتجارة", "notDue": 0, "days1To30": 64, "days31To60": 0,
                      "days61To90": 0, "over90": 0, "unapplied": -200, "total": -136 } ],
          "totals": { "partyCode": "", "nameEn": "", "nameAr": "", "notDue": 0, "days1To30": 64, "days31To60": 0, "days61To90": 0, "over90": 0, "unapplied": -200, "total": -136 } }
        """;

    private const string StatementJson = """
        { "kind": "customers", "partyCode": "C001", "nameEn": "Nile Trading", "nameAr": "النيل للتجارة", "from": "2027-01-01", "to": "2027-12-31",
          "opening": 0, "debit": 114, "credit": 50, "closing": 64,
          "rows": [ { "date": "2027-03-15", "type": "invoice", "number": "INV-2027-000001", "reference": null, "debit": 114, "credit": 0, "balance": 114, "open": 64 },
                    { "date": "2027-03-15", "type": "receipt", "number": "RCT-2027-000001", "reference": "ref", "debit": 0, "credit": 50, "balance": 64, "open": null } ] }
        """;

    [Fact]
    public void TheAgeingShowsEachCustomerWithTotalsAndLinksToTheStatement()
    {
        Api.Answers["/api/erp-finance/reports/HQ/ageing/customers"] = AgeingJson;
        Api.Answers["/api/erp-finance/reports/HQ/ageing/customers/export"] = """{ "fileName": "ageing.xlsx", "content": "UEs=" }""";

        var page = Render<Ageing>();

        page.WaitForAssertion(() => page.Find("tr[data-party='C001']"));
        page.Find(".fn-totals").TextContent.ShouldContain("-136.00");
        page.Find("tr[data-party='C001'] a.mud-link").GetAttribute("href")!.ShouldStartWith("erp-finance/statements?company=HQ&kind=customers&party=C001&from=");

        page.Find(".fn-export-button").Click();

        page.WaitForAssertion(() => page.Find("a.fn-download").GetAttribute("download").ShouldBe("ageing.xlsx"));
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void TheStatementShowsTheRunningBalanceAndWhatIsLeftOnTheInvoice()
    {
        Api.Answers["/api/erp-finance/reports/HQ/statements/customers/C001"] = StatementJson;

        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("party", "C001"));

        var page = Render<Statement>();

        page.WaitForAssertion(() => page.Find("tr[data-type='invoice']"));
        page.Find("tr[data-type='invoice']").TextContent.ShouldContain("64.00");
        page.Find("tr[data-type='receipt']").TextContent.ShouldContain("INV-2027-000001".Replace("INV", "RCT"));
        page.Find(".fn-totals").TextContent.ShouldContain("64.00");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void TheStatementAsksForAPartyFirst() => InCulture("ar", () =>
    {
        var page = Render<Statement>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("كشف حساب"));
        page.FindAll("table").ShouldBeEmpty();
    });
}
