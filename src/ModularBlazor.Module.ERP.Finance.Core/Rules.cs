namespace ModularBlazor.Module.ERP.Finance.Core;

/// <summary>The checks the aggregates share.</summary>
public static class Rules
{
    public const int NameMaxLength = 200;
    public const int CompanyCodeMaxLength = 20;
    public const int AccountCodeMaxLength = 20;
    public const int PartyCodeMaxLength = 20;
    public const int ProjectCodeMaxLength = 20;

    /// <summary>The code of a Projects module project (this module keeps the code only and does not check it): 1 to 20 English letters, digits or hyphens, in capitals.</summary>
    public static string ProjectCode(string? code)
    {
        var text = code?.Trim().ToUpperInvariant() ?? "";
        return text.Length > 0 && text.Length <= ProjectCodeMaxLength && text.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            ? text
            : throw new DomainException($"'{code}' is not a project code: 1 to {ProjectCodeMaxLength} English letters, digits or hyphens.");
    }

    /// <summary>Documents are in the company's currency, kept to 2 decimals; each line is rounded, half away from zero.</summary>
    public const int MoneyDecimals = 2;

    public static decimal Money(decimal amount) => decimal.Round(amount, MoneyDecimals, MidpointRounding.AwayFromZero);

    /// <summary>A three-letter currency code, in capitals; empty when it is not one.</summary>
    public static string Currency(string? code)
    {
        var text = code?.Trim().ToUpperInvariant() ?? "";
        return text.Length == 3 && text.All(char.IsAsciiLetter) ? text : "";
    }

    /// <summary>The largest rate accepted (a decimal(19,6) column holds it with room to multiply).</summary>
    public const decimal MaxRate = 999_999_999m;

    /// <summary>An account code: English digits, letters, dots or hyphens, upper case.</summary>
    public static string AccountCode(string? code)
    {
        var text = code?.Trim().ToUpperInvariant() ?? "";
        return text.Length > 0 && text.Length <= AccountCodeMaxLength && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.')
            ? text
            : throw new DomainException($"'{code}' is not an account code: 1 to {AccountCodeMaxLength} English digits, letters, dots or hyphens.");
    }

    /// <summary>The English and Arabic names; one of them may be left out and takes the other.</summary>
    public static (string En, string Ar) Names(string? nameEn, string? nameAr)
    {
        var en = nameEn?.Trim() ?? "";
        var ar = nameAr?.Trim() ?? "";
        if (en.Length == 0) en = ar;
        if (ar.Length == 0) ar = en;
        if (en.Length == 0) throw new DomainException("A name is needed, in English or Arabic.");
        if (en.Length > NameMaxLength || ar.Length > NameMaxLength)
            throw new DomainException($"A name is at most {NameMaxLength} characters.");
        return (en, ar);
    }
}
