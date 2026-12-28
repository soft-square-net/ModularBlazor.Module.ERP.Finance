using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Treasury;

namespace ModularBlazor.Module.ERP.Finance.UseCases;

/// <summary>
/// The events of what was posted, built from the posted document alone. Posting a document and an admin's replay of the documents already posted both call these,
/// so a replayed event is the event that was sent (the document is frozen once posted). Call them after <c>Post</c> and before the save.
/// </summary>
internal static class PostedEvents
{
    public static void Sales(IIntegrationEvents events, SalesDocument d, bool replayed = false) => events.Publish(FinanceEvents.SalesPosted,
        new SalesPosted(d.CompanyCode, d.Kind == SalesKind.Invoice ? "invoice" : "credit-note", d.Number!, d.Date,
            d.DueDate, d.PartyCode, d.Currency, d.NetTotal, d.TaxTotal, d.GrossTotal,
            d.EntryNumber!, d.OriginalNumber,
            [.. d.Lines.OrderBy(l => l.LineNumber).Select(l => new SalesPostedLine(l.LineNumber, l.ItemCode, l.Description, l.Quantity, l.UnitPrice,
                l.DiscountPercent, l.TaxCode, l.TaxRate, l.Net, l.Tax))],
            d.PartyNameEn, d.PartyNameAr, d.PartyTaxNumber, d.PostedAt, replayed ? true : null, d.Reference,
            d.ForeignCurrency, d.ForeignGrossTotal, d.ExchangeRate),
        $"sales:{d.CompanyCode}:{d.Number}");

    public static void Purchase(IIntegrationEvents events, PurchaseDocument d) => events.Publish(FinanceEvents.PurchasePosted,
        new PurchasePosted(d.CompanyCode, d.Kind == PurchaseKind.Bill ? "bill" : "debit-note", d.Number!, d.SupplierNumber, d.Date,
            d.DueDate, d.PartyCode, d.Currency, d.NetTotal, d.TaxTotal, d.GrossTotal,
            d.EntryNumber!, d.OriginalNumber,
            [.. d.Lines.Where(l => l.ProjectCode is not null).GroupBy(l => l.ProjectCode!).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new PurchasePostedProject(g.Key, (d.Kind == PurchaseKind.Bill ? 1m : -1m) * g.Sum(l => l.Net))).Where(p => p.Net != 0)],
            d.ForeignCurrency, d.ForeignGrossTotal, d.ExchangeRate),
        $"purchase:{d.CompanyCode}:{d.Number}");

    public static void Treasury(IIntegrationEvents events, TreasuryDocument d) => events.Publish(FinanceEvents.TreasuryPosted,
        new TreasuryPosted(d.CompanyCode, d.Kind == TreasuryKind.Receipt ? "receipt" : "payment", d.Number!, d.Date, d.PartyCode,
            d.BankAccountCode, d.Currency, d.Amount, d.WithholdingAmount, d.Advance, d.EntryNumber!,
            [.. d.Allocations.Select(a => new AllocationDto(a.DocumentId, a.DocumentNumber, a.Amount))]),
        $"treasury:{d.CompanyCode}:{d.Number}");

    /// <summary>The tax lines of a posted bill or debit note.</summary>
    public static void Tax(IIntegrationEvents events, PurchaseDocument d, bool replayed = false) => events.Publish(FinanceEvents.TaxPosted,
        new TaxPosted(d.CompanyCode, d.Kind == PurchaseKind.Bill ? "bill" : "debit-note", d.Number!, d.Date, d.PartyCode, d.PartyNameEn, d.PartyNameAr, d.PartyTaxNumber,
            d.Currency, d.EntryNumber!, [.. d.Lines.OrderBy(l => l.LineNumber).Select(l => new TaxPostedLine(l.LineNumber, l.TaxCode, l.TaxRate, l.Net, l.Tax))], null,
            d.PostedAt, replayed ? true : null),
        $"tax:{d.CompanyCode}:{(d.Kind == PurchaseKind.Bill ? "bill" : "debit-note")}:{d.Number}");

    /// <summary>The withholding of a posted receipt or payment; nothing is sent when none was withheld.</summary>
    public static void Tax(IIntegrationEvents events, TreasuryDocument d, bool replayed = false)
    {
        if (d.WithholdingCode is null || d.WithholdingAmount == 0) return;
        var kind = d.Kind == TreasuryKind.Receipt ? "receipt" : "payment";
        events.Publish(FinanceEvents.TaxPosted,
            new TaxPosted(d.CompanyCode, kind, d.Number!, d.Date, d.PartyCode, d.PartyNameEn, d.PartyNameAr, d.PartyTaxNumber, d.Currency, d.EntryNumber!, [],
                new TaxPostedWithholding(d.WithholdingCode, d.WithholdingRate, d.WithholdingBase, d.WithholdingAmount), d.PostedAt, replayed ? true : null),
            $"tax:{d.CompanyCode}:{kind}:{d.Number}");
    }

    public static void Journal(IIntegrationEvents events, JournalEntry entry) => events.Publish(FinanceEvents.JournalPosted,
        new JournalPosted(entry.CompanyCode, entry.Number!, entry.Date, entry.Currency, entry.ReversesNumber,
            [.. entry.Lines.OrderBy(l => l.LineNumber).Select(l => new JournalPostedLine(l.AccountCode, l.Debit, l.Credit))]),
        $"journal:{entry.CompanyCode}:{entry.Number}");
}
