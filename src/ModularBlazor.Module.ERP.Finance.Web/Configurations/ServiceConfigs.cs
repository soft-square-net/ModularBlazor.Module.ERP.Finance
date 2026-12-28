using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Infrastructure;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Currencies;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;
using ModularBlazor.Module.ERP.Finance.UseCases.Periods;
using ModularBlazor.Module.ERP.Finance.UseCases.Posting;
using ModularBlazor.Module.ERP.Finance.UseCases.Purchases;
using ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;
using ModularBlazor.Module.ERP.Finance.UseCases.Treasury;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ModularBlazor.Module.ERP.Finance.Web.Configurations;

public static class ServiceConfigs
{
    public static IServiceCollection AddServiceConfigs(this IServiceCollection services, IConfiguration settings)
    {
        services.Configure<FinanceOptions>(settings.GetSection("Finance"));
        services.AddInfrastructureServices();
        services.AddScoped<CompanyDirectory>();
        services.AddScoped<Poster>();
        services.AddScoped<Reports>();
        services.AddScoped<Subledgers>();
        services.AddScoped<FinancialStatements>();
        services.AddScoped<StatementViews>();
        services.AddScoped<CloseChecks>();
        services.AddScoped<RequestProcessor>();
        services.AddScoped<DocumentCurrency>();
        services.AddScoped<SalesInputs>();
        services.AddScoped<SalesBooking>();
        services.AddScoped<PurchaseInputs>();
        services.AddScoped<PurchaseBooking>();
        services.AddScoped<BillMatching>();
        services.AddScoped<InvoiceMatching>();
        services.AddScoped<TreasuryInputs>();
        services.AddScoped<TreasuryBooking>();
        services.TryAddSingleton(TimeProvider.System);

        // Integration event handlers, by pattern; the same patterns are the manifest's Subscriptions.
        services.AddIntegrationHandler<CompanyChangedHandler>(FinanceEvents.CompanyChanged);
        services.AddIntegrationHandler<CurrencyChangedHandler>(FinanceEvents.CurrencyChanged);
        services.AddIntegrationHandler<ExchangeRateChangedHandler>(FinanceEvents.ExchangeRateChanged);
        services.AddIntegrationHandler<OrderChangedHandler>(FinanceEvents.PurchasingOrderChanged);
        services.AddIntegrationHandler<SalesOrderChangedHandler>(FinanceEvents.SalesOrderChanged);
        services.AddIntegrationHandler<PostingRequestedHandler>(FinanceEvents.PostingRequested);
        services.AddIntegrationHandler<EtaDocumentDecidedHandler>(FinanceEvents.EtaDocumentDecided);

        services.AddMediatorSourceGen();
        return services;
    }
}
