using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Years, their periods and the document numbers on PostgreSQL. Each test uses a tenant of its own.</summary>
public sealed class FiscalYearDataTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Day = new(2027, 3, 15);

    private async Task AddYearAsync(string tenant)
    {
        await using var context = database.For(tenant);
        await new EfRepository<FiscalYear>(context).AddAsync(FiscalYear.Create("HQ", "2027", new DateOnly(2027, 1, 1), 12), Ct);
    }

    private async Task<string> NumberAsync(string tenant, bool commit = true)
    {
        await using var context = database.For(tenant);
        await using var transaction = await context.Database.BeginTransactionAsync(Ct);
        var number = await new DocumentNumbers(context).NextAsync("HQ", DocumentTypes.Journal, Day, Ct);
        if (commit) await transaction.CommitAsync(Ct);
        return number;
    }

    private async Task<List<FiscalYear>> YearsAsync(FinanceDbContext context) =>
        await new EfRepository<FiscalYear>(context).ListAsync(new FiscalYearsSpec("HQ"), Ct);

    [Fact]
    public async Task AYearIsSavedWithItsPeriodsAndNumbering()
    {
        await AddYearAsync("saved");
        await using (var context = database.For("saved"))
        {
            var year = (await YearsAsync(context)).Single();
            year.SetStatus(2, PeriodStatus.Closed, null);
            await context.SaveChangesAsync(Ct);
        }

        await using var again = database.For("saved");
        var saved = (await YearsAsync(again)).Single();
        saved.Periods.Count.ShouldBe(12);
        saved.Periods.Single(p => p.Number == 2).Status.ShouldBe(PeriodStatus.Closed);
        saved.Numbering.Count.ShouldBe(DocumentTypes.DefaultPrefixes.Count);
        saved.Numbering.ShouldAllBe(c => c.TenantId == "saved");
    }

    [Fact]
    public async Task NumbersTakenAtOnceHaveNoGapsOrRepeats()
    {
        await AddYearAsync("numbers");
        await AddYearAsync("other-numbers");

        var taken = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => NumberAsync("numbers"), Ct)));

        taken.Order().ShouldBe(Enumerable.Range(1, 20).Select(n => $"JV-2027-{n:000000}"));
        (await NumberAsync("other-numbers")).ShouldBe("JV-2027-000001");
    }

    [Fact]
    public async Task ARolledBackDocumentGivesItsNumberBack()
    {
        await AddYearAsync("rollback");

        (await NumberAsync("rollback", commit: false)).ShouldBe("JV-2027-000001");
        (await NumberAsync("rollback")).ShouldBe("JV-2027-000001");
    }

    [Fact]
    public async Task ANumberNeedsATransaction()
    {
        await AddYearAsync("bare");
        await using var context = database.For("bare");

        await Should.ThrowAsync<InvalidOperationException>(() => new DocumentNumbers(context).NextAsync("HQ", DocumentTypes.Journal, Day, Ct));
    }

    [Fact]
    public async Task RemovingAYearRemovesItsPeriodsAndNumbering()
    {
        await AddYearAsync("removed");
        await using var context = database.For("removed");

        await new EfRepository<FiscalYear>(context).DeleteAsync((await YearsAsync(context)).Single(), Ct);

        (await context.Set<NumberCounter>().CountAsync(Ct)).ShouldBe(0);
    }
}
