using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Purchases;

public sealed record OrderLineView(int LineNumber, string ItemCode, decimal Quantity, decimal UnitPrice, decimal ReceivedQuantity, decimal BilledQuantity, decimal Billable);

public sealed record OrderSummary(string Number, string Status, string SupplierCode, string Currency, bool HasBillable);

public sealed record OrderView(string Number, string Status, string SupplierCode, string Currency, IReadOnlyList<OrderLineView> Lines)
{
    public static OrderView From(OrderCopy o) => new(
        o.Number, o.Status, o.SupplierCode, o.Currency,
        [.. o.Lines.OrderBy(l => l.LineNumber).Select(l => new OrderLineView(l.LineNumber, l.ItemCode, l.Quantity, l.UnitPrice, l.ReceivedQuantity, l.BilledQuantity, l.Billable))]);
}

/// <summary>A company's orders (a supplier's), for a bill to be matched to; the ones with goods still to bill first.</summary>
public sealed record ListOrdersQuery(string Company, string? Supplier, bool BillableOnly) : IQuery<Result<IReadOnlyList<OrderSummary>>>;

public sealed class ListOrdersHandler(IReadRepository<OrderCopy> orders) : IQueryHandler<ListOrdersQuery, Result<IReadOnlyList<OrderSummary>>>
{
    public async ValueTask<Result<IReadOnlyList<OrderSummary>>> Handle(ListOrdersQuery query, CancellationToken ct)
    {
        var supplier = string.IsNullOrWhiteSpace(query.Supplier) ? null : query.Supplier.Trim().ToUpperInvariant();
        var list = await orders.ListAsync(new OrderCopiesSpec(query.Company.Trim().ToUpperInvariant(), supplier), ct);
        return Result<IReadOnlyList<OrderSummary>>.Success(
            [.. list.Select(o => new OrderSummary(o.Number, o.Status, o.SupplierCode, o.Currency, o.Lines.Any(l => l.Billable > 0))).Where(o => !query.BillableOnly || o.HasBillable)]);
    }
}

public sealed record GetOrderQuery(string Company, string Number) : IQuery<Result<OrderView>>;

public sealed class GetOrderHandler(IReadRepository<OrderCopy> orders) : IQueryHandler<GetOrderQuery, Result<OrderView>>
{
    public async ValueTask<Result<OrderView>> Handle(GetOrderQuery query, CancellationToken ct) =>
        await orders.FirstOrDefaultAsync(new OrderCopyByNumberSpec(query.Company.Trim().ToUpperInvariant(), query.Number.Trim().ToUpperInvariant()), ct) is { } order
            ? OrderView.From(order)
            : Result<OrderView>.NotFound("There is no such order. Orders arrive when Purchasing approves them.");
}

/// <summary>Keeps an order Purchasing changed (its lines, and what was received). The platform saves with the inbox row.</summary>
public sealed class OrderChangedHandler(IRepository<OrderCopy> copies) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var order = envelope.DataAs<PurchasingOrderChanged>();
        var company = order.CompanyCode.Trim().ToUpperInvariant();
        var lines = order.Lines.Select(l => (l.LineNumber, l.ItemCode, l.Quantity, l.UnitPrice, l.ReceivedQuantity)).ToList();
        if (await copies.FirstOrDefaultAsync(new OrderCopyByNumberSpec(company, order.Number), ct) is { } copy)
            copy.Apply(order.Status, order.SupplierCode, order.Currency, lines, order.Version);
        else
            await copies.AddAsync(OrderCopy.Create(company, order.Number, order.Status, order.SupplierCode, order.Currency, lines, order.Version), ct);
    }
}

/// <summary>
/// Matches the lines of a bill to the received goods of Purchasing orders. A matched line bills at most what was received
/// and not yet billed, of an order of the same supplier; the order's price is read from the copy, never taken from the
/// request. The books then clear <i>goods received, not invoiced</i> at that price and put any difference in the price variance.
/// </summary>
public sealed class BillMatching(IRepository<OrderCopy> orders)
{
    public const string GoodsReceivedRole = "goods-received";
    public const string PriceVarianceRole = "price-variance";

    private static string Name(string? order) => order?.Trim().ToUpperInvariant() ?? "";

    private async Task<Dictionary<string, OrderCopy>> LoadAsync(string company, IEnumerable<string> numbers, CancellationToken ct) =>
        (await orders.ListAsync(new OrderCopiesByNumbersSpec(company, [.. numbers.Distinct()]), ct)).ToDictionary(o => o.Number);

    /// <summary>The same lines with the order's price filled in, or why they cannot be matched.</summary>
    public async Task<Result<IReadOnlyList<PurchaseLineInput>>> PrepareAsync(
        string company, string partyCode, PurchaseKind kind, IReadOnlyList<PurchaseLineInput> lines, CancellationToken ct)
    {
        var matched = lines.Where(l => !string.IsNullOrWhiteSpace(l.Order)).ToList();
        if (matched.Count == 0) return Result<IReadOnlyList<PurchaseLineInput>>.Success(lines);
        if (kind != PurchaseKind.Bill) return Result<IReadOnlyList<PurchaseLineInput>>.Invalid(new ValidationError("lines", "Only a bill is matched to an order."));

        var found = await LoadAsync(company, matched.Select(l => Name(l.Order)), ct);
        var wanted = lines.Select((l, i) => (No: i + 1, Order: Name(l.Order), Line: l.OrderLine ?? 0, Quantity: l.Quantity ?? 0m)).Where(w => w.Order.Length > 0);
        if (Check(partyCode, wanted, found) is { } why) return Result<IReadOnlyList<PurchaseLineInput>>.Conflict(why);

        return Result<IReadOnlyList<PurchaseLineInput>>.Success([.. lines.Select(l =>
            string.IsNullOrWhiteSpace(l.Order)
                ? l with { Order = null, OrderLine = null, OrderPrice = null }
                : l with { Order = Name(l.Order), OrderPrice = found[Name(l.Order)].Lines.First(x => x.LineNumber == l.OrderLine).UnitPrice })]);
    }

    /// <summary>Checks a saved document again (when it is approved, and inside the posting transaction).</summary>
    public async Task<string?> CheckAsync(PurchaseDocument document, CancellationToken ct) =>
        (await CheckLoadedAsync(document, ct)).Why;

    /// <summary>Checks the document and returns the orders it matched (tracked, to move their billed quantity).</summary>
    public async Task<(string? Why, IReadOnlyDictionary<string, OrderCopy> Orders)> CheckLoadedAsync(PurchaseDocument document, CancellationToken ct)
    {
        var matched = document.Lines.Where(l => l.IsMatched).ToList();
        if (matched.Count == 0) return (null, new Dictionary<string, OrderCopy>());
        var found = await LoadAsync(document.CompanyCode, matched.Select(l => l.OrderNumber!), ct);
        return (Check(document.PartyCode, matched.Select(l => (l.LineNumber, l.OrderNumber!, l.OrderLine ?? 0, l.Quantity)), found), found);
    }

    private static string? Check(
        string partyCode, IEnumerable<(int No, string Order, int Line, decimal Quantity)> wanted, IReadOnlyDictionary<string, OrderCopy> found)
    {
        var all = wanted.ToList();
        foreach (var (no, number, line, _) in all)
        {
            string Line(string what) => $"Line {no}: {what}";
            if (!found.TryGetValue(number, out var order)) return Line($"there is no order {number}. Orders arrive when Purchasing approves them.");
            if (order.SupplierCode != partyCode) return Line($"the order {number} is for supplier {order.SupplierCode}, not {partyCode}.");
            if (order.Lines.All(l => l.LineNumber != line)) return Line($"the order {number} has no line {line}.");
        }
        foreach (var group in all.GroupBy(w => (w.Order, w.Line)))
        {
            var ordered = found[group.Key.Order].Lines.First(l => l.LineNumber == group.Key.Line);
            var quantity = group.Sum(w => w.Quantity);
            if (quantity > ordered.Billable)
                return $"Line {group.First().No}: order {group.Key.Order} line {ordered.LineNumber} ({ordered.ItemCode}) has {ordered.Billable:0.####} received and not yet billed; " +
                       $"the bill has {quantity:0.####}. Goods are billed after they are received.";
        }
        return null;
    }

    /// <summary>Moves the billed quantity of each matched line on the (tracked) orders and tells Purchasing.</summary>
    public static void Bill(IIntegrationEvents events, PurchaseDocument document, string number, IReadOnlyDictionary<string, OrderCopy> orders)
    {
        var matched = document.Lines.Where(l => l.IsMatched).ToList();
        if (matched.Count == 0) return;
        foreach (var line in matched) orders[line.OrderNumber!].Bill(line.OrderLine!.Value, line.Quantity);
        events.Publish(
            FinanceEvents.OrderBilled,
            new OrderBilled(document.CompanyCode, number, document.SupplierNumber, document.PartyCode,
                [.. matched.Select(l => new OrderBilledLine(l.OrderNumber!, l.OrderLine!.Value, l.Quantity, l.Net, l.MatchedValue))]),
            $"order-billed:{document.CompanyCode}:{number}");
    }
}
