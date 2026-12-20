using Carter;
using ModularBlazor.Module.ERP.Finance.Web.Endpoints;

namespace ModularBlazor.Module.ERP.Finance.Web;

public sealed class FinanceRoutes : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app) =>
        // Problem details for domain rules and lost races, on the module's own group (module code, unloads with it).
        AccountEndpoints.Map(app.MapGroup("/accounts").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
}
