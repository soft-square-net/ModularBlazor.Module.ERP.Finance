using System.Globalization;
using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;
using Ardalis.Result;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Currencies;

/// <summary>This module's copy of what it reads from <c>erp-masterdata.currency-changed.v1</c>.</summary>
public sealed record CurrencyChanged(string Code, string NameEn, string NameAr, int Decimals, bool IsActive, int Version);

/// <summary>This module's copy of <c>erp-masterdata.exchange-rate-changed.v1</c>.</summary>
public sealed record ExchangeRateChanged(string From, string To, DateOnly Date, decimal Rate, bool Removed, int Version);

/// <summary>Keeps the currencies. The platform saves with the inbox row, so this changes a tracked row or adds one and never saves.</summary>
public sealed class CurrencyChangedHandler(IRepository<CurrencyCopy> currencies) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var e = envelope.DataAs<CurrencyChanged>();
        var code = Rules.Currency(e.Code);
        if (code.Length == 0) return;
        if (await currencies.FirstOrDefaultAsync(new CurrencyByCodeSpec(code), ct) is { } copy) copy.Apply(e.NameEn, e.NameAr, e.Decimals, e.IsActive, e.Version);
        else await currencies.AddAsync(CurrencyCopy.Create(code, e.NameEn, e.NameAr, e.Decimals, e.IsActive, e.Version), ct);
    }
}

/// <summary>Keeps the daily rates.</summary>
public sealed class ExchangeRateChangedHandler(IRepository<RateCopy> rates) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var e = envelope.DataAs<ExchangeRateChanged>();
        var (from, to) = (Rules.Currency(e.From), Rules.Currency(e.To));
        if (from.Length == 0 || to.Length == 0 || from == to || e.Date.Year < 2000) return;
        if (await rates.FirstOrDefaultAsync(new RateByKeySpec(from, to, e.Date), ct) is { } copy) copy.Apply(e.Rate, e.Removed, e.Version);
        else await rates.AddAsync(RateCopy.Create(from, to, e.Date, e.Rate, e.Removed, e.Version), ct);
    }
}

public sealed record CurrencyDto(string Code, string NameEn, string NameAr, int Decimals);

public sealed record ListCurrenciesQuery(string Company) : IQuery<Result<IReadOnlyList<CurrencyDto>>>;

/// <summary>The currencies a company's entries may use besides its own.</summary>
public sealed class ListCurrenciesHandler(CompanyDirectory companies, IReadRepository<CurrencyCopy> currencies)
    : IQueryHandler<ListCurrenciesQuery, Result<IReadOnlyList<CurrencyDto>>>
{
    public async ValueTask<Result<IReadOnlyList<CurrencyDto>>> Handle(ListCurrenciesQuery query, CancellationToken ct)
    {
        var company = await companies.FindAsync(query.Company, ct);
        if (!company.IsSuccess) return company.As<CompanyCopy, IReadOnlyList<CurrencyDto>>();
        var list = await currencies.ListAsync(new ActiveCurrenciesSpec(), ct);
        return Result<IReadOnlyList<CurrencyDto>>.Success([.. list.Where(c => c.Code != company.Value.BaseCurrency).Select(c => new CurrencyDto(c.Code, c.NameEn, c.NameAr, c.Decimals))]);
    }
}

/// <summary>The rate of a day: company currency per unit of <see cref="Currency"/>. <see cref="RateDate"/> is the day the rate was entered for; <see cref="Inverted"/> when it was entered the other way round.</summary>
public sealed record RateDto(string Currency, string BaseCurrency, DateOnly Date, decimal Rate, DateOnly RateDate, bool Inverted);

public sealed record GetRateQuery(string Company, string Currency, DateOnly Date) : IQuery<Result<RateDto>>;

public sealed class GetRateHandler(CompanyDirectory companies, IReadRepository<RateCopy> rates) : IQueryHandler<GetRateQuery, Result<RateDto>>
{
    public async ValueTask<Result<RateDto>> Handle(GetRateQuery query, CancellationToken ct)
    {
        var company = await companies.FindAsync(query.Company, ct);
        if (!company.IsSuccess) return company.As<CompanyCopy, RateDto>();
        var code = Rules.Currency(query.Currency);
        var home = company.Value.BaseCurrency;
        if (code.Length == 0) return Result<RateDto>.Invalid(new ValidationError("Currency", "Choose a currency (three letters)."));
        if (code == home) return Result<RateDto>.Invalid(new ValidationError("Currency", $"{code} is the company's currency; it has no rate."));
        return await ResolveAsync(rates, code, home, query.Date, ct) ?? Result<RateDto>.NotFound(
            $"There is no rate from {code} to {home} on or before {query.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}. Enter it in MasterData first.");
    }

    /// <summary>The newest rate of the pair on or before the date, or the other way round (one over it, to 6 decimals); null when there is none.</summary>
    public static async Task<RateDto?> ResolveAsync(IReadRepository<RateCopy> rates, string currency, string home, DateOnly on, CancellationToken ct)
    {
        var direct = await rates.FirstOrDefaultAsync(new LatestRateSpec(currency, home, on), ct);
        var inverse = await rates.FirstOrDefaultAsync(new LatestRateSpec(home, currency, on), ct);
        if (direct is null && inverse is null) return null;
        // The newer of the two wins; the same day prefers the rate entered in this direction.
        if (inverse is not null && (direct is null || inverse.Date > direct.Date) && inverse.Rate > 0)
            return new RateDto(currency, home, on, decimal.Round(1m / inverse.Rate, 6, MidpointRounding.AwayFromZero), inverse.Date, true);
        return direct is null ? null : new RateDto(currency, home, on, direct.Rate, direct.Date, false);
    }
}

/// <summary>
/// The currency of a document: none (the company's own), or a currency Finance knows with the rate it is worked out at. A credit or debit note takes the currency and the rate of the document it takes back from.
/// </summary>
public sealed class DocumentCurrency(IReadRepository<CurrencyCopy> currencies, IReadRepository<RateCopy> rates)
{
    /// <returns>The terms (null for the company's currency), or a reason in words when the document cannot be in that currency.</returns>
    public async Task<(ForeignTerms? Terms, string? Refusal)> ResolveAsync(
        string baseCurrency, string? currency, decimal? rate, DateOnly date, bool hasOriginal, ForeignTerms? original, CancellationToken ct)
    {
        var typed = string.IsNullOrWhiteSpace(currency) ? "" : Rules.Currency(currency);
        if (!string.IsNullOrWhiteSpace(currency) && typed.Length == 0) return (null, "Choose the document's currency (three letters).");
        if (typed == baseCurrency) typed = "";

        if (hasOriginal)
        {
            // Taking back from a document: same currency, and the rate it was made at unless another is given.
            if (typed.Length > 0 && typed != original?.Currency)
                return (null, original is null ? $"The document it takes back from is in {baseCurrency}." : $"The document it takes back from is in {original.Currency}.");
            if (typed.Length == 0 && original is not null && !string.IsNullOrWhiteSpace(currency)) return (null, $"The document it takes back from is in {original.Currency}.");
            if (original is null) return (null, null);
            typed = original.Currency;
            rate ??= original.Rate;
        }
        if (typed.Length == 0) return (null, null);

        var copy = await currencies.FirstOrDefaultAsync(new CurrencyByCodeSpec(typed), ct);
        if (copy is null) return (null, $"Finance does not know the currency {typed}; add it in MasterData (and replay if it is old).");
        if (!copy.IsActive) return (null, $"The currency {typed} is not active.");

        if (rate is null)
        {
            var found = await GetRateHandler.ResolveAsync(rates, typed, baseCurrency, date, ct);
            if (found is null) return (null, $"There is no rate from {typed} to {baseCurrency} on or before {date:yyyy-MM-dd}. Enter it in MasterData, or give the rate.");
            rate = found.Rate;
        }
        try { return (new ForeignTerms(typed, rate.Value), null); }
        catch (DomainException e) { return (null, e.Message); }
    }
}

/// <summary>What a foreign line needs beyond the entry's own rules: a currency Finance knows, in use, other than the company's, with an amount in its decimals.</summary>
public static class ForeignLines
{
    /// <returns>A reason in words, or null when the lines pass.</returns>
    public static async Task<string?> CheckAsync(IReadOnlyList<LineInput> lines, string baseCurrency, bool opening, IReadRepository<CurrencyCopy> currencies, CancellationToken ct)
    {
        var foreign = lines.Select((l, i) => (Line: l, Number: i + 1)).Where(x => !string.IsNullOrWhiteSpace(x.Line.ForeignCurrency)).ToList();
        if (foreign.Count == 0) return null;
        if (opening) return "Opening balances are in the company's currency.";
        var known = new Dictionary<string, CurrencyCopy?>();
        foreach (var (line, number) in foreign)
        {
            var code = Rules.Currency(line.ForeignCurrency);
            if (code.Length == 0) return $"Line {number}: choose the line's currency (three letters).";
            if (code == baseCurrency) return $"Line {number}: {code} is the company's currency; leave the foreign fields empty.";
            if (!known.TryGetValue(code, out var copy)) known[code] = copy = await currencies.FirstOrDefaultAsync(new CurrencyByCodeSpec(code), ct);
            if (copy is null) return $"Line {number}: Finance does not know the currency {code}; add it in MasterData (and replay if it is old).";
            if (!copy.IsActive) return $"Line {number}: the currency {code} is not active.";
            if (line.ForeignAmount is { } amount && decimal.Round(amount, copy.Decimals) != amount)
                return $"Line {number}: {code} has {copy.Decimals} decimal(s).";
        }
        return null;
    }
}
