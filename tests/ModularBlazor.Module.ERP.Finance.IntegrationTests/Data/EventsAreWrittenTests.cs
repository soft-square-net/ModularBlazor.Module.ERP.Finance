using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Banking;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;
using ModularBlazor.Module.ERP.Finance.UseCases.Periods;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>
/// With the platform's real integration events: the repositories save on add and update, and the outbox row is written by that save, so a handler must publish BEFORE it saves.
/// A handler that publishes after its save leaves the event unwritten (nothing saves again), and no other module ever hears of it. The other tests use a recording fake and cannot see this.
/// </summary>
public sealed class EventsAreWrittenTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class NoCompanies : ICompanyLookup
    {
        public Task<CompanyInfo?> FindAsync(string code, CancellationToken ct) => Task.FromResult<CompanyInfo?>(null);
    }

    private sealed class Access : IAccessScopes
    {
        public string? UserId => "mona";
        public Task<bool> HasPermissionAsync(string permission, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> HasPermissionAsync(string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) => Task.FromResult(true);
        public Task<IReadOnlyList<string>> ScopesAsync(string permission, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyCollection<string>> PermissionsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<string>>([]);
        public Task<bool> UserHasPermissionAsync(string userId, string permission, IReadOnlyCollection<string>? resourceScopes = null, CancellationToken ct = default) => Task.FromResult(true);
    }

    private static IntegrationEvents<FinanceDbContext> RealEvents(FinanceDbContext context) =>
        new(context, new IntegrationEventContext(), new IntegrationEventsSettings<FinanceDbContext>(new IntegrationEventsOptions { Source = "erp-finance" }));

    private async Task<List<string>> WrittenAsync(FinanceDbContext context)
    {
        context.ChangeTracker.Clear(); // what the handlers saved, and nothing more: no SaveChanges of the test's own
        return await context.Set<OutboxMessage>().Select(m => m.Type).ToListAsync(Ct);
    }

    [Fact]
    public async Task AccountChangesWriteTheirEventsToTheOutbox()
    {
        await using var context = database.For("outbox-accounts");
        context.Add(CompanyCopy.Create("HQ", "Nile Press", "دار النيل", "EGP", true, 1));
        await context.SaveChangesAsync(Ct);
        var events = RealEvents(context);
        var accounts = new EfRepository<Account>(context);
        var companies = new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoCompanies());

        var created = (await new CreateAccountHandler(accounts, companies, events)
            .Handle(new CreateAccountCommand("HQ", "1101", "Cash", null, AccountType.Asset, null, false), Ct)).Value;
        context.ChangeTracker.Clear(); // a request ends here: an event left unsaved must not ride on the next handler's save
        await new UpdateAccountHandler(accounts, new EfRepository<JournalEntry>(context), events)
            .Handle(new UpdateAccountCommand("HQ", "1101", created.Version, "Cash box", null, null, false, true), Ct);

        (await WrittenAsync(context)).Count(t => t == FinanceEvents.AccountChanged).ShouldBe(2);
    }

    [Fact]
    public async Task BankAccountChangesWriteTheirEventsToTheOutbox()
    {
        await using var context = database.For("outbox-banks");
        context.Add(CompanyCopy.Create("HQ", "Nile Press", "دار النيل", "EGP", true, 1));
        context.Add(Account.Create("HQ", "1101", "Bank", null, AccountType.Asset, false));
        context.Add(Account.Create("HQ", "1102", "Bank 2", null, AccountType.Asset, false));
        await context.SaveChangesAsync(Ct);
        var events = RealEvents(context);
        var banks = new EfRepository<BankAccount>(context);
        var companies = new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoCompanies());

        var created = (await new CreateBankAccountHandler(banks, banks, new EfRepository<Account>(context), companies, events)
            .Handle(new CreateBankAccountCommand("HQ", "CIB", "CIB", null, BankAccountKind.Bank, "1101", "EG1"), Ct)).Value;
        context.ChangeTracker.Clear(); // each handler is its own request
        (await WrittenAsync(context)).Count(t => t == FinanceEvents.BankAccountChanged).ShouldBe(1);

        await new UpdateBankAccountHandler(banks, banks, new EfRepository<Account>(context), new EfRepository<TreasuryDocument>(context), events)
            .Handle(new UpdateBankAccountCommand("HQ", "CIB", created.Version, "CIB main", null, BankAccountKind.Bank, "1102", "EG1", false), Ct);

        (await WrittenAsync(context)).Count(t => t == FinanceEvents.BankAccountChanged).ShouldBe(2);
    }

    [Fact]
    public async Task CreatingAYearAndSoftClosingAPeriodWriteTheirEventsToTheOutbox()
    {
        await using var context = database.For("outbox-periods");
        context.Add(CompanyCopy.Create("HQ", "Nile Press", "دار النيل", "EGP", true, 1));
        await context.SaveChangesAsync(Ct);
        var events = RealEvents(context);
        var years = new EfRepository<FiscalYear>(context);
        var companies = new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoCompanies());

        var year = (await new CreateFiscalYearHandler(years, companies, events)
            .Handle(new CreateFiscalYearCommand("HQ", "2027", new DateOnly(2027, 1, 1), 12), Ct)).Value;
        context.ChangeTracker.Clear(); // see above: each handler is its own request
        var checks = new CloseChecks(new EfRepository<FiscalYear>(context), new EfRepository<JournalEntry>(context),
            new EfRepository<PostingRecord>(context), new EfRepository<Account>(context), new LedgerData(context),
            new Subledgers(new SubledgerData(context)), new EfRepository<PurchaseDocument>(context), new NoStock());
        await new SetPeriodStatusHandler(years, events, checks, new Transactions(context), new PostingPeriods(context))
            .Handle(new SetPeriodStatusCommand("HQ", "2027", 1, year.Version, PeriodStatus.SoftClosed, "month end"), Ct);

        (await WrittenAsync(context)).Count(t => t == FinanceEvents.PeriodChanged).ShouldBe(13); // 12 periods, then the one changed
    }

    [Fact]
    public async Task PostingAnEntryInsideTheTransactionWritesItsEventToTheOutbox()
    {
        await using var context = database.For("outbox-journal");
        context.Add(Account.Create("HQ", "1101", "Cash", null, AccountType.Asset, false));
        context.Add(Account.Create("HQ", "4101", "Sales", null, AccountType.Revenue, false));
        context.Add(FiscalYear.Create("HQ", "2027", new DateOnly(2027, 1, 1), 12));
        var entry = JournalEntry.Create("HQ", "EGP", new DateOnly(2027, 3, 15), "Sale",
            [new LineInput("1101", "", 100m, null), new LineInput("4101", "", null, 100m)], "mona");
        context.Add(entry);
        await context.SaveChangesAsync(Ct);
        var poster = new Poster(new EfRepository<Account>(context), new PostingPeriods(context), new DocumentNumbers(context),
            new Access(), RealEvents(context), TimeProvider.System);

        await new PostEntryHandler(new EfRepository<JournalEntry>(context), poster, new Transactions(context), new EfRepository<FiscalYear>(context))
            .Handle(new PostEntryCommand("HQ", entry.Id, entry.Version), Ct);

        (await WrittenAsync(context)).Count(t => t == FinanceEvents.JournalPosted).ShouldBe(1);
    }
}
