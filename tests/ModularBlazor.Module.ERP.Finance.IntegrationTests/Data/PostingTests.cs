using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Posting and reversing as the handlers do it, on PostgreSQL. Each test uses a tenant of its own.</summary>
public sealed class PostingTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Day = new(2027, 3, 15);

    private async Task SeedAsync(string tenant)
    {
        await using var context = database.For(tenant);
        context.Add(Account.Create("HQ", "1101", "Cash", null, AccountType.Asset, false));
        context.Add(Account.Create("HQ", "4101", "Sales", null, AccountType.Revenue, false));
        context.Add(Account.Create("HQ", "5", "Expenses", null, AccountType.Expense, true));
        context.Add(FiscalYear.Create("HQ", "2027", new DateOnly(2027, 1, 1), 12));
        await context.SaveChangesAsync(Ct);
    }

    private async Task<int> DraftAsync(string tenant, decimal debit = 100.25m, decimal credit = 100.25m, string account = "4101")
    {
        await using var context = database.For(tenant);
        var entry = JournalEntry.Create("HQ", "EGP", Day, "Sale",
            [new LineInput("1101", "", debit, null), new LineInput(account, "", null, credit)], "mona");
        context.Add(entry);
        await context.SaveChangesAsync(Ct);
        return entry.Id;
    }

    private static Poster Poster(FinanceDbContext context, bool closer) => new(
        new EfRepository<Account>(context), new PostingPeriods(context), new DocumentNumbers(context),
        new Caller(closer), new NoEvents(), TimeProvider.System);

    private async Task<Result<EntryDto>> PostAsync(string tenant, int id, int version = 0, bool closer = false)
    {
        await using var context = database.For(tenant);
        var handler = new PostEntryHandler(new EfRepository<JournalEntry>(context), Poster(context, closer), new Transactions(context),
            new EfRepository<FiscalYear>(context));
        return await handler.Handle(new PostEntryCommand("HQ", id, version), Ct);
    }

    private async Task<JournalEntry> LoadAsync(string tenant, int id)
    {
        await using var context = database.For(tenant);
        return (await new EfRepository<JournalEntry>(context).FirstOrDefaultAsync(new JournalEntrySpec("HQ", id), Ct))!;
    }

    private async Task SetPeriodAsync(string tenant, PeriodStatus status)
    {
        await using var context = database.For(tenant);
        var year = await context.FiscalYears.SingleAsync(Ct);
        year.SetStatus(Day.Month, status, "test");
        await context.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task PostingNumbersTheEntryAndKeepsItsAmounts()
    {
        await SeedAsync("post");
        var id = await DraftAsync("post", 1234567.8901m, 1234567.8901m);

        var result = await PostAsync("post", id);

        result.Value.Number.ShouldBe("JV-2027-000001");
        var saved = await LoadAsync("post", id);
        saved.Status.ShouldBe(EntryStatus.Posted);
        saved.PostedBy.ShouldBe("mona");
        saved.Lines.Sum(l => l.Credit).ShouldBe(1234567.8901m);
    }

    [Theory]
    [InlineData("unbalanced", 100, 90, "4101")]
    [InlineData("group", 100, 100, "5")]
    [InlineData("unknown", 100, 100, "9999")]
    public async Task ARefusedPostingLeavesTheDraftAndUsesNoNumber(string tenant, int debit, int credit, string account)
    {
        await SeedAsync(tenant);
        var bad = await DraftAsync(tenant, debit, credit, account);

        (await PostAsync(tenant, bad)).IsSuccess.ShouldBeFalse();

        (await LoadAsync(tenant, bad)).Status.ShouldBe(EntryStatus.Draft);
        (await PostAsync(tenant, await DraftAsync(tenant))).Value.Number.ShouldBe("JV-2027-000001");
    }

    [Fact]
    public async Task ACompanyPostsOneOpeningDatedTheFirstDayOfItsFirstYear()
    {
        await SeedAsync("openings");
        async Task<int> OpeningAsync(DateOnly date)
        {
            await using var context = database.For("openings");
            var entry = JournalEntry.Create("HQ", "EGP", date, "",
                [new LineInput("1101", "", 10, null), new LineInput("4101", "", null, 10)], "mona", opening: true);
            context.Add(entry);
            await context.SaveChangesAsync(Ct);
            return entry.Id;
        }

        var late = await OpeningAsync(new DateOnly(2027, 2, 1));
        (await PostAsync("openings", late)).Errors.Single().ShouldContain("first day");
        await using (var context = database.For("openings"))
            await context.JournalEntries.Where(e => e.Id == late).ExecuteDeleteAsync(Ct);

        var first = await OpeningAsync(new DateOnly(2027, 1, 1));
        var second = await OpeningAsync(new DateOnly(2027, 1, 1));
        // Two drafts made at once: neither posts until one is removed.
        (await PostAsync("openings", first)).Errors.Single().ShouldContain("already has opening balances");
        await using (var context = database.For("openings"))
            await context.JournalEntries.Where(e => e.Id == second).ExecuteDeleteAsync(Ct);

        // The refusals used no number.
        (await PostAsync("openings", first)).Value.Number.ShouldBe("JV-2027-000001");
    }

    [Fact]
    public async Task APeriodsStatusDecidesWhoPosts()
    {
        await SeedAsync("periods");
        var id = await DraftAsync("periods");

        await SetPeriodAsync("periods", PeriodStatus.SoftClosed);
        (await PostAsync("periods", id)).Status.ShouldBe(ResultStatus.Forbidden);
        await SetPeriodAsync("periods", PeriodStatus.Closed);
        (await PostAsync("periods", id, closer: true)).Status.ShouldBe(ResultStatus.Conflict);
        await SetPeriodAsync("periods", PeriodStatus.SoftClosed);
        (await PostAsync("periods", id, closer: true)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ClosingAPeriodWaitsForAPostingInProgress()
    {
        await SeedAsync("lock");
        await using var posting = database.For("lock");
        await using var transaction = await posting.Database.BeginTransactionAsync(Ct);
        await new PostingPeriods(posting).LockAsync("HQ", Day, Ct);

        var closing = Task.Run(() => SetPeriodAsync("lock", PeriodStatus.Closed), Ct);
        await Task.Delay(700, Ct);
        closing.IsCompleted.ShouldBeFalse();

        await transaction.CommitAsync(Ct);
        await closing;
    }

    [Fact]
    public async Task AReversalIsPostedAndLinkedOnce()
    {
        await SeedAsync("reverse");
        var id = await DraftAsync("reverse");
        await PostAsync("reverse", id);

        async Task<Result<EntryDto>> ReverseAsync(int version)
        {
            await using var context = database.For("reverse");
            var handler = new ReverseEntryHandler(
                new EfRepository<JournalEntry>(context), Poster(context, false), new Transactions(context), new Caller(false));
            return await handler.Handle(new ReverseEntryCommand("HQ", id, version, Day, null), Ct);
        }

        var reversal = await ReverseAsync(1);

        reversal.Value.Number.ShouldBe("JV-2027-000002");
        reversal.Value.ReversesNumber.ShouldBe("JV-2027-000001");
        (await LoadAsync("reverse", id)).ReversedByNumber.ShouldBe("JV-2027-000002");
        (await ReverseAsync(1)).Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task AnAccountWithEntriesIsFound()
    {
        await SeedAsync("used");
        await DraftAsync("used");
        await using var context = database.For("used");
        var entries = new EfRepository<JournalEntry>(context);

        (await entries.AnyAsync(new EntriesOnAccountSpec("HQ", "4101"), Ct)).ShouldBeTrue();
        (await entries.AnyAsync(new EntriesOnAccountSpec("HQ", "5"), Ct)).ShouldBeFalse();
    }

    private sealed class Caller(bool closer) : IAccessScopes
    {
        public string? UserId => "mona";
        public Task<bool> HasPermissionAsync(string permission, CancellationToken ct = default) => Task.FromResult(closer);
        public Task<bool> HasPermissionAsync(string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) => Task.FromResult(closer);
        public Task<IReadOnlyList<string>> ScopesAsync(string permission, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyCollection<string>> PermissionsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<string>>([]);
        public Task<bool> UserHasPermissionAsync(string userId, string permission, IReadOnlyCollection<string>? resourceScopes = null, CancellationToken ct = default) => Task.FromResult(closer);
    }

    private sealed class NoEvents : IIntegrationEvents
    {
        public IntegrationEnvelope Publish(string type, object data, string subject, string? unitPath = null, string? orgId = null) => null!;
    }
}
