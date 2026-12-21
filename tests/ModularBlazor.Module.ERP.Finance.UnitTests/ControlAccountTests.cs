using soft.square.net.WebApi.SharedKernel;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public sealed class ControlAccountTests
{
    private static Account Make(AccountType type) => Account.Create("HQ", "1401", "Stock", null, type, false);

    [Fact]
    public void StockIsAnAssetAndGoodsReceivedIsOwedSoEachTakesItsOwnType()
    {
        Make(AccountType.Asset).Update("Stock", null, false, true, null, AccountControl.Inventory);
        Make(AccountType.Liability).Update("Goods received", null, false, true, null, AccountControl.GoodsReceived);

        Should.Throw<DomainException>(() => Make(AccountType.Liability).Update("Stock", null, false, true, null, AccountControl.Inventory)).Message.ShouldContain("asset");
        Should.Throw<DomainException>(() => Make(AccountType.Asset).Update("Goods", null, false, true, null, AccountControl.GoodsReceived)).Message.ShouldContain("liability");
    }

    [Fact]
    public void AGroupIsNotAControlAccount() =>
        Should.Throw<DomainException>(() => Make(AccountType.Asset).Update("Stock", null, true, true, null, AccountControl.Inventory));
}
