using soft.square.net.WebApi.SharedKernel;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public sealed class TreasuryDocumentTests
{
    private static readonly DateOnly Day = new(2027, 3, 15);
    private static readonly PartySnapshot Customer = new("C001", "Acme", "أكمي", "123-456-789");

    private static TreasuryDocument Receipt(decimal amount, WithholdingInput? withholding = null, params AllocationInput[] parts) =>
        TreasuryDocument.Create(TreasuryKind.Receipt, "HQ", "EGP", Customer, "CIB", Day, amount, withholding, parts, null, null, "mona");

    private static TreasuryDocument Payment(decimal amount) =>
        TreasuryDocument.Create(TreasuryKind.Payment, "HQ", "EGP", Customer, "CIB", Day, amount, null, [], null, null, "mona");

    [Fact]
    public void WithholdingIsRoundedAndCountsTowardsWhatIsSettled()
    {
        // 5% of 100.10 = 5.005 -> 5.01 (half away from zero)
        var document = Receipt(95m, new WithholdingInput("WHT5", 5m, 100.10m));

        (document.WithholdingAmount, document.Settled, document.Advance).ShouldBe((5.01m, 100.01m, 100.01m));
    }

    [Fact]
    public void WhatNoDocumentTakesIsAnAdvance()
    {
        var document = Receipt(500m, null, new AllocationInput(5, "INV-1", 120m), new AllocationInput(6, "INV-2", 80m));

        (document.Allocated, document.Advance).ShouldBe((200m, 300m));
    }

    [Fact]
    public void ADocumentCannotSettleMoreThanTheDocumentDoes()
    {
        Should.Throw<DomainException>(() => Receipt(100m, null, new AllocationInput(5, "INV-1", 100.01m))).Message.ShouldContain("more than");
    }

    [Fact]
    public void ADocumentIsListedOnce() =>
        Should.Throw<DomainException>(() => Receipt(100m, null, new AllocationInput(5, "INV-1", 10m), new AllocationInput(5, "INV-1", 10m)))
            .Message.ShouldContain("listed twice");

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10.001)]
    public void TheAmountIsAboveZeroWithTwoDecimals(double amount) =>
        Should.Throw<DomainException>(() => Receipt((decimal)amount));

    [Fact]
    public void AReceiptMayBeApprovedByItsWriterButAPaymentMayNot()
    {
        var receipt = Receipt(10m);
        var payment = Payment(10m);

        receipt.Approve("mona", DateTimeOffset.UtcNow);
        receipt.Status.ShouldBe(TreasuryStatus.Approved);
        Should.Throw<DomainException>(() => payment.Approve("mona", DateTimeOffset.UtcNow));
        payment.Approve("sara", DateTimeOffset.UtcNow);
        payment.Status.ShouldBe(TreasuryStatus.Approved);
    }

    [Fact]
    public void APostedDocumentCannotBeChanged()
    {
        var document = Receipt(10m);
        document.Approve("mona", DateTimeOffset.UtcNow);
        document.Post("RCT-2027-000001", "JV-2027-000001", "sara", DateTimeOffset.UtcNow);

        Should.Throw<DomainException>(() => document.Update(Customer, "CIB", Day, 20m, null, [], null, null));
        Should.Throw<DomainException>(document.ReturnToDraft);
    }

    [Fact]
    public void ACashBoxHasNoAccountNumber()
    {
        var box = BankAccount.Create("HQ", "box", "Cash box", null, BankAccountKind.Cash, "1102", "123");

        box.AccountNumber.ShouldBeNull();
        box.Code.ShouldBe("BOX");
    }
}
