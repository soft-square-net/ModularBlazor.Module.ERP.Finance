using System.Reflection;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data;

/// <summary>
/// The module's tenant data: schema "erp_finance" in each tenant's database (table prefix on engines without schemas).
/// The platform's <see cref="TenantDbContext"/> adds the tenant filter on every <c>ITenantOwned</c> entity, stamps the
/// tenant on save and dispatches domain events. The entity mappings are the <c>IEntityTypeConfiguration</c> classes in
/// <c>Data/Config</c>; the migrations, one set per engine, are in <c>Data/Migrations/&lt;Provider&gt;</c>.
/// <para><see cref="UsesIntegrationEvents"/> maps the platform's integration outbox and inbox (tables
/// <c>integration_outbox</c> and <c>integration_inbox</c> in this schema; migration <c>IntegrationEvents</c>). A module
/// that neither publishes nor subscribes removes the override, that migration and <c>AddIntegrationEvents</c>.</para>
/// </summary>
public sealed class FinanceDbContext(DbContextOptions<FinanceDbContext> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    protected override string Schema => "erp_finance";

    protected override bool UsesIntegrationEvents => true;

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<CompanyCopy> Companies => Set<CompanyCopy>();
    public DbSet<CurrencyCopy> Currencies => Set<CurrencyCopy>();
    public DbSet<RateCopy> Rates => Set<RateCopy>();
    public DbSet<FiscalYear> FiscalYears => Set<FiscalYear>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<PostingRule> PostingRules => Set<PostingRule>();
    public DbSet<PostingRecord> PostingRecords => Set<PostingRecord>();
    public DbSet<SalesDocument> SalesDocuments => Set<SalesDocument>();
    public DbSet<PurchaseDocument> PurchaseDocuments => Set<PurchaseDocument>();
    public DbSet<OrderCopy> PurchaseOrders => Set<OrderCopy>();
    public DbSet<SalesOrderCopy> SalesOrders => Set<SalesOrderCopy>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<TreasuryDocument> TreasuryDocuments => Set<TreasuryDocument>();
    public DbSet<BankRule> BankRules => Set<BankRule>();
    public DbSet<BankStatement> BankStatements => Set<BankStatement>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
}
