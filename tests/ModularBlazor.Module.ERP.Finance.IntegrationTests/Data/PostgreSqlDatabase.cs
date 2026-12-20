using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using Testcontainers.PostgreSql;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>
/// A real PostgreSQL in a container (Docker must be running), built by the module's PostgreSQL migrations, as a tenant's
/// database is. Posting, numbering and stock are tested here: SQLite has no decimal type and locks differently.
/// Use it as a class fixture; each <see cref="For"/> call is a new context, as a new request would get.
/// </summary>
public sealed class PostgreSqlDatabase : IAsyncLifetime
{
    private readonly PostgreSqlContainer _server = new PostgreSqlBuilder("postgres:17").Build();
    private DbContextOptions<FinanceDbContext> _options = null!;

    public async ValueTask InitializeAsync()
    {
        await _server.StartAsync();
        _options = TenantDbDesignTime.Builder<FinanceDbContext>(DatabaseProvider.PostgreSql)
            .UseNpgsql(_server.GetConnectionString())
            .Options;
        await using var context = For("acme");
        await context.Database.MigrateAsync();
    }

    public FinanceDbContext For(string tenantId) => new(_options, new TestTenant(tenantId));

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    private sealed class TestTenant(string id) : ITenantContext
    {
        public TenantInfo? Tenant { get; } = new TenantInfo(id, id, TenantStatus.Active, [], "", "");
        public string? ResolvedBy => "test";
    }
}
