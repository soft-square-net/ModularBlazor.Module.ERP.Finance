using Ardalis.Result;
using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Purchases;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Bills and debit notes in another currency (phase 20, FX1).</summary>
public sealed partial class PurchaseTests
{
    private async Task SeedCurrenciesAsync(string tenant)
    {
        await using var context = database.For(tenant);
        context.Add(CurrencyCopy.Create("USD", "US dollar", "دولار", 2, true, 1));
        context.Add(RateCopy.Create("USD", "EGP", new DateOnly(2027, 3, 10), 49m, false, 1));
        await context.SaveChangesAsync(Ct);
    }

    private async Task<Result<PurchaseDto>> ForeignDraftAsync(string tenant, string number, PurchaseKind kind, string? currency, int? original, params PurchaseLineInput[] lines)
    {
        await using var context = database.For(tenant);
        return await new Books(context, "mona").Create.Handle(new CreatePurchaseCommand("HQ", kind, "S001", number, Day, null, null, null, null, original,
            lines.Length == 0 ? [Item(2, 40.255m)] : lines, currency, null), Ct);
    }

    [Fact]
    public async Task ABillInDollarsIsBookedInPoundsAndTheControlLineKeepsTheDollars()
    {
        await SeedAsync("fxbill");
        await SeedCurrenciesAsync("fxbill");
        var draft = await ForeignDraftAsync("fxbill", "SUP-1", PurchaseKind.Bill, "USD", null);
        draft.IsSuccess.ShouldBeTrue(Why(draft));
        var approved = await ApproveAsync("fxbill", draft.Value);
        var posted = (await PostAsync("fxbill", approved.Value)).Value;

        // 2 x 40.255 = 80.51 USD, tax 11.27, gross 91.78 USD; at 49: 3944.99 + 552.23
        (posted.ForeignCurrency, posted.ExchangeRate, posted.ForeignNet, posted.ForeignTax, posted.ForeignGross).ShouldBe(("USD", 49m, 80.51m, 11.27m, 91.78m));
        (posted.Net, posted.Tax, posted.Gross).ShouldBe((3944.99m, 552.23m, 4497.22m));
        var entry = await EntryAsync("fxbill", posted.EntryNumber!);
        var payable = entry.Lines.Single(l => l.AccountCode == "2101");
        (payable.Credit, payable.ForeignCurrency, payable.ForeignAmount, payable.Rate).ShouldBe((4497.22m, "USD", 91.78m, 49m));
        entry.Lines.Sum(l => l.Debit).ShouldBe(entry.Lines.Sum(l => l.Credit));
    }

    [Fact]
    public async Task ADebitNoteFollowsItsBillsCurrencyAndRefusesAnother()
    {
        await SeedAsync("fxdebit");
        await SeedCurrenciesAsync("fxdebit");
        var draft = await ForeignDraftAsync("fxdebit", "SUP-1", PurchaseKind.Bill, "USD", null);
        var bill = (await PostAsync("fxdebit", (await ApproveAsync("fxdebit", draft.Value)).Value)).Value;

        var note = await ForeignDraftAsync("fxdebit", "SUP-2", PurchaseKind.DebitNote, null, bill.Id, Item(1, 10m));
        var wrong = await ForeignDraftAsync("fxdebit", "SUP-3", PurchaseKind.DebitNote, "EGP", bill.Id, Item(1, 10m));

        note.IsSuccess.ShouldBeTrue(Why(note));
        (note.Value.ForeignCurrency, note.Value.ExchangeRate).ShouldBe(("USD", 49m));
        wrong.Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task ABillInAnUnknownCurrencyIsRefused()
    {
        await SeedAsync("fxunknown");
        await SeedCurrenciesAsync("fxunknown");

        var draft = await ForeignDraftAsync("fxunknown", "SUP-1", PurchaseKind.Bill, "JPY", null);

        draft.Status.ShouldBe(ResultStatus.Conflict);
        draft.Errors.Single().ShouldContain("does not know");
    }
}
