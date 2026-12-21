using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class BankAccountsPageTests : FinanceTestContext
{
    private void Answer()
    {
        Api.Answers["/api/erp-finance/bank-accounts/HQ"] = """
            [ { "code": "CIB", "nameEn": "CIB current", "nameAr": "الأهلي", "kind": "Bank", "accountCode": "1101", "accountNumber": "EG12", "isActive": true, "version": 1 },
              { "code": "BOX", "nameEn": "Cash box", "nameAr": "الخزينة", "kind": "Cash", "accountCode": "1102", "isActive": false, "version": 1 } ]
            """;
        Api.Answers["/api/erp-finance/accounts/HQ"] = """
            [ { "code": "1101", "nameEn": "Bank", "nameAr": "البنك", "type": "Asset", "isGroup": false, "isActive": true, "version": 1, "control": "None" },
              { "code": "1201", "nameEn": "Receivables", "nameAr": "العملاء", "type": "Asset", "isGroup": false, "isActive": true, "version": 1, "control": "Receivables" } ]
            """;
    }

    [Fact]
    public void ListsTheBankAccountsAndCashBoxes()
    {
        Answer();

        var page = Render<BankAccounts>();

        page.WaitForAssertion(() => page.Find("tr[data-bank='CIB']"));
        page.Find("tr[data-bank='BOX']").TextContent.ShouldContain("Cash box");
        page.Find("tr[data-bank='BOX']").TextContent.ShouldContain("Inactive");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ALedgerAccountIsChosenFromThePostingAssetsThatAreNotControlAccounts()
    {
        Answer();
        var page = Render<BankAccounts>();
        page.WaitForAssertion(() => page.Find("#fn-new-bank"));

        page.Find("#fn-new-bank").Click();

        var options = page.FindAll("#fn-ledger option").Select(o => o.GetAttribute("value")).ToList();
        options.ShouldContain("1101");
        options.ShouldNotContain("1201");
    }

    [Fact]
    public void AnExistingCodeCannotBeChanged()
    {
        Answer();
        var page = Render<BankAccounts>();
        page.WaitForAssertion(() => page.Find("tr[data-bank='CIB'] .fn-open-bank"));

        page.Find("tr[data-bank='CIB'] .fn-open-bank").Click();

        page.Find("#fn-code").HasAttribute("disabled").ShouldBeTrue();
        page.Find("#fn-active");
    }

    [Fact]
    public void SpeaksArabic() => InCulture("ar", () =>
    {
        Answer();

        var page = Render<BankAccounts>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("حساب بنكي جديد"));
    });
}
