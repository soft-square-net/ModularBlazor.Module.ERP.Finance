using ModularBlazor.Module.ERP.Finance.UseCases.Sales;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

/// <summary>Sales' orders as Finance knows them, for an invoice to be matched to (what was delivered and not yet invoiced), and a customer's open balance.</summary>
public static class SalesOrderEndpoints
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(FinancePermissions.SalesRead).WithName("Finance_ListSalesOrders");
        group.MapGet("/{company}/{number}", GetAsync).RequirePermission(FinancePermissions.SalesRead).WithName("Finance_GetSalesOrder");
        group.MapGet("/{company}/customers/{customer}/balance", BalanceAsync).RequirePermission(FinancePermissions.SalesRead).WithName("Finance_GetCustomerBalance");
    }

    private static async Task<Results<Ok<IReadOnlyList<SalesOrderSummary>>, ProblemHttpResult>> ListAsync(
        string company, ISender sender, CancellationToken ct, string? customer = null, bool invoiceableOnly = true) =>
        (await sender.Send(new ListSalesOrdersQuery(company, customer, invoiceableOnly), ct)).ToOkResult();

    private static async Task<Results<Ok<SalesOrderView>, ProblemHttpResult>> GetAsync(string company, string number, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetSalesOrderQuery(company, number), ct)).ToOkResult();

    private static async Task<Results<Ok<CustomerBalance>, ProblemHttpResult>> BalanceAsync(string company, string customer, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetCustomerBalanceQuery(company, customer), ct)).ToOkResult();
}
