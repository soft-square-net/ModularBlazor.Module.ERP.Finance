using Ardalis.Result;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class ReportEndpoints
{
    public sealed record ClosingRequest(string RetainedEarningsAccount);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}/trial-balance", TrialBalanceAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_GetTrialBalance");
        group.MapGet("/{company}/trial-balance/export", ExportTrialBalanceAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_ExportTrialBalance");
        group.MapGet("/{company}/ledger/{account}", LedgerAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_GetLedger");
        group.MapGet("/{company}/ledger/{account}/export", ExportLedgerAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_ExportLedger");

        group.MapGet("/{company}/balance-sheet", (string company, DateOnly asOf, FinancialStatements statements, CancellationToken ct) => BalanceSheetAsync(company, asOf, statements, ct))
            .RequirePermission(FinancePermissions.JournalRead).WithName("Finance_GetBalanceSheet");
        group.MapGet("/{company}/balance-sheet/export", (string company, DateOnly asOf, FinancialStatements statements, CancellationToken ct, bool arabic = false) => ExportBalanceSheetAsync(company, asOf, arabic, statements, ct))
            .RequirePermission(FinancePermissions.JournalRead).WithName("Finance_ExportBalanceSheet");
        group.MapGet("/{company}/profit-loss", (string company, DateOnly from, DateOnly to, FinancialStatements statements, CancellationToken ct) => ProfitLossAsync(company, from, to, statements, ct))
            .RequirePermission(FinancePermissions.JournalRead).WithName("Finance_GetProfitLoss");
        group.MapGet("/{company}/profit-loss/export", (string company, DateOnly from, DateOnly to, FinancialStatements statements, CancellationToken ct, bool arabic = false) => ExportProfitLossAsync(company, from, to, arabic, statements, ct))
            .RequirePermission(FinancePermissions.JournalRead).WithName("Finance_ExportProfitLoss");
        group.MapPost("/{company}/closing-entry/{year}", (string company, string year, ClosingRequest b, ISender sender, CancellationToken ct) => ClosingAsync(company, year, b, sender, ct))
            .RequirePermission(FinancePermissions.JournalWrite).WithName("Finance_CreateClosingEntry");

        // Customers are read with the sales permission, suppliers with the purchases one.
        group.MapGet("/{company}/ageing/customers", (string company, DateOnly asOf, Subledgers subledgers, CancellationToken ct) => AgeingAsync(company, Subledgers.Customers, asOf, subledgers, ct))
            .RequirePermission(FinancePermissions.SalesRead).WithName("Finance_GetCustomerAgeing");
        group.MapGet("/{company}/ageing/suppliers", (string company, DateOnly asOf, Subledgers subledgers, CancellationToken ct) => AgeingAsync(company, Subledgers.Suppliers, asOf, subledgers, ct))
            .RequirePermission(FinancePermissions.PurchasesRead).WithName("Finance_GetSupplierAgeing");
        group.MapGet("/{company}/ageing/customers/export", (string company, DateOnly asOf, Subledgers subledgers, CancellationToken ct, bool arabic = false) => ExportAgeingAsync(company, Subledgers.Customers, asOf, arabic, subledgers, ct))
            .RequirePermission(FinancePermissions.SalesRead).WithName("Finance_ExportCustomerAgeing");
        group.MapGet("/{company}/ageing/suppliers/export", (string company, DateOnly asOf, Subledgers subledgers, CancellationToken ct, bool arabic = false) => ExportAgeingAsync(company, Subledgers.Suppliers, asOf, arabic, subledgers, ct))
            .RequirePermission(FinancePermissions.PurchasesRead).WithName("Finance_ExportSupplierAgeing");
        group.MapGet("/{company}/statements/customers/{party}", (string company, string party, DateOnly from, DateOnly to, Subledgers subledgers, CancellationToken ct) => StatementAsync(company, Subledgers.Customers, party, from, to, subledgers, ct))
            .RequirePermission(FinancePermissions.SalesRead).WithName("Finance_GetCustomerStatement");
        group.MapGet("/{company}/statements/suppliers/{party}", (string company, string party, DateOnly from, DateOnly to, Subledgers subledgers, CancellationToken ct) => StatementAsync(company, Subledgers.Suppliers, party, from, to, subledgers, ct))
            .RequirePermission(FinancePermissions.PurchasesRead).WithName("Finance_GetSupplierStatement");
        group.MapGet("/{company}/statements/customers/{party}/export", (string company, string party, DateOnly from, DateOnly to, Subledgers subledgers, CancellationToken ct, bool arabic = false) => ExportStatementAsync(company, Subledgers.Customers, party, from, to, arabic, subledgers, ct))
            .RequirePermission(FinancePermissions.SalesRead).WithName("Finance_ExportCustomerStatement");
        group.MapGet("/{company}/statements/suppliers/{party}/export", (string company, string party, DateOnly from, DateOnly to, Subledgers subledgers, CancellationToken ct, bool arabic = false) => ExportStatementAsync(company, Subledgers.Suppliers, party, from, to, arabic, subledgers, ct))
            .RequirePermission(FinancePermissions.PurchasesRead).WithName("Finance_ExportSupplierStatement");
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

    private static async Task<Results<Ok<AgeingDto>, ProblemHttpResult>> AgeingAsync(
        string company, string kind, DateOnly asOf, Subledgers subledgers, CancellationToken ct) =>
        (await subledgers.AgeingAsync(company, kind, asOf, ct)).ToOkResult();

    private static async Task<Results<Ok<ExportDto>, ProblemHttpResult>> ExportAgeingAsync(
        string company, string kind, DateOnly asOf, bool arabic, Subledgers subledgers, CancellationToken ct)
    {
        var report = await subledgers.AgeingAsync(company, kind, asOf, ct);
        return (report.IsSuccess ? Result<ExportDto>.Success(ReportExports.Ageing(company.ToUpperInvariant(), report.Value, arabic))
            : report.As<AgeingDto, ExportDto>()).ToOkResult();
    }

    private static async Task<Results<Ok<StatementDto>, ProblemHttpResult>> StatementAsync(
        string company, string kind, string party, DateOnly from, DateOnly to, Subledgers subledgers, CancellationToken ct) =>
        (await subledgers.StatementAsync(company, kind, party, from, to, ct)).ToOkResult();

    private static async Task<Results<Ok<ExportDto>, ProblemHttpResult>> ExportStatementAsync(
        string company, string kind, string party, DateOnly from, DateOnly to, bool arabic, Subledgers subledgers, CancellationToken ct)
    {
        var report = await subledgers.StatementAsync(company, kind, party, from, to, ct);
        return (report.IsSuccess ? Result<ExportDto>.Success(ReportExports.Statement(company.ToUpperInvariant(), report.Value, arabic))
            : report.As<StatementDto, ExportDto>()).ToOkResult();
    }

    private static async Task<Results<Ok<BalanceSheetDto>, ProblemHttpResult>> BalanceSheetAsync(string company, DateOnly asOf, FinancialStatements statements, CancellationToken ct) =>
        (await statements.BalanceSheetAsync(company, asOf, ct)).ToOkResult();

    private static async Task<Results<Ok<ExportDto>, ProblemHttpResult>> ExportBalanceSheetAsync(string company, DateOnly asOf, bool arabic, FinancialStatements statements, CancellationToken ct)
    {
        var report = await statements.BalanceSheetAsync(company, asOf, ct);
        return (report.IsSuccess ? Result<ExportDto>.Success(ReportExports.BalanceSheet(company.ToUpperInvariant(), report.Value, arabic))
            : report.As<BalanceSheetDto, ExportDto>()).ToOkResult();
    }

    private static async Task<Results<Ok<ProfitLossDto>, ProblemHttpResult>> ProfitLossAsync(string company, DateOnly from, DateOnly to, FinancialStatements statements, CancellationToken ct) =>
        (await statements.ProfitLossAsync(company, from, to, ct)).ToOkResult();

    private static async Task<Results<Ok<ExportDto>, ProblemHttpResult>> ExportProfitLossAsync(string company, DateOnly from, DateOnly to, bool arabic, FinancialStatements statements, CancellationToken ct)
    {
        var report = await statements.ProfitLossAsync(company, from, to, ct);
        return (report.IsSuccess ? Result<ExportDto>.Success(ReportExports.ProfitLoss(company.ToUpperInvariant(), report.Value, arabic))
            : report.As<ProfitLossDto, ExportDto>()).ToOkResult();
    }

    private static async Task<Results<Ok<EntryDto>, ProblemHttpResult>> ClosingAsync(string company, string year, ClosingRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateClosingEntryCommand(company, year, b.RetainedEarningsAccount), ct)).ToOkResult();
}
