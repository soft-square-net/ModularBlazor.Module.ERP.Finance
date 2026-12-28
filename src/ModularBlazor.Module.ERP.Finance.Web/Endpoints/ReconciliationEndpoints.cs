using Ardalis.Result;
using ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class ReconciliationEndpoints
{
    public sealed record StatementImportRequest(string BankAccount, string FileName, byte[] Content, bool Preview, decimal? OpeningBalance = null, decimal? ClosingBalance = null);

    public sealed record BalancesRequest(int Version, decimal? OpeningBalance, decimal? ClosingBalance);

    public sealed record MatchRequest(int Version, int BookLineId, IReadOnlyList<int>? MoreBookLineIds = null);

    public sealed record VersionRequest(int Version);

    public sealed record SignRequest(int Version, string? Note);

    public sealed record ReopenRequest(int Version, string Reason);

    public sealed record RuleRequest(int Version, string BankAccount, string Contains, RuleDirection Direction, string Account, string? Description);

    public sealed record EntryRequest(int Version, string Account, string? Description);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}/statements", ListAsync).RequirePermission(FinancePermissions.ReconciliationRead).WithName("Finance_ListStatements");
        group.MapGet("/{company}/statements/{id:int}", GetAsync).RequirePermission(FinancePermissions.ReconciliationRead).WithName("Finance_GetStatement");
        group.MapPost("/{company}/statements/import", ImportAsync).RequirePermission(FinancePermissions.ReconciliationWrite).WithName("Finance_ImportStatement");
        group.MapDelete("/{company}/statements/{id:int}", DeleteAsync).RequirePermission(FinancePermissions.ReconciliationWrite).WithName("Finance_DeleteStatement");
        group.MapPost("/{company}/statements/{id:int}/lines/{line:int}/match", MatchAsync).RequirePermission(FinancePermissions.ReconciliationWrite).WithName("Finance_MatchStatementLine");
        group.MapPost("/{company}/statements/{id:int}/lines/{line:int}/unmatch", UnmatchAsync).RequirePermission(FinancePermissions.ReconciliationWrite).WithName("Finance_UnmatchStatementLine");
        group.MapPut("/{company}/statements/{id:int}/balances", BalancesAsync).RequirePermission(FinancePermissions.ReconciliationWrite).WithName("Finance_SetStatementBalances");
        group.MapPost("/{company}/statements/{id:int}/match-suggested", MatchSuggestedAsync).RequirePermission(FinancePermissions.ReconciliationWrite).WithName("Finance_MatchSuggested");
        group.MapPost("/{company}/statements/{id:int}/apply-rules", ApplyRulesAsync).RequirePermission(FinancePermissions.ReconciliationWrite).WithName("Finance_ApplyBankRules");
        group.MapPost("/{company}/statements/{id:int}/sign", SignAsync).RequirePermission(FinancePermissions.ReconciliationSign).WithName("Finance_SignStatement");
        group.MapPost("/{company}/statements/{id:int}/reopen", ReopenAsync).RequirePermission(FinancePermissions.ReconciliationSign).WithName("Finance_ReopenStatement");
        group.MapGet("/{company}/statements/{id:int}/report", ReportAsync).RequirePermission(FinancePermissions.ReconciliationRead).WithName("Finance_GetReconciliationReport");
        group.MapGet("/{company}/statements/{id:int}/report/export", ExportAsync).RequirePermission(FinancePermissions.ReconciliationRead).WithName("Finance_ExportReconciliationReport");
        group.MapGet("/{company}/bank-rules", RulesAsync).RequirePermission(FinancePermissions.ReconciliationRead).WithName("Finance_ListBankRules");
        group.MapPost("/{company}/bank-rules", CreateRuleAsync).RequirePermission(FinancePermissions.ReconciliationWrite).WithName("Finance_CreateBankRule");
        group.MapPut("/{company}/bank-rules/{id:int}", UpdateRuleAsync).RequirePermission(FinancePermissions.ReconciliationWrite).WithName("Finance_UpdateBankRule");
        group.MapDelete("/{company}/bank-rules/{id:int}", DeleteRuleAsync).RequirePermission(FinancePermissions.ReconciliationWrite).WithName("Finance_DeleteBankRule");
        group.MapPost("/{company}/statements/{id:int}/lines/{line:int}/entry", EntryAsync).RequirePermission(FinancePermissions.ReconciliationWrite).WithName("Finance_EntryFromStatementLine");
    }

    private static async Task<Results<Ok<IReadOnlyList<StatementSummaryDto>>, ProblemHttpResult>> ListAsync(string company, ISender sender, CancellationToken ct, string? bankAccount = null) =>
        (await sender.Send(new ListStatementsQuery(company, bankAccount), ct)).ToOkResult();

    private static async Task<Results<Ok<StatementDetailDto>, ProblemHttpResult>> GetAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetStatementQuery(company, id), ct)).ToOkResult();

    private static async Task<Results<Ok<ImportStatementResult>, ProblemHttpResult>> ImportAsync(string company, StatementImportRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ImportStatementCommand(company, b.BankAccount, b.FileName, b.Content, b.Preview, b.OpeningBalance, b.ClosingBalance), ct)).ToOkResult();

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(string company, int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteStatementCommand(company, id, version), ct)).ToNoContentResult();

    private static async Task<Results<Ok<StatementDetailDto>, ProblemHttpResult>> MatchAsync(string company, int id, int line, MatchRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new MatchLineCommand(company, id, line, b.Version, b.BookLineId, b.MoreBookLineIds), ct)).ToOkResult();

    private static async Task<Results<Ok<StatementDetailDto>, ProblemHttpResult>> UnmatchAsync(string company, int id, int line, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UnmatchLineCommand(company, id, line, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<StatementDetailDto>, ProblemHttpResult>> MatchSuggestedAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new MatchSuggestedCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<StatementDetailDto>, ProblemHttpResult>> ApplyRulesAsync(string company, int id, VersionRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ApplyRulesCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<IReadOnlyList<BankRuleDto>>, ProblemHttpResult>> RulesAsync(string company, ISender sender, CancellationToken ct, string? bankAccount = null) =>
        (await sender.Send(new ListBankRulesQuery(company, bankAccount), ct)).ToOkResult();

    private static async Task<Results<Ok<BankRuleDto>, ProblemHttpResult>> CreateRuleAsync(string company, RuleRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SaveBankRuleCommand(company, null, 0, b.BankAccount, b.Contains, b.Direction, b.Account, b.Description), ct)).ToOkResult();

    private static async Task<Results<Ok<BankRuleDto>, ProblemHttpResult>> UpdateRuleAsync(string company, int id, RuleRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SaveBankRuleCommand(company, id, b.Version, b.BankAccount, b.Contains, b.Direction, b.Account, b.Description), ct)).ToOkResult();

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteRuleAsync(string company, int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteBankRuleCommand(company, id, version), ct)).ToNoContentResult();

    private static async Task<Results<Ok<StatementDetailDto>, ProblemHttpResult>> SignAsync(string company, int id, SignRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SignStatementCommand(company, id, b.Version, b.Note), ct)).ToOkResult();

    private static async Task<Results<Ok<StatementDetailDto>, ProblemHttpResult>> ReopenAsync(string company, int id, ReopenRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ReopenStatementCommand(company, id, b.Version, b.Reason), ct)).ToOkResult();

    private static async Task<Results<Ok<StatementReportDto>, ProblemHttpResult>> ReportAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new StatementReportQuery(company, id), ct)).ToOkResult();

    private static async Task<Results<Ok<ExportDto>, ProblemHttpResult>> ExportAsync(string company, int id, ISender sender, CancellationToken ct, bool arabic = false)
    {
        var report = await sender.Send(new StatementReportQuery(company, id), ct);
        return (report.IsSuccess ? Result<ExportDto>.Success(ReportExports.Reconciliation(report.Value, arabic)) : report.As<StatementReportDto, ExportDto>()).ToOkResult();
    }

    private static async Task<Results<Ok<StatementDetailDto>, ProblemHttpResult>> BalancesAsync(string company, int id, BalancesRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SetBalancesCommand(company, id, b.Version, b.OpeningBalance, b.ClosingBalance), ct)).ToOkResult();

    private static async Task<Results<Ok<StatementDetailDto>, ProblemHttpResult>> EntryAsync(string company, int id, int line, EntryRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new EntryFromLineCommand(company, id, line, b.Version, b.Account, b.Description), ct)).ToOkResult();
}
