using Microsoft.EntityFrameworkCore;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data;

/// <summary>
/// The subledgers as of a date: only posted documents dated up to it count, so a past ageing does not change when later
/// documents are posted. Each part is one query; the arithmetic of what is open is done here, in memory.
/// </summary>
public sealed class SubledgerData(FinanceDbContext context) : ISubledgerData
{
    private sealed record Doc(int Id, string? Number, string Party, string NameEn, string NameAr, DateOnly Date, DateOnly DueDate, decimal Gross, int? OriginalId, string? Reference, bool IsNote);

    private IQueryable<Doc> Documents(string company, TreasuryKind kind, DateOnly to, string? party)
    {
        if (kind == TreasuryKind.Receipt)
        {
            var sales = context.SalesDocuments.AsNoTracking()
                .Where(d => d.CompanyCode == company && d.Status == SalesStatus.Posted && d.Date <= to);
            if (party is not null) sales = sales.Where(d => d.PartyCode == party);
            return sales.Select(d => new Doc(d.Id, d.Number, d.PartyCode, d.PartyNameEn, d.PartyNameAr, d.Date, d.DueDate, d.GrossTotal,
                d.OriginalId, d.Reference, d.Kind == SalesKind.CreditNote));
        }
        var purchases = context.PurchaseDocuments.AsNoTracking()
            .Where(d => d.CompanyCode == company && d.Status == PurchaseStatus.Posted && d.Date <= to);
        if (party is not null) purchases = purchases.Where(d => d.PartyCode == party);
        return purchases.Select(d => new Doc(d.Id, d.Number, d.PartyCode, d.PartyNameEn, d.PartyNameAr, d.Date, d.DueDate, d.GrossTotal,
            d.OriginalId, d.SupplierNumber, d.Kind == PurchaseKind.DebitNote));
    }

    private IQueryable<TreasuryDocument> Treasury(string company, TreasuryKind kind, DateOnly to) =>
        context.TreasuryDocuments.AsNoTracking()
            .Where(t => t.CompanyCode == company && t.Kind == kind && t.Status == TreasuryStatus.Posted && t.Date <= to);

    public async Task<IReadOnlyList<SubledgerItem>> ItemsAsync(string company, TreasuryKind kind, DateOnly asOf, string? partyCode, CancellationToken ct)
    {
        var documents = await Documents(company, kind, asOf, partyCode).ToListAsync(ct);
        var notes = documents.Where(d => d.IsNote && d.OriginalId != null)
            .GroupBy(d => d.OriginalId!.Value).ToDictionary(g => g.Key, g => g.Sum(d => d.Gross));

        var allocations = Treasury(company, kind, asOf);
        if (partyCode is not null) allocations = allocations.Where(t => t.PartyCode == partyCode);
        var settled = await allocations.SelectMany(t => t.Allocations).GroupBy(a => a.DocumentId)
            .Select(g => new { Id = g.Key, Amount = g.Sum(a => a.Amount) }).ToDictionaryAsync(g => g.Id, g => g.Amount, ct);

        return [.. documents.Where(d => !d.IsNote)
            .Select(d => new SubledgerItem(d.Party, d.NameEn, d.NameAr, d.Id, d.Number ?? "", d.Date, d.DueDate, d.Gross,
                d.Gross - notes.GetValueOrDefault(d.Id) - settled.GetValueOrDefault(d.Id)))
            .OrderBy(i => i.PartyCode, StringComparer.Ordinal).ThenBy(i => i.DueDate).ThenBy(i => i.DocumentId)];
    }

    public async Task<IReadOnlyList<SubledgerAdvance>> AdvancesAsync(string company, TreasuryKind kind, DateOnly asOf, CancellationToken ct) =>
        [.. (await Treasury(company, kind, asOf)
                .Select(t => new
                {
                    t.PartyCode, t.PartyNameEn, t.PartyNameAr,
                    Advance = t.Amount + t.WithholdingAmount - t.Allocations.Sum(a => a.Amount)
                })
                .Where(t => t.Advance != 0)
                .ToListAsync(ct))
            .GroupBy(t => t.PartyCode)
            .Select(g => new SubledgerAdvance(g.Key, g.First().PartyNameEn, g.First().PartyNameAr, g.Sum(t => t.Advance)))];

    public async Task<PartyMovements?> MovementsAsync(string company, TreasuryKind kind, string partyCode, DateOnly to, CancellationToken ct)
    {
        var customers = kind == TreasuryKind.Receipt;
        var documents = await Documents(company, kind, to, partyCode).ToListAsync(ct);
        var money = await Treasury(company, kind, to).Where(t => t.PartyCode == partyCode)
            .Select(t => new { t.Id, t.Number, t.Date, t.Reference, t.PartyNameEn, t.PartyNameAr, Settled = t.Amount + t.WithholdingAmount })
            .ToListAsync(ct);
        if (documents.Count == 0 && money.Count == 0) return null;

        var moves = new List<SubledgerMovement>();
        foreach (var d in documents)
        {
            // A customer's invoice is a debit and its credit note a credit; a supplier's bill is a credit and its debit note a debit.
            var type = (customers, d.IsNote) switch
            {
                (true, false) => "invoice", (true, true) => "credit-note", (false, false) => "bill", _ => "debit-note"
            };
            var debit = customers != d.IsNote;
            moves.Add(new SubledgerMovement(d.Date, type, d.Number ?? "", d.Reference, debit ? d.Gross : 0, debit ? 0 : d.Gross, d.Id));
        }
        foreach (var t in money)
            moves.Add(new SubledgerMovement(t.Date, customers ? "receipt" : "payment", t.Number ?? "", t.Reference,
                customers ? 0 : t.Settled, customers ? t.Settled : 0, t.Id));

        var any = documents.FirstOrDefault();
        return new PartyMovements(any?.NameEn ?? money[0].PartyNameEn, any?.NameAr ?? money[0].PartyNameAr, moves);
    }
}
