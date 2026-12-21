using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Periods;

/// <summary>Something that stops a period from closing.</summary>
/// <param name="Code">Stable, for code and translation.</param>
/// <param name="Reason">For people, in English.</param>
public sealed record CloseProblem(string Code, int Count, string Reason);

/// <summary>
/// A period closes when the earlier ones are closed, nothing dated in it still waits to be booked, and each control
/// account is what the customers' (suppliers') balances add up to at the end of the period. A company that marks inventory
/// control accounts also has them agree with Inventory's stock value, and goods received, not invoiced, with the receipts
/// against orders that no matched bill has cleared.
/// </summary>
public sealed class CloseChecks(
    IReadRepository<FiscalYear> years, IReadRepository<JournalEntry> entries, IReadRepository<PostingRecord> requests,
    IReadRepository<Account> accounts, ILedgerData ledger, Subledgers subledgers, IReadRepository<PurchaseDocument> bills, IStockValueSource stock)
{
    public async Task<IReadOnlyList<CloseProblem>> RunAsync(string company, FiscalPeriod period, CancellationToken ct)
    {
        var problems = new List<CloseProblem>();
        void Add(string code, int count, string reason)
        {
            if (count > 0) problems.Add(new CloseProblem(code, count, reason));
        }

        var earlier = (await years.ListAsync(new FiscalYearsSpec(company), ct))
            .SelectMany(y => y.Periods).Count(p => p.EndDate < period.StartDate && p.Status != PeriodStatus.Closed);
        Add("earlier-open", earlier, $"Earlier periods not closed: {earlier}.");

        var drafts = await entries.CountAsync(new DraftsInRangeSpec(company, period.StartDate, period.EndDate), ct);
        Add("drafts", drafts, $"Draft entries dated in the period: {drafts}.");

        var rejected = await requests.CountAsync(new RejectedInRangeSpec(company, period.StartDate, period.EndDate), ct);
        Add("rejected-requests", rejected, $"Requests from other modules not booked: {rejected}.");

        foreach (var (control, kind, name) in new[]
                 {
                     (AccountControl.Receivables, TreasuryKind.Receipt, "Receivables"),
                     (AccountControl.Payables, TreasuryKind.Payment, "Payables")
                 })
        {
            var codes = (await accounts.ListAsync(new ChartSpec(company), ct)).Where(a => a.Control == control).Select(a => a.Code).ToHashSet();
            // Debit minus credit; payables are a liability, so what is owed is the opposite.
            var inLedger = (await ledger.SumsAsync(new ReportFilter(company, period.EndDate, period.EndDate, DateOnly.MinValue, null), ct))
                .Where(s => codes.Contains(s.Account)).Sum(s => s.Before + s.Debit - s.Credit);
            if (control == AccountControl.Payables) inLedger = -inLedger;
            var inSubledger = await subledgers.TotalAsync(company, kind, period.EndDate, ct);
            if (inLedger != inSubledger)
                Add($"{name.ToLowerInvariant()}-differ", 1,
                    $"{name}: the control accounts hold {inLedger:0.00}, the {(kind == TreasuryKind.Receipt ? "customer" : "supplier")} balances add up to {inSubledger:0.00}.");
        }

        var chart = await accounts.ListAsync(new ChartSpec(company), ct);
        var stockCodes = chart.Where(a => a.Control == AccountControl.Inventory).Select(a => a.Code).ToHashSet();
        var receivedCodes = chart.Where(a => a.Control == AccountControl.GoodsReceived).Select(a => a.Code).ToHashSet();
        if (stockCodes.Count + receivedCodes.Count > 0)
        {
            StockTotals? inventory = null;
            try
            {
                inventory = await stock.TotalsAsync(company, period.EndDate, ct);
                if (inventory is null) Add("inventory-unknown", 1, $"Inventory has no stock for {company}, or you may not see it, so the stock accounts cannot be checked.");
            }
            catch (InventoryUnavailableException e)
            {
                Add("inventory-unreachable", 1, $"Inventory could not be asked, so the stock accounts cannot be checked: {e.Message}");
            }

            if (inventory is not null)
            {
                var sums = (await ledger.SumsAsync(new ReportFilter(company, period.EndDate, period.EndDate, DateOnly.MinValue, null), ct)).ToList();
                if (stockCodes.Count > 0)
                {
                    var held = sums.Where(s => stockCodes.Contains(s.Account)).Sum(s => s.Before + s.Debit - s.Credit);
                    if (held != inventory.StockValue)
                        Add("stock-differ", 1, $"Stock: the inventory control accounts hold {held:0.00}, Inventory's stock is worth {inventory.StockValue:0.00}.");
                }
                if (receivedCodes.Count > 0)
                {
                    // Owed for goods that arrived: what receipts credited, less what matched bills cleared (a liability, so credit minus debit).
                    var owed = -sums.Where(s => receivedCodes.Contains(s.Account)).Sum(s => s.Before + s.Debit - s.Credit);
                    var cleared = (await bills.ListAsync(new PostedMatchedBillsSpec(company, period.EndDate), ct)).Sum(b => b.Lines.Sum(l => l.MatchedValue));
                    var expected = inventory.ReceivedValue - cleared;
                    if (owed != expected)
                        Add("grni-differ", 1,
                            $"Goods received, not invoiced: the control accounts hold {owed:0.00}, receipts against orders ({inventory.ReceivedValue:0.00}) less matched bills ({cleared:0.00}) leave {expected:0.00}.");
                }
            }
        }

        return problems;
    }
}

public sealed record CheckPeriodCloseQuery(string Company, string Code, int Number) : IQuery<Result<IReadOnlyList<CloseProblem>>>;

public sealed class CheckPeriodCloseHandler(IReadRepository<FiscalYear> years, CloseChecks checks)
    : IQueryHandler<CheckPeriodCloseQuery, Result<IReadOnlyList<CloseProblem>>>
{
    public async ValueTask<Result<IReadOnlyList<CloseProblem>>> Handle(CheckPeriodCloseQuery query, CancellationToken ct)
    {
        var company = query.Company.ToUpperInvariant();
        var period = (await years.ListAsync(new FiscalYearsSpec(company), ct))
            .FirstOrDefault(y => y.Code == query.Code.ToUpperInvariant())?.Periods.FirstOrDefault(p => p.Number == query.Number);
        return period is null
            ? Result<IReadOnlyList<CloseProblem>>.NotFound("There is no such period.")
            : Result<IReadOnlyList<CloseProblem>>.Success(await checks.RunAsync(company, period, ct));
    }
}
