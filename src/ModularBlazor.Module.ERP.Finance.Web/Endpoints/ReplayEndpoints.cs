using ModularBlazor.Module.ERP.Finance.UseCases.Replay;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class ReplayEndpoints
{
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/{company}", ReplayAsync).RequirePermission(FinancePermissions.Replay).WithName("Finance_Replay");

    /// <param name="events">Comma separated: bank-account-changed, sales-posted, purchase-posted, treasury-posted, journal-posted, tax-posted, bank-reconciled. Nothing named: all but sales-posted.</param>
    private static async Task<Results<Ok<ReplayResultDto>, ProblemHttpResult>> ReplayAsync(
        string company, ISender sender, CancellationToken ct, string? events = null) =>
        (await sender.Send(new ReplayCommand(company, events?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)), ct)).ToOkResult();
}
