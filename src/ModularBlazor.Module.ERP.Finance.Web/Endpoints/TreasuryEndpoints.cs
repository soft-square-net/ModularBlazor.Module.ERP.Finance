using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Banking;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;
using ModularBlazor.Module.ERP.Finance.UseCases.Purchases;
using ModularBlazor.Module.ERP.Finance.UseCases.Treasury;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class TreasuryEndpoints
{
    public sealed record TreasuryInput(
        TreasuryKind Kind, string? PartyCode, string? BankAccountCode, DateOnly Date, decimal Amount, string? WithholdingCode, decimal? WithholdingBase,
        IReadOnlyList<AllocationLine> Allocations, string? Reference, string? Notes);

    public sealed record TreasuryEdit(
        int Version, string? PartyCode, string? BankAccountCode, DateOnly Date, decimal Amount, string? WithholdingCode, decimal? WithholdingBase,
        IReadOnlyList<AllocationLine> Allocations, string? Reference, string? Notes);

    public sealed record VersionRequest(int Version);

    public sealed record BankAccountInput(string Code, string? NameEn, string? NameAr, BankAccountKind Kind, string AccountCode, string? AccountNumber);

    public sealed record BankAccountEdit(int Version, string? NameEn, string? NameAr, BankAccountKind Kind, string AccountCode, string? AccountNumber, bool IsActive);

    public static void MapBanks(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListBanksAsync).RequirePermission(FinancePermissions.BankRead).WithName("Finance_ListBankAccounts");
        group.MapPost("/{company}", CreateBankAsync).RequirePermission(FinancePermissions.BankWrite).WithName("Finance_CreateBankAccount");
        group.MapPut("/{company}/{code}", UpdateBankAsync).RequirePermission(FinancePermissions.BankWrite).WithName("Finance_UpdateBankAccount");
    }

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(FinancePermissions.TreasuryRead).WithName("Finance_ListTreasury");
        group.MapGet("/{company}/{id:int}", GetAsync).RequirePermission(FinancePermissions.TreasuryRead).WithName("Finance_GetTreasury");
        group.MapPost("/{company}", CreateAsync).RequirePermission(FinancePermissions.TreasuryWrite).WithName("Finance_CreateTreasury");
        group.MapPut("/{company}/{id:int}", UpdateAsync).RequirePermission(FinancePermissions.TreasuryWrite).WithName("Finance_UpdateTreasury");
        group.MapDelete("/{company}/{id:int}", DeleteAsync).RequirePermission(FinancePermissions.TreasuryWrite).WithName("Finance_DeleteTreasury");
        group.MapPost("/{company}/{id:int}/approve", ApproveAsync).RequirePermission(FinancePermissions.TreasuryApprove).WithName("Finance_ApproveTreasury");
        group.MapPost("/{company}/{id:int}/return-to-draft", ReturnAsync).RequirePermission(FinancePermissions.TreasuryWrite).WithName("Finance_ReturnTreasuryToDraft");
        group.MapPost("/{company}/{id:int}/post", PostAsync).RequirePermission(FinancePermissions.TreasuryPost).WithName("Finance_PostTreasury");
        group.MapGet("/{company}/lookups/open-items", OpenItemsAsync).RequirePermission(FinancePermissions.TreasuryRead).WithName("Finance_TreasuryOpenItems");
        group.MapGet("/lookups/withholding-codes", WithholdingAsync).RequirePermission(FinancePermissions.TreasuryRead).WithName("Finance_TreasuryWithholdingCodes");
        group.MapGet("/lookups/customers", CustomersAsync).RequirePermission(FinancePermissions.TreasuryRead).WithName("Finance_TreasuryCustomers");
        group.MapGet("/lookups/suppliers", SuppliersAsync).RequirePermission(FinancePermissions.TreasuryRead).WithName("Finance_TreasurySuppliers");
    }

    private static async Task<Results<Ok<IReadOnlyList<BankAccountDto>>, ProblemHttpResult>> ListBanksAsync(string company, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListBankAccountsQuery(company), ct)).ToOkResult();

    private static async Task<Results<Created<BankAccountDto>, ProblemHttpResult>> CreateBankAsync(string company, BankAccountInput b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateBankAccountCommand(company, b.Code, b.NameEn, b.NameAr, b.Kind, b.AccountCode, b.AccountNumber), ct))
        .ToCreatedResult(d => $"bank-accounts/{company}/{d.Code}");

    private static async Task<Results<Ok<BankAccountDto>, ProblemHttpResult>> UpdateBankAsync(string company, string code, BankAccountEdit b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdateBankAccountCommand(company, code, b.Version, b.NameEn, b.NameAr, b.Kind, b.AccountCode, b.AccountNumber, b.IsActive), ct)).ToOkResult();

    private static async Task<Results<Ok<TreasuryPageDto>, ProblemHttpResult>> ListAsync(
        string company, ISender sender, CancellationToken ct, TreasuryKind? kind = null, TreasuryStatus? status = null, string? party = null,
        int skip = 0, int take = 20) =>
        (await sender.Send(new ListTreasuryQuery(company, kind, status, party, skip, take), ct)).ToOkResult();

    private static async Task<Results<Ok<TreasuryDto>, ProblemHttpResult>> GetAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetTreasuryQuery(company, id), ct)).ToOkResult();

    private static async Task<Results<Created<TreasuryDto>, ProblemHttpResult>> CreateAsync(string company, TreasuryInput b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateTreasuryCommand(company, b.Kind, b.PartyCode, b.BankAccountCode, b.Date, b.Amount, b.WithholdingCode, b.WithholdingBase,
            b.Allocations ?? [], b.Reference, b.Notes), ct)).ToCreatedResult(d => $"treasury/{company}/{d.Id}");

    private static async Task<Results<Ok<TreasuryDto>, ProblemHttpResult>> UpdateAsync(string company, int id, TreasuryEdit b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdateTreasuryCommand(company, id, b.Version, b.PartyCode, b.BankAccountCode, b.Date, b.Amount, b.WithholdingCode,
            b.WithholdingBase, b.Allocations ?? [], b.Reference, b.Notes), ct)).ToOkResult();

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(string company, int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteTreasuryCommand(company, id, version), ct)).ToNoContentResult();

    private static async Task<Results<Ok<TreasuryDto>, ProblemHttpResult>> ApproveAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ApproveTreasuryCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<TreasuryDto>, ProblemHttpResult>> ReturnAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ReturnTreasuryToDraftCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<TreasuryDto>, ProblemHttpResult>> PostAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new PostTreasuryCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<IReadOnlyList<OpenItem>>, ProblemHttpResult>> OpenItemsAsync(
        string company, TreasuryKind kind, string party, ISender sender, CancellationToken ct, int exceptId = 0) =>
        (await sender.Send(new ListOpenItemsQuery(company, kind, party, exceptId), ct)).ToOkResult();

    private static async Task<Results<Ok<IReadOnlyList<WithholdingChoiceDto>>, ProblemHttpResult>> WithholdingAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListWithholdingCodesQuery(), ct)).ToOkResult();

    private static async Task<Results<Ok<IReadOnlyList<CustomerDto>>, ProblemHttpResult>> CustomersAsync(ISender sender, CancellationToken ct, string? text = null, int take = 20) =>
        (await sender.Send(new SearchCustomersQuery(text, take), ct)).ToOkResult();

    private static async Task<Results<Ok<IReadOnlyList<SupplierDto>>, ProblemHttpResult>> SuppliersAsync(ISender sender, CancellationToken ct, string? text = null, int take = 20) =>
        (await sender.Send(new SearchSuppliersQuery(text, take), ct)).ToOkResult();
}
