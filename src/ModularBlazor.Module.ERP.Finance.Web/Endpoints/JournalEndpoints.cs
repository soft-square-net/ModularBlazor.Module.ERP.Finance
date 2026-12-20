using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;

namespace ModularBlazor.Module.ERP.Finance.Web.Endpoints;

public static class JournalEndpoints
{
    public sealed record EntryInput(DateOnly Date, string? Description, IReadOnlyList<LineInput> Lines, bool Opening = false);

    public sealed record EntryEdit(int Version, DateOnly Date, string? Description, IReadOnlyList<LineInput> Lines);

    public sealed record PostRequest(int Version);

    public sealed record ReverseRequest(int Version, DateOnly Date, string? Description);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/{company}", ListAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_ListJournal");
        group.MapGet("/{company}/{id:int}", GetAsync).RequirePermission(FinancePermissions.JournalRead).WithName("Finance_GetEntry");
        group.MapPost("/{company}", CreateAsync).RequirePermission(FinancePermissions.JournalWrite).WithName("Finance_CreateEntry");
        group.MapPut("/{company}/{id:int}", UpdateAsync).RequirePermission(FinancePermissions.JournalWrite).WithName("Finance_UpdateEntry");
        group.MapDelete("/{company}/{id:int}", DeleteAsync).RequirePermission(FinancePermissions.JournalWrite).WithName("Finance_DeleteEntry");
        group.MapPost("/{company}/{id:int}/post", PostAsync).RequirePermission(FinancePermissions.JournalPost).WithName("Finance_PostEntry");
        group.MapPost("/{company}/{id:int}/reverse", ReverseAsync).RequirePermission(FinancePermissions.JournalPost).WithName("Finance_ReverseEntry");
    }

    private static async Task<Results<Ok<JournalPageDto>, ProblemHttpResult>> ListAsync(
        string company, ISender sender, CancellationToken ct, EntryStatus? status = null, int skip = 0, int take = 20) =>
        (await sender.Send(new ListJournalQuery(company, status, skip, take), ct)).ToOkResult();

    private static async Task<Results<Ok<EntryDto>, ProblemHttpResult>> GetAsync(string company, int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetEntryQuery(company, id), ct)).ToOkResult();

    private static async Task<Results<Created<EntryDto>, ProblemHttpResult>> CreateAsync(string company, EntryInput b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateEntryCommand(company, b.Date, b.Description, b.Lines, b.Opening), ct))
        .ToCreatedResult(e => $"journal/{company}/{e.Id}");

    private static async Task<Results<Ok<EntryDto>, ProblemHttpResult>> UpdateAsync(string company, int id, EntryEdit b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new UpdateEntryCommand(company, id, b.Version, b.Date, b.Description, b.Lines), ct)).ToOkResult();

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(string company, int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteEntryCommand(company, id, version), ct)).ToNoContentResult();

    private static async Task<Results<Ok<EntryDto>, ProblemHttpResult>> PostAsync(string company, int id, PostRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new PostEntryCommand(company, id, b.Version), ct)).ToOkResult();

    private static async Task<Results<Ok<EntryDto>, ProblemHttpResult>> ReverseAsync(string company, int id, ReverseRequest b, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ReverseEntryCommand(company, id, b.Version, b.Date, b.Description), ct)).ToOkResult();
}
