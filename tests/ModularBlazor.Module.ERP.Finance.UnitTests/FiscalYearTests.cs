using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.SharedKernel;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Periods;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public sealed class FiscalYearTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FiscalYear Year(string code = "2027", int startYear = 2026, int months = 12) =>
        FiscalYear.Create("HQ", code, new DateOnly(startYear, 7, 1), months);

    [Fact]
    public void AYearIsCutIntoMonths()
    {
        var year = Year();

        year.Periods.Count.ShouldBe(12);
        year.EndDate.ShouldBe(new DateOnly(2027, 6, 30));
        year.Periods[7].EndDate.ShouldBe(new DateOnly(2027, 2, 28));
        year.PeriodOf(new DateOnly(2026, 8, 31))!.Number.ShouldBe(2);
        year.PeriodOf(new DateOnly(2027, 7, 1)).ShouldBeNull();
        year.Numbering.Single(c => c.DocumentType == DocumentTypes.Journal).Prefix.ShouldBe("JV");
    }

    [Theory]
    [InlineData("", 1, 12)]
    [InlineData("20/27", 1, 12)]
    [InlineData("2027", 2, 12)]
    [InlineData("2027", 1, 0)]
    [InlineData("2027", 1, 19)]
    public void AWrongYearIsRefused(string code, int day, int months) =>
        Should.Throw<DomainException>(() => FiscalYear.Create("HQ", code, new DateOnly(2027, 1, day), months));

    [Fact]
    public void ReopeningAClosedPeriodNeedsAReason()
    {
        var year = Year();
        year.SetStatus(1, PeriodStatus.Closed, null);

        Should.Throw<DomainException>(() => year.SetStatus(1, PeriodStatus.Open, " "));
        year.SetStatus(1, PeriodStatus.Open, "late invoice").ReopenReason.ShouldBe("late invoice");
        year.Version.ShouldBe(2);
    }

    [Fact]
    public void ANewYearKeepsThePrefixOfTheOneBefore()
    {
        var first = Year();
        first.SetPrefix(DocumentTypes.Journal, "qd");

        var next = FiscalYear.Create("HQ", "2028", new DateOnly(2027, 7, 1), 12, first);

        next.Numbering.Single(c => c.DocumentType == DocumentTypes.Journal).Prefix.ShouldBe("QD");
        NumberCounter.Format("QD", "2028", 7).ShouldBe("QD-2028-000007");
    }

    [Fact]
    public async Task YearsOfACompanyDoNotOverlap()
    {
        var years = Substitute.For<IRepository<FiscalYear>>();
        years.ListAsync(Arg.Any<FiscalYearsSpec>(), Arg.Any<CancellationToken>()).Returns([Year()]);
        var copies = Substitute.For<IRepository<Core.CompanyAggregate.CompanyCopy>>();
        copies.FirstOrDefaultAsync(Arg.Any<Core.CompanyAggregate.CompanyByCodeSpec>(), Arg.Any<CancellationToken>())
            .Returns(Core.CompanyAggregate.CompanyCopy.Create("HQ", "Head", "الرئيسي", "EGP", true, 0));
        var handler = new CreateFiscalYearHandler(
            years, new UseCases.Accounts.CompanyDirectory(copies, Substitute.For<UseCases.ICompanyLookup>()), Substitute.For<IIntegrationEvents>());

        var result = await handler.Handle(new CreateFiscalYearCommand("HQ", "2028", new DateOnly(2027, 6, 1), 12), Ct);

        result.Status.ShouldBe(ResultStatus.Conflict);
        await years.DidNotReceive().AddAsync(Arg.Any<FiscalYear>(), Arg.Any<CancellationToken>());
    }
}
