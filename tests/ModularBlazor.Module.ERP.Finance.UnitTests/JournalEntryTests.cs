using soft.square.net.WebApi.SharedKernel;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public sealed class JournalEntryTests
{
    private static readonly DateOnly Day = new(2027, 3, 15);

    private static LineInput Debit(decimal amount, string account = "1101") => new(account, "", amount, null);

    private static LineInput Credit(decimal amount, string account = "4101") => new(account, "", null, amount);

    private static JournalEntry Entry(params LineInput[] lines) => JournalEntry.Create("HQ", "EGP", Day, "Sale", lines, "mona");

    [Fact]
    public void ADraftNeedNotBalanceAndHasNoNumber()
    {
        var entry = Entry(Debit(100));

        entry.Status.ShouldBe(EntryStatus.Draft);
        entry.Number.ShouldBeNull();
        entry.Unbalanced().ShouldNotBeNull();
        Should.Throw<DomainException>(() => entry.Post("JV-1", "mona", DateTimeOffset.UnixEpoch));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(5.0, 5.0)]
    [InlineData(-5.0, null)]
    [InlineData(1.00001, null)]
    public void AWrongLineIsRefused(double? debit, double? credit) =>
        Should.Throw<DomainException>(() => Entry(new LineInput("1101", "", (decimal?)debit, (decimal?)credit)));

    [Fact]
    public void APostedEntryIsFrozen()
    {
        var entry = Entry(Debit(100), Credit(100));

        entry.Post("JV-2027-000001", "mona", DateTimeOffset.UnixEpoch);

        entry.Total.ShouldBe(100);
        Should.Throw<DomainException>(() => entry.Update(Day, "other", [Debit(1)]));
    }

    [Fact]
    public void AReversalSwapsTheSidesOnce()
    {
        var entry = Entry(Debit(100), Credit(100));
        entry.Post("JV-2027-000001", "mona", DateTimeOffset.UnixEpoch);

        Should.Throw<DomainException>(() => entry.Reversal(Day.AddDays(-1), null, "mona"));
        var reversal = entry.Reversal(Day, null, "mona");
        reversal.Post("JV-2027-000002", "mona", DateTimeOffset.UnixEpoch);
        entry.MarkReversed(reversal);

        reversal.ReversesNumber.ShouldBe("JV-2027-000001");
        reversal.Lines[0].Credit.ShouldBe(100);
        reversal.Lines[1].Debit.ShouldBe(100);
        entry.ReversedByNumber.ShouldBe("JV-2027-000002");
        Should.Throw<DomainException>(() => entry.Reversal(Day, null, "mona"));
    }
}
