using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Purchases;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class PurchaseEndpoints
{
    public sealed record PurchaseInput(
        PurchaseKind Kind, string? PartyCode, string? SupplierNumber, DateOnly Date, DateOnly? DueDate, string? PaymentTermCode, string? Reference, string? Notes,
        int? OriginalId, IReadOnlyList<PurchaseLineInput> Lines, string? ForeignCurrency = null, decimal? Rate = null);

    public sealed record PurchaseEdit(
        int Version, string? PartyCode, string? SupplierNumber, DateOnly Date, DateOnly? DueDate, string? PaymentTermCode, string? Reference, string? Notes,
        IReadOnlyList<PurchaseLineInput> Lines, string? ForeignCurrency = null, decimal? Rate = null);

    public sealed record VersionRequest(int Version);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(FinancePermissions.PurchasesRead).WithName("Finance_ListPurchases");
        group.MapGet("/{company}/{id:int}", GetAsync).RequirePermission(FinancePermissions.PurchasesRead).WithName("Finance_GetPurchase");
        group.MapPost("/{company}", CreateAsync).RequirePermission(FinancePermissions.PurchasesWrite).WithName("Finance_CreatePurchase");
        group.MapPut("/{company}/{id:int}", UpdateAsync).RequirePermission(FinancePermissions.PurchasesWrite).WithName("Finance_UpdatePurchase");
        group.MapDelete("/{company}/{id:int}", DeleteAsync).RequirePermission(FinancePermissions.PurchasesWrite).WithName("Finance_DeletePurchase");
        group.MapPost("/{company}/{id:int}/approve", ApproveAsync).RequirePermission(FinancePermissions.PurchasesApprove).WithName("Finance_ApprovePurchase");
        group.MapPost("/{company}/{id:int}/return-to-draft", ReturnAsync).RequirePermission(FinancePermissions.PurchasesWrite).WithName("Finance_ReturnPurchaseToDraft");
        group.MapPost("/{company}/{id:int}/post", PostAsync).RequirePermission(FinancePermissions.PurchasesPost).WithName("Finance_PostPurchase");
        group.MapGet("/lookups/suppliers", SuppliersAsync).RequirePermission(FinancePermissions.PurchasesRead).WithName("Finance_PurchaseSuppliers");
        group.MapGet("/lookups/tax-codes", TaxCodesAsync).RequirePermission(FinancePermissions.PurchasesRead).WithName("Finance_PurchaseTaxCodes");
    }

    private static async Task<Results<Ok<PurchasePageDto>, ProblemHttpResult>> ListAsync(
        string company, ISender sender, CancellationToken ct, PurchaseKind? kind = null, PurchaseStatus? status = null, string? party = null,
        int skip = 0, int take = 20) =>
        (await sender.Send(new ListPurchasesQuery(company, kind, status, party, skip, take), ct)).ToOkResult();

    private static async Task<Results<Ok<PurchaseDto>, ProblemHttpResult>> GetAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetPurchaseQuery(company, id), ct)).ToOkResult();

    private static async Task<Results<Created<PurchaseDto>, ProblemHttpResult>> CreateAsync(string company, PurchaseInput b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreatePurchaseCommand(company, b.Kind, b.PartyCode, b.SupplierNumber, b.Date, b.DueDate, b.PaymentTermCode, b.Reference, b.Notes,
            b.OriginalId, b.Lines, b.ForeignCurrency, b.Rate), ct)).ToCreatedResult(d => $"purchases/{company}/{d.Id}");

    private static async Task<Results<Ok<PurchaseDto>, ProblemHttpResult>> UpdateAsync(string company, int id, PurchaseEdit b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdatePurchaseCommand(company, id, b.Version, b.PartyCode, b.SupplierNumber, b.Date, b.DueDate, b.PaymentTermCode, b.Reference,
            b.Notes, b.Lines, b.ForeignCurrency, b.Rate), ct)).ToOkResult();

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(string company, int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeletePurchaseCommand(company, id, version), ct)).ToNoContentResult();

    private static async Task<Results<Ok<PurchaseDto>, ProblemHttpResult>> ApproveAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ApprovePurchaseCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<PurchaseDto>, ProblemHttpResult>> ReturnAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ReturnPurchaseToDraftCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<PurchaseDto>, ProblemHttpResult>> PostAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new PostPurchaseCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<IReadOnlyList<SupplierDto>>, ProblemHttpResult>> SuppliersAsync(ISender sender, CancellationToken ct, string? text = null, int take = 20) =>
        (await sender.Send(new SearchSuppliersQuery(text, take), ct)).ToOkResult();

    private static async Task<Results<Ok<IReadOnlyList<TaxChoiceDto>>, ProblemHttpResult>> TaxCodesAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListTaxChoicesQuery(), ct)).ToOkResult();
}
