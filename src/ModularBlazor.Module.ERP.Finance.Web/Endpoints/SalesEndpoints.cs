using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class SalesEndpoints
{
    public sealed record SalesInput(
        SalesKind Kind, string? PartyCode, DateOnly Date, DateOnly? DueDate, string? PaymentTermCode, string? Reference, string? Notes,
        int? OriginalId, IReadOnlyList<SalesLineInput> Lines);

    public sealed record SalesEdit(
        int Version, string? PartyCode, DateOnly Date, DateOnly? DueDate, string? PaymentTermCode, string? Reference, string? Notes,
        IReadOnlyList<SalesLineInput> Lines);

    public sealed record VersionRequest(int Version);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(FinancePermissions.SalesRead).WithName("Finance_ListSales");
        group.MapGet("/{company}/{id:int}", GetAsync).RequirePermission(FinancePermissions.SalesRead).WithName("Finance_GetSales");
        group.MapPost("/{company}", CreateAsync).RequirePermission(FinancePermissions.SalesWrite).WithName("Finance_CreateSales");
        group.MapPut("/{company}/{id:int}", UpdateAsync).RequirePermission(FinancePermissions.SalesWrite).WithName("Finance_UpdateSales");
        group.MapDelete("/{company}/{id:int}", DeleteAsync).RequirePermission(FinancePermissions.SalesWrite).WithName("Finance_DeleteSales");
        group.MapPost("/{company}/{id:int}/approve", ApproveAsync).RequirePermission(FinancePermissions.SalesApprove).WithName("Finance_ApproveSales");
        group.MapPost("/{company}/{id:int}/return-to-draft", ReturnAsync).RequirePermission(FinancePermissions.SalesWrite).WithName("Finance_ReturnSalesToDraft");
        group.MapPost("/{company}/{id:int}/post", PostAsync).RequirePermission(FinancePermissions.SalesPost).WithName("Finance_PostSales");
        group.MapGet("/lookups/customers", CustomersAsync).RequirePermission(FinancePermissions.SalesRead).WithName("Finance_SalesCustomers");
        group.MapGet("/lookups/tax-codes", TaxCodesAsync).RequirePermission(FinancePermissions.SalesRead).WithName("Finance_SalesTaxCodes");
    }

    private static async Task<Results<Ok<SalesPageDto>, ProblemHttpResult>> ListAsync(
        string company, ISender sender, CancellationToken ct, SalesKind? kind = null, SalesStatus? status = null, string? party = null,
        int skip = 0, int take = 20) =>
        (await sender.Send(new ListSalesQuery(company, kind, status, party, skip, take), ct)).ToOkResult();

    private static async Task<Results<Ok<SalesDto>, ProblemHttpResult>> GetAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetSalesQuery(company, id), ct)).ToOkResult();

    private static async Task<Results<Created<SalesDto>, ProblemHttpResult>> CreateAsync(string company, SalesInput b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateSalesCommand(company, b.Kind, b.PartyCode, b.Date, b.DueDate, b.PaymentTermCode, b.Reference, b.Notes,
            b.OriginalId, b.Lines), ct)).ToCreatedResult(d => $"sales/{company}/{d.Id}");

    private static async Task<Results<Ok<SalesDto>, ProblemHttpResult>> UpdateAsync(string company, int id, SalesEdit b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdateSalesCommand(company, id, b.Version, b.PartyCode, b.Date, b.DueDate, b.PaymentTermCode, b.Reference,
            b.Notes, b.Lines), ct)).ToOkResult();

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(string company, int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteSalesCommand(company, id, version), ct)).ToNoContentResult();

    private static async Task<Results<Ok<SalesDto>, ProblemHttpResult>> ApproveAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ApproveSalesCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<SalesDto>, ProblemHttpResult>> ReturnAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ReturnSalesToDraftCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<SalesDto>, ProblemHttpResult>> PostAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new PostSalesCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<IReadOnlyList<CustomerDto>>, ProblemHttpResult>> CustomersAsync(ISender sender, CancellationToken ct, string? text = null, int take = 20) =>
        (await sender.Send(new SearchCustomersQuery(text, take), ct)).ToOkResult();

    private static async Task<Results<Ok<IReadOnlyList<TaxChoiceDto>>, ProblemHttpResult>> TaxCodesAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListTaxChoicesQuery(), ct)).ToOkResult();
}
