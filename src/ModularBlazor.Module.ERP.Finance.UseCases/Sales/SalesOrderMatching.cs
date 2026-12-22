using soft.square.net.WebApi.Contracts.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Treasury;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Sales;

public sealed record SalesOrderLineView(int LineNumber, string ItemCode, decimal Quantity, decimal UnitPrice, decimal DeliveredQuantity, decimal InvoicedQuantity, decimal Invoiceable);

public sealed record SalesOrderSummary(string Number, string Status, string CustomerCode, string Currency, bool HasInvoiceable, bool HasInvoiced = false);

public sealed record SalesOrderView(string Number, string Status, string CustomerCode, string Currency, IReadOnlyList<SalesOrderLineView> Lines)
{
    public static SalesOrderView From(SalesOrderCopy o) => new(
        o.Number, o.Status, o.CustomerCode, o.Currency,
        [.. o.Lines.OrderBy(l => l.LineNumber).Select(l => new SalesOrderLineView(l.LineNumber, l.ItemCode, l.Quantity, l.UnitPrice, l.DeliveredQuantity, l.InvoicedQuantity, l.Invoiceable))]);
}

/// <summary>A company's sales orders (a customer's), for an invoice to be matched to; the ones with goods still to invoice first.</summary>
public sealed record ListSalesOrdersQuery(string Company, string? Customer, bool InvoiceableOnly) : IQuery<Result<IReadOnlyList<SalesOrderSummary>>>;

public sealed class ListSalesOrdersHandler(IReadRepository<SalesOrderCopy> orders) : IQueryHandler<ListSalesOrdersQuery, Result<IReadOnlyList<SalesOrderSummary>>>
{
    public async ValueTask<Result<IReadOnlyList<SalesOrderSummary>>> Handle(ListSalesOrdersQuery query, CancellationToken ct)
    {
        var customer = string.IsNullOrWhiteSpace(query.Customer) ? null : query.Customer.Trim().ToUpperInvariant();
        var list = await orders.ListAsync(new SalesOrderCopiesSpec(query.Company.Trim().ToUpperInvariant(), customer), ct);
        return Result<IReadOnlyList<SalesOrderSummary>>.Success(
            [.. list.Select(o => new SalesOrderSummary(o.Number, o.Status, o.CustomerCode, o.Currency, o.Lines.Any(l => l.Invoiceable > 0), o.Lines.Any(l => l.InvoicedQuantity > 0))).Where(o => !query.InvoiceableOnly || o.HasInvoiceable)]);
    }
}

public sealed record GetSalesOrderQuery(string Company, string Number) : IQuery<Result<SalesOrderView>>;

public sealed class GetSalesOrderHandler(IReadRepository<SalesOrderCopy> orders) : IQueryHandler<GetSalesOrderQuery, Result<SalesOrderView>>
{
    public async ValueTask<Result<SalesOrderView>> Handle(GetSalesOrderQuery query, CancellationToken ct) =>
        await orders.FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec(query.Company.Trim().ToUpperInvariant(), query.Number.Trim().ToUpperInvariant()), ct) is { } order
            ? SalesOrderView.From(order)
            : Result<SalesOrderView>.NotFound("There is no such sales order. Orders arrive when Sales approves them.");
}

/// <summary>Keeps an order Sales changed (its lines, and what was delivered). The platform saves with the inbox row.</summary>
public sealed class SalesOrderChangedHandler(IRepository<SalesOrderCopy> copies) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var order = envelope.DataAs<SalesOrderChanged>();
        var company = order.CompanyCode.Trim().ToUpperInvariant();
        var number = order.Number.Trim().ToUpperInvariant();
        var lines = order.Lines.Select(l => (l.LineNumber, l.ItemCode, l.Quantity, l.UnitPrice, l.DeliveredQuantity)).ToList();
        if (await copies.FirstOrDefaultAsync(new SalesOrderCopyByNumberSpec(company, number), ct) is { } copy)
            copy.Apply(order.Status, order.CustomerCode, order.Currency, lines, order.Version);
        else
            await copies.AddAsync(SalesOrderCopy.Create(company, number, order.Status, order.CustomerCode, order.Currency, lines, order.Version), ct);
    }
}

/// <summary>
/// Matches the lines of an invoice to the delivered goods of Sales orders. A matched line invoices at most what was
/// delivered and not yet invoiced, of an order of the same customer, at the order's price: the price is read from the copy,
/// never taken from the request. Delivery already booked the cost of goods sold; the invoice books the revenue.
/// </summary>
public sealed class InvoiceMatching(IRepository<SalesOrderCopy> orders)
{
    private static string Name(string? order) => order?.Trim().ToUpperInvariant() ?? "";

    private async Task<Dictionary<string, SalesOrderCopy>> LoadAsync(string company, IEnumerable<string> numbers, CancellationToken ct) =>
        (await orders.ListAsync(new SalesOrderCopiesByNumbersSpec(company, [.. numbers.Distinct()]), ct)).ToDictionary(o => o.Number);

    /// <summary>The same lines with the order's price filled in (as the line's price too), or why they cannot be matched.</summary>
    public async Task<Result<IReadOnlyList<SalesLineInput>>> PrepareAsync(
        string company, string partyCode, SalesKind kind, IReadOnlyList<SalesLineInput> lines, CancellationToken ct)
    {
        var matched = lines.Where(l => !string.IsNullOrWhiteSpace(l.Order)).ToList();
        if (matched.Count == 0) return Result<IReadOnlyList<SalesLineInput>>.Success(lines);

        var found = await LoadAsync(company, matched.Select(l => Name(l.Order)), ct);
        var wanted = lines.Select((l, i) => (No: i + 1, Order: Name(l.Order), Line: l.OrderLine ?? 0, Quantity: l.Quantity ?? 0m)).Where(w => w.Order.Length > 0);
        if (Check(partyCode, kind == SalesKind.CreditNote, wanted, found) is { } why) return Result<IReadOnlyList<SalesLineInput>>.Conflict(why);

        return Result<IReadOnlyList<SalesLineInput>>.Success([.. lines.Select(l =>
        {
            if (string.IsNullOrWhiteSpace(l.Order)) return l with { Order = null, OrderLine = null, OrderPrice = null };
            var price = found[Name(l.Order)].Lines.First(x => x.LineNumber == l.OrderLine).UnitPrice;
            var matchedLine = found[Name(l.Order)].Lines.First(x => x.LineNumber == l.OrderLine);
            return l with { Order = Name(l.Order), UnitPrice = price, OrderPrice = price, ItemCode = matchedLine.ItemCode };
        })]);
    }

    /// <summary>Checks a saved document again (when it is approved, and inside the posting transaction).</summary>
    public async Task<string?> CheckAsync(SalesDocument document, CancellationToken ct) =>
        (await CheckLoadedAsync(document, ct)).Why;

    /// <summary>Checks the document and returns the orders it matched (tracked, to move their invoiced quantity).</summary>
    public async Task<(string? Why, IReadOnlyDictionary<string, SalesOrderCopy> Orders)> CheckLoadedAsync(SalesDocument document, CancellationToken ct)
    {
        var matched = document.Lines.Where(l => l.IsMatched).ToList();
        if (matched.Count == 0) return (null, new Dictionary<string, SalesOrderCopy>());
        var found = await LoadAsync(document.CompanyCode, matched.Select(l => l.OrderNumber!), ct);
        return (Check(document.PartyCode, document.Kind == SalesKind.CreditNote, matched.Select(l => (l.LineNumber, l.OrderNumber!, l.OrderLine ?? 0, l.Quantity)), found), found);
    }

    private static string? Check(
        string partyCode, bool credit, IEnumerable<(int No, string Order, int Line, decimal Quantity)> wanted, IReadOnlyDictionary<string, SalesOrderCopy> found)
    {
        var all = wanted.ToList();
        foreach (var (no, number, line, _) in all)
        {
            string Line(string what) => $"Line {no}: {what}";
            if (!found.TryGetValue(number, out var order)) return Line($"there is no sales order {number}. Orders arrive when Sales approves them.");
            if (order.CustomerCode != partyCode) return Line($"the order {number} is for customer {order.CustomerCode}, not {partyCode}.");
            if (order.Lines.All(l => l.LineNumber != line)) return Line($"the order {number} has no line {line}.");
        }
        foreach (var group in all.GroupBy(w => (w.Order, w.Line)))
        {
            var ordered = found[group.Key.Order].Lines.First(l => l.LineNumber == group.Key.Line);
            var quantity = group.Sum(w => w.Quantity);
            if (credit)
            {
                if (quantity > ordered.InvoicedQuantity)
                    return $"Line {group.First().No}: order {group.Key.Order} line {ordered.LineNumber} ({ordered.ItemCode}) has {ordered.InvoicedQuantity:0.####} invoiced; " +
                           $"the credit note has {quantity:0.####}. A credit note takes back only what was invoiced.";
                continue;
            }
            if (quantity > ordered.Invoiceable)
                return $"Line {group.First().No}: order {group.Key.Order} line {ordered.LineNumber} ({ordered.ItemCode}) has {ordered.Invoiceable:0.####} delivered and not yet invoiced; " +
                       $"the invoice has {quantity:0.####}. Goods are invoiced after they are delivered.";
        }
        return null;
    }

    /// <summary>Moves the invoiced quantity of each matched line on the (tracked) orders and tells Sales.</summary>
    public static void Invoice(IIntegrationEvents events, SalesDocument document, string number, IReadOnlyDictionary<string, SalesOrderCopy> orders)
    {
        var matched = document.Lines.Where(l => l.IsMatched).ToList();
        if (matched.Count == 0) return;
        var sign = document.Kind == SalesKind.CreditNote ? -1m : 1m; // a credit note takes back what was invoiced; Sales is told with negative quantities
        foreach (var line in matched) orders[line.OrderNumber!].Invoice(line.OrderLine!.Value, sign * line.Quantity);
        events.Publish(
            FinanceEvents.OrderInvoiced,
            new OrderInvoiced(document.CompanyCode, number, document.PartyCode,
                [.. matched.Select(l => new OrderInvoicedLine(l.OrderNumber!, l.OrderLine!.Value, sign * l.Quantity, sign * l.Net))]),
            $"order-invoiced:{document.CompanyCode}:{number}");
    }
}

/// <summary>What a customer still owes: the open amount of every posted invoice (less credit notes and approved receipts).</summary>
public sealed record CustomerBalance(string Customer, decimal Open);

public sealed record GetCustomerBalanceQuery(string Company, string Customer) : IQuery<Result<CustomerBalance>>;

public sealed class GetCustomerBalanceHandler(IOpenItems items) : IQueryHandler<GetCustomerBalanceQuery, Result<CustomerBalance>>
{
    public async ValueTask<Result<CustomerBalance>> Handle(GetCustomerBalanceQuery query, CancellationToken ct)
    {
        var customer = query.Customer.Trim().ToUpperInvariant();
        var open = await items.ListAsync(query.Company.Trim().ToUpperInvariant(), Core.TreasuryAggregate.TreasuryKind.Receipt, customer, 0, ct);
        return new CustomerBalance(customer, open.Sum(i => i.Open));
    }
}
