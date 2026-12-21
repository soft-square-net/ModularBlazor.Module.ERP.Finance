namespace ModularBlazor.Module.ERP.Finance.Core.OrderAggregate;

public sealed class OrderLineCopy
{
    private OrderLineCopy() { } // EF Core

    internal OrderLineCopy(int lineNumber, string itemCode, decimal quantity, decimal unitPrice, decimal received, decimal billed) =>
        (LineNumber, ItemCode, Quantity, UnitPrice, ReceivedQuantity, BilledQuantity) = (lineNumber, itemCode, quantity, unitPrice, received, billed);

    public int Id { get; private set; }
    public int LineNumber { get; private set; }
    public string ItemCode { get; private set; } = "";
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }

    /// <summary>What the stores received, as Purchasing last told (it follows Inventory's receipts).</summary>
    public decimal ReceivedQuantity { get; private set; }

    /// <summary>What posted bills claimed. Finance's own: Purchasing does not send it.</summary>
    public decimal BilledQuantity { get; private set; }

    /// <summary>What a bill may still claim: received and not yet billed.</summary>
    public decimal Billable => Math.Max(ReceivedQuantity - BilledQuantity, 0m);

    internal void Bill(decimal quantity) => BilledQuantity += quantity;
}

/// <summary>
/// What Finance keeps of a Purchasing order to match a supplier's bill to it: the lines, their price and how much came in
/// and was billed. Purchasing owns the order and the received quantity (<c>erp-purchasing.order-changed.v1</c>); the billed
/// quantity is Finance's, moved by the bills it posts, and Purchasing is told (<c>erp-finance.order-billed.v1</c>).
/// </summary>
public sealed class OrderCopy : AggregateRoot<int>, ITenantOwned
{
    public const int NumberMaxLength = 40;

    private readonly List<OrderLineCopy> _lines = [];

    private OrderCopy() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string Number { get; private set; } = "";
    public string Status { get; private set; } = "";
    public string SupplierCode { get; private set; } = "";
    public string Currency { get; private set; } = "";
    public int SourceVersion { get; private set; }
    public IReadOnlyList<OrderLineCopy> Lines => _lines;

    public static OrderCopy Create(
        string company, string number, string status, string supplier, string currency, IEnumerable<(int Line, string Item, decimal Quantity, decimal Price, decimal Received)> lines, int version)
    {
        var copy = new OrderCopy { CompanyCode = company, Number = number };
        copy.Apply(status, supplier, currency, lines, version, force: true);
        return copy;
    }

    /// <summary>Events can arrive out of order: an older version changes nothing. What was billed stays with its line number.</summary>
    public void Apply(
        string status, string supplier, string currency, IEnumerable<(int Line, string Item, decimal Quantity, decimal Price, decimal Received)> lines, int version, bool force = false)
    {
        if (!force && version <= SourceVersion) return;
        var billed = _lines.ToDictionary(l => l.LineNumber, l => l.BilledQuantity);
        (Status, SupplierCode, Currency, SourceVersion) = (status, supplier, currency, version);
        _lines.Clear();
        _lines.AddRange(lines.Select(l => new OrderLineCopy(l.Line, l.Item, l.Quantity, l.Price, l.Received, billed.GetValueOrDefault(l.Line))));
    }

    /// <summary>A bill was posted for this quantity of the line.</summary>
    public void Bill(int lineNumber, decimal quantity) => _lines.FirstOrDefault(l => l.LineNumber == lineNumber)?.Bill(quantity);
}

public sealed class OrderCopyByNumberSpec : SingleResultSpecification<OrderCopy>
{
    public OrderCopyByNumberSpec(string company, string number) => Query.Where(o => o.CompanyCode == company && o.Number == number);
}

public sealed class OrderCopiesByNumbersSpec : Specification<OrderCopy>
{
    public OrderCopiesByNumbersSpec(string company, IReadOnlyCollection<string> numbers) => Query.Where(o => o.CompanyCode == company && numbers.Contains(o.Number));
}

/// <summary>A company's orders, optionally one supplier's, newest number last, untracked.</summary>
public sealed class OrderCopiesSpec : Specification<OrderCopy>
{
    public OrderCopiesSpec(string company, string? supplier)
    {
        Query.Where(o => o.CompanyCode == company);
        if (!string.IsNullOrWhiteSpace(supplier)) Query.Where(o => o.SupplierCode == supplier);
        Query.OrderBy(o => o.Number).AsNoTracking();
    }
}
