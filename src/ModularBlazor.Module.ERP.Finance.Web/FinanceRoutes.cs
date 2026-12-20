using Carter;
using ModularBlazor.Module.ERP.Finance.Web.Endpoints;

namespace ModularBlazor.Module.ERP.Finance.Web;

public sealed class FinanceRoutes : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        // Problem details for domain rules and lost races, on the module's own groups (module code, unloads with it).
        AccountEndpoints.Map(app.MapGroup("/accounts").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        // The "Accounts" tag keeps one typed client (FinanceClient) for the module.
        FiscalYearEndpoints.Map(app.MapGroup("/fiscal-years").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        JournalEndpoints.Map(app.MapGroup("/journal").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
    }
}
