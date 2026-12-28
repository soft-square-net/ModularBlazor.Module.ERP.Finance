using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class ReconciliationPageTests : FinanceTestContext
{
    private const string Banks = """
        [ { "code": "CIB", "nameEn": "CIB current", "nameAr": "البنك التجاري", "kind": "Bank", "accountCode": "1101", "accountNumber": "EG12", "isActive": true, "version": 1 },
          { "code": "BOX", "nameEn": "Cash box", "nameAr": "خزينة", "kind": "Cash", "accountCode": "1102", "accountNumber": null, "isActive": true, "version": 1 } ]
        """;

    private const string Summary = """{ "id": 7, "bankAccountCode": "CIB", "fileName": "march.csv", "from": "2027-03-16", "to": "2027-03-17", "importedAt": "2027-03-20T10:00:00+00:00", "lines": 2, "matched": 0, "net": 45, "version": 1 }""";

    private const string Detail = $$"""
        { "summary": {{Summary}},
          "lines": [
            { "lineNumber": 1, "date": "2027-03-16", "description": "Transfer Nile", "reference": "R1", "amount": 50, "status": "open", "match": null, "pendingEntryId": null, "suggestedLineId": 11 },
            { "lineNumber": 2, "date": "2027-03-17", "description": "Bank fee", "reference": null, "amount": -5, "status": "open", "match": null, "pendingEntryId": null, "suggestedLineId": null } ],
          "candidates": [ { "lineId": 11, "entryId": 3, "number": "JV-2027-000003", "date": "2027-03-15", "description": "Receipt", "amount": 50 } ],
          "unmatchedStatement": 45, "unmatchedBook": 50 }
        """;

    [Fact]
    public void ShowsAStatementWithTheSuggestedMatchAndMatchesOnConfirm()
    {
        Api.Answers["/api/erp-finance/bank-accounts/HQ"] = Banks;
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements"] = $"[ {Summary} ]";
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7"] = Detail;
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7/lines/1/match"] = Detail.Replace("\"status\": \"open\", \"match\": null, \"pendingEntryId\": null, \"suggestedLineId\": 11",
            "\"status\": \"matched\", \"match\": { \"lineId\": 11, \"entryId\": 3, \"number\": \"JV-2027-000003\", \"date\": \"2027-03-15\", \"description\": \"Receipt\", \"amount\": 50 }, \"pendingEntryId\": null, \"suggestedLineId\": null");

        var page = Render<Reconciliation>();

        page.WaitForAssertion(() => page.Find("#fn-bank"));
        page.FindAll("#fn-bank option").Select(o => o.GetAttribute("value")).ShouldBe(["", "CIB"]); // a cash box has no statement
        page.Find("#fn-bank").Change("CIB");
        page.WaitForAssertion(() => page.Find("tr[data-statement='7']"));
        page.Find("tr[data-statement='7'] .fn-open").Click();

        page.WaitForAssertion(() => page.Find("tr[data-line='1']"));
        page.Find(".fn-difference").TextContent.ShouldContain("45.00");
        page.Find("tr[data-line='1'] select.fn-pick").GetAttribute("value").ShouldBe("11"); // the suggestion is chosen, not matched
        page.Find("tr[data-line='1'] .fn-match").HasAttribute("disabled").ShouldBeFalse();
        page.Find("tr[data-line='2'] .fn-match").HasAttribute("disabled").ShouldBeTrue();

        page.Find("tr[data-line='1'] .fn-match").Click();

        page.WaitForAssertion(() => page.Find("tr[data-line='1'][data-status='matched'] a.mud-link").TextContent.ShouldContain("JV-2027-000003"));
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ShowsTheBalanceCheckAndSavesTheBalances()
    {
        var withCheck = Detail.Replace("\"unmatchedStatement\": 45", "\"check\": { \"date\": \"2027-03-17\", \"bookBalance\": 50, \"statementBalance\": 1045, \"unmatchedBook\": 50, \"unmatchedBookLines\": 1, \"unmatchedStatement\": 45, \"unmatchedStatementLines\": 2, \"adjustedBook\": 95, \"adjustedStatement\": 1095, \"difference\": -1000, \"reconciled\": false }, \"unmatchedStatement\": 45")
                               .Replace("\"net\": 45, \"version\": 1", "\"net\": 45, \"version\": 1, \"openingBalance\": 1000, \"closingBalance\": 1045");
        Api.Answers["/api/erp-finance/bank-accounts/HQ"] = Banks;
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements"] = $"[ {Summary} ]";
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7"] = withCheck;
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7/balances"] = withCheck.Replace("\"difference\": -1000, \"reconciled\": false", "\"difference\": 0, \"reconciled\": true");

        var page = Render<Reconciliation>();
        page.WaitForAssertion(() => page.Find("#fn-bank"));
        page.Find("#fn-bank").Change("CIB");
        page.WaitForAssertion(() => page.Find("tr[data-statement='7']"));
        page.Find("tr[data-statement='7'] .fn-open").Click();

        page.WaitForAssertion(() => page.Find("#fn-check-off"));
        page.Find("#fn-check").GetAttribute("data-reconciled").ShouldBe("no");
        page.Find("#fn-check-difference").TextContent.ShouldContain("1,000.00");
        page.Find("#fn-set-closing").GetAttribute("value").ShouldBe("1045");

        page.Find("#fn-set-opening").Change("0");
        page.Find("#fn-set-closing").Change("45");
        page.Find("#fn-balances-save").Click();

        page.WaitForAssertion(() => page.Find("#fn-check-ok"));
        Api.Bodies["PUT /api/erp-finance/reconciliation/HQ/statements/7/balances"].ShouldContain("\"closingBalance\":45");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void SeveralLedgerLinesCanBeTickedAndMatchedToOneStatementLineOnlyWhenTheyAddUp()
    {
        var detail = Detail.Replace("\"candidates\": [ { \"lineId\": 11, \"entryId\": 3, \"number\": \"JV-2027-000003\", \"date\": \"2027-03-15\", \"description\": \"Receipt\", \"amount\": 50 } ]",
            "\"candidates\": [ { \"lineId\": 11, \"entryId\": 3, \"number\": \"JV-2027-000003\", \"date\": \"2027-03-15\", \"description\": \"Receipt\", \"amount\": 20 }, { \"lineId\": 12, \"entryId\": 4, \"number\": \"JV-2027-000004\", \"date\": \"2027-03-15\", \"description\": \"Receipt\", \"amount\": 30 } ]")
            .Replace("\"suggestedLineId\": 11", "\"suggestedLineId\": null");
        Api.Answers["/api/erp-finance/bank-accounts/HQ"] = Banks;
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements"] = $"[ {Summary} ]";
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7"] = detail;
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7/lines/1/match"] = detail.Replace("\"status\": \"open\", \"match\": null", "\"status\": \"matched\", \"match\": { \"lineId\": 11, \"entryId\": 3, \"number\": \"JV-2027-000003\", \"date\": \"2027-03-15\", \"description\": \"Receipt\", \"amount\": 20 }, \"matches\": [ { \"lineId\": 11, \"entryId\": 3, \"number\": \"JV-2027-000003\", \"date\": \"2027-03-15\", \"description\": \"Receipt\", \"amount\": 20 }, { \"lineId\": 12, \"entryId\": 4, \"number\": \"JV-2027-000004\", \"date\": \"2027-03-15\", \"description\": \"Receipt\", \"amount\": 30 } ]");

        var page = Render<Reconciliation>();
        page.WaitForAssertion(() => page.Find("#fn-bank"));
        page.Find("#fn-bank").Change("CIB");
        page.WaitForAssertion(() => page.Find("tr[data-statement='7']"));
        page.Find("tr[data-statement='7'] .fn-open").Click();
        page.WaitForAssertion(() => page.Find("tr[data-line='1']"));

        var picks = page.FindAll("tr[data-line='1'] .fn-several-pick");
        picks.Count.ShouldBe(2);
        page.Find("tr[data-line='1'] .fn-match-several").HasAttribute("disabled").ShouldBeTrue();
        picks[0].Change(true);
        page.Find("tr[data-line='1'] .fn-match-several").HasAttribute("disabled").ShouldBeTrue();   // 20 of 50
        page.FindAll("tr[data-line='1'] .fn-several-pick")[1].Change(true);
        page.Find("tr[data-line='1'] .fn-several-sum").TextContent.ShouldContain("50.00");
        page.Find("tr[data-line='1'] .fn-match-several").HasAttribute("disabled").ShouldBeFalse();

        page.Find("tr[data-line='1'] .fn-match-several").Click();

        page.WaitForAssertion(() => page.FindAll("tr[data-line='1'][data-status='matched'] a.mud-link").Count.ShouldBe(2));
        Api.Bodies["POST /api/erp-finance/reconciliation/HQ/statements/7/lines/1/match"].ShouldContain("\"moreBookLineIds\":[12]");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void MatchAllAndTheBankRulesWorkFromTheScreen()
    {
        var rule = """{ "id": 3, "bankAccountCode": "CIB", "contains": "bank fee", "direction": "Out", "accountCode": "5101", "description": "Bank fees", "version": 0 }""";
        Api.Answers["/api/erp-finance/bank-accounts/HQ"] = Banks;
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements"] = $"[ {Summary} ]";
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7"] = Detail;
        Api.Answers["/api/erp-finance/reconciliation/HQ/bank-rules"] = $"[ {rule} ]";
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7/match-suggested"] = Detail.Replace("\"status\": \"open\", \"match\": null, \"pendingEntryId\": null, \"suggestedLineId\": 11", "\"status\": \"matched\", \"match\": null, \"pendingEntryId\": null, \"suggestedLineId\": null");
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7/apply-rules"] = Detail;

        var page = Render<Reconciliation>();
        page.WaitForAssertion(() => page.Find("#fn-bank"));
        page.Find("#fn-bank").Change("CIB");
        page.WaitForAssertion(() => page.Find("tr[data-rule='3']"));
        page.Find("tr[data-rule='3']").TextContent.ShouldContain("5101");
        page.Find("tr[data-statement='7'] .fn-open").Click();
        page.WaitForAssertion(() => page.Find("tr[data-line='1']"));

        page.Find("#fn-rule-add").HasAttribute("disabled").ShouldBeTrue();   // no text or account yet
        page.Find("#fn-rule-text").Change("interest");
        page.Find("#fn-rule-account").Change("4201");
        page.Find("#fn-rule-add").HasAttribute("disabled").ShouldBeFalse();

        page.Find("#fn-apply-rules").Click();
        page.WaitForAssertion(() => Api.Calls.ShouldContain(("POST", "/api/erp-finance/reconciliation/HQ/statements/7/apply-rules")));
        page.Find("#fn-match-all").Click();
        page.WaitForAssertion(() => page.Find("tr[data-line='1'][data-status='matched']"));
        page.Find("#fn-match-all").HasAttribute("disabled").ShouldBeTrue();   // nothing suggested any more
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void ASignedStatementIsLockedAndReopensWithAReason()
    {
        var withBalance = Detail.Replace("\"net\": 45, \"version\": 1", "\"net\": 45, \"version\": 1, \"openingBalance\": 0, \"closingBalance\": 45");
        var signed = withBalance.Replace("\"closingBalance\": 45", "\"closingBalance\": 45, \"signedBy\": \"mona\", \"signedAt\": \"2027-03-21T09:30:00+00:00\", \"signedDifference\": 0");
        Api.Answers["/api/erp-finance/bank-accounts/HQ"] = Banks;
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements"] = $"[ {Summary} ]";
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7"] = withBalance;
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7/sign"] = signed;
        Api.Answers["/api/erp-finance/reconciliation/HQ/statements/7/reopen"] = withBalance;

        var page = Render<Reconciliation>();
        page.WaitForAssertion(() => page.Find("#fn-bank"));
        page.Find("#fn-bank").Change("CIB");
        page.WaitForAssertion(() => page.Find("tr[data-statement='7']"));
        page.Find("tr[data-statement='7'] .fn-open").Click();
        page.WaitForAssertion(() => page.Find("#fn-sign"));
        page.Find("#fn-sign").HasAttribute("disabled").ShouldBeFalse();

        page.Find("#fn-sign-note").Change("Fee booked next month");
        page.Find("#fn-sign").Click();

        page.WaitForAssertion(() => page.Find("#fn-signed").TextContent.ShouldContain("mona"));
        Api.Bodies["POST /api/erp-finance/reconciliation/HQ/statements/7/sign"].ShouldContain("Fee booked next month");
        page.Find("tr[data-line='1'] .fn-match").HasAttribute("disabled").ShouldBeTrue();   // locked
        page.Find("#fn-match-all").HasAttribute("disabled").ShouldBeTrue();
        page.Find("#fn-reopen").HasAttribute("disabled").ShouldBeTrue();   // a reason first

        page.Find("#fn-reopen-reason").Change("Bank sent a corrected file");
        page.Find("#fn-reopen").Click();

        page.WaitForAssertion(() => page.Find("#fn-sign"));
        Api.Bodies["POST /api/erp-finance/reconciliation/HQ/statements/7/reopen"].ShouldContain("Bank sent a corrected file");
        page.FindAll("[role=alert]").Where(a => a.Id != "fn-check-off").ShouldBeEmpty();
    }
}
