using Ardalis.Result;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Currencies;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Foreign-currency lines and the rates they use, as the handlers do it, on PostgreSQL.</summary>
public sealed class ForeignCurrencyTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Day = new(2027, 3, 15);

    private async Task SeedAsync(string tenant)
    {
        await using var context = database.For(tenant);
        context.Add(CompanyCopy.Create("HQ", "Nile Press", "دار النيل", "EGP", true, 1));
        context.Add(CurrencyCopy.Create("USD", "US dollar", "دولار", 2, true, 1));
        context.Add(CurrencyCopy.Create("JOD", "Dinar", "دينار", 3, true, 1));
        context.Add(CurrencyCopy.Create("OLD", "Old money", "قديم", 2, false, 1));
        context.Add(RateCopy.Create("USD", "EGP", new DateOnly(2027, 3, 10), 48m, false, 1));
        context.Add(RateCopy.Create("USD", "EGP", new DateOnly(2027, 3, 14), 49m, false, 1));
        context.Add(RateCopy.Create("USD", "EGP", new DateOnly(2027, 3, 15), 50m, true, 1)); // removed: does not count
        context.Add(RateCopy.Create("EGP", "JOD", new DateOnly(2027, 3, 12), 0.02m, false, 1));
        await context.SaveChangesAsync(Ct);
    }

    private sealed class NoMasterData : ICompanyLookup
    {
        public Task<CompanyInfo?> FindAsync(string code, CancellationToken ct) => Task.FromResult<CompanyInfo?>(null);
    }

    private sealed class Caller : IAccessScopes
    {
        public string? UserId => "mona";
        public Task<bool> HasPermissionAsync(string permission, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> HasPermissionAsync(string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) => Task.FromResult(true);
        public Task<IReadOnlyList<string>> ScopesAsync(string permission, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyCollection<string>> PermissionsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<string>>([]);
        public Task<bool> UserHasPermissionAsync(string userId, string permission, IReadOnlyCollection<string>? resourceScopes = null, CancellationToken ct = default) => Task.FromResult(true);
    }

    private async Task<Result<EntryDto>> CreateAsync(string tenant, params LineInput[] lines)
    {
        await using var context = database.For(tenant);
        var directory = new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoMasterData());
        return await new CreateEntryHandler(new EfRepository<JournalEntry>(context), directory, new Caller(), new EfRepository<FiscalYear>(context),
            new EfRepository<CurrencyCopy>(context)).Handle(new CreateEntryCommand("HQ", Day, "Dollars", lines), Ct);
    }

    private static LineInput Foreign(string currency, decimal amount, decimal rate, bool debit = true) =>
        new("1201", "", debit ? ForeignMoney.ToBase(amount, rate) : null, debit ? null : ForeignMoney.ToBase(amount, rate), null, null, currency, amount, rate);

    [Fact]
    public async Task AForeignLineIsSavedAndReadBackWithItsRate()
    {
        await SeedAsync("fx1");

        var created = await CreateAsync("fx1", Foreign("USD", 100m, 49m), new LineInput("4101", "", null, 4900m));

        created.IsSuccess.ShouldBeTrue();
        var line = created.Value.Lines[0];
        (line.ForeignCurrency, line.ForeignAmount, line.Rate, line.Debit).ShouldBe(("USD", 100m, 49m, 4900m));
        await using var context = database.For("fx1");
        var stored = await new EfRepository<JournalEntry>(context).FirstOrDefaultAsync(new JournalEntrySpec("HQ", created.Value.Id), Ct);
        stored!.Lines[0].Rate.ShouldBe(49m);
    }

    [Theory]
    [InlineData("JPY", "does not know")]
    [InlineData("OLD", "not active")]
    [InlineData("EGP", "company's currency")]
    public async Task ACurrencyFinanceDoesNotKnowIsNotActiveOrIsTheCompanysOwnIsRefused(string currency, string why)
    {
        await SeedAsync("fx2" + currency);

        var created = await CreateAsync("fx2" + currency, Foreign(currency, 10m, 1m), new LineInput("4101", "", null, 10m));

        created.Status.ShouldBe(ResultStatus.Conflict);
        created.Errors.Single().ShouldContain(why);
    }

    [Fact]
    public async Task AnAmountWithMoreDecimalsThanTheCurrencyHasIsRefused()
    {
        await SeedAsync("fx3");

        var created = await CreateAsync("fx3", Foreign("USD", 10.005m, 48m), new LineInput("4101", "", null, 480.24m));

        created.Status.ShouldBe(ResultStatus.Conflict);
        created.Errors.Single().ShouldContain("2 decimal");
        (await CreateAsync("fx3", Foreign("JOD", 10.005m, 2m), new LineInput("4101", "", null, 20.01m))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task TheRateOfTheDayIsTheNewestOneOnOrBeforeItAndARemovedDayIsSkipped()
    {
        await SeedAsync("fx4");
        await using var context = database.For("fx4");
        var rates = new EfRepository<RateCopy>(context);

        (await GetRateHandler.ResolveAsync(rates, "USD", "EGP", Day, Ct))!.ShouldBe(new RateDto("USD", "EGP", Day, 49m, new DateOnly(2027, 3, 14), false));
        (await GetRateHandler.ResolveAsync(rates, "USD", "EGP", new DateOnly(2027, 3, 11), Ct))!.Rate.ShouldBe(48m);
        (await GetRateHandler.ResolveAsync(rates, "USD", "EGP", new DateOnly(2027, 3, 9), Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task ARateEnteredTheOtherWayRoundIsInvertedToSixDecimals()
    {
        await SeedAsync("fx5");
        await using var context = database.For("fx5");

        var rate = await GetRateHandler.ResolveAsync(new EfRepository<RateCopy>(context), "JOD", "EGP", Day, Ct);

        (rate!.Rate, rate.Inverted, rate.RateDate).ShouldBe((50m, true, new DateOnly(2027, 3, 12)));
    }
}
