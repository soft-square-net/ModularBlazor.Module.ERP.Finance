using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Posting;
using ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;
using ModularBlazor.Module.ERP.Finance.UseCases.Treasury;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Http;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;

namespace ModularBlazor.Module.ERP.Finance.Infrastructure;

public static class InfrastructureServiceExtensions
{
    /// <summary>
    /// The module's data access, in the module's own container: the tenant DbContext, and through it
    /// <c>IRepository&lt;T&gt;</c> / <c>IReadRepository&lt;T&gt;</c> for every aggregate root (Note) and the
    /// domain event dispatcher. The connection comes from the tenant, so there is no connection string here.
    /// <para>Integration events: <c>IIntegrationEvents</c> (publish through the outbox), the after-commit sender, the
    /// outbox sweeper and the inbox the host delivers subscribed events to. All in the module's container, so they stop
    /// with the module.</para>
    /// </summary>
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        services.AddTenantDbContext<FinanceDbContext>();
        services.AddIntegrationEvents<FinanceDbContext>(o => o.Source = "erp-finance");
        services.AddScoped<IDocumentNumbers, DocumentNumbers>();
        services.AddScoped<ITransactions, Transactions>();
        services.AddScoped<IPostingPeriods, PostingPeriods>();
        services.AddScoped<IPostingStore, PostingStore>();
        services.AddScoped<ILedgerData, LedgerData>();
        services.AddScoped<IOpenItems, OpenItems>();
        services.AddScoped<ISubledgerData, SubledgerData>();
        services.AddScoped<IBookLines, BookLines>();
        services.AddHttpContextAccessor();
        services.AddHttpClient<ICompanyLookup, MasterDataCompanyLookup>();
        services.AddHttpClient<IStockValueSource, InventoryStockValue>();
        services.AddHttpClient<MasterDataLookups>();
        services.AddScoped<IPartyLookup>(p => p.GetRequiredService<MasterDataLookups>());
        services.AddScoped<ITaxCodeLookup>(p => p.GetRequiredService<MasterDataLookups>());
        services.AddScoped<IPaymentTermLookup>(p => p.GetRequiredService<MasterDataLookups>());
        return services;
    }
}
