using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Posting;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class PostingEndpoints
{
    public sealed record RuleInput(string DocumentType, string Role, EntrySide Side, string Account);

    public static void MapRules(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListRulesAsync).RequirePermission(FinancePermissions.PostingRead).WithName("Finance_ListPostingRules");
        group.MapPut("/{company}", SetRuleAsync).RequirePermission(FinancePermissions.PostingWrite).WithName("Finance_SetPostingRule");
        group.MapDelete("/{company}/{id:int}", DeleteRuleAsync).RequirePermission(FinancePermissions.PostingWrite).WithName("Finance_DeletePostingRule");
    }

    public static void MapRequests(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListRequestsAsync).RequirePermission(FinancePermissions.PostingRead).WithName("Finance_ListPostingRequests");
        group.MapPost("/{company}/{id:int}/dismiss", DismissAsync).RequirePermission(FinancePermissions.JournalPost).WithName("Finance_DismissPostingRequest");
        group.MapPost("/{company}/{id:int}/retry", RetryAsync).RequirePermission(FinancePermissions.JournalPost).WithName("Finance_RetryPostingRequest");
    }

    private static async Task<Results<Ok<IReadOnlyList<RuleDto>>, ProblemHttpResult>> ListRulesAsync(string company, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListRulesQuery(company), ct)).ToOkResult();

    private static async Task<Results<Ok<RuleDto>, ProblemHttpResult>> SetRuleAsync(string company, RuleInput b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new SetRuleCommand(company, b.DocumentType, b.Role, b.Side, b.Account), ct)).ToOkResult();

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteRuleAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteRuleCommand(company, id), ct)).ToNoContentResult();

    private static async Task<Results<Ok<IReadOnlyList<RequestDto>>, ProblemHttpResult>> ListRequestsAsync(
        string company, ISender sender, CancellationToken ct, RequestStatus? status = null) =>
        (await sender.Send(new ListRequestsQuery(company, status), ct)).ToOkResult();

    private static async Task<Results<Ok<RequestDto>, ProblemHttpResult>> DismissAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DismissRequestCommand(company, id), ct)).ToOkResult();

    private static async Task<Results<Ok<RequestDto>, ProblemHttpResult>> RetryAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new RetryRequestCommand(company, id), ct)).ToOkResult();
}
