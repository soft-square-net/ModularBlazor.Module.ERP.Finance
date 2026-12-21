using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class AccountEndpoints
{
    public sealed record NewAccount(string Code, string? NameEn, string? NameAr, AccountType? Type, string? ParentCode, bool IsGroup);

    public sealed record AccountEdit(int Version, string? NameEn, string? NameAr, string? ParentCode, bool IsGroup, bool IsActive, AccountControl Control = AccountControl.None);

    public sealed record StarterRequest(string Chart);

    /// <param name="Content">The .xlsx or .csv file.</param>
    public sealed record ImportRequest(byte[] Content, bool Preview);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(FinancePermissions.AccountsRead).WithName("Finance_ListAccounts");
        group.MapPost("/{company}", CreateAsync).RequirePermission(FinancePermissions.AccountsWrite).WithName("Finance_CreateAccount");
        group.MapPut("/{company}/{code}", UpdateAsync).RequirePermission(FinancePermissions.AccountsWrite).WithName("Finance_UpdateAccount");
        group.MapDelete("/{company}/{code}", DeleteAsync).RequirePermission(FinancePermissions.AccountsWrite).WithName("Finance_DeleteAccount");
        group.MapPost("/{company}/starter", StarterAsync).RequirePermission(FinancePermissions.AccountsWrite).WithName("Finance_AddStarterChart");
        group.MapPost("/{company}/import", ImportAsync).RequirePermission(FinancePermissions.AccountsWrite).WithName("Finance_ImportChart");
    }

    private static async Task<Results<Ok<IReadOnlyList<AccountDto>>, ProblemHttpResult>> ListAsync(string company, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListAccountsQuery(company), ct)).ToOkResult();

    private static async Task<Results<Created<AccountDto>, ProblemHttpResult>> CreateAsync(string company, NewAccount b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateAccountCommand(company, b.Code, b.NameEn, b.NameAr, b.Type, b.ParentCode, b.IsGroup), ct))
        .ToCreatedResult(a => $"accounts/{company}/{a.Code}");

    private static async Task<Results<Ok<AccountDto>, ProblemHttpResult>> UpdateAsync(string company, string code, AccountEdit b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdateAccountCommand(company, code, b.Version, b.NameEn, b.NameAr, b.ParentCode, b.IsGroup, b.IsActive, b.Control), ct))
        .ToOkResult();

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(string company, string code, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteAccountCommand(company, code, version), ct)).ToNoContentResult();

    private static async Task<Results<Ok<int>, ProblemHttpResult>> StarterAsync(string company, StarterRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new AddStarterChartCommand(company, b.Chart), ct)).ToOkResult();

    private static async Task<Results<Ok<ImportResult>, ProblemHttpResult>> ImportAsync(string company, ImportRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ImportChartCommand(company, b.Content, b.Preview), ct)).ToOkResult();
}
