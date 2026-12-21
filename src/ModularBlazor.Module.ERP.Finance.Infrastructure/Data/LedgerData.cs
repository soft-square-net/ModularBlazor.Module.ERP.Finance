using Microsoft.EntityFrameworkCore;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data;

/// <summary>Sums are made by the database; only the page asked for comes back line by line.</summary>
public sealed class LedgerData(FinanceDbContext db) : ILedgerData
{
    private sealed class Row
    {
        public required JournalEntry Entry { get; init; }
        public required JournalLine Line { get; init; }
    }

    private IQueryable<Row> Posted(string companyCode) =>
        db.JournalEntries.AsNoTracking()
            .Where(e => e.CompanyCode == companyCode && e.Status == EntryStatus.Posted)
            .SelectMany(e => e.Lines, (e, l) => new Row { Entry = e, Line = l });

    private IQueryable<Row> Upto(ReportFilter filter)
    {
        var rows = Posted(filter.CompanyCode).Where(r => r.Entry.Date <= filter.To);
        if (filter.ExcludeClosing) rows = rows.Where(r => r.Entry.SourceType != JournalEntry.YearEndClosing);
        return filter.CostCentre is { } costCentre ? rows.Where(r => r.Line.CostCentre == costCentre) : rows;
    }

    private static IQueryable<AccountSums> Sum(IQueryable<Row> rows, ReportFilter filter) =>
        rows.GroupBy(r => r.Line.AccountCode).Select(g => new AccountSums(
            g.Key,
            g.Sum(r => r.Entry.IsOpening || r.Entry.Date < filter.From ? r.Line.Debit - r.Line.Credit : 0),
            g.Sum(r => r.Entry.Date < filter.YearStart ? r.Line.Debit - r.Line.Credit : 0),
            g.Sum(r => !r.Entry.IsOpening && r.Entry.Date >= filter.From ? r.Line.Debit : 0),
            g.Sum(r => !r.Entry.IsOpening && r.Entry.Date >= filter.From ? r.Line.Credit : 0)));

    public async Task<IReadOnlyList<AccountSums>> SumsAsync(ReportFilter filter, CancellationToken ct) =>
        await Sum(Upto(filter), filter).ToListAsync(ct);

    public async Task<LedgerPage> LedgerAsync(ReportFilter filter, string account, int skip, int take, CancellationToken ct)
    {
        var rows = Upto(filter).Where(r => r.Line.AccountCode == account);
        var sums = (await Sum(rows, filter).ToListAsync(ct)).FirstOrDefault() ?? new AccountSums(account, 0, 0, 0, 0);

        var inRange = rows.Where(r => !r.Entry.IsOpening && r.Entry.Date >= filter.From)
            .OrderBy(r => r.Entry.Date).ThenBy(r => r.Entry.Number).ThenBy(r => r.Line.LineNumber);
        var count = await inRange.CountAsync(ct);
        var before = skip == 0 ? 0 : await inRange.Take(skip).SumAsync(r => r.Line.Debit - r.Line.Credit, ct);
        var lines = await inRange.Skip(skip).Take(take)
            .Select(r => new LedgerLine(r.Entry.Date, r.Entry.Id, r.Entry.Number!,
                r.Line.Description != "" ? r.Line.Description : r.Entry.Description,
                r.Line.CostCentre, r.Line.Debit, r.Line.Credit))
            .ToListAsync(ct);
        return new LedgerPage(sums, count, before, lines);
    }

    public async Task<IReadOnlyList<string>> CostCentresAsync(string companyCode, CancellationToken ct) =>
        await Posted(companyCode).Where(r => r.Line.CostCentre != null)
            .Select(r => r.Line.CostCentre!).Distinct().OrderBy(c => c).ToListAsync(ct);
}
