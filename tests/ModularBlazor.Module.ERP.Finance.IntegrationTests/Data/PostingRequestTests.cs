using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;
using ModularBlazor.Module.ERP.Finance.UseCases.Posting;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>
/// Requests from other modules on PostgreSQL, delivered as the platform does it: one transaction around the handler,
/// which the platform saves and commits. Each test uses a tenant of its own.
/// </summary>
public sealed class PostingRequestTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task SeedAsync(string tenant, bool rules = true)
    {
        await using var context = database.For(tenant);
        context.Add(CompanyCopy.Create("HQ", "Head", "الرئيسي", "EGP", true, 0));
        context.Add(Account.Create("HQ", "1106", "Stock", null, AccountType.Asset, false));
        context.Add(Account.Create("HQ", "2104", "Goods received", null, AccountType.Liability, false));
        context.Add(FiscalYear.Create("HQ", "2027", new DateOnly(2027, 1, 1), 12));
        if (rules) AddRules(context);
        await context.SaveChangesAsync(Ct);
    }

    private static void AddRules(FinanceDbContext context)
    {
        context.Add(PostingRule.Create("HQ", "goods-received", "stock", EntrySide.Debit, "1106"));
        context.Add(PostingRule.Create("HQ", "goods-received", "goods-received", EntrySide.Credit, "2104"));
    }

    private static PostingRequested Request(int version = 1, decimal amount = 250, string id = "GR-1", string currency = "EGP") =>
        new(new DocumentRef("erp-inventory", "goods-received", id, version), "HQ", new DateOnly(2027, 3, 15), currency,
            [new PostingLine("stock", amount, "CC-1"), new PostingLine("goods-received", amount)]);

    private static RequestProcessor Processor(FinanceDbContext context, Events events) => new(
        new EfRepository<CompanyCopy>(context), new EfRepository<PostingRule>(context), new EfRepository<PostingRecord>(context),
        new PostingStore(context),
        new Poster(new EfRepository<Account>(context), new PostingPeriods(context), new DocumentNumbers(context),
            new Nobody(), events, TimeProvider.System),
        events, TimeProvider.System);

    private async Task<Events> DeliverAsync(string tenant, PostingRequested request)
    {
        var events = new Events();
        await using var context = database.For(tenant);
        await using var transaction = await context.Database.BeginTransactionAsync(Ct);
        var envelope = new IntegrationEnvelope(Guid.NewGuid(), "erp-inventory.posting-requested.v1", tenant, "goods-received:GR-1",
            DateTimeOffset.UnixEpoch, "test", "erp-inventory", JsonSerializer.SerializeToElement(request, IntegrationEnvelope.JsonOptions));
        await new PostingRequestedHandler(Processor(context, events)).HandleAsync(envelope, Ct);
        await context.SaveChangesAsync(Ct);
        await transaction.CommitAsync(Ct);
        return events;
    }

    private async Task<(List<JournalEntry> Entries, List<PostingRecord> Records)> ReadAsync(string tenant)
    {
        await using var context = database.For(tenant);
        return (await context.JournalEntries.ToListAsync(Ct), await context.PostingRecords.ToListAsync(Ct));
    }

    [Fact]
    public async Task ARequestIsBookedByTheRulesAndOnlyOnce()
    {
        await SeedAsync("request");

        var first = await DeliverAsync("request", Request());
        var again = await DeliverAsync("request", Request());

        first.Of(FinanceEvents.EntryPosted).ShouldBeOfType<EntryPosted>().EntryNumber.ShouldBe("JV-2027-000001");
        again.Of(FinanceEvents.EntryPosted).ShouldBeOfType<EntryPosted>().EntryNumber.ShouldBe("JV-2027-000001");
        var (entries, records) = await ReadAsync("request");
        var entry = entries.Single();
        entry.PostedBy.ShouldBe("erp-inventory");
        entry.Lines.OrderBy(l => l.LineNumber).Select(l => (l.AccountCode, l.Debit, l.Credit, l.CostCentre))
            .ShouldBe([("1106", 250, 0, "CC-1"), ("2104", 0, 250, null)]);
        records.Single().Status.ShouldBe(RequestStatus.Posted);
    }

    [Fact]
    public async Task ANegativeAmountTakesTheOtherSide()
    {
        await SeedAsync("negative");

        await DeliverAsync("negative", Request(amount: -40));

        var lines = (await ReadAsync("negative")).Entries.Single().Lines.OrderBy(l => l.LineNumber).ToList();
        lines[0].Credit.ShouldBe(40);
        lines[1].Debit.ShouldBe(40);
    }

    [Fact]
    public async Task ALaterVersionOfABookedDocumentIsRefusedAndAnOlderOneIgnored()
    {
        await SeedAsync("versions");
        await DeliverAsync("versions", Request(version: 2));

        var later = await DeliverAsync("versions", Request(version: 3));
        var older = await DeliverAsync("versions", Request(version: 1));

        later.Of(FinanceEvents.PostingRejected).ShouldBeOfType<PostingRejected>().Code.ShouldBe("already-posted");
        older.Published.ShouldBeEmpty();
        (await ReadAsync("versions")).Entries.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ARejectionIsAnsweredRecordedAndCanBeRetried()
    {
        await SeedAsync("rejected", rules: false);

        var answer = await DeliverAsync("rejected", Request());

        answer.Of(FinanceEvents.PostingRejected).ShouldBeOfType<PostingRejected>().Code.ShouldBe("missing-rule");
        var (entries, records) = await ReadAsync("rejected");
        entries.ShouldBeEmpty();

        await using (var context = database.For("rejected"))
        {
            AddRules(context);
            await context.SaveChangesAsync(Ct);
        }

        var events = new Events();
        await using var retry = database.For("rejected");
        var handler = new RetryRequestHandler(new EfRepository<PostingRecord>(retry), Processor(retry, events), new Transactions(retry));
        var result = await handler.Handle(new RetryRequestCommand("HQ", records.Single().Id), Ct);

        result.Value.Status.ShouldBe(RequestStatus.Posted);
        result.Value.EntryNumber.ShouldBe("JV-2027-000001");
        events.Of(FinanceEvents.EntryPosted).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("currency", "USD", "currency-not-supported")]
    public async Task ACurrencyOtherThanTheCompanysIsRefused(string tenant, string currency, string code)
    {
        await SeedAsync(tenant);

        var answer = await DeliverAsync(tenant, Request(currency: currency));

        answer.Of(FinanceEvents.PostingRejected).ShouldBeOfType<PostingRejected>().Code.ShouldBe(code);
    }

    private sealed class Events : IIntegrationEvents
    {
        public List<(string Type, object Data)> Published { get; } = [];

        public object? Of(string type) => Published.SingleOrDefault(e => e.Type == type).Data;

        public IntegrationEnvelope Publish(string type, object data, string subject, string? unitPath = null, string? orgId = null)
        {
            Published.Add((type, data));
            return null!;
        }
    }

    /// <summary>A handler has no caller: no user and no permission.</summary>
    private sealed class Nobody : IAccessScopes
    {
        public string? UserId => null;
        public Task<bool> HasPermissionAsync(string permission, CancellationToken ct = default) => Task.FromResult(false);
        public Task<bool> HasPermissionAsync(string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) => Task.FromResult(false);
        public Task<IReadOnlyList<string>> ScopesAsync(string permission, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyCollection<string>> PermissionsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<string>>([]);
        public Task<bool> UserHasPermissionAsync(string userId, string permission, IReadOnlyCollection<string>? resourceScopes = null, CancellationToken ct = default) => Task.FromResult(false);
    }
}
