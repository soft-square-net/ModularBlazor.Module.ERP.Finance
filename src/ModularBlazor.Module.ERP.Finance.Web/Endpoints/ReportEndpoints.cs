using Ardalis.Result;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class ReportEndpoints
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}/trial-balance", TrialBalanceAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_GetTrialBalance");
        group.MapGet("/{company}/trial-balance/export", ExportTrialBalanceAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_ExportTrialBalance");
        group.MapGet("/{company}/ledger/{account}", LedgerAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_GetLedger");
        group.MapGet("/{company}/ledger/{account}/export", ExportLedgerAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_ExportLedger");
    }

    private static async Task<Results<Ok<TrialBalanceDto>, ProblemHttpResult>> TrialBalanceAsync(
        string company, DateOnly from, DateOnly to, Reports reports, CancellationToken ct, string? costCentre = null) =>
        (await reports.TrialBalanceAsync(company, from, to, costCentre, ct)).ToOkResult();

    private static async Task<Results<Ok<ExportDto>, ProblemHttpResult>> ExportTrialBalanceAsync(
        string company, DateOnly from, DateOnly to, Reports reports, CancellationToken ct, string? costCentre = null, bool arabic = false)
    {
        var report = await reports.TrialBalanceAsync(company, from, to, costCentre, ct);
        var file = report.IsSuccess
            ? Result<ExportDto>.Success(ReportExports.TrialBalance(company.ToUpperInvariant(), report.Value, arabic))
            : report.As<TrialBalanceDto, ExportDto>();
        return file.ToOkResult();
    }

    private static async Task<Results<Ok<LedgerDto>, ProblemHttpResult>> LedgerAsync(
        string company, string account, DateOnly from, DateOnly to, Reports reports, CancellationToken ct,
        string? costCentre = null, int skip = 0, int take = 50) =>
        (await reports.LedgerAsync(company, account, from, to, costCentre, skip, Math.Clamp(take, 1, 200), ct)).ToOkResult();

    private static async Task<Results<Ok<ExportDto>, ProblemHttpResult>> ExportLedgerAsync(
        string company, string account, DateOnly from, DateOnly to, Reports reports, CancellationToken ct,
        string? costCentre = null, bool arabic = false)
    {
        var report = await reports.LedgerAsync(company, account, from, to, costCentre, 0, Reports.MaxExportLines, ct);
        var file = !report.IsSuccess ? report.As<LedgerDto, ExportDto>()
            : report.Value.Count > Reports.MaxExportLines
                ? Result<ExportDto>.Conflict($"More than {Reports.MaxExportLines} lines: choose a shorter range.")
                : Result<ExportDto>.Success(ReportExports.Ledger(company.ToUpperInvariant(), report.Value, arabic));
        return file.ToOkResult();
    }
}
