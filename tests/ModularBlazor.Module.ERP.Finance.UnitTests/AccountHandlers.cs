using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using NSubstitute.ExceptionExtensions;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public sealed class AccountHandlers
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly IRepository<Account> _accounts = Substitute.For<IRepository<Account>>();
    private readonly IRepository<CompanyCopy> _copies = Substitute.For<IRepository<CompanyCopy>>();
    private readonly ICompanyLookup _masterData = Substitute.For<ICompanyLookup>();
    private readonly IReadRepository<JournalEntry> _entries = Substitute.For<IReadRepository<JournalEntry>>();
    private readonly IReadRepository<Core.PostingAggregate.PostingRule> _rules = Substitute.For<IReadRepository<Core.PostingAggregate.PostingRule>>();
    private readonly IIntegrationEvents _events = Substitute.For<IIntegrationEvents>();

    public AccountHandlers()
    {
        _accounts.ListAsync(Arg.Any<ChartSpec>(), Arg.Any<CancellationToken>()).Returns([]);
        _masterData.FindAsync("HQ", Arg.Any<CancellationToken>()).Returns(new CompanyInfo("HQ", "Head", "الرئيسي", "EGP", true, 0));
        _copies.AddAsync(Arg.Any<CompanyCopy>(), Arg.Any<CancellationToken>()).Returns(c => c.Arg<CompanyCopy>());
    }

    private ValueTask<Result<int>> StarterAsync(string company) =>
        new AddStarterChartHandler(_accounts, new CompanyDirectory(_copies, _masterData), _events)
            .Handle(new AddStarterChartCommand(company, "services"), Ct);

    [Fact]
    public async Task AStarterChartKeepsACopyOfAnUnknownCompany()
    {
        var result = await StarterAsync("hq");

        result.Value.ShouldBe(StarterCharts.Find("services")!.Count);
        await _copies.Received().AddAsync(Arg.Is<CompanyCopy>(c => c.Code == "HQ"), Arg.Any<CancellationToken>());
        await _accounts.Received().AddRangeAsync(Arg.Any<IEnumerable<Account>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AStarterChartIsForAnEmptyOne()
    {
        _accounts.ListAsync(Arg.Any<ChartSpec>(), Arg.Any<CancellationToken>())
            .Returns([Account.Create("HQ", "1", "Assets", null, AccountType.Asset, true)]);

        (await StarterAsync("HQ")).Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task AnUnknownCompanyIsNotFound() => (await StarterAsync("NOPE")).Status.ShouldBe(ResultStatus.NotFound);

    [Fact]
    public async Task MasterDataAwayIsUnavailable()
    {
        _masterData.FindAsync("HQ", Arg.Any<CancellationToken>()).ThrowsAsync(new MasterDataUnavailableException("down"));

        (await StarterAsync("HQ")).Status.ShouldBe(ResultStatus.Unavailable);
    }

    [Fact]
    public async Task APreviewSavesNothing()
    {
        var handler = new ImportChartHandler(_accounts, new CompanyDirectory(_copies, _masterData), _events);
        var result = await handler.Handle(new ImportChartCommand("HQ", "Code,Name,Type\n1,Assets,Asset\n"u8.ToArray(), Preview: true), Ct);

        result.Value.Added.ShouldBe(1);
        result.Value.Saved.ShouldBeFalse();
        await _accounts.DidNotReceive().AddRangeAsync(Arg.Any<IEnumerable<Account>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AGroupWithAccountsIsNotRemoved()
    {
        _accounts.ListAsync(Arg.Any<ChartSpec>(), Arg.Any<CancellationToken>()).Returns(
        [
            Account.Create("HQ", "1", "Assets", null, AccountType.Asset, true),
            Account.Create("HQ", "11", "Cash", null, AccountType.Asset, false, "1")
        ]);

        var result = await new DeleteAccountHandler(_accounts, _entries, _rules, _events).Handle(new DeleteAccountCommand("HQ", "1", 0), Ct);

        result.Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task AnAccountWithEntriesIsNotRemoved()
    {
        _accounts.ListAsync(Arg.Any<ChartSpec>(), Arg.Any<CancellationToken>())
            .Returns([Account.Create("HQ", "1101", "Cash", null, AccountType.Asset, false)]);
        _entries.AnyAsync(Arg.Any<EntriesOnAccountSpec>(), Arg.Any<CancellationToken>()).Returns(true);

        var result = await new DeleteAccountHandler(_accounts, _entries, _rules, _events).Handle(new DeleteAccountCommand("HQ", "1101", 0), Ct);

        result.Status.ShouldBe(ResultStatus.Conflict);
        await _accounts.DidNotReceive().DeleteAsync(Arg.Any<Account>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AnOlderCompanyEventChangesNothing()
    {
        var copy = CompanyCopy.Create("HQ", "New", "جديد", "EGP", true, 3);
        copy.Apply("Old", "قديم", "EGP", true, 2);

        copy.NameEn.ShouldBe("New");
    }
}
