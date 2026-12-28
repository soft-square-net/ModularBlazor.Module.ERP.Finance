using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using ModularBlazor.Module.ERP.Finance.Web.Configurations;

namespace ModularBlazor.Module.ERP.Finance.Web;

public sealed class FinanceModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("erp-finance", "Finance", "0.11.0", "erp-finance")
    {
        Description = "ERP finance: each company's chart of accounts, fiscal years, periods, document numbers, journal entries and posting for other modules.",
        DefaultSettings = new Dictionary<string, string?> { ["Finance:ApiBaseUrl"] = "" },
        Permissions = FinancePermissions.All,
        Subscriptions = FinanceEvents.Subscriptions
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
