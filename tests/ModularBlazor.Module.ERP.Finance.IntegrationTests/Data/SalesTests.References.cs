using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>The reference typed on a draft travels on the events, so the module that asked for the invoice can follow it.</summary>
public sealed partial class SalesTests
{
    [Fact]
    public async Task APostedInvoiceAndACreditNoteCarryTheirReference()
    {
        await SeedAsync("ref1");
        var draft = await DraftAsync("ref1");
        var approved = await ApproveAsync("ref1", draft.Value);
        await using var context = database.For("ref1");
        var books = new Books(context);

        (await books.Post.Handle(new PostSalesCommand("HQ", approved.Value.Id, approved.Value.Version), Ct)).IsSuccess.ShouldBeTrue();

        ((SalesPosted)books.Published.Single(e => e.Type == FinanceEvents.SalesPosted).Data).Reference.ShouldBe("PO-7");
    }

    [Fact]
    public async Task DeletingADraftWithAReferenceSaysSo()
    {
        await SeedAsync("ref2");
        var draft = (await DraftAsync("ref2")).Value;
        await using var context = database.For("ref2");
        var books = new Books(context);

        (await books.Delete.Handle(new DeleteSalesCommand("HQ", draft.Id, draft.Version), Ct)).IsSuccess.ShouldBeTrue();

        var removed = (SalesDraftRemoved)books.Published.Single(e => e.Type == FinanceEvents.SalesDraftRemoved).Data;
        (removed.CompanyCode, removed.Reference).ShouldBe(("HQ", "PO-7"));
    }
}
