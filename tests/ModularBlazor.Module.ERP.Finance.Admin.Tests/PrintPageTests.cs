using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class PrintPageTests : FinanceTestContext
{
    private const string Companies = """
        [ { "code": "HQ", "nameEn": "Nile Press", "nameAr": "دار النيل", "taxRegistrationNumber": "100-200-300", "commercialRegister": "55123" } ]
        """;

    private static string Invoice(string status, string? number) => $$"""
        { "id": 5, "kind": "Invoice", "number": {{(number is null ? "null" : $"\"{number}\"")}}, "status": "{{status}}", "date": "2027-03-15", "dueDate": "2027-04-14",
          "partyCode": "C001", "partyNameEn": "Nile Trading", "partyNameAr": "النيل للتجارة", "partyTaxNumber": "200-300-400", "currency": "EGP",
          "paymentTermCode": "NET30", "reference": "PO-9", "notes": "Thank you", "originalId": null, "originalNumber": null,
          "net": 100, "tax": 14, "gross": 114, "entryNumber": null, "createdBy": "mona", "approvedBy": null, "postedBy": null, "postedAt": null, "version": 3,
          "lines": [ { "lineNumber": 1, "description": "Consulting", "quantity": 1, "unitPrice": 100, "discountPercent": 0, "taxCode": "VAT14", "taxRate": 14,
                       "revenueAccount": "4101", "net": 100, "tax": 14, "total": 114 } ] }
        """;

    [Fact]
    public void AnInvoicePrintsWithTheCompanyAndCanSwitchToArabic()
    {
        Api.Answers["/api/erp-masterdata/companies"] = Companies;
        Api.Answers["/api/erp-finance/sales/HQ/5"] = Invoice("Posted", "INV-2027-000001");
        JSInterop.SetupVoid("print");

        var page = Render<PrintInvoice>(p => p.Add(x => x.Company, "HQ").Add(x => x.Id, 5));

        page.WaitForAssertion(() => page.Find(".fn-sheet-number").TextContent.ShouldBe("INV-2027-000001"));
        var sheet = page.Find("article.fn-sheet");
        sheet.TextContent.ShouldContain("Nile Press");
        sheet.TextContent.ShouldContain("100-200-300");
        sheet.TextContent.ShouldContain("Tax invoice");
        sheet.TextContent.ShouldContain("114.00 EGP");
        sheet.GetAttribute("dir").ShouldBe("ltr");

        page.Find("#fn-print-language").Change("ar");

        page.WaitForAssertion(() => page.Find("article.fn-sheet").GetAttribute("dir").ShouldBe("rtl"));
        var arabic = page.Find("article.fn-sheet").TextContent;
        arabic.ShouldContain("فاتورة ضريبية");
        arabic.ShouldContain("دار النيل");
        arabic.ShouldContain("النيل للتجارة");

        page.Find("#fn-print").Click();
        JSInterop.VerifyInvoke("print");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    private static string WithEta(string status) => Invoice("Posted", "INV-2027-000001").Replace("\"version\": 3,",
        $"\"version\": 3, \"etaStatus\": \"{status}\", \"etaUuid\": \"UUID-123\", \"etaLongId\": \"LONG-1\", \"etaShareUrl\": \"https://preprod.invoicing.eta.gov.eg/documents/UUID-123/share/LONG-1\",");

    [Fact]
    public void AValidInvoicePrintsTheEtaQrCodeAndId()
    {
        Api.Answers["/api/erp-masterdata/companies"] = Companies;
        Api.Answers["/api/erp-finance/sales/HQ/5"] = WithEta("valid");
        Api.Answers["/api/erp-finance/sales/HQ/5/eta-qr"] = """{ "svg": "<svg id=\"fn-test-qr\" xmlns=\"http://www.w3.org/2000/svg\"></svg>", "url": "https://preprod.invoicing.eta.gov.eg/documents/UUID-123/share/LONG-1" }""";

        var page = Render<PrintInvoice>(p => p.Add(x => x.Company, "HQ").Add(x => x.Id, 5));

        page.WaitForAssertion(() => page.Find("#fn-eta-block"));
        page.Find("#fn-test-qr");
        page.Find(".fn-sheet-uuid").TextContent.ShouldBe("UUID-123");
        page.FindAll("#fn-eta-warning").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("rejected")]
    [InlineData("cancelled")]
    public void ARejectedOrCancelledInvoiceIsMarkedNotValidAndHasNoQrCode(string status)
    {
        Api.Answers["/api/erp-masterdata/companies"] = Companies;
        Api.Answers["/api/erp-finance/sales/HQ/5"] = WithEta(status);

        var page = Render<PrintInvoice>(p => p.Add(x => x.Company, "HQ").Add(x => x.Id, 5));

        page.WaitForAssertion(() => page.Find("#fn-eta-warning").TextContent.ShouldContain("not a valid tax document"));
        page.FindAll("#fn-eta-block").ShouldBeEmpty();
        Api.Calls.ShouldNotContain(c => c.Path.EndsWith("/eta-qr"));
    }

    [Fact]
    public void ADraftIsMarkedAsNotValid()
    {
        Api.Answers["/api/erp-finance/sales/HQ/5"] = Invoice("Draft", null);

        var page = Render<PrintInvoice>(p => p.Add(x => x.Company, "HQ").Add(x => x.Id, 5));

        page.WaitForAssertion(() => page.Find(".fn-sheet-draft"));
        page.FindAll(".fn-sheet-number").ShouldBeEmpty();
    }

    [Fact]
    public void AStatementPrintsItsMovementsAndClosingBalance()
    {
        Api.Answers["/api/erp-masterdata/companies"] = Companies;
        Api.Answers["/api/erp-finance/reports/HQ/statements/customers/C001"] = """
            { "kind": "customers", "partyCode": "C001", "nameEn": "Nile Trading", "nameAr": "النيل للتجارة", "from": "2027-01-01", "to": "2027-12-31",
              "opening": 0, "debit": 114, "credit": 50, "closing": 64,
              "rows": [ { "date": "2027-03-15", "type": "invoice", "number": "INV-2027-000001", "reference": null, "debit": 114, "credit": 0, "balance": 114, "open": 64 },
                        { "date": "2027-03-16", "type": "receipt", "number": "RCT-2027-000001", "reference": "R1", "debit": 0, "credit": 50, "balance": 64, "open": null } ] }
            """;
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameters(new Dictionary<string, object?> { ["company"] = "HQ", ["kind"] = "customers", ["party"] = "C001", ["from"] = "2027-01-01", ["to"] = "2027-12-31" }));

        var page = Render<PrintStatement>();

        page.WaitForAssertion(() => page.Find("tr[data-type='receipt']"));
        page.Find(".fn-totals").TextContent.ShouldContain("64.00");
        page.Find("article.fn-sheet").TextContent.ShouldContain("Nile Trading");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }
}
