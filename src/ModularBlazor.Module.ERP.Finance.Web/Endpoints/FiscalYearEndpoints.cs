using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Periods;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class FiscalYearEndpoints
{
    public sealed record NewFiscalYear(string Code, DateOnly StartDate, int Months);

    public sealed record PeriodStatusChange(int Version, PeriodStatus Status, string? Reason);

    public sealed record PrefixChange(int Version, string Prefix);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(FinancePermissions.PeriodsRead).WithName("Finance_ListFiscalYears");
        group.MapPost("/{company}", CreateAsync).RequirePermission(FinancePermissions.PeriodsWrite).WithName("Finance_CreateFiscalYear");
        group.MapDelete("/{company}/{code}", DeleteAsync).RequirePermission(FinancePermissions.PeriodsWrite).WithName("Finance_DeleteFiscalYear");
        group.MapGet("/{company}/{code}/periods/{number:int}/close-checks", ChecksAsync).RequirePermission(FinancePermissions.PeriodsClose).WithName("Finance_CheckPeriodClose");
        group.MapPut("/{company}/{code}/periods/{number:int}", StatusAsync).RequirePermission(FinancePermissions.PeriodsClose).WithName("Finance_SetPeriodStatus");
        group.MapPut("/{company}/{code}/numbering/{documentType}", PrefixAsync).RequirePermission(FinancePermissions.PeriodsWrite).WithName("Finance_SetNumberPrefix");
    }

    private static async Task<Results<Ok<IReadOnlyList<FiscalYearDto>>, ProblemHttpResult>> ListAsync(string company, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListFiscalYearsQuery(company), ct)).ToOkResult();

    private static async Task<Results<Created<FiscalYearDto>, ProblemHttpResult>> CreateAsync(string company, NewFiscalYear b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateFiscalYearCommand(company, b.Code, b.StartDate, b.Months), ct))
        .ToCreatedResult(y => $"fiscal-years/{company}/{y.Code}");

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(string company, string code, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteFiscalYearCommand(company, code, version), ct)).ToNoContentResult();

    private static async Task<Results<Ok<IReadOnlyList<CloseProblem>>, ProblemHttpResult>> ChecksAsync(string company, string code, int number, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CheckPeriodCloseQuery(company, code, number), ct)).ToOkResult();

    private static async Task<Results<Ok<FiscalYearDto>, ProblemHttpResult>> StatusAsync(string company, string code, int number, PeriodStatusChange b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SetPeriodStatusCommand(company, code, number, b.Version, b.Status, b.Reason), ct)).ToOkResult();

    private static async Task<Results<Ok<FiscalYearDto>, ProblemHttpResult>> PrefixAsync(string company, string code, string documentType, PrefixChange b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SetPrefixCommand(company, code, b.Version, documentType, b.Prefix), ct)).ToOkResult();
}
