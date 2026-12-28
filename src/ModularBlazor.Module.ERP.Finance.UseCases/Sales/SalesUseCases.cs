using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Currencies;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Sales;

public sealed record SalesLineDto(
    int LineNumber, string Description, decimal Quantity, decimal UnitPrice, decimal DiscountPercent, string? TaxCode, decimal TaxRate,
    string RevenueAccount, decimal Net, decimal Tax, decimal Total, string? OrderNumber, int? OrderLine, decimal? OrderUnitPrice, string? ItemCode = null,
    decimal? ForeignUnitPrice = null, decimal? ForeignNet = null, decimal? ForeignTax = null, decimal? ForeignTotal = null);

public sealed record SalesSummaryDto(
    int Id, SalesKind Kind, string? Number, SalesStatus Status, DateOnly Date, DateOnly DueDate, string PartyCode, string PartyNameEn,
    string PartyNameAr, string Currency, decimal Net, decimal Tax, decimal Gross, string? OriginalNumber, string? ForeignCurrency = null, decimal? ForeignGross = null);

public sealed record SalesDto(
    int Id, SalesKind Kind, string? Number, SalesStatus Status, DateOnly Date, DateOnly DueDate, string PartyCode, string PartyNameEn,
    string PartyNameAr, string? PartyTaxNumber, string Currency, string? PaymentTermCode, string? Reference, string? Notes,
    int? OriginalId, string? OriginalNumber, decimal Net, decimal Tax, decimal Gross, string? EntryNumber, string? CreatedBy,
    string? ApprovedBy, string? PostedBy, DateTimeOffset? PostedAt, int Version, IReadOnlyList<SalesLineDto> Lines, string? EtaStatus = null, string? EtaUuid = null,
    string? EtaLongId = null, string? EtaShareUrl = null, string? EtaReasons = null,
    string? ForeignCurrency = null, decimal? ExchangeRate = null, decimal? ForeignNet = null, decimal? ForeignTax = null, decimal? ForeignGross = null)
{
    public static SalesDto From(SalesDocument d) => new(
        d.Id, d.Kind, d.Number, d.Status, d.Date, d.DueDate, d.PartyCode, d.PartyNameEn, d.PartyNameAr, d.PartyTaxNumber, d.Currency,
        d.PaymentTermCode, d.Reference, d.Notes, d.OriginalId, d.OriginalNumber, d.NetTotal, d.TaxTotal, d.GrossTotal, d.EntryNumber,
        d.CreatedBy, d.ApprovedBy, d.PostedBy, d.PostedAt, d.Version,
        [.. d.Lines.OrderBy(l => l.LineNumber).Select(l => new SalesLineDto(l.LineNumber, l.Description, l.Quantity, l.UnitPrice,
            l.DiscountPercent, l.TaxCode, l.TaxRate, l.RevenueAccount, l.Net, l.Tax, l.Total, l.OrderNumber, l.OrderLine, l.OrderUnitPrice, l.ItemCode,
            l.ForeignUnitPrice, l.ForeignNet, l.ForeignTax, l.ForeignTotal))],
        d.EtaStatus, d.EtaUuid, d.EtaLongId, d.EtaShareUrl, d.EtaReasons,
        d.ForeignCurrency, d.ExchangeRate, d.ForeignNetTotal, d.ForeignTaxTotal, d.ForeignGrossTotal);

    public static SalesSummaryDto Summary(SalesDocument d) => new(d.Id, d.Kind, d.Number, d.Status, d.Date, d.DueDate, d.PartyCode,
        d.PartyNameEn, d.PartyNameAr, d.Currency, d.NetTotal, d.TaxTotal, d.GrossTotal, d.OriginalNumber, d.ForeignCurrency, d.ForeignGrossTotal);
}

public sealed record SalesPageDto(IReadOnlyList<SalesSummaryDto> Items, int Total);

public sealed record ListSalesQuery(string Company, SalesKind? Kind, SalesStatus? Status, string? Party, int Skip, int Take)
    : IQuery<Result<SalesPageDto>>;

public sealed class ListSalesHandler(IReadRepository<SalesDocument> documents) : IQueryHandler<ListSalesQuery, Result<SalesPageDto>>
{
    public const int MaxTake = 100;

    public async ValueTask<Result<SalesPageDto>> Handle(ListSalesQuery query, CancellationToken ct)
    {
        var company = query.Company.ToUpperInvariant();
        var party = string.IsNullOrWhiteSpace(query.Party) ? null : query.Party.Trim().ToUpperInvariant();
        var page = await documents.ListAsync(
            new SalesPageSpec(company, query.Kind, query.Status, party, Math.Max(query.Skip, 0), Math.Clamp(query.Take, 1, MaxTake)), ct);
        return new SalesPageDto([.. page.Select(SalesDto.Summary)], await documents.CountAsync(new SalesCountSpec(company, query.Kind, query.Status, party), ct));
    }
}

public sealed record GetSalesQuery(string Company, int Id) : IQuery<Result<SalesDto>>;

public sealed class GetSalesHandler(IReadRepository<SalesDocument> documents) : IQueryHandler<GetSalesQuery, Result<SalesDto>>
{
    public async ValueTask<Result<SalesDto>> Handle(GetSalesQuery query, CancellationToken ct) =>
        await documents.FirstOrDefaultAsync(new SalesDocumentSpec(query.Company.ToUpperInvariant(), query.Id), ct) is { } document
            ? SalesDto.From(document)
            : Result<SalesDto>.NotFound("There is no such document.");
}

/// <param name="OriginalId">For a credit note: the posted invoice it takes back from. Its customer is the credit note's customer.</param>
/// <param name="DueDate">Left out, it is worked out from the payment term (the customer's, unless one is given).</param>
public sealed record CreateSalesCommand(
    string Company, SalesKind Kind, string? PartyCode, DateOnly Date, DateOnly? DueDate, string? PaymentTermCode, string? Reference,
    string? Notes, int? OriginalId, IReadOnlyList<SalesLineInput> Lines, string? ForeignCurrency = null, decimal? Rate = null) : ICommand<Result<SalesDto>>;

public sealed class CreateSalesHandler(
    IRepository<SalesDocument> documents, CompanyDirectory companies, SalesInputs inputs, InvoiceMatching matching, IAccessScopes access, DocumentCurrency currency)
    : ICommandHandler<CreateSalesCommand, Result<SalesDto>>
{
    public async ValueTask<Result<SalesDto>> Handle(CreateSalesCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, SalesDto>();
        var company = found.Value;
        if (!company.IsActive) return Result<SalesDto>.Conflict($"The company {company.Code} is not active.");

        var partyCode = command.PartyCode;
        string? originalNumber = null;
        ForeignTerms? originalTerms = null;
        var hasOriginal = false;
        if (command.Kind == SalesKind.CreditNote && command.OriginalId is { } originalId)
        {
            var original = await documents.FirstOrDefaultAsync(new SalesDocumentSpec(company.Code, originalId), ct);
            if (original is null || original.Kind != SalesKind.Invoice || original.Status != SalesStatus.Posted)
                return Result<SalesDto>.Conflict("A credit note takes back from a posted invoice.");
            (partyCode, originalNumber) = (original.PartyCode, original.Number);
            hasOriginal = true;
            originalTerms = original.ForeignCurrency is null ? null : new ForeignTerms(original.ForeignCurrency, original.ExchangeRate!.Value);
        }

        var (terms, refusal) = await currency.ResolveAsync(company.BaseCurrency, command.ForeignCurrency, command.Rate, command.Date, hasOriginal, originalTerms, ct);
        if (refusal is not null) return Result<SalesDto>.Conflict(refusal);

        var prepared = await inputs.PrepareAsync(company.Code, partyCode ?? "", command.Date, command.DueDate, command.PaymentTermCode, command.Lines, ct);
        if (!prepared.IsSuccess) return prepared.As<PreparedSales, SalesDto>();

        var matched = await matching.PrepareAsync(company.Code, prepared.Value.Party.Code, command.Kind, command.Lines, ct);
        if (!matched.IsSuccess) return matched.As<IReadOnlyList<SalesLineInput>, SalesDto>();

        var document = SalesDocument.Create(command.Kind, company.Code, company.BaseCurrency, prepared.Value.Party, command.Date,
            prepared.Value.DueDate, prepared.Value.PaymentTermCode, command.Reference, command.Notes, command.OriginalId, originalNumber,
            matched.Value, prepared.Value.Rates, access.UserId, terms);
        await documents.AddAsync(document, ct);
        return SalesDto.From(document);
    }
}

public sealed record UpdateSalesCommand(
    string Company, int Id, int Version, string? PartyCode, DateOnly Date, DateOnly? DueDate, string? PaymentTermCode, string? Reference,
    string? Notes, IReadOnlyList<SalesLineInput> Lines, string? ForeignCurrency = null, decimal? Rate = null) : ICommand<Result<SalesDto>>;

public sealed class UpdateSalesHandler(IRepository<SalesDocument> documents, SalesInputs inputs, InvoiceMatching matching, DocumentCurrency currency) : ICommandHandler<UpdateSalesCommand, Result<SalesDto>>
{
    public async ValueTask<Result<SalesDto>> Handle(UpdateSalesCommand command, CancellationToken ct)
    {
        var company = command.Company.ToUpperInvariant();
        if (await documents.FirstOrDefaultAsync(new SalesDocumentSpec(company, command.Id), ct) is not { } document)
            return Result<SalesDto>.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result<SalesDto>.Conflict(Stale.Message("The document"));
        if (document.Status != SalesStatus.Draft) return Result<SalesDto>.Conflict($"{document.Number ?? "The document"} is not a draft, so it cannot be changed.");

        SalesDocument? original = null;
        if (document.Kind == SalesKind.CreditNote && document.OriginalId is { } originalId)
            original = await documents.FirstOrDefaultAsync(new SalesDocumentSpec(company, originalId), ct);
        var (terms, refusal) = await currency.ResolveAsync(document.Currency, command.ForeignCurrency, command.Rate, command.Date, document.Kind == SalesKind.CreditNote,
            original?.ForeignCurrency is null ? null : new ForeignTerms(original.ForeignCurrency, original.ExchangeRate!.Value), ct);
        if (refusal is not null) return Result<SalesDto>.Conflict(refusal);

        // A credit note keeps the customer of its invoice.
        var partyCode = document.Kind == SalesKind.CreditNote ? document.PartyCode : command.PartyCode;
        var prepared = await inputs.PrepareAsync(company, partyCode ?? "", command.Date, command.DueDate, command.PaymentTermCode, command.Lines, ct);
        if (!prepared.IsSuccess) return prepared.As<PreparedSales, SalesDto>();

        var matched = await matching.PrepareAsync(company, prepared.Value.Party.Code, document.Kind, command.Lines, ct);
        if (!matched.IsSuccess) return matched.As<IReadOnlyList<SalesLineInput>, SalesDto>();

        document.Update(prepared.Value.Party, command.Date, prepared.Value.DueDate, prepared.Value.PaymentTermCode, command.Reference,
            command.Notes, matched.Value, prepared.Value.Rates, terms);
        await documents.UpdateAsync(document, ct);
        return SalesDto.From(document);
    }
}

public sealed record DeleteSalesCommand(string Company, int Id, int Version) : ICommand<Result>;

public sealed class DeleteSalesHandler(IRepository<SalesDocument> documents, IIntegrationEvents events) : ICommandHandler<DeleteSalesCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteSalesCommand command, CancellationToken ct)
    {
        if (await documents.FirstOrDefaultAsync(new SalesDocumentSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } document)
            return Result.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result.Conflict(Stale.Message("The document"));
        if (document.Status != SalesStatus.Draft) return Result.Conflict($"{document.Number ?? "The document"} is not a draft and stays; correct it with a credit note.");

        if (document.Reference is { } reference)
            events.Publish(FinanceEvents.SalesDraftRemoved, new SalesDraftRemoved(document.CompanyCode, reference), $"sales-draft:{document.CompanyCode}:{document.Id}");
        await documents.DeleteAsync(document, ct);
        return Result.Success();
    }
}

/// <summary>Approves a draft once the books can take it: its rules, accounts and, for a credit note, its invoice.</summary>
public sealed record ApproveSalesCommand(string Company, int Id, int Version) : ICommand<Result<SalesDto>>;

public sealed class ApproveSalesHandler(
    IRepository<SalesDocument> documents, SalesBooking booking, InvoiceMatching matching, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<ApproveSalesCommand, Result<SalesDto>>
{
    public async ValueTask<Result<SalesDto>> Handle(ApproveSalesCommand command, CancellationToken ct)
    {
        if (await documents.FirstOrDefaultAsync(new SalesDocumentSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } document)
            return Result<SalesDto>.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result<SalesDto>.Conflict(Stale.Message("The document"));
        if (document.Status != SalesStatus.Draft) return Result<SalesDto>.Conflict($"The document is already {document.Status.ToString().ToLowerInvariant()}.");

        if (await matching.CheckAsync(document, ct) is { } unmatched) return Result<SalesDto>.Conflict(unmatched);

        var (_, refusal) = await booking.BuildAsync(document, null, access.UserId, ct);
        refusal ??= await booking.CheckCreditAsync(document, ct);
        if (refusal is not null) return refusal.ToResult<SalesDto>();

        document.Approve(access.UserId, clock.GetUtcNow());
        await documents.UpdateAsync(document, ct);
        return SalesDto.From(document);
    }
}

public sealed record ReturnSalesToDraftCommand(string Company, int Id, int Version) : ICommand<Result<SalesDto>>;

public sealed class ReturnSalesToDraftHandler(IRepository<SalesDocument> documents) : ICommandHandler<ReturnSalesToDraftCommand, Result<SalesDto>>
{
    public async ValueTask<Result<SalesDto>> Handle(ReturnSalesToDraftCommand command, CancellationToken ct)
    {
        if (await documents.FirstOrDefaultAsync(new SalesDocumentSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } document)
            return Result<SalesDto>.NotFound("There is no such document.");
        if (document.Version != command.Version) return Result<SalesDto>.Conflict(Stale.Message("The document"));
        if (document.Status != SalesStatus.Approved) return Result<SalesDto>.Conflict("Only an approved document is returned to a draft.");

        document.ReturnToDraft();
        await documents.UpdateAsync(document, ct);
        return SalesDto.From(document);
    }
}

/// <summary>
/// Posts an approved document: its number (gap-free, per company and year), then its journal entry, in one transaction.
/// A refusal gives the number back.
/// </summary>
public sealed record PostSalesCommand(string Company, int Id, int Version) : ICommand<Result<SalesDto>>;

public sealed class PostSalesHandler(
    IRepository<SalesDocument> documents, IRepository<JournalEntry> entries, SalesBooking booking, InvoiceMatching matching, Poster poster, IDocumentNumbers numbers,
    ITransactions transactions, IIntegrationEvents events, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<PostSalesCommand, Result<SalesDto>>
{
    public async ValueTask<Result<SalesDto>> Handle(PostSalesCommand command, CancellationToken ct) =>
        await transactions.RunAsync<Result<SalesDto>>(async token =>
        {
            if (await documents.FirstOrDefaultAsync(new SalesDocumentSpec(command.Company.ToUpperInvariant(), command.Id), token) is not { } document)
                return Result<SalesDto>.NotFound("There is no such document.");
            if (document.Version != command.Version) return Result<SalesDto>.Conflict(Stale.Message("The document"));
            if (document.Status != SalesStatus.Approved)
                return Result<SalesDto>.Conflict(document.Status == SalesStatus.Posted ? $"{document.Number} is already posted." : "Approve the document before posting it.");

            if (await booking.CheckCreditAsync(document, token) is { } credit) return credit.ToResult<SalesDto>();

            // Another invoice may have claimed the goods since this one was approved: look again, inside the transaction.
            var (unmatched, orders) = await matching.CheckLoadedAsync(document, token);
            if (unmatched is not null) return Result<SalesDto>.Conflict(unmatched);

            var type = document.Kind == SalesKind.Invoice ? DocumentTypes.SalesInvoice : DocumentTypes.CreditNote;
            var number = await numbers.NextAsync(document.CompanyCode, type, document.Date, token);

            var (entry, refusal) = await booking.BuildAsync(document, number, access.UserId, token);
            refusal ??= await poster.PostAsync(entry!, token);
            if (refusal is not null) return refusal.ToResult<SalesDto>();

            document.Post(number, entry!.Number!, access.UserId, clock.GetUtcNow());
            InvoiceMatching.Invoice(events, document, number, orders);
            PostedEvents.Sales(events, document);
            await entries.AddAsync(entry, token); // one SaveChanges: the entry and the document's new state
            return SalesDto.From(document);
        }, ct);
}

public sealed record CustomerDto(string Code, string NameEn, string NameAr, string? TaxNumber, string? PaymentTermCode);

public sealed record SearchCustomersQuery(string? Text, int Take = 20) : IQuery<Result<IReadOnlyList<CustomerDto>>>;

/// <summary>The customers to choose from on an invoice, asked of MasterData as the caller.</summary>
public sealed class SearchCustomersHandler(IPartyLookup parties) : IQueryHandler<SearchCustomersQuery, Result<IReadOnlyList<CustomerDto>>>
{
    public async ValueTask<Result<IReadOnlyList<CustomerDto>>> Handle(SearchCustomersQuery query, CancellationToken ct)
    {
        try
        {
            var found = await parties.SearchCustomersAsync(query.Text, Math.Clamp(query.Take, 1, 50), ct);
            return Result<IReadOnlyList<CustomerDto>>.Success(
                [.. found.Select(p => new CustomerDto(p.Code, p.NameEn, p.NameAr, p.TaxRegistrationNumber, p.PaymentTermCode))]);
        }
        catch (MasterDataUnavailableException)
        {
            return Result<IReadOnlyList<CustomerDto>>.Unavailable("MasterData cannot be reached. Try again later.");
        }
    }
}

public sealed record TaxChoiceDto(string Code, string NameEn, string NameAr, string Kind, decimal Rate);

public sealed record ListTaxChoicesQuery : IQuery<Result<IReadOnlyList<TaxChoiceDto>>>;

/// <summary>The tax codes a line may carry: active, and not withholding.</summary>
public sealed class ListTaxChoicesHandler(ITaxCodeLookup taxes) : IQueryHandler<ListTaxChoicesQuery, Result<IReadOnlyList<TaxChoiceDto>>>
{
    public async ValueTask<Result<IReadOnlyList<TaxChoiceDto>>> Handle(ListTaxChoicesQuery query, CancellationToken ct)
    {
        try
        {
            return Result<IReadOnlyList<TaxChoiceDto>>.Success(
                [.. (await taxes.ListAsync(ct)).Where(t => t.IsActive && !string.Equals(t.Kind, "Withholding", StringComparison.OrdinalIgnoreCase))
                    .Select(t => new TaxChoiceDto(t.Code, t.NameEn, t.NameAr, t.Kind, t.Rate))]);
        }
        catch (MasterDataUnavailableException)
        {
            return Result<IReadOnlyList<TaxChoiceDto>>.Unavailable("MasterData cannot be reached. Try again later.");
        }
    }
}
