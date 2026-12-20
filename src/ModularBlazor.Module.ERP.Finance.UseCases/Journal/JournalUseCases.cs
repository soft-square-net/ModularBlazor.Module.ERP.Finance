using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Journal;

public sealed record LineDto(string Account, string Description, decimal Debit, decimal Credit);

public sealed record EntrySummaryDto(
    int Id, string? Number, DateOnly Date, string Description, EntryStatus Status, decimal Total, string Currency,
    string? ReversesNumber, string? ReversedByNumber);

public sealed record EntryDto(
    int Id, string? Number, DateOnly Date, string Description, EntryStatus Status, string Currency,
    string? ReversesNumber, string? ReversedByNumber, int Version, IReadOnlyList<LineDto> Lines)
{
    public static EntryDto From(JournalEntry e) => new(
        e.Id, e.Number, e.Date, e.Description, e.Status, e.Currency, e.ReversesNumber, e.ReversedByNumber, e.Version,
        [.. e.Lines.OrderBy(l => l.LineNumber).Select(l => new LineDto(l.AccountCode, l.Description, l.Debit, l.Credit))]);
}

public sealed record JournalPageDto(IReadOnlyList<EntrySummaryDto> Items, int Total);

public sealed record ListJournalQuery(string Company, EntryStatus? Status, int Skip, int Take) : IQuery<Result<JournalPageDto>>;

public sealed class ListJournalHandler(IReadRepository<JournalEntry> entries) : IQueryHandler<ListJournalQuery, Result<JournalPageDto>>
{
    public const int MaxTake = 100;

    public async ValueTask<Result<JournalPageDto>> Handle(ListJournalQuery query, CancellationToken ct)
    {
        var company = query.Company.ToUpperInvariant();
        var page = await entries.ListAsync(
            new JournalPageSpec(company, query.Status, Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxTake)), ct);
        return new JournalPageDto(
            [.. page.Select(e => new EntrySummaryDto(e.Id, e.Number, e.Date, e.Description, e.Status, e.Total, e.Currency,
                e.ReversesNumber, e.ReversedByNumber))],
            await entries.CountAsync(new JournalCountSpec(company, query.Status), ct));
    }
}

public sealed record GetEntryQuery(string Company, int Id) : IQuery<Result<EntryDto>>;

public sealed class GetEntryHandler(IReadRepository<JournalEntry> entries) : IQueryHandler<GetEntryQuery, Result<EntryDto>>
{
    public async ValueTask<Result<EntryDto>> Handle(GetEntryQuery query, CancellationToken ct) =>
        await entries.FirstOrDefaultAsync(new JournalEntrySpec(query.Company.ToUpperInvariant(), query.Id), ct) is { } entry
            ? EntryDto.From(entry)
            : Result<EntryDto>.NotFound("There is no such entry.");
}

public sealed record CreateEntryCommand(string Company, DateOnly Date, string? Description, IReadOnlyList<LineInput> Lines)
    : ICommand<Result<EntryDto>>;

public sealed class CreateEntryHandler(IRepository<JournalEntry> entries, CompanyDirectory companies, IAccessScopes access)
    : ICommandHandler<CreateEntryCommand, Result<EntryDto>>
{
    public async ValueTask<Result<EntryDto>> Handle(CreateEntryCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, EntryDto>();
        if (!found.Value.IsActive) return Result<EntryDto>.Conflict($"The company {found.Value.Code} is not active.");

        var entry = JournalEntry.Create(found.Value.Code, found.Value.BaseCurrency, command.Date, command.Description, command.Lines, access.UserId);
        await entries.AddAsync(entry, ct);
        return EntryDto.From(entry);
    }
}

public sealed record UpdateEntryCommand(
    string Company, int Id, int Version, DateOnly Date, string? Description, IReadOnlyList<LineInput> Lines)
    : ICommand<Result<EntryDto>>;

public sealed class UpdateEntryHandler(IRepository<JournalEntry> entries) : ICommandHandler<UpdateEntryCommand, Result<EntryDto>>
{
    public async ValueTask<Result<EntryDto>> Handle(UpdateEntryCommand command, CancellationToken ct)
    {
        if (await entries.FirstOrDefaultAsync(new JournalEntrySpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } entry)
            return Result<EntryDto>.NotFound("There is no such entry.");
        if (entry.Version != command.Version) return Result<EntryDto>.Conflict(Stale.Message("The entry"));

        entry.Update(command.Date, command.Description, command.Lines);
        await entries.UpdateAsync(entry, ct);
        return EntryDto.From(entry);
    }
}

public sealed record DeleteEntryCommand(string Company, int Id, int Version) : ICommand<Result>;

public sealed class DeleteEntryHandler(IRepository<JournalEntry> entries) : ICommandHandler<DeleteEntryCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteEntryCommand command, CancellationToken ct)
    {
        if (await entries.FirstOrDefaultAsync(new JournalEntrySpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } entry)
            return Result.NotFound("There is no such entry.");
        if (entry.Version != command.Version) return Result.Conflict(Stale.Message("The entry"));
        if (entry.Status != EntryStatus.Draft) return Result.Conflict($"{entry.Number} is posted and stays; reverse it instead.");

        await entries.DeleteAsync(entry, ct);
        return Result.Success();
    }
}

public sealed record PostEntryCommand(string Company, int Id, int Version) : ICommand<Result<EntryDto>>;

public sealed class PostEntryHandler(IRepository<JournalEntry> entries, Poster poster, ITransactions transactions)
    : ICommandHandler<PostEntryCommand, Result<EntryDto>>
{
    public async ValueTask<Result<EntryDto>> Handle(PostEntryCommand command, CancellationToken ct) =>
        await transactions.RunAsync<Result<EntryDto>>(async token =>
        {
            if (await entries.FirstOrDefaultAsync(new JournalEntrySpec(command.Company.ToUpperInvariant(), command.Id), token) is not { } entry)
                return Result<EntryDto>.NotFound("There is no such entry.");
            if (entry.Version != command.Version) return Result<EntryDto>.Conflict(Stale.Message("The entry"));
            if (entry.Status != EntryStatus.Draft) return Result<EntryDto>.Conflict($"{entry.Number} is already posted.");

            var posted = await poster.PostAsync(entry, token);
            if (!posted.IsSuccess) return posted.As<EntryDto>();
            await entries.UpdateAsync(entry, token);
            return EntryDto.From(entry);
        }, ct);
}

/// <summary>Posts an entry with debit and credit swapped, linked to the one it reverses.</summary>
public sealed record ReverseEntryCommand(string Company, int Id, int Version, DateOnly Date, string? Description)
    : ICommand<Result<EntryDto>>;

public sealed class ReverseEntryHandler(
    IRepository<JournalEntry> entries, Poster poster, ITransactions transactions, IAccessScopes access)
    : ICommandHandler<ReverseEntryCommand, Result<EntryDto>>
{
    public async ValueTask<Result<EntryDto>> Handle(ReverseEntryCommand command, CancellationToken ct) =>
        await transactions.RunAsync<Result<EntryDto>>(async token =>
        {
            if (await entries.FirstOrDefaultAsync(new JournalEntrySpec(command.Company.ToUpperInvariant(), command.Id), token) is not { } entry)
                return Result<EntryDto>.NotFound("There is no such entry.");
            if (entry.Version != command.Version) return Result<EntryDto>.Conflict(Stale.Message("The entry"));

            var reversal = entry.Reversal(command.Date, command.Description, access.UserId);
            var posted = await poster.PostAsync(reversal, token);
            if (!posted.IsSuccess) return posted.As<EntryDto>();
            entry.MarkReversed(reversal);
            await entries.AddAsync(reversal, token); // one SaveChanges: the reversal and the mark on the original
            return EntryDto.From(reversal);
        }, ct);
}
