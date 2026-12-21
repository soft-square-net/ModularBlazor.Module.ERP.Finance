using Microsoft.EntityFrameworkCore;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Treasury;

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data;

/// <summary>
/// What is left to settle on a party's posted invoices (or bills): the total, less the credit (debit) notes that are
/// approved or posted, less what approved or posted receipts (payments) already settle. A receipt that is only approved
/// counts, so two of them cannot both take the same money.
/// </summary>
public sealed class OpenItems(FinanceDbContext context) : IOpenItems
{
    public async Task<IReadOnlyList<OpenItem>> ListAsync(string company, TreasuryKind kind, string partyCode, int exceptTreasuryId, CancellationToken ct)
    {
        var settled = await context.TreasuryDocuments.AsNoTracking()
            .Where(t => t.CompanyCode == company && t.Kind == kind && t.Status != TreasuryStatus.Draft && t.Id != exceptTreasuryId)
            .SelectMany(t => t.Allocations)
            .GroupBy(a => a.DocumentId)
            .Select(g => new { Id = g.Key, Amount = g.Sum(a => a.Amount) })
            .ToDictionaryAsync(g => g.Id, g => g.Amount, ct);

        if (kind == TreasuryKind.Receipt)
        {
            var invoices = await context.SalesDocuments.AsNoTracking()
                .Where(d => d.CompanyCode == company && d.PartyCode == partyCode && d.Kind == SalesKind.Invoice && d.Status == SalesStatus.Posted)
                .Select(d => new { d.Id, d.Number, d.Date, d.DueDate, d.GrossTotal }).ToListAsync(ct);
            var credits = await context.SalesDocuments.AsNoTracking()
                .Where(d => d.CompanyCode == company && d.PartyCode == partyCode && d.Kind == SalesKind.CreditNote && d.Status != SalesStatus.Draft && d.OriginalId != null)
                .GroupBy(d => d.OriginalId!.Value).Select(g => new { Id = g.Key, Amount = g.Sum(d => d.GrossTotal) })
                .ToDictionaryAsync(g => g.Id, g => g.Amount, ct);
            return Items(invoices.Select(d => (d.Id, d.Number!, d.Date, d.DueDate, d.GrossTotal)), credits, settled);
        }

        var bills = await context.PurchaseDocuments.AsNoTracking()
            .Where(d => d.CompanyCode == company && d.PartyCode == partyCode && d.Kind == PurchaseKind.Bill && d.Status == PurchaseStatus.Posted)
            .Select(d => new { d.Id, d.Number, d.Date, d.DueDate, d.GrossTotal }).ToListAsync(ct);
        var debits = await context.PurchaseDocuments.AsNoTracking()
            .Where(d => d.CompanyCode == company && d.PartyCode == partyCode && d.Kind == PurchaseKind.DebitNote && d.Status != PurchaseStatus.Draft && d.OriginalId != null)
            .GroupBy(d => d.OriginalId!.Value).Select(g => new { Id = g.Key, Amount = g.Sum(d => d.GrossTotal) })
            .ToDictionaryAsync(g => g.Id, g => g.Amount, ct);
        return Items(bills.Select(d => (d.Id, d.Number!, d.Date, d.DueDate, d.GrossTotal)), debits, settled);
    }

    private static List<OpenItem> Items(
        IEnumerable<(int Id, string Number, DateOnly Date, DateOnly DueDate, decimal Gross)> documents,
        Dictionary<int, decimal> notes, Dictionary<int, decimal> settled) =>
        [.. documents
            .Select(d => new OpenItem(d.Id, d.Number, d.Date, d.DueDate, d.Gross, d.Gross - notes.GetValueOrDefault(d.Id) - settled.GetValueOrDefault(d.Id)))
            .Where(i => i.Open > 0)
            .OrderBy(i => i.DueDate).ThenBy(i => i.Id)];
}
