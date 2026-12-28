using Microsoft.EntityFrameworkCore;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data;

/// <summary>Posted ledger lines for matching with a bank statement. A line already matched to a statement line is left out.</summary>
public sealed class BookLines(FinanceDbContext context) : IBookLines
{
    private sealed record Row(int LineId, int EntryId, string Number, DateOnly Date, string Description, string EntryDescription, decimal Amount);

    private static BookLine ToLine(Row r) => new(r.LineId, r.EntryId, r.Number, r.Date, r.Description != "" ? r.Description : r.EntryDescription, r.Amount);

    public async Task<IReadOnlyList<BookLine>> UnmatchedAsync(string company, string accountCode, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var lines = context.JournalEntries.AsNoTracking()
            .Where(e => e.CompanyCode == company && e.Status == EntryStatus.Posted && !e.IsOpening && e.Date >= from && e.Date <= to)
            .SelectMany(e => e.Lines, (e, l) => new { e, l })
            .Where(r => r.l.AccountCode == accountCode);
        var matched = context.BankStatements.AsNoTracking().Where(s => s.CompanyCode == company)
            .SelectMany(s => s.Lines).Where(l => l.MatchedLineId != null).Select(l => l.MatchedLineId!.Value);
        var extra = context.BankStatements.AsNoTracking().Where(s => s.CompanyCode == company)
            .SelectMany(s => s.Lines).SelectMany(l => l.Extra).Select(x => x.JournalLineId);
        var rows = await lines.Where(r => !matched.Contains(r.l.Id) && !extra.Contains(r.l.Id))
            .Select(r => new Row(r.l.Id, r.e.Id, r.e.Number!, r.e.Date, r.l.Description, r.e.Description, r.l.Debit - r.l.Credit))
            .ToListAsync(ct);
        return [.. rows.Select(ToLine)];
    }

    public async Task<decimal> BalanceAsync(string company, string accountCode, DateOnly to, CancellationToken ct) =>
        await context.JournalEntries.AsNoTracking().Where(e => e.CompanyCode == company && e.Status == EntryStatus.Posted && e.Date <= to)
            .SelectMany(e => e.Lines).Where(l => l.AccountCode == accountCode).SumAsync(l => (decimal?)(l.Debit - l.Credit), ct) ?? 0m;

    public async Task<IReadOnlyDictionary<int, BookLine>> FindAsync(string company, IReadOnlyCollection<int> lineIds, CancellationToken ct) =>
        lineIds.Count == 0
            ? new Dictionary<int, BookLine>()
            : (await context.JournalEntries.AsNoTracking()
                .Where(e => e.CompanyCode == company && e.Status == EntryStatus.Posted)
                .SelectMany(e => e.Lines, (e, l) => new { e, l }).Where(r => lineIds.Contains(r.l.Id))
                .Select(r => new Row(r.l.Id, r.e.Id, r.e.Number!, r.e.Date, r.l.Description, r.e.Description, r.l.Debit - r.l.Credit))
                .ToListAsync(ct)).ToDictionary(r => r.LineId, ToLine);

    public async Task<BookLine?> OfPostedEntryAsync(string company, int entryId, string accountCode, CancellationToken ct)
    {
        var row = await context.JournalEntries.AsNoTracking()
            .Where(e => e.CompanyCode == company && e.Status == EntryStatus.Posted && e.Id == entryId)
            .SelectMany(e => e.Lines, (e, l) => new { e, l }).Where(r => r.l.AccountCode == accountCode)
            .Select(r => new Row(r.l.Id, r.e.Id, r.e.Number!, r.e.Date, r.l.Description, r.e.Description, r.l.Debit - r.l.Credit))
            .FirstOrDefaultAsync(ct);
        return row is null ? null : ToLine(row);
    }
}
