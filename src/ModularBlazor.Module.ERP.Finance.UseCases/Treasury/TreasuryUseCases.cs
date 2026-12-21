using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Treasury;

public sealed record AllocationDto(int DocumentId, string DocumentNumber, decimal Amount);

public sealed record TreasurySummaryDto(
    int Id, TreasuryKind Kind, string? Number, TreasuryStatus Status, DateOnly Date, string PartyCode, string PartyNameEn, string PartyNameAr,
    string Currency, string BankAccountCode, decimal Amount, decimal WithholdingAmount, decimal Advance);

public sealed record TreasuryDto(
    int Id, TreasuryKind Kind, string? Number, TreasuryStatus Status, DateOnly Date, string PartyCode, string PartyNameEn, string PartyNameAr,
    string? PartyTaxNumber, string Currency, string BankAccountCode, decimal Amount, string? WithholdingCode, decimal WithholdingRate,
    decimal WithholdingBase, decimal WithholdingAmount, decimal Settled, decimal Allocated, decimal Advance, string? Reference, string? Notes,
    string? EntryNumber, string? CreatedBy, string? ApprovedBy, string? PostedBy, DateTimeOffset? PostedAt, int Version,
    IReadOnlyList<AllocationDto> Allocations)
{
    public static TreasuryDto From(TreasuryDocument d) => new(
        d.Id, d.Kind, d.Number, d.Status, d.Date, d.PartyCode, d.PartyNameEn, d.PartyNameAr, d.PartyTaxNumber, d.Currency, d.BankAccountCode,
        d.Amount, d.WithholdingCode, d.WithholdingRate, d.WithholdingBase, d.WithholdingAmount, d.Settled, d.Allocated, d.Advance, d.Reference,
        d.Notes, d.EntryNumber, d.CreatedBy, d.ApprovedBy, d.PostedBy, d.PostedAt, d.Version,
        [.. d.Allocations.Select(a => new AllocationDto(a.DocumentId, a.DocumentNumber, a.Amount))]);

    public static TreasurySummaryDto Summary(TreasuryDocument d) => new(d.Id, d.Kind, d.Number, d.Status, d.Date, d.PartyCode, d.PartyNameEn,
        d.PartyNameAr, d.Currency, d.BankAccountCode, d.Amount, d.WithholdingAmount, d.Advance);
}

public sealed record TreasuryPageDto(IReadOnlyList<TreasurySummaryDto> Items, int Total);

public sealed record ListTreasuryQuery(string Company, TreasuryKind? Kind, TreasuryStatus? Status, string? Party, int Skip, int Take)
    : IQuery<Result<TreasuryPageDto>>;

public sealed class ListTreasuryHandler(IReadRepository<TreasuryDocument> documents) : IQueryHandler<ListTreasuryQuery, Result<TreasuryPageDto>>
{
    public const int MaxTake = 100;

    public async ValueTask<Result<TreasuryPageDto>> Handle(ListTreasuryQuery query, CancellationToken ct)
    {
        var company = query.Company.ToUpperInvariant();
        var party = string.IsNullOrWhiteSpace(query.Party) ? null : query.Party.Trim().ToUpperInvariant();
        var page = await documents.ListAsync(
            new TreasuryPageSpec(company, query.Kind, query.Status, party, Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxTake)), ct);
        return new TreasuryPageDto([.. page.Select(TreasuryDto.Summary)], await documents.CountAsync(new TreasuryCountSpec(company, query.Kind, query.Status, party), ct));
    }
}

public sealed record GetTreasuryQuery(string Company, int Id) : IQuery<Result<TreasuryDto>>;

public sealed class GetTreasuryHandler(IReadRepository<TreasuryDocument> documents) : IQueryHandler<GetTreasuryQuery, Result<TreasuryDto>>
{
    public async ValueTask<Result<TreasuryDto>> Handle(GetTreasuryQuery query, CancellationToken ct) =>
        await documents.FirstOrDefaultAsync(new TreasuryDocumentSpec(query.Company.ToUpperInvariant(), query.Id), ct) is { } document
            ? TreasuryDto.From(document)
            : Result<TreasuryDto>.NotFound("There is no such document.");
}

/// <summary>The invoices (for a receipt) or bills (for a payment) of a party that have something left to settle.</summary>
public sealed record ListOpenItemsQuery(string Company, TreasuryKind Kind, string Party, int ExceptId) : IQuery<Result<IReadOnlyList<OpenItem>>>;

public sealed class ListOpenItemsHandler(IOpenItems items) : IQueryHandler<ListOpenItemsQuery, Result<IReadOnlyList<OpenItem>>>
{
    public async ValueTask<Result<IReadOnlyList<OpenItem>>> Handle(ListOpenItemsQuery query, CancellationToken ct) =>
        Result<IReadOnlyList<OpenItem>>.Success(
            await items.ListAsync(query.Company.ToUpperInvariant(), query.Kind, query.Party.Trim().ToUpperInvariant(), query.ExceptId, ct));
}

public sealed record WithholdingChoiceDto(string Code, string NameEn, string NameAr, decimal Rate);

public sealed record ListWithholdingCodesQuery : IQuery<Result<IReadOnlyList<WithholdingChoiceDto>>>;

public sealed class ListWithholdingCodesHandler(ITaxCodeLookup taxes) : IQueryHandler<ListWithholdingCodesQuery, Result<IReadOnlyList<WithholdingChoiceDto>>>
{
    public async ValueTask<Result<IReadOnlyList<WithholdingChoiceDto>>> Handle(ListWithholdingCodesQuery query, CancellationToken ct)
    {
        try
        {
            return Result<IReadOnlyList<WithholdingChoiceDto>>.Success(
                [.. (await taxes.ListAsync(ct)).Where(t => t.IsActive && string.Equals(t.Kind, "Withholding", StringComparison.OrdinalIgnoreCase))
                    .Select(t => new WithholdingChoiceDto(t.Code, t.NameEn, t.NameAr, t.Rate))]);
        }
        catch (MasterDataUnavailableException)
        {
            return Result<IReadOnlyList<WithholdingChoiceDto>>.Unavailable("MasterData cannot be reached. Try again later.");
        }
    }
}

/// <param name="Allocations">Which invoices or bills it settles and how much of each; what is left over stays as an advance.</param>
public sealed record CreateTreasuryCommand(
    string Company, TreasuryKind Kind, string? PartyCode, string? BankAccountCode, DateOnly Date, decimal Amount, string? WithholdingCode,
    decimal? WithholdingBase, IReadOnlyList<AllocationLine> Allocations, string? Reference, string? Notes) : ICommand<Result<TreasuryDto>>;

public sealed class CreateTreasuryHandler(
    IRepository<TreasuryDocument> documents, CompanyDirectory companies, TreasuryInputs inputs, IAccessScopes access)
    : ICommandHandler<CreateTreasuryCommand, Result<TreasuryDto>>
{
    public async ValueTask<Result<TreasuryDto>> Handle(CreateTreasuryCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, TreasuryDto>();
        var company = found.Value;
        if (!company.IsActive) return Result<TreasuryDto>.Conflict($"The company {company.Code} is not active.");

        var prepared = await inputs.PrepareAsync(company.Code, command.Kind, command.PartyCode ?? "", command.BankAccountCode ?? "", command.WithholdingCode,
            command.WithholdingBase, command.Allocations, 0, ct);
        if (!prepared.IsSuccess) return prepared.As<PreparedTreasury, TreasuryDto>();

        var document = TreasuryDocument.Create(command.Kind, company.Code, company.BaseCurrency, prepared.Value.Party, command.BankAccountCode!, command.Date,
            command.Amount, prepared.Value.Withholding, prepared.Value.Allocations, command.Reference, command.Notes, access.UserId);
        await documents.AddAsync(document, ct);
        return TreasuryDto.From(document);
    }
}

public sealed record UpdateTreasuryCommand(
    string Company, int Id, int Version, string? PartyCode, string? BankAccountCode, DateOnly Date, decimal Amount, string? WithholdingCode,
    decimal? WithholdingBase, IReadOnlyList<AllocationLine> Allocations, string? Reference, string? Notes) : ICommand<Result<TreasuryDto>>;

public sealed class UpdateTreasuryHandler(IRepository<TreasuryDocument> documents, TreasuryInputs inputs) : ICommandHandler<UpdateTreasuryCommand, Result<TreasuryDto>>
{
    public async ValueTask<Result<TreasuryDto>> Handle(UpdateTreasuryCommand command, CancellationToken ct)
    {
        var company = command.Company.ToUpperInvariant();
        if (await documents.FirstOrDefaultAsync(new TreasuryDocumentSpec(company, command.Id), ct) is not { } document)
            return Result<TreasuryDto>.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result<TreasuryDto>.Conflict(Stale.Message("The document"));
        if (document.Status != TreasuryStatus.Draft) return Result<TreasuryDto>.Conflict($"{document.Number ?? "The document"} is not a draft, so it cannot be changed.");

        var prepared = await inputs.PrepareAsync(company, document.Kind, command.PartyCode ?? "", command.BankAccountCode ?? "", command.WithholdingCode,
            command.WithholdingBase, command.Allocations, document.Id, ct);
        if (!prepared.IsSuccess) return prepared.As<PreparedTreasury, TreasuryDto>();

        document.Update(prepared.Value.Party, command.BankAccountCode!, command.Date, command.Amount, prepared.Value.Withholding, prepared.Value.Allocations,
            command.Reference, command.Notes);
        await documents.UpdateAsync(document, ct);
        return TreasuryDto.From(document);
    }
}

public sealed record DeleteTreasuryCommand(string Company, int Id, int Version) : ICommand<Result>;

public sealed class DeleteTreasuryHandler(IRepository<TreasuryDocument> documents) : ICommandHandler<DeleteTreasuryCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteTreasuryCommand command, CancellationToken ct)
    {
        if (await documents.FirstOrDefaultAsync(new TreasuryDocumentSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } document)
            return Result.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result.Conflict(Stale.Message("The document"));
        if (document.Status != TreasuryStatus.Draft) return Result.Conflict($"{document.Number ?? "The document"} is not a draft and stays.");

        await documents.DeleteAsync(document, ct);
        return Result.Success();
    }
}

/// <summary>Approves a draft once the books can take it: its rules, accounts and what it settles.</summary>
public sealed record ApproveTreasuryCommand(string Company, int Id, int Version) : ICommand<Result<TreasuryDto>>;

public sealed class ApproveTreasuryHandler(
    IRepository<TreasuryDocument> documents, TreasuryBooking booking, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<ApproveTreasuryCommand, Result<TreasuryDto>>
{
    public async ValueTask<Result<TreasuryDto>> Handle(ApproveTreasuryCommand command, CancellationToken ct)
    {
        if (await documents.FirstOrDefaultAsync(new TreasuryDocumentSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } document)
            return Result<TreasuryDto>.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result<TreasuryDto>.Conflict(Stale.Message("The document"));
        if (document.Status != TreasuryStatus.Draft) return Result<TreasuryDto>.Conflict($"The document is already {document.Status.ToString().ToLowerInvariant()}.");

        if (document.Kind == TreasuryKind.Payment && (access.UserId is null || string.Equals(access.UserId, document.CreatedBy, StringComparison.Ordinal)))
            return Result<TreasuryDto>.Conflict("A payment is approved by someone other than the one who wrote it.");

        var (_, refusal) = await booking.BuildAsync(document, null, access.UserId, ct);
        refusal ??= await booking.CheckAllocationsAsync(document, ct);
        if (refusal is not null) return refusal.ToResult<TreasuryDto>();

        document.Approve(access.UserId, clock.GetUtcNow());
        await documents.UpdateAsync(document, ct);
        return TreasuryDto.From(document);
    }
}

public sealed record ReturnTreasuryToDraftCommand(string Company, int Id, int Version) : ICommand<Result<TreasuryDto>>;

public sealed class ReturnTreasuryToDraftHandler(IRepository<TreasuryDocument> documents) : ICommandHandler<ReturnTreasuryToDraftCommand, Result<TreasuryDto>>
{
    public async ValueTask<Result<TreasuryDto>> Handle(ReturnTreasuryToDraftCommand command, CancellationToken ct)
    {
        if (await documents.FirstOrDefaultAsync(new TreasuryDocumentSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } document)
            return Result<TreasuryDto>.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result<TreasuryDto>.Conflict(Stale.Message("The document"));
        if (document.Status != TreasuryStatus.Approved) return Result<TreasuryDto>.Conflict("Only an approved document is returned to a draft.");

        document.ReturnToDraft();
        await documents.UpdateAsync(document, ct);
        return TreasuryDto.From(document);
    }
}

/// <summary>Posts an approved receipt or payment: its number, then its journal entry, in one transaction; a refusal gives the number back.</summary>
public sealed record PostTreasuryCommand(string Company, int Id, int Version) : ICommand<Result<TreasuryDto>>;

public sealed class PostTreasuryHandler(
    IRepository<TreasuryDocument> documents, IRepository<JournalEntry> entries, TreasuryBooking booking, Poster poster, IDocumentNumbers numbers,
    ITransactions transactions, IIntegrationEvents events, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<PostTreasuryCommand, Result<TreasuryDto>>
{
    public async ValueTask<Result<TreasuryDto>> Handle(PostTreasuryCommand command, CancellationToken ct) =>
        await transactions.RunAsync<Result<TreasuryDto>>(async token =>
        {
            if (await documents.FirstOrDefaultAsync(new TreasuryDocumentSpec(command.Company.ToUpperInvariant(), command.Id), token) is not { } document)
                return Result<TreasuryDto>.NotFound("There is no such document.");
            if (document.Version != command.Version) return Result<TreasuryDto>.Conflict(Stale.Message("The document"));
            if (document.Status != TreasuryStatus.Approved)
                return Result<TreasuryDto>.Conflict(document.Status == TreasuryStatus.Posted ? $"{document.Number} is already posted." : "Approve the document before posting it.");

            if (await booking.CheckAllocationsAsync(document, token) is { } allocation) return allocation.ToResult<TreasuryDto>();

            var type = TreasuryBooking.RuleType(document.Kind);
            var number = await numbers.NextAsync(document.CompanyCode, type, document.Date, token);

            var (entry, refusal) = await booking.BuildAsync(document, number, access.UserId, token);
            refusal ??= await poster.PostAsync(entry!, token);
            if (refusal is not null) return refusal.ToResult<TreasuryDto>();

            document.Post(number, entry!.Number!, access.UserId, clock.GetUtcNow());
            events.Publish(FinanceEvents.TreasuryPosted,
                new TreasuryPosted(document.CompanyCode, document.Kind == TreasuryKind.Receipt ? "receipt" : "payment", number, document.Date, document.PartyCode,
                    document.BankAccountCode, document.Currency, document.Amount, document.WithholdingAmount, document.Advance, entry.Number!,
                    [.. document.Allocations.Select(a => new AllocationDto(a.DocumentId, a.DocumentNumber, a.Amount))]),
                $"treasury:{document.CompanyCode}:{number}");
            await entries.AddAsync(entry, token); // one SaveChanges: the entry and the document's new state
            return TreasuryDto.From(document);
        }, ct);
}
