namespace ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;

/// <summary>What Finance keeps of a MasterData currency (<c>erp-masterdata.currency-changed.v1</c>): its decimals and whether it may still be used. MasterData owns it.</summary>
public sealed class CurrencyCopy : AggregateRoot<int>, ITenantOwned
{
    private CurrencyCopy() { } // EF Core

    public string TenantId { get; set; } = "";
    public string Code { get; private set; } = "";
    public string NameEn { get; private set; } = "";
    public string NameAr { get; private set; } = "";
    public int Decimals { get; private set; }
    public bool IsActive { get; private set; }
    public int SourceVersion { get; private set; }

    public static CurrencyCopy Create(string code, string nameEn, string nameAr, int decimals, bool isActive, int version)
    {
        var copy = new CurrencyCopy { Code = Rules.Currency(code), SourceVersion = int.MinValue };
        copy.Apply(nameEn, nameAr, decimals, isActive, version);
        return copy;
    }

    /// <returns>False when the version is not newer than the copy's (events can arrive out of order).</returns>
    public bool Apply(string nameEn, string nameAr, int decimals, bool isActive, int version)
    {
        if (version <= SourceVersion) return false;
        (NameEn, NameAr, Decimals, IsActive, SourceVersion) = (nameEn, nameAr, Math.Clamp(decimals, 0, 4), isActive, version);
        return true;
    }
}

public sealed class CurrencyByCodeSpec : SingleResultSpecification<CurrencyCopy>
{
    public CurrencyByCodeSpec(string code) => Query.Where(c => c.Code == code);
}

/// <summary>The currencies that may be used, by code.</summary>
public sealed class ActiveCurrenciesSpec : Specification<CurrencyCopy>
{
    public ActiveCurrenciesSpec() => Query.Where(c => c.IsActive).OrderBy(c => c.Code).AsNoTracking();
}

/// <summary>
/// One day's exchange rate from <c>erp-masterdata.exchange-rate-changed.v1</c>: <see cref="Rate"/> units of <see cref="To"/> for one unit of <see cref="From"/>.
/// A newer version replaces it; an older or repeated one changes nothing. A removed rate stays as a row marked <see cref="Removed"/> so a late older event cannot bring it back.
/// </summary>
public sealed class RateCopy : AggregateRoot<int>, ITenantOwned
{
    private RateCopy() { } // EF Core

    public string TenantId { get; set; } = "";
    public string From { get; private set; } = "";
    public string To { get; private set; } = "";
    public DateOnly Date { get; private set; }
    public decimal Rate { get; private set; }
    public bool Removed { get; private set; }
    public int SourceVersion { get; private set; }

    public static RateCopy Create(string from, string to, DateOnly date, decimal rate, bool removed, int version)
    {
        var copy = new RateCopy { From = Rules.Currency(from), To = Rules.Currency(to), Date = date, SourceVersion = int.MinValue };
        copy.Apply(rate, removed, version);
        return copy;
    }

    public bool Apply(decimal rate, bool removed, int version)
    {
        if (version <= SourceVersion) return false;
        (Rate, Removed, SourceVersion) = (rate, removed, version);
        return true;
    }
}

public sealed class RateByKeySpec : SingleResultSpecification<RateCopy>
{
    public RateByKeySpec(string from, string to, DateOnly date) => Query.Where(r => r.From == from && r.To == to && r.Date == date);
}

/// <summary>The newest rate in force of a pair on or before a date.</summary>
public sealed class LatestRateSpec : SingleResultSpecification<RateCopy>
{
    public LatestRateSpec(string from, string to, DateOnly on) =>
        Query.Where(r => r.From == from && r.To == to && r.Date <= on && !r.Removed).OrderByDescending(r => r.Date).AsNoTracking();
}

/// <summary>A document in another currency than the company's: the currency and the rate (company currency per unit) its amounts are worked out with.</summary>
public sealed record ForeignTerms
{
    public ForeignTerms(string currency, decimal rate)
    {
        Currency = Rules.Currency(currency);
        if (Currency.Length == 0) throw new DomainException("Choose the document's currency (three letters).");
        if (rate <= 0 || rate > Rules.MaxRate || decimal.Round(rate, 6) != rate) throw new DomainException("A rate is above zero, with at most 6 decimals.");
        Rate = rate;
    }

    public string Currency { get; }
    public decimal Rate { get; }

    /// <summary>A foreign amount in the company's currency.</summary>
    public decimal ToBase(decimal amount) => ForeignMoney.ToBase(amount, Rate);
}

/// <summary>A foreign amount at a rate, in the company's currency: rounded to 2 decimals, half away from zero.</summary>
public static class ForeignMoney
{
    public static decimal ToBase(decimal foreignAmount, decimal rate) => Rules.Money(foreignAmount * rate);
}
