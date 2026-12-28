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
        CurrencyEndpoints.Map(app.MapGroup("/currencies").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        JournalEndpoints.Map(app.MapGroup("/journal").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        ReportEndpoints.Map(app.MapGroup("/reports").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        SalesEndpoints.Map(app.MapGroup("/sales").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        SalesOrderEndpoints.Map(app.MapGroup("/sales-orders").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        OrderEndpoints.Map(app.MapGroup("/orders").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        PurchaseEndpoints.Map(app.MapGroup("/purchases").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        TreasuryEndpoints.Map(app.MapGroup("/treasury").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        TreasuryEndpoints.MapBanks(app.MapGroup("/bank-accounts").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        ReconciliationEndpoints.Map(app.MapGroup("/reconciliation").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        PostingEndpoints.MapRules(app.MapGroup("/posting-rules").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        ReplayEndpoints.Map(app.MapGroup("/replay").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
        PostingEndpoints.MapRequests(app.MapGroup("/posting-requests").WithTags("Accounts").AddEndpointFilter<FinanceProblemsFilter>());
    }
}
