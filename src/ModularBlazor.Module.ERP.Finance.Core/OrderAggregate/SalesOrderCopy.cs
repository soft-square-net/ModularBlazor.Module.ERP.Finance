namespace ModularBlazor.Module.ERP.Finance.Core.OrderAggregate;

public sealed class SalesOrderLineCopy
{
    private SalesOrderLineCopy() { } // EF Core

    internal SalesOrderLineCopy(int lineNumber, string itemCode, decimal quantity, decimal unitPrice, decimal delivered, decimal invoiced) =>
        (LineNumber, ItemCode, Quantity, UnitPrice, DeliveredQuantity, InvoicedQuantity) = (lineNumber, itemCode, quantity, unitPrice, delivered, invoiced);

    public int Id { get; private set; }
    public int LineNumber { get; private set; }
    public string ItemCode { get; private set; } = "";
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }

    /// <summary>What the stores delivered, as Sales last told (it follows Inventory's deliveries).</summary>
    public decimal DeliveredQuantity { get; private set; }

    /// <summary>What posted invoices claimed. Finance's own: Sales does not send it.</summary>
    public decimal InvoicedQuantity { get; private set; }

    /// <summary>What an invoice may still claim: delivered and not yet invoiced.</summary>
    public decimal Invoiceable => Math.Max(DeliveredQuantity - InvoicedQuantity, 0m);

    internal void Invoice(decimal quantity) => InvoicedQuantity += quantity;
}

/// <summary>
/// What Finance keeps of a Sales order to invoice what was delivered: the lines, their price and how much was delivered and
/// invoiced. Sales owns the order and the delivered quantity (<c>erp-sales.order-changed.v1</c>); the invoiced quantity is
/// Finance's, moved by the invoices it posts, and Sales is told (<c>erp-finance.order-invoiced.v1</c>).
/// </summary>
public sealed class SalesOrderCopy : AggregateRoot<int>, ITenantOwned
{
    public const int NumberMaxLength = 40;

    private readonly List<SalesOrderLineCopy> _lines = [];

    private SalesOrderCopy() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string Number { get; private set; } = "";
    public string Status { get; private set; } = "";
    public string CustomerCode { get; private set; } = "";
    public string Currency { get; private set; } = "";
    public int SourceVersion { get; private set; }
    public IReadOnlyList<SalesOrderLineCopy> Lines => _lines;

    public static SalesOrderCopy Create(
        string company, string number, string status, string customer, string currency,
        IEnumerable<(int Line, string Item, decimal Quantity, decimal Price, decimal Delivered)> lines, int version)
    {
        var copy = new SalesOrderCopy { CompanyCode = company, Number = number };
        copy.Apply(status, customer, currency, lines, version, force: true);
        return copy;
    }

    /// <summary>Events can arrive out of order: an older version changes nothing. What was invoiced stays with its line number.</summary>
    public void Apply(
        string status, string customer, string currency, IEnumerable<(int Line, string Item, decimal Quantity, decimal Price, decimal Delivered)> lines,
        int version, bool force = false)
    {
        if (!force && version <= SourceVersion) return;
        var invoiced = _lines.ToDictionary(l => l.LineNumber, l => l.InvoicedQuantity);
        (Status, CustomerCode, Currency, SourceVersion) = (status, customer, currency, version);
        _lines.Clear();
        _lines.AddRange(lines.Select(l => new SalesOrderLineCopy(l.Line, l.Item, l.Quantity, l.Price, l.Delivered, invoiced.GetValueOrDefault(l.Line))));
    }

    /// <summary>An invoice was posted for this quantity of the line.</summary>
    public void Invoice(int lineNumber, decimal quantity) => _lines.FirstOrDefault(l => l.LineNumber == lineNumber)?.Invoice(quantity);
}

public sealed class SalesOrderCopyByNumberSpec : SingleResultSpecification<SalesOrderCopy>
{
    public SalesOrderCopyByNumberSpec(string company, string number) => Query.Where(o => o.CompanyCode == company && o.Number == number);
}

public sealed class SalesOrderCopiesByNumbersSpec : Specification<SalesOrderCopy>
{
    public SalesOrderCopiesByNumbersSpec(string company, IReadOnlyCollection<string> numbers) => Query.Where(o => o.CompanyCode == company && numbers.Contains(o.Number));
}

/// <summary>A company's sales orders, optionally one customer's, by number, untracked.</summary>
public sealed class SalesOrderCopiesSpec : Specification<SalesOrderCopy>
{
    public SalesOrderCopiesSpec(string company, string? customer)
    {
        Query.Where(o => o.CompanyCode == company);
        if (!string.IsNullOrWhiteSpace(customer)) Query.Where(o => o.CustomerCode == customer);
        Query.OrderBy(o => o.Number).AsNoTracking();
    }
}
