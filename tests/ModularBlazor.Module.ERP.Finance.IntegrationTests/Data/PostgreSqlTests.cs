using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>The mappings and specifications on PostgreSQL. Each test uses a tenant of its own.</summary>
public sealed class PostgreSqlTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Account NewAccount(string company, string code) => Account.Create(company, code, code, "حساب", AccountType.Asset, false);

    private async Task AddAsync(string tenant, params Account[] accounts)
    {
        await using var context = database.For(tenant);
        await new EfRepository<Account>(context).AddRangeAsync(accounts, Ct);
    }

    [Fact]
    public async Task TheMigrationsBuildTheDatabaseTheModelDescribes()
    {
        await using var context = database.For("acme");

        (await context.Database.GetPendingMigrationsAsync(Ct)).ShouldBeEmpty();
        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task ACodeIsUniqueInItsCompanyOnly()
    {
        await AddAsync("codes", NewAccount("A", "1"), NewAccount("B", "1"));
        await AddAsync("other-codes", NewAccount("A", "1"));

        await Should.ThrowAsync<DbUpdateException>(() => AddAsync("codes", NewAccount("A", "1")));
    }

    [Fact]
    public async Task AChartIsOneCompanysAccountsByCode()
    {
        await AddAsync("chart", NewAccount("A", "2"), NewAccount("A", "1"), NewAccount("B", "3"));

        await using var context = database.For("chart");
        var chart = await new EfRepository<Account>(context).ListAsync(new ChartSpec("A"), Ct);

        chart.Select(a => a.Code).ShouldBe(["1", "2"]);
        chart[0].NameAr.ShouldBe("حساب");
    }
}
