using ModularBlazor.Module.ERP.Finance.UseCases.Purchases;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

/// <summary>Purchasing's orders as Finance knows them, for a supplier's bill to be matched to: what was received and not yet billed.</summary>
public static class OrderEndpoints
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(FinancePermissions.PurchasesRead).WithName("Finance_ListOrders");
        group.MapGet("/{company}/{number}", GetAsync).RequirePermission(FinancePermissions.PurchasesRead).WithName("Finance_GetOrder");
    }

    private static async Task<Results<Ok<IReadOnlyList<OrderSummary>>, ProblemHttpResult>> ListAsync(
        string company, ISender sender, CancellationToken ct, string? supplier = null, bool billableOnly = true) =>
        (await sender.Send(new ListOrdersQuery(company, supplier, billableOnly), ct)).ToOkResult();

    private static async Task<Results<Ok<OrderView>, ProblemHttpResult>> GetAsync(string company, string number, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetOrderQuery(company, number), ct)).ToOkResult();
}
