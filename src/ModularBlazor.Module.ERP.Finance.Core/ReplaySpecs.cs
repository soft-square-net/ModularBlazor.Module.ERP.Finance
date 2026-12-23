using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;

namespace ModularBlazor.Module.ERP.Finance.Core;

// What a replay reads: the posted documents of a company a page at a time, in the order they were made (by id, so a page never skips or repeats one).

public sealed class PostedSalesAfterSpec : Specification<SalesDocument>
{
    public PostedSalesAfterSpec(string companyCode, int afterId, int take) =>
        Query.Where(d => d.CompanyCode == companyCode && d.Status == SalesStatus.Posted && d.Id > afterId).OrderBy(d => d.Id).Take(take).AsNoTracking();
}

public sealed class PostedPurchasesAfterSpec : Specification<PurchaseDocument>
{
    public PostedPurchasesAfterSpec(string companyCode, int afterId, int take) =>
        Query.Where(d => d.CompanyCode == companyCode && d.Status == PurchaseStatus.Posted && d.Id > afterId).OrderBy(d => d.Id).Take(take).AsNoTracking();
}

public sealed class PostedTreasuryAfterSpec : Specification<TreasuryDocument>
{
    public PostedTreasuryAfterSpec(string companyCode, int afterId, int take) =>
        Query.Where(d => d.CompanyCode == companyCode && d.Status == TreasuryStatus.Posted && d.Id > afterId).OrderBy(d => d.Id).Take(take).AsNoTracking();
}

public sealed class PostedEntriesAfterSpec : Specification<JournalEntry>
{
    public PostedEntriesAfterSpec(string companyCode, int afterId, int take) =>
        Query.Where(e => e.CompanyCode == companyCode && e.Status == EntryStatus.Posted && e.Id > afterId).OrderBy(e => e.Id).Take(take).AsNoTracking();
}
