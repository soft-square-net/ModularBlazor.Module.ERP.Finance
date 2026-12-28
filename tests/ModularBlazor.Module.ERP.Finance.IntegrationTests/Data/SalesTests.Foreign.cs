using Ardalis.Result;
using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Invoices and credit notes in another currency (phase 20, FX1).</summary>
public sealed partial class SalesTests
{
    private async Task SeedCurrenciesAsync(string tenant)
    {
        await using var context = database.For(tenant);
        context.Add(CurrencyCopy.Create("USD", "US dollar", "دولار", 2, true, 1));
        context.Add(CurrencyCopy.Create("JOD", "Dinar", "دينار", 3, true, 1));
        context.Add(RateCopy.Create("USD", "EGP", new DateOnly(2027, 3, 10), 49m, false, 1));
        await context.SaveChangesAsync(Ct);
    }

    private async Task<Result<SalesDto>> ForeignDraftAsync(string tenant, SalesKind kind, string? currency, decimal? rate, int? original, params SalesLineInput[] lines)
    {
        await using var context = database.For(tenant);
        return await new Books(context).Create.Handle(new CreateSalesCommand("HQ", kind, "C001", Day, null, null, null, null, original,
            lines.Length == 0 ? [Service(3, 33.335m)] : lines, currency, rate), Ct);
    }

    private async Task<SalesDto> ForeignIssueAsync(string tenant, SalesKind kind = SalesKind.Invoice, string? currency = "USD", decimal? rate = null, int? original = null)
    {
        var draft = await ForeignDraftAsync(tenant, kind, currency, rate, original);
        draft.IsSuccess.ShouldBeTrue(Why(draft));
        var approved = await ApproveAsync(tenant, draft.Value);
        approved.IsSuccess.ShouldBeTrue(Why(approved));
        var posted = await PostAsync(tenant, approved.Value);
        posted.IsSuccess.ShouldBeTrue(Why(posted));
        return posted.Value;
    }

    [Fact]
    public async Task AnInvoiceInDollarsIsWorkedOutInDollarsAndBookedInPoundsAtTheRateOfTheDay()
    {
        await SeedAsync("fxinv");
        await SeedCurrenciesAsync("fxinv");

        var posted = await ForeignIssueAsync("fxinv");

        // 3 x 33.335 = 100.005 -> 100.01 USD, tax 14.00, gross 114.01 USD; each amount at 49 into pounds
        (posted.ForeignCurrency, posted.ExchangeRate).ShouldBe(("USD", 49m));
        (posted.ForeignNet, posted.ForeignTax, posted.ForeignGross).ShouldBe((100.01m, 14.00m, 114.01m));
        (posted.Net, posted.Tax, posted.Gross, posted.Currency).ShouldBe((4900.49m, 686.00m, 5586.49m, "EGP"));
        var line = posted.Lines.Single();
        (line.ForeignUnitPrice, line.UnitPrice, line.Net, line.ForeignNet).ShouldBe((33.335m, 1633.415m, 4900.49m, 100.01m));
        var entry = await EntryAsync("fxinv", posted.EntryNumber!);
        var receivable = entry.Lines.Single(l => l.AccountCode == "1201");
        (receivable.Debit, receivable.ForeignCurrency, receivable.ForeignAmount, receivable.Rate).ShouldBe((5586.49m, "USD", 114.01m, 49m));
        entry.Lines.Single(l => l.AccountCode == "4101").ForeignCurrency.ShouldBeNull();
        entry.Lines.Sum(l => l.Debit).ShouldBe(entry.Lines.Sum(l => l.Credit));
    }

    [Fact]
    public async Task ARateGivenByHandIsUsedAndKept()
    {
        await SeedAsync("fxhand");
        await SeedCurrenciesAsync("fxhand");

        var posted = await ForeignIssueAsync("fxhand", rate: 50.5m);

        (posted.ExchangeRate, posted.Gross, posted.ForeignGross).ShouldBe((50.5m, 5757.51m, 114.01m)); // 100.01 -> 5050.51, 14.00 -> 707.00
    }

    [Fact]
    public async Task ACreditNoteTakesTheCurrencyAndTheRateOfItsInvoiceWhateverTheRatesAreNow()
    {
        await SeedAsync("fxcredit");
        await SeedCurrenciesAsync("fxcredit");
        var invoice = await ForeignIssueAsync("fxcredit");
        await using (var context = database.For("fxcredit"))
        {
            context.Add(RateCopy.Create("USD", "EGP", Day, 60m, false, 1));
            await context.SaveChangesAsync(Ct);
        }

        var credit = await ForeignDraftAsync("fxcredit", SalesKind.CreditNote, null, null, invoice.Id, Service(1, 10m));

        credit.IsSuccess.ShouldBeTrue(Why(credit));
        (credit.Value.ForeignCurrency, credit.Value.ExchangeRate, credit.Value.Gross).ShouldBe(("USD", 49m, 558.60m)); // 11.40 USD at 49
    }

    [Theory]
    [InlineData("JOD", "takes back from is in USD")]
    [InlineData("EGP", "takes back from is in USD")]
    public async Task ACreditNoteInAnotherCurrencyThanItsInvoiceIsRefused(string currency, string why)
    {
        await SeedAsync("fxmix" + currency);
        await SeedCurrenciesAsync("fxmix" + currency);
        var invoice = await ForeignIssueAsync("fxmix" + currency);

        var credit = await ForeignDraftAsync("fxmix" + currency, SalesKind.CreditNote, currency, null, invoice.Id, Service(1, 10m));

        credit.Status.ShouldBe(ResultStatus.Conflict);
        credit.Errors.Single().ShouldContain(why);
    }

    [Fact]
    public async Task ACreditNoteAgainstAnInvoiceInPoundsCannotBeInDollars()
    {
        await SeedAsync("fxbase");
        await SeedCurrenciesAsync("fxbase");
        var invoice = await IssueAsync("fxbase");

        var credit = await ForeignDraftAsync("fxbase", SalesKind.CreditNote, "USD", null, invoice.Id, Service(1, 10m));

        credit.Status.ShouldBe(ResultStatus.Conflict);
        credit.Errors.Single().ShouldContain("EGP");
    }

    [Theory]
    [InlineData("JOD", null, "no rate from JOD")]
    [InlineData("XXX", null, "does not know")]
    [InlineData("USD", 0.0, "above zero")]
    public async Task ADocumentWithoutAKnownCurrencyOrARateIsRefused(string currency, double? rate, string why)
    {
        await SeedAsync("fxno" + currency);
        await SeedCurrenciesAsync("fxno" + currency);

        var draft = await ForeignDraftAsync("fxno" + currency, SalesKind.Invoice, currency, (decimal?)rate, null);

        draft.Status.ShouldBe(ResultStatus.Conflict);
        draft.Errors.Single().ShouldContain(why);
    }

    [Fact]
    public async Task AForeignDocumentTakesNoLineMatchedToAnOrder()
    {
        await SeedAsync("fxorder");
        await SeedCurrenciesAsync("fxorder");

        var draft = await ForeignDraftAsync("fxorder", SalesKind.Invoice, "USD", null, null,
            new SalesLineInput("Goods", 1, 10m, null, null, "4101", "SO-1", 1, 10m));

        draft.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task ADocumentInPoundsHasNoForeignFields()
    {
        await SeedAsync("fxnone");
        await SeedCurrenciesAsync("fxnone");

        var posted = await ForeignIssueAsync("fxnone", currency: "EGP");

        (posted.ForeignCurrency, posted.ExchangeRate, posted.ForeignGross).ShouldBe((null, null, null));
        (await EntryAsync("fxnone", posted.EntryNumber!)).Lines.ShouldAllBe(l => l.ForeignCurrency == null);
    }
}
