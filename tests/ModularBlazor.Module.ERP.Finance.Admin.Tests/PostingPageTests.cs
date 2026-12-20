using ModularBlazor.Module.ERP.Finance.Admin.Pages;

namespace ModularBlazor.Module.ERP.Finance.Admin.Tests;

public sealed class PostingPageTests : FinanceTestContext
{
    private void Answer(string rules, string requests)
    {
        Api.Answers["/api/erp-finance/posting-rules/HQ"] = rules;
        Api.Answers["/api/erp-finance/posting-requests/HQ"] = requests;
    }

    [Fact]
    public void ShowsTheRulesAndOffersToRetryARejection()
    {
        Answer("""[ { "id": 1, "documentType": "goods-received", "role": "stock", "side": "Debit", "account": "1106" } ]""",
            """
            [ { "id": 5, "sourceModule": "erp-inventory", "documentType": "goods-received", "documentId": "GR-1",
                "documentVersion": 1, "date": "2027-03-15", "status": "Rejected", "entryNumber": null,
                "rejectionCode": "missing-rule", "reason": "There is no rule.", "receivedAt": "2027-03-15T10:00:00Z" } ]
            """);

        var page = Render<Posting>();

        page.WaitForAssertion(() => page.Find("tr[data-rule='1']"));
        page.Find("tr[data-request='5'] .fn-retry");
        page.Markup.ShouldContain("There is no rule.");
        page.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void SpeaksArabic() => InCulture("ar", () =>
    {
        Answer("[]", "[]");

        var page = Render<Posting>();

        page.WaitForAssertion(() => page.Markup.ShouldContain("لم يُرسل شيء بعد"));
        page.Markup.ShouldContain("قواعد الترحيل");
    });
}
