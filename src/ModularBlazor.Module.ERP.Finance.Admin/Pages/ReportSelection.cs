using System.Globalization;

namespace ModularBlazor.Module.ERP.Finance.Admin.Pages;

/// <summary>What a report is about.</summary>
public sealed record ReportSelection(string Company, DateOnly From, DateOnly To, string? CostCentre)
{
    internal static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    internal static DateOnly? Date(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    internal static string Amount(decimal value) => value.ToString("#,##0.00##", CultureInfo.InvariantCulture);
}
