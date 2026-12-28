using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Replay;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public sealed class ReplayKindsTests
{
    [Theory]
    [InlineData("sales-posted", "sales-posted")]
    [InlineData("  Journal-Posted ", "journal-posted")]
    [InlineData("erp-finance.purchase-posted.v1", "purchase-posted")]
    [InlineData("bank-account-changed", "bank-account-changed")]
    [InlineData("erp-finance.account-changed.v1", "account-changed")]
    public void AnEventIsNamedWithOrWithoutItsPrefixAndVersion(string given, string expected) => ReplayKinds.Normalize(given).ShouldBe(expected);

    [Theory]
    [InlineData("")]
    [InlineData("order-billed")]
    [InlineData("erp-finance.order-billed.v1")]
    public void AnEventThatCannotBeReplayedHasNoName(string given) => ReplayKinds.Normalize(given).ShouldBeNull();

    [Fact]
    public void NamingNothingSendsEverythingButInvoices()
    {
        // EInvoicing reads sales-posted and queues what it has not seen: sending invoices again is a choice made by name.
        ReplayKinds.Default.ShouldNotContain(ReplayKinds.Sales);
        ReplayKinds.Default.Count.ShouldBe(ReplayKinds.All.Count - 1);
    }

    [Fact]
    public void EveryReplayableEventIsOneTheModulePublishes()
    {
        string[] published =
        [
            FinanceEvents.AccountChanged, FinanceEvents.BankAccountChanged, FinanceEvents.SalesPosted, FinanceEvents.PurchasePosted, FinanceEvents.TreasuryPosted, FinanceEvents.JournalPosted, FinanceEvents.TaxPosted, FinanceEvents.BankReconciled
        ];
        ReplayKinds.All.Select(k => $"erp-finance.{k}.v1").ShouldBe(published, ignoreOrder: true);
    }

    [Fact]
    public void ReplayIsItsOwnPermissionAndIsNotGrantedWhileActingAsSomeoneElse()
    {
        FinancePermissions.Replay.ShouldBe("erp-finance.replay");
        var permission = FinancePermissions.All.Single(p => p.Name == FinancePermissions.Replay);
        permission.BlockedWhileActing.ShouldBeTrue();
        FinancePermissions.All.Select(p => p.Name).Distinct().Count().ShouldBe(FinancePermissions.All.Count);
    }
}
