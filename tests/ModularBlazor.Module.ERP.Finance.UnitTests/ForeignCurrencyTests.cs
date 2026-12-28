using soft.square.net.WebApi.SharedKernel;
using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public sealed class ForeignCurrencyTests
{
    private static readonly DateOnly Day = new(2027, 3, 15);

    private static LineInput Usd(decimal amount, decimal rate, bool debit = true, string account = "1201") =>
        new(account, "", debit ? ForeignMoney.ToBase(amount, rate) : null, debit ? null : ForeignMoney.ToBase(amount, rate), null, null, "usd", amount, rate);

    private static JournalEntry Entry(params LineInput[] lines) => JournalEntry.Create("HQ", "EGP", Day, "Sale in dollars", lines, "mona");

    [Fact]
    public void AForeignLineKeepsItsCurrencyAmountAndRateAndItsBaseAmountIsTheProductRoundedToTwoDecimals()
    {
        var entry = Entry(Usd(100.55m, 48.123456m), new LineInput("4101", "", null, 4838.81m));

        var line = entry.Lines[0];
        (line.ForeignCurrency, line.ForeignAmount, line.Rate).ShouldBe(("USD", 100.55m, 48.123456m));
        line.Debit.ShouldBe(4838.81m); // 100.55 x 48.123456 = 4838.8135... rounded to 2 decimals
        entry.Unbalanced().ShouldBeNull();
        entry.Lines[1].ForeignCurrency.ShouldBeNull();
    }

    [Theory]
    [InlineData(null, 5.0, 48.0)]
    [InlineData("USD", null, 48.0)]
    [InlineData("USD", 0.0, 48.0)]
    [InlineData("USD", 5.0, null)]
    [InlineData("USD", 5.0, 0.0)]
    [InlineData("US", 5.0, 48.0)]
    [InlineData("USD", 5.0, 48.1234567)]
    public void AnIncompleteForeignLineIsRefused(string? currency, double? amount, double? rate) =>
        Should.Throw<DomainException>(() => Entry(new LineInput("1201", "", 240m, null, null, null, currency, (decimal?)amount, (decimal?)rate)));

    [Fact]
    public void TheBaseAmountMustBeTheForeignAmountTimesTheRate() =>
        Should.Throw<DomainException>(() => Entry(new LineInput("1201", "", 241m, null, null, null, "USD", 5m, 48m)))
            .Message.ShouldContain("240.00");

    [Fact]
    public void ALineInTheCompanysOwnCurrencyIsRefused() =>
        Should.Throw<DomainException>(() => Entry(new LineInput("1201", "", 48m, null, null, null, "EGP", 48m, 1m)));

    [Fact]
    public void OpeningBalancesAreInTheCompanysCurrency() =>
        Should.Throw<DomainException>(() => JournalEntry.Create("HQ", "EGP", Day, "Opening", [Usd(10m, 48m)], "mona", opening: true));

    [Fact]
    public void AReversalKeepsTheForeignFieldsAndSwapsTheSides()
    {
        var entry = Entry(Usd(100m, 48m), new LineInput("4101", "", null, 4800m));
        entry.Post("JV-1", "mona", DateTimeOffset.UnixEpoch);

        var reversal = entry.Reversal(Day, null, "mona");

        var line = reversal.Lines[0];
        (line.Debit, line.Credit, line.ForeignCurrency, line.ForeignAmount, line.Rate).ShouldBe((0m, 4800m, "USD", 100m, 48m));
    }

    [Fact]
    public void ACurrencyCopyTakesOnlyANewerVersion()
    {
        var copy = CurrencyCopy.Create("usd", "US dollar", "دولار", 2, true, 3);

        copy.Apply("Old", "قديم", 0, false, 2).ShouldBeFalse();
        copy.Apply("Dollar", "دولار", 2, false, 4).ShouldBeTrue();

        (copy.Code, copy.NameEn, copy.IsActive, copy.SourceVersion).ShouldBe(("USD", "Dollar", false, 4));
    }

    [Fact]
    public void ARateCopyKeepsARemovedDayAsARowSoALateOlderEventCannotBringItBack()
    {
        var rate = RateCopy.Create("usd", "egp", Day, 48m, false, 1);

        rate.Apply(48m, true, 2).ShouldBeTrue();
        rate.Apply(47m, false, 1).ShouldBeFalse();

        (rate.From, rate.To, rate.Removed, rate.Rate).ShouldBe(("USD", "EGP", true, 48m));
    }
}
