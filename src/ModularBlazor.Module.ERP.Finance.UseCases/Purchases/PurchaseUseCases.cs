using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Currencies;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Purchases;

public sealed record PurchaseLineDto(
    int LineNumber, string Description, decimal Quantity, decimal UnitPrice, decimal DiscountPercent, string? TaxCode, decimal TaxRate,
    string ExpenseAccount, decimal Net, decimal Tax, decimal Total, string? OrderNumber, int? OrderLine, decimal? OrderUnitPrice,
    decimal MatchedValue, decimal PriceVariance, string? ProjectCode,
    decimal? ForeignUnitPrice = null, decimal? ForeignNet = null, decimal? ForeignTax = null, decimal? ForeignTotal = null);

public sealed record PurchaseSummaryDto(
    int Id, PurchaseKind Kind, string? Number, PurchaseStatus Status, DateOnly Date, DateOnly DueDate, string PartyCode, string PartyNameEn,
    string PartyNameAr, string Currency, decimal Net, decimal Tax, decimal Gross, string? OriginalNumber, string SupplierNumber,
    string? ForeignCurrency = null, decimal? ForeignGross = null);

public sealed record PurchaseDto(
    int Id, PurchaseKind Kind, string? Number, PurchaseStatus Status, DateOnly Date, DateOnly DueDate, string PartyCode, string PartyNameEn,
    string PartyNameAr, string? PartyTaxNumber, string SupplierNumber, string Currency, string? PaymentTermCode, string? Reference, string? Notes,
    int? OriginalId, string? OriginalNumber, decimal Net, decimal Tax, decimal Gross, string? EntryNumber, string? CreatedBy,
    string? ApprovedBy, string? PostedBy, DateTimeOffset? PostedAt, int Version, IReadOnlyList<PurchaseLineDto> Lines,
    string? ForeignCurrency = null, decimal? ExchangeRate = null, decimal? ForeignNet = null, decimal? ForeignTax = null, decimal? ForeignGross = null)
{
    public static PurchaseDto From(PurchaseDocument d) => new(
        d.Id, d.Kind, d.Number, d.Status, d.Date, d.DueDate, d.PartyCode, d.PartyNameEn, d.PartyNameAr, d.PartyTaxNumber, d.SupplierNumber, d.Currency,
        d.PaymentTermCode, d.Reference, d.Notes, d.OriginalId, d.OriginalNumber, d.NetTotal, d.TaxTotal, d.GrossTotal, d.EntryNumber,
        d.CreatedBy, d.ApprovedBy, d.PostedBy, d.PostedAt, d.Version,
        [.. d.Lines.OrderBy(l => l.LineNumber).Select(l => new PurchaseLineDto(l.LineNumber, l.Description, l.Quantity, l.UnitPrice,
            l.DiscountPercent, l.TaxCode, l.TaxRate, l.ExpenseAccount, l.Net, l.Tax, l.Total, l.OrderNumber, l.OrderLine, l.OrderUnitPrice, l.MatchedValue,
            l.PriceVariance, l.ProjectCode, l.ForeignUnitPrice, l.ForeignNet, l.ForeignTax, l.ForeignTotal))],
        d.ForeignCurrency, d.ExchangeRate, d.ForeignNetTotal, d.ForeignTaxTotal, d.ForeignGrossTotal);

    public static PurchaseSummaryDto Summary(PurchaseDocument d) => new(d.Id, d.Kind, d.Number, d.Status, d.Date, d.DueDate, d.PartyCode,
        d.PartyNameEn, d.PartyNameAr, d.Currency, d.NetTotal, d.TaxTotal, d.GrossTotal, d.OriginalNumber, d.SupplierNumber, d.ForeignCurrency, d.ForeignGrossTotal);
}

public sealed record PurchasePageDto(IReadOnlyList<PurchaseSummaryDto> Items, int Total);

public sealed record ListPurchasesQuery(string Company, PurchaseKind? Kind, PurchaseStatus? Status, string? Party, int Skip, int Take)
    : IQuery<Result<PurchasePageDto>>;

public sealed class ListPurchasesHandler(IReadRepository<PurchaseDocument> documents) : IQueryHandler<ListPurchasesQuery, Result<PurchasePageDto>>
{
    public const int MaxTake = 100;

    public async ValueTask<Result<PurchasePageDto>> Handle(ListPurchasesQuery query, CancellationToken ct)
    {
        var company = query.Company.ToUpperInvariant();
        var party = string.IsNullOrWhiteSpace(query.Party) ? null : query.Party.Trim().ToUpperInvariant();
        var page = await documents.ListAsync(
            new PurchasePageSpec(company, query.Kind, query.Status, party, Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxTake)), ct);
        return new PurchasePageDto([.. page.Select(PurchaseDto.Summary)], await documents.CountAsync(new PurchaseCountSpec(company, query.Kind, query.Status, party), ct));
    }
}

public sealed record GetPurchaseQuery(string Company, int Id) : IQuery<Result<PurchaseDto>>;

public sealed class GetPurchaseHandler(IReadRepository<PurchaseDocument> documents) : IQueryHandler<GetPurchaseQuery, Result<PurchaseDto>>
{
    public async ValueTask<Result<PurchaseDto>> Handle(GetPurchaseQuery query, CancellationToken ct) =>
        await documents.FirstOrDefaultAsync(new PurchaseDocumentSpec(query.Company.ToUpperInvariant(), query.Id), ct) is { } document
            ? PurchaseDto.From(document)
            : Result<PurchaseDto>.NotFound("There is no such document.");
}

/// <param name="OriginalId">For a debit note: the posted bill it takes back from. Its supplier is the debit note's supplier.</param>
/// <param name="DueDate">Left out, it is worked out from the payment term (the supplier's, unless one is given).</param>
public sealed record CreatePurchaseCommand(
    string Company, PurchaseKind Kind, string? PartyCode, string? SupplierNumber, DateOnly Date, DateOnly? DueDate, string? PaymentTermCode, string? Reference,
    string? Notes, int? OriginalId, IReadOnlyList<PurchaseLineInput> Lines, string? ForeignCurrency = null, decimal? Rate = null) : ICommand<Result<PurchaseDto>>;

public sealed class CreatePurchaseHandler(
    IRepository<PurchaseDocument> documents, CompanyDirectory companies, PurchaseInputs inputs, PurchaseBooking booking, BillMatching matching, IAccessScopes access, DocumentCurrency currency)
    : ICommandHandler<CreatePurchaseCommand, Result<PurchaseDto>>
{
    public async ValueTask<Result<PurchaseDto>> Handle(CreatePurchaseCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, PurchaseDto>();
        var company = found.Value;
        if (!company.IsActive) return Result<PurchaseDto>.Conflict($"The company {company.Code} is not active.");

        var partyCode = command.PartyCode;
        string? originalNumber = null;
        ForeignTerms? originalTerms = null;
        var hasOriginal = false;
        if (command.Kind == PurchaseKind.DebitNote && command.OriginalId is { } originalId)
        {
            var original = await documents.FirstOrDefaultAsync(new PurchaseDocumentSpec(company.Code, originalId), ct);
            if (original is null || original.Kind != PurchaseKind.Bill || original.Status != PurchaseStatus.Posted)
                return Result<PurchaseDto>.Conflict("A debit note takes back from a posted bill.");
            (partyCode, originalNumber) = (original.PartyCode, original.Number);
            hasOriginal = true;
            originalTerms = original.ForeignCurrency is null ? null : new ForeignTerms(original.ForeignCurrency, original.ExchangeRate!.Value);
        }

        var (terms, refusal) = await currency.ResolveAsync(company.BaseCurrency, command.ForeignCurrency, command.Rate, command.Date, hasOriginal, originalTerms, ct);
        if (refusal is not null) return Result<PurchaseDto>.Conflict(refusal);

        var prepared = await inputs.PrepareAsync(company.Code, partyCode ?? "", command.Date, command.DueDate, command.PaymentTermCode, command.Lines, ct);
        if (!prepared.IsSuccess) return prepared.As<PreparedPurchase, PurchaseDto>();

        var matched = await matching.PrepareAsync(company.Code, prepared.Value.Party.Code, command.Kind, command.Lines, ct);
        if (!matched.IsSuccess) return matched.As<IReadOnlyList<PurchaseLineInput>, PurchaseDto>();

        if (await booking.IsDuplicateAsync(company.Code, prepared.Value.Party.Code, command.Kind, command.SupplierNumber, 0, ct))
            return Result<PurchaseDto>.Conflict($"The supplier's number {command.SupplierNumber!.Trim()} was already entered for {prepared.Value.Party.Code}.");

        var document = PurchaseDocument.Create(command.Kind, company.Code, company.BaseCurrency, prepared.Value.Party, command.SupplierNumber, command.Date,
            prepared.Value.DueDate, prepared.Value.PaymentTermCode, command.Reference, command.Notes, command.OriginalId, originalNumber,
            matched.Value, prepared.Value.Rates, access.UserId, terms);
        await documents.AddAsync(document, ct);
        return PurchaseDto.From(document);
    }
}

public sealed record UpdatePurchaseCommand(
    string Company, int Id, int Version, string? PartyCode, string? SupplierNumber, DateOnly Date, DateOnly? DueDate, string? PaymentTermCode, string? Reference,
    string? Notes, IReadOnlyList<PurchaseLineInput> Lines, string? ForeignCurrency = null, decimal? Rate = null) : ICommand<Result<PurchaseDto>>;

public sealed class UpdatePurchaseHandler(IRepository<PurchaseDocument> documents, PurchaseInputs inputs, PurchaseBooking booking, BillMatching matching, DocumentCurrency currency) : ICommandHandler<UpdatePurchaseCommand, Result<PurchaseDto>>
{
    public async ValueTask<Result<PurchaseDto>> Handle(UpdatePurchaseCommand command, CancellationToken ct)
    {
        var company = command.Company.ToUpperInvariant();
        if (await documents.FirstOrDefaultAsync(new PurchaseDocumentSpec(company, command.Id), ct) is not { } document)
            return Result<PurchaseDto>.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result<PurchaseDto>.Conflict(Stale.Message("The document"));
        if (document.Status != PurchaseStatus.Draft) return Result<PurchaseDto>.Conflict($"{document.Number ?? "The document"} is not a draft, so it cannot be changed.");

        PurchaseDocument? original = null;
        if (document.Kind == PurchaseKind.DebitNote && document.OriginalId is { } originalId)
            original = await documents.FirstOrDefaultAsync(new PurchaseDocumentSpec(company, originalId), ct);
        var (terms, refusal) = await currency.ResolveAsync(document.Currency, command.ForeignCurrency, command.Rate, command.Date, document.Kind == PurchaseKind.DebitNote,
            original?.ForeignCurrency is null ? null : new ForeignTerms(original.ForeignCurrency, original.ExchangeRate!.Value), ct);
        if (refusal is not null) return Result<PurchaseDto>.Conflict(refusal);

        // A debit note keeps the supplier of its bill.
        var partyCode = document.Kind == PurchaseKind.DebitNote ? document.PartyCode : command.PartyCode;
        var prepared = await inputs.PrepareAsync(company, partyCode ?? "", command.Date, command.DueDate, command.PaymentTermCode, command.Lines, ct);
        if (!prepared.IsSuccess) return prepared.As<PreparedPurchase, PurchaseDto>();

        var matched = await matching.PrepareAsync(company, prepared.Value.Party.Code, document.Kind, command.Lines, ct);
        if (!matched.IsSuccess) return matched.As<IReadOnlyList<PurchaseLineInput>, PurchaseDto>();

        if (await booking.IsDuplicateAsync(company, prepared.Value.Party.Code, document.Kind, command.SupplierNumber, document.Id, ct))
            return Result<PurchaseDto>.Conflict($"The supplier's number {command.SupplierNumber!.Trim()} was already entered for {prepared.Value.Party.Code}.");

        document.Update(prepared.Value.Party, command.SupplierNumber, command.Date, prepared.Value.DueDate, prepared.Value.PaymentTermCode, command.Reference,
            command.Notes, matched.Value, prepared.Value.Rates, terms);
        await documents.UpdateAsync(document, ct);
        return PurchaseDto.From(document);
    }
}

public sealed record DeletePurchaseCommand(string Company, int Id, int Version) : ICommand<Result>;

public sealed class DeletePurchaseHandler(IRepository<PurchaseDocument> documents) : ICommandHandler<DeletePurchaseCommand, Result>
{
    public async ValueTask<Result> Handle(DeletePurchaseCommand command, CancellationToken ct)
    {
        if (await documents.FirstOrDefaultAsync(new PurchaseDocumentSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } document)
            return Result.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result.Conflict(Stale.Message("The document"));
        if (document.Status != PurchaseStatus.Draft) return Result.Conflict($"{document.Number ?? "The document"} is not a draft and stays; correct it with a debit note.");

        await documents.DeleteAsync(document, ct);
        return Result.Success();
    }
}

/// <summary>Approves a draft once the books can take it: its rules, accounts and, for a debit note, its bill.</summary>
public sealed record ApprovePurchaseCommand(string Company, int Id, int Version) : ICommand<Result<PurchaseDto>>;

public sealed class ApprovePurchaseHandler(
    IRepository<PurchaseDocument> documents, PurchaseBooking booking, BillMatching matching, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<ApprovePurchaseCommand, Result<PurchaseDto>>
{
    public async ValueTask<Result<PurchaseDto>> Handle(ApprovePurchaseCommand command, CancellationToken ct)
    {
        if (await documents.FirstOrDefaultAsync(new PurchaseDocumentSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } document)
            return Result<PurchaseDto>.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result<PurchaseDto>.Conflict(Stale.Message("The document"));
        if (document.Status != PurchaseStatus.Draft) return Result<PurchaseDto>.Conflict($"The document is already {document.Status.ToString().ToLowerInvariant()}.");

        if (access.UserId is null || string.Equals(access.UserId, document.CreatedBy, StringComparison.Ordinal))
            return Result<PurchaseDto>.Conflict("A document is approved by someone other than the one who wrote it.");
        if (await booking.IsDuplicateAsync(document.CompanyCode, document.PartyCode, document.Kind, document.SupplierNumber, document.Id, ct))
            return Result<PurchaseDto>.Conflict($"The supplier's number {document.SupplierNumber} was already entered for {document.PartyCode}.");

        if (await matching.CheckAsync(document, ct) is { } unmatched) return Result<PurchaseDto>.Conflict(unmatched);

        var (_, refusal) = await booking.BuildAsync(document, null, access.UserId, ct);
        refusal ??= await booking.CheckDebitNoteAsync(document, ct);
        if (refusal is not null) return refusal.ToResult<PurchaseDto>();

        document.Approve(access.UserId, clock.GetUtcNow());
        await documents.UpdateAsync(document, ct);
        return PurchaseDto.From(document);
    }
}

public sealed record ReturnPurchaseToDraftCommand(string Company, int Id, int Version) : ICommand<Result<PurchaseDto>>;

public sealed class ReturnPurchaseToDraftHandler(IRepository<PurchaseDocument> documents) : ICommandHandler<ReturnPurchaseToDraftCommand, Result<PurchaseDto>>
{
    public async ValueTask<Result<PurchaseDto>> Handle(ReturnPurchaseToDraftCommand command, CancellationToken ct)
    {
        if (await documents.FirstOrDefaultAsync(new PurchaseDocumentSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } document)
            return Result<PurchaseDto>.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result<PurchaseDto>.Conflict(Stale.Message("The document"));
        if (document.Status != PurchaseStatus.Approved) return Result<PurchaseDto>.Conflict("Only an approved document is returned to a draft.");

        document.ReturnToDraft();
        await documents.UpdateAsync(document, ct);
        return PurchaseDto.From(document);
    }
}

/// <summary>
/// Posts an approved document: its number (gap-free, per company and year), then its journal entry, in one transaction.
/// A refusal gives the number back.
/// </summary>
public sealed record PostPurchaseCommand(string Company, int Id, int Version) : ICommand<Result<PurchaseDto>>;

public sealed class PostPurchaseHandler(
    IRepository<PurchaseDocument> documents, IRepository<JournalEntry> entries, PurchaseBooking booking, BillMatching matching, Poster poster, IDocumentNumbers numbers,
    ITransactions transactions, IIntegrationEvents events, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<PostPurchaseCommand, Result<PurchaseDto>>
{
    public async ValueTask<Result<PurchaseDto>> Handle(PostPurchaseCommand command, CancellationToken ct) =>
        await transactions.RunAsync<Result<PurchaseDto>>(async token =>
        {
            if (await documents.FirstOrDefaultAsync(new PurchaseDocumentSpec(command.Company.ToUpperInvariant(), command.Id), token) is not { } document)
                return Result<PurchaseDto>.NotFound("There is no such document.");
            if (document.Version != command.Version) return Result<PurchaseDto>.Conflict(Stale.Message("The document"));
            if (document.Status != PurchaseStatus.Approved)
                return Result<PurchaseDto>.Conflict(document.Status == PurchaseStatus.Posted ? $"{document.Number} is already posted." : "Approve the document before posting it.");

            if (await booking.CheckDebitNoteAsync(document, token) is { } credit) return credit.ToResult<PurchaseDto>();

            // Another bill may have claimed the goods since this one was approved: look again, inside the transaction.
            var (unmatched, orders) = await matching.CheckLoadedAsync(document, token);
            if (unmatched is not null) return Result<PurchaseDto>.Conflict(unmatched);

            var type = document.Kind == PurchaseKind.Bill ? DocumentTypes.PurchaseBill : DocumentTypes.DebitNote;
            var number = await numbers.NextAsync(document.CompanyCode, type, document.Date, token);

            var (entry, refusal) = await booking.BuildAsync(document, number, access.UserId, token);
            refusal ??= await poster.PostAsync(entry!, token);
            if (refusal is not null) return refusal.ToResult<PurchaseDto>();

            document.Post(number, entry!.Number!, access.UserId, clock.GetUtcNow());
            BillMatching.Bill(events, document, number, orders);
            PostedEvents.Purchase(events, document);
            PostedEvents.Tax(events, document);
            await entries.AddAsync(entry, token); // one SaveChanges: the entry and the document's new state
            return PurchaseDto.From(document);
        }, ct);
}

public sealed record SupplierDto(string Code, string NameEn, string NameAr, string? TaxNumber, string? PaymentTermCode);

public sealed record SearchSuppliersQuery(string? Text, int Take = 20) : IQuery<Result<IReadOnlyList<SupplierDto>>>;

/// <summary>The suppliers to choose from on an bill, asked of MasterData as the caller.</summary>
public sealed class SearchSuppliersHandler(IPartyLookup parties) : IQueryHandler<SearchSuppliersQuery, Result<IReadOnlyList<SupplierDto>>>
{
    public async ValueTask<Result<IReadOnlyList<SupplierDto>>> Handle(SearchSuppliersQuery query, CancellationToken ct)
    {
        try
        {
            var found = await parties.SearchSuppliersAsync(query.Text, Math.Clamp(query.Take, 1, 50), ct);
            return Result<IReadOnlyList<SupplierDto>>.Success(
                [.. found.Select(p => new SupplierDto(p.Code, p.NameEn, p.NameAr, p.TaxRegistrationNumber, p.PaymentTermCode))]);
        }
        catch (MasterDataUnavailableException)
        {
            return Result<IReadOnlyList<SupplierDto>>.Unavailable("MasterData cannot be reached. Try again later.");
        }
    }
}
