using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Reports;

/// <summary>
/// One account of a trial balance. Opening and closing are debit minus credit. The row without an account is the
/// profit or loss of earlier fiscal years that no closing entry has moved to equity yet.
/// </summary>
public sealed record TrialBalanceRow(
    string Account, string NameEn, string NameAr, decimal Opening, decimal Debit, decimal Credit, decimal Closing);

public sealed record TrialBalanceTotals(
    decimal OpeningDebit, decimal OpeningCredit, decimal Debit, decimal Credit, decimal ClosingDebit, decimal ClosingCredit);

public sealed record TrialBalanceDto(
    DateOnly From, DateOnly To, IReadOnlyList<TrialBalanceRow> Rows, TrialBalanceTotals Totals, IReadOnlyList<string> CostCentres);

public sealed record LedgerRow(
    DateOnly Date, int EntryId, string Number, string Description, string? CostCentre, decimal Debit, decimal Credit, decimal Balance);

/// <param name="Count">The lines in the range; <paramref name="Rows"/> is one page of them.</param>
public sealed record LedgerDto(
    string Account, string NameEn, string NameAr, DateOnly From, DateOnly To, decimal Opening, decimal Debit, decimal Credit,
    decimal Closing, int Count, IReadOnlyList<LedgerRow> Rows);

public sealed record ExportDto(string FileName, byte[] Content);

/// <summary>What both reports and their exports need: a sane range and the start of its fiscal year.</summary>
public sealed class Reports(IReadRepository<Account> accounts, IReadRepository<FiscalYear> years, ILedgerData data)
{
    /// <summary>The most lines an export of one account holds.</summary>
    public const int MaxExportLines = 50_000;

    private async Task<Result<ReportFilter>> FilterAsync(string company, DateOnly from, DateOnly to, string? costCentre, CancellationToken ct)
    {
        if (from > to) return Result<ReportFilter>.Invalid(new ValidationError("to", "The range ends before it starts."));
        var code = company.ToUpperInvariant();
        var year = (await years.ListAsync(new FiscalYearsSpec(code), ct)).LastOrDefault(y => y.StartDate <= from);
        return new ReportFilter(code, from, to, year?.StartDate ?? DateOnly.MinValue,
            string.IsNullOrWhiteSpace(costCentre) ? null : costCentre.Trim());
    }

    /// <summary>Revenue and expense start each fiscal year at zero.</summary>
    private static bool RestartsYearly(AccountType type) => type is AccountType.Revenue or AccountType.Expense;

    public async Task<Result<TrialBalanceDto>> TrialBalanceAsync(
        string company, DateOnly from, DateOnly to, string? costCentre, CancellationToken ct)
    {
        var made = await FilterAsync(company, from, to, costCentre, ct);
        if (!made.IsSuccess) return made.As<ReportFilter, TrialBalanceDto>();
        var filter = made.Value;

        var chart = (await accounts.ListAsync(new ChartSpec(filter.CompanyCode), ct)).ToDictionary(a => a.Code);
        var rows = new List<TrialBalanceRow>();
        var earlier = 0m;
        foreach (var sums in (await data.SumsAsync(filter, ct)).OrderBy(s => s.Account, StringComparer.Ordinal))
        {
            var account = chart.GetValueOrDefault(sums.Account);
            var opening = sums.Before;
            if (account is not null && RestartsYearly(account.Type))
            {
                opening -= sums.BeforeThisYear;
                earlier += sums.BeforeThisYear;
            }
            if (opening != 0 || sums.Debit != 0 || sums.Credit != 0)
                rows.Add(new TrialBalanceRow(sums.Account, account?.NameEn ?? "", account?.NameAr ?? "", opening, sums.Debit, sums.Credit,
                    opening + sums.Debit - sums.Credit));
        }
        if (earlier != 0)
            rows.Add(new TrialBalanceRow("", "Profit or loss of earlier years, not yet closed",
                "أرباح أو خسائر سنوات سابقة لم تُقفل", earlier, 0, 0, earlier));

        var totals = new TrialBalanceTotals(
            rows.Sum(r => Math.Max(r.Opening, 0)), rows.Sum(r => Math.Max(-r.Opening, 0)),
            rows.Sum(r => r.Debit), rows.Sum(r => r.Credit),
            rows.Sum(r => Math.Max(r.Closing, 0)), rows.Sum(r => Math.Max(-r.Closing, 0)));
        return new TrialBalanceDto(from, to, rows, totals, await data.CostCentresAsync(filter.CompanyCode, ct));
    }

    public async Task<Result<LedgerDto>> LedgerAsync(
        string company, string account, DateOnly from, DateOnly to, string? costCentre, int skip, int take, CancellationToken ct)
    {
        var made = await FilterAsync(company, from, to, costCentre, ct);
        if (!made.IsSuccess) return made.As<ReportFilter, LedgerDto>();
        var filter = made.Value;

        var found = (await accounts.ListAsync(new ChartSpec(filter.CompanyCode), ct)).FirstOrDefault(a => a.Code == account);
        if (found is null || found.IsGroup) return Result<LedgerDto>.NotFound("There is no such posting account.");

        var page = await data.LedgerAsync(filter, found.Code, Math.Max(skip, 0), take, ct);
        var opening = page.Sums.Before - (RestartsYearly(found.Type) ? page.Sums.BeforeThisYear : 0);
        var balance = opening + page.BeforePage;
        var rows = page.Lines.Select(l => new LedgerRow(l.Date, l.EntryId, l.Number, l.Description, l.CostCentre, l.Debit, l.Credit,
            balance += l.Debit - l.Credit)).ToList();
        return new LedgerDto(found.Code, found.NameEn, found.NameAr, from, to, opening, page.Sums.Debit, page.Sums.Credit,
            opening + page.Sums.Debit - page.Sums.Credit, page.Count, rows);
    }
}
