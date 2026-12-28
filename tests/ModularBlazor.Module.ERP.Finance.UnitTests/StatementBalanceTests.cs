using soft.square.net.WebApi.SharedKernel;
using ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public sealed class StatementBalanceTests
{
    private static readonly DateOnly Day = new(2027, 3, 16);

    private static BankStatement Make(decimal? opening = null, decimal? closing = null) =>
        BankStatement.Create("HQ", "CIB", "march.csv", "hash", [new StatementLineInput(Day, "Transfer", null, 50m), new StatementLineInput(Day, "Fee", null, -5m)], "mona", DateTimeOffset.UnixEpoch, opening, closing);

    [Fact]
    public void OpeningPlusTheLinesMustMakeTheClosingBalanceWhenBothAreGiven()
    {
        var ok = Make(1000m, 1045m);
        (ok.OpeningBalance, ok.ClosingBalance).ShouldBe((1000m, 1045m));
        Make(null, 1045m).ClosingBalance.ShouldBe(1045m);   // either alone is kept
        Should.Throw<DomainException>(() => Make(1000m, 1000m)).Message.ShouldContain("1045.00");
        Should.Throw<DomainException>(() => Make(null, 99_999_999_999_999_999m));
    }

    [Fact]
    public void SettingTheBalancesLaterIsCheckedTheSameWayAndChangesTheVersion()
    {
        var statement = Make();
        var version = statement.Version;

        statement.SetBalances(0m, 45m);

        (statement.OpeningBalance, statement.ClosingBalance, statement.Version).ShouldBe((0m, 45m, version + 1));
        Should.Throw<DomainException>(() => statement.SetBalances(0m, 46m));
        (statement.ClosingBalance, statement.Version).ShouldBe((45m, version + 1));   // refused: nothing changed
        statement.SetBalances(null, null);
        statement.ClosingBalance.ShouldBeNull();
    }

    [Fact]
    public void TheDifferenceIsWhatTheUnmatchedLinesOnBothSidesDoNotExplain()
    {
        BookLine Book(decimal amount) => new(1, 1, "JV-1", Day, "x", amount);
        var statement = Make();

        // Books hold 50 (not at the bank yet); the bank holds 45 (50 in, 5 fee not booked): the two sides explain each other.
        var explained = StatementViews.Balance(Day, 50m, 45m, [Book(50m)], [.. statement.Lines]);
        (explained.AdjustedBook, explained.AdjustedStatement, explained.Difference, explained.Reconciled).ShouldBe((95m, 95m, 0m, true));

        // Books hold 10 more than anything listed accounts for.
        var off = StatementViews.Balance(Day, 60m, 45m, [Book(50m)], [.. statement.Lines]);
        (off.Difference, off.Reconciled).ShouldBe((10m, false));
    }

    [Fact]
    public void ALineMatchedToSeveralLedgerLinesListsThemAllAndUndoClearsThemAll()
    {
        var statement = Make();

        statement.MatchMany(1, [10, 11, 12], "mona", DateTimeOffset.UnixEpoch);

        statement.Lines.First().MatchedLineIds.ShouldBe([10, 11, 12]);
        Should.Throw<DomainException>(() => statement.MatchMany(1, [13], null, DateTimeOffset.UnixEpoch));   // matched already
        Should.Throw<DomainException>(() => statement.MatchMany(2, [14, 14], null, DateTimeOffset.UnixEpoch));
        Should.Throw<DomainException>(() => statement.MatchMany(2, [], null, DateTimeOffset.UnixEpoch));

        statement.Unmatch(1);
        statement.Lines.First().MatchedLineIds.ShouldBeEmpty();
        statement.Lines.First().Extra.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("bank fee", RuleDirection.Out, -5, "Monthly BANK FEE", true)]
    [InlineData("bank fee", RuleDirection.In, -5, "Monthly BANK FEE", false)]
    [InlineData("bank fee", RuleDirection.Any, 5, "bank fee refund", true)]
    [InlineData("bank fee", RuleDirection.Any, -5, "Transfer", false)]
    public void ARuleFitsTheTextInAnyCaseAndTheDirectionOfTheLine(string contains, RuleDirection direction, int amount, string description, bool fits)
    {
        var rule = BankRule.Create("HQ", "CIB", contains, direction, "5101", null);
        var line = BankStatement.Create("HQ", "CIB", "f.csv", "h", [new StatementLineInput(Day, description, null, amount)], null, DateTimeOffset.UnixEpoch).Lines.Single();

        rule.Applies(line).ShouldBe(fits);
    }

    [Fact]
    public void ARuleNeedsTextAndAKnownDirection()
    {
        Should.Throw<DomainException>(() => BankRule.Create("HQ", "CIB", "  ", RuleDirection.Any, "5101", null));
        Should.Throw<DomainException>(() => BankRule.Create("HQ", "CIB", "fee", (RuleDirection)9, "5101", null));
        BankRule.Create("HQ", "CIB", " fee ", RuleDirection.Out, "5101", "  ").Contains.ShouldBe("fee");
    }
}
