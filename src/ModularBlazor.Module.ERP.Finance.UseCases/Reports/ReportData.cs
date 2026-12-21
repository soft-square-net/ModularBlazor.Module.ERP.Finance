namespace ModularBlazor.Module.ERP.Finance.UseCases.Reports;

/// <summary>An account's posted movements, up to the end of the range asked for. Sums are debit minus credit.</summary>
/// <param name="Before">Everything before the range.</param>
/// <param name="BeforeThisYear">The part of <paramref name="Before"/> that is older than the fiscal year.</param>
public sealed record AccountSums(string Account, decimal Before, decimal BeforeThisYear, decimal Debit, decimal Credit);

public sealed record LedgerLine(DateOnly Date, int EntryId, string Number, string Description, string? CostCentre, decimal Debit, decimal Credit);

/// <param name="Sums">The account's sums over the whole range, not only the page.</param>
/// <param name="BeforePage">Debit minus credit of the range's lines that come before the page.</param>
public sealed record LedgerPage(AccountSums Sums, int Count, decimal BeforePage, IReadOnlyList<LedgerLine> Lines);

/// <param name="ExcludeClosing">Leave out year-end closing entries, so a year's profit and loss still show after it is closed.</param>
public sealed record ReportFilter(string CompanyCode, DateOnly From, DateOnly To, DateOnly YearStart, string? CostCentre, bool ExcludeClosing = false);

/// <summary>Reads posted entries only. Lines are ordered by date, entry number and line.</summary>
public interface ILedgerData
{
    Task<IReadOnlyList<AccountSums>> SumsAsync(ReportFilter filter, CancellationToken ct);
    Task<LedgerPage> LedgerAsync(ReportFilter filter, string account, int skip, int take, CancellationToken ct);
    Task<IReadOnlyList<string>> CostCentresAsync(string companyCode, CancellationToken ct);
}
