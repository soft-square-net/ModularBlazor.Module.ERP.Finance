using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;

using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;

namespace ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PurchaseKind>))]
public enum PurchaseKind
{
    Bill = 1,
    DebitNote = 2
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PurchaseStatus>))]
public enum PurchaseStatus
{
    Draft = 1,
    Approved = 2,
    Posted = 3
}

/// <summary>A line as it is typed. The tax code gives the rate; the revenue account is where the net amount is booked.</summary>
/// <param name="Order">A bill line can be matched to a line of a Purchasing order (<paramref name="OrderLine"/>): goods that were received. The goods-received
/// account is debited at the order's price, a difference goes to the price variance, and no expense account is given.</param>
/// <param name="OrderPrice">The order's price, set by the server from its copy of the order; whatever is sent is replaced.</param>
public sealed record PurchaseLineInput(
    string? Description, decimal? Quantity, decimal? UnitPrice, decimal? DiscountPercent, string? TaxCode, string? ExpenseAccount,
    string? Order = null, int? OrderLine = null, decimal? OrderPrice = null, string? ProjectCode = null);

public sealed class PurchaseLine
{
    private PurchaseLine() { } // EF Core

    internal PurchaseLine(int number, string description, decimal quantity, decimal unitPrice, decimal discount, string? taxCode,
        decimal taxRate, string revenueAccount, string? order = null, int? orderLine = null, decimal? orderPrice = null, string? projectCode = null, ForeignTerms? foreign = null)
    {
        ProjectCode = projectCode;
        (LineNumber, Description, Quantity, UnitPrice, DiscountPercent, TaxCode, TaxRate, ExpenseAccount) =
            (number, description, quantity, unitPrice, discount, taxCode, taxRate, revenueAccount);
        (OrderNumber, OrderLine, OrderUnitPrice) = (order, orderLine, orderPrice);
        Net = Rules.Money(quantity * unitPrice * (1 - discount / 100m));
        Tax = Rules.Money(Net * taxRate / 100m);
        Total = Net + Tax;
        if (foreign is null) return;
        // In another currency the price is typed in it: the line is worked out there, then each amount is turned into the company's currency.
        (ForeignUnitPrice, ForeignNet, ForeignTax, ForeignTotal) = (unitPrice, Net, Tax, Total);
        UnitPrice = decimal.Round(unitPrice * foreign.Rate, 4, MidpointRounding.AwayFromZero);
        Net = foreign.ToBase(ForeignNet.Value);
        Tax = foreign.ToBase(ForeignTax.Value);
        Total = Net + Tax;
    }

    public int Id { get; private set; }
    public int LineNumber { get; private set; }
    public string Description { get; private set; } = "";
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal DiscountPercent { get; private set; }
    public string? TaxCode { get; private set; }

    /// <summary>The tax code's rate (a percentage) when the line was written; a later change of the code does not touch it.</summary>
    public decimal TaxRate { get; private set; }

    public string ExpenseAccount { get; private set; } = "";

    /// <summary>The project this cost belongs to: its code in the Projects module, which is not checked here. It becomes the cost centre of the expense line. Null: none.</summary>
    public string? ProjectCode { get; private set; }
    public decimal Net { get; private set; }
    public decimal Tax { get; private set; }
    public decimal Total { get; private set; }

    /// <summary>In a foreign-currency document: the price as typed and the line's amounts in that currency (<c>UnitPrice</c>, <c>Net</c>, <c>Tax</c> and <c>Total</c> are in the company's currency). Null otherwise.</summary>
    public decimal? ForeignUnitPrice { get; private set; }

    public decimal? ForeignNet { get; private set; }
    public decimal? ForeignTax { get; private set; }
    public decimal? ForeignTotal { get; private set; }

    /// <summary>The order and line this line bills goods of (null: an ordinary expense line).</summary>
    public string? OrderNumber { get; private set; }

    public int? OrderLine { get; private set; }

    /// <summary>The order's price when the line was written: what the goods were received at.</summary>
    public decimal? OrderUnitPrice { get; private set; }

    public bool IsMatched => OrderNumber is not null;

    /// <summary>What clears goods received not invoiced: the quantity at the order's price.</summary>
    public decimal MatchedValue => OrderUnitPrice is { } price ? Rules.Money(Quantity * price) : 0m;

    /// <summary>Billed above (positive) or below (negative) what the goods were received at.</summary>
    public decimal PriceVariance => IsMatched ? Net - MatchedValue : 0m;
}

/// <summary>
/// A supplier bill or debit note, in the company's currency. A draft can be changed and removed; approving it
/// freezes the lines for review; posting it gives it its number and its journal entry, and nothing changes after that:
/// a mistake is corrected by a debit note.
/// </summary>
public sealed class PurchaseDocument : AggregateRoot<int>, ITenantOwned
{
    public const int MaxLines = 200;
    public const int TextMaxLength = 500;
    public const int NumberMaxLength = 40;
    public const int UserMaxLength = 200;
    public const int ReferenceMaxLength = 100;
    public const int SupplierNumberMaxLength = 50;

    /// <summary>The largest amount a decimal(19,4) column holds, kept well under so sums fit.</summary>
    public const decimal MaxAmount = 999_999_999_999m;

    private readonly List<PurchaseLine> _lines = [];

    private PurchaseDocument() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public PurchaseKind Kind { get; private set; }
    public PurchaseStatus Status { get; private set; }
    public string Currency { get; private set; } = "";
    public string? Number { get; private set; }

    public string PartyCode { get; private set; } = "";
    public string PartyNameEn { get; private set; } = "";
    public string PartyNameAr { get; private set; } = "";
    public string? PartyTaxNumber { get; private set; }

    /// <summary>The number the supplier gave their document: one supplier's number is used once per kind of document.</summary>
    public string SupplierNumber { get; private set; } = "";

    public DateOnly Date { get; private set; }
    public DateOnly DueDate { get; private set; }
    public string? PaymentTermCode { get; private set; }
    public string? Reference { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>For a debit note: the bill it takes back from.</summary>
    public int? OriginalId { get; private set; }

    public string? OriginalNumber { get; private set; }

    public decimal NetTotal { get; private set; }
    public decimal TaxTotal { get; private set; }
    public decimal GrossTotal { get; private set; }

    /// <summary>The currency the document was written in, when it is not the company's, and the rate used (company currency per unit); null for a document in the company's currency.</summary>
    public string? ForeignCurrency { get; private set; }

    public decimal? ExchangeRate { get; private set; }
    public decimal? ForeignNetTotal { get; private set; }
    public decimal? ForeignTaxTotal { get; private set; }
    public decimal? ForeignGrossTotal { get; private set; }

    /// <summary>The journal entry that booked it.</summary>
    public string? EntryNumber { get; private set; }

    public string? CreatedBy { get; private set; }
    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public string? PostedBy { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public int Version { get; private set; }
    public IReadOnlyList<PurchaseLine> Lines => _lines;

    /// <param name="rates">The rate of every tax code the lines may use, as MasterData gives it.</param>
    public static PurchaseDocument Create(
        PurchaseKind kind, string companyCode, string currency, PartySnapshot party, string? supplierNumber, DateOnly date, DateOnly dueDate, string? paymentTermCode,
        string? reference, string? notes, int? originalId, string? originalNumber, IReadOnlyList<PurchaseLineInput> lines,
        IReadOnlyDictionary<string, decimal> rates, string? user, ForeignTerms? foreign = null)
    {
        if (!Enum.IsDefined(kind)) throw new DomainException("A document is a bill or a debit note.");
        if (kind == PurchaseKind.DebitNote && originalId is null) throw new DomainException("A debit note takes back from a bill: choose it.");
        if (kind == PurchaseKind.Bill && originalId is not null) throw new DomainException("A bill does not refer to another bill.");

        var document = new PurchaseDocument
        {
            CompanyCode = companyCode, Currency = currency, Kind = kind, Status = PurchaseStatus.Draft, CreatedBy = user,
            OriginalId = originalId, OriginalNumber = originalNumber
        };
        document.Set(party, supplierNumber, date, dueDate, paymentTermCode, reference, notes, lines, rates, foreign);
        return document;
    }

    public void Update(
        PartySnapshot party, string? supplierNumber, DateOnly date, DateOnly dueDate, string? paymentTermCode, string? reference, string? notes,
        IReadOnlyList<PurchaseLineInput> lines, IReadOnlyDictionary<string, decimal> rates, ForeignTerms? foreign = null)
    {
        RequireStatus(PurchaseStatus.Draft, "changed");
        Set(party, supplierNumber, date, dueDate, paymentTermCode, reference, notes, lines, rates, foreign);
        Version++;
    }

    /// <summary>Someone other than the one who wrote the document approves it.</summary>
    public void Approve(string? user, DateTimeOffset at)
    {
        RequireStatus(PurchaseStatus.Draft, "approved");
        if (user is null || string.Equals(user, CreatedBy, StringComparison.Ordinal))
            throw new DomainException("A document is approved by someone other than the one who wrote it.");
        if (_lines.Count == 0 || GrossTotal <= 0) throw new DomainException("A document to approve has a total above zero.");
        (Status, ApprovedBy, ApprovedAt) = (PurchaseStatus.Approved, user, at);
        Version++;
    }

    /// <summary>Takes an approved document back to a draft, to change it.</summary>
    public void ReturnToDraft()
    {
        RequireStatus(PurchaseStatus.Approved, "returned to a draft");
        (Status, ApprovedBy, ApprovedAt) = (PurchaseStatus.Draft, null, null);
        Version++;
    }

    public void Post(string number, string entryNumber, string? user, DateTimeOffset at)
    {
        RequireStatus(PurchaseStatus.Approved, "posted");
        (Number, EntryNumber, Status, PostedBy, PostedAt) = (number, entryNumber, PurchaseStatus.Posted, user, at);
        Version++;
    }

    public void RequireDraftToDelete()
    {
        if (Status != PurchaseStatus.Draft) throw new DomainException($"{Number ?? "The document"} is not a draft and stays; correct it with a debit note.");
    }

    private void RequireStatus(PurchaseStatus status, string what)
    {
        if (Status != status) throw new DomainException($"{Number ?? "The document"} is {Status.ToString().ToLowerInvariant()}, so it cannot be {what}.");
    }

    private void Set(
        PartySnapshot party, string? supplierNumber, DateOnly date, DateOnly dueDate, string? paymentTermCode, string? reference, string? notes,
        IReadOnlyList<PurchaseLineInput> lines, IReadOnlyDictionary<string, decimal> rates, ForeignTerms? foreign)
    {
        if (date.Year is < 1900 or > 2200) throw new DomainException("Check the document's date.");
        if (dueDate < date) throw new DomainException("The due date is not before the document's date.");
        if (lines.Count == 0) throw new DomainException("A document needs at least one line.");
        if (lines.Count > MaxLines) throw new DomainException($"A document is at most {MaxLines} lines.");

        var supplied = supplierNumber?.Trim() ?? "";
        if (supplied.Length == 0) throw new DomainException("Enter the supplier's number of the document.");
        if (supplied.Length > SupplierNumberMaxLength) throw new DomainException($"The supplier's number is at most {SupplierNumberMaxLength} characters.");
        var text = reference?.Trim() ?? "";
        var note = notes?.Trim() ?? "";
        if (text.Length > ReferenceMaxLength) throw new DomainException($"A reference is at most {ReferenceMaxLength} characters.");
        if (note.Length > TextMaxLength) throw new DomainException($"Notes are at most {TextMaxLength} characters.");

        var checkedLines = lines.Select((line, i) => Check(i + 1, line, rates, Kind, foreign)).ToList();
        var term = string.IsNullOrWhiteSpace(paymentTermCode) ? null : paymentTermCode.Trim().ToUpperInvariant();

        (PartyCode, PartyNameEn, PartyNameAr, PartyTaxNumber) = (party.Code, party.NameEn, party.NameAr, party.TaxNumber);
        SupplierNumber = supplied;
        (Date, DueDate, PaymentTermCode) = (date, dueDate, term);
        (Reference, Notes) = (text.Length == 0 ? null : text, note.Length == 0 ? null : note);
        _lines.Clear();
        _lines.AddRange(checkedLines);
        (NetTotal, TaxTotal) = (_lines.Sum(l => l.Net), _lines.Sum(l => l.Tax));
        GrossTotal = NetTotal + TaxTotal;
        if (GrossTotal > MaxAmount) throw new DomainException("The document's total is too large.");
        ForeignCurrency = foreign?.Currency;
        ExchangeRate = foreign?.Rate;
        ForeignNetTotal = foreign is null ? null : _lines.Sum(l => l.ForeignNet);
        ForeignTaxTotal = foreign is null ? null : _lines.Sum(l => l.ForeignTax);
        ForeignGrossTotal = foreign is null ? null : ForeignNetTotal + ForeignTaxTotal;
        if (ForeignGrossTotal > MaxAmount) throw new DomainException("The document's total is too large.");
    }

    private static PurchaseLine Check(int number, PurchaseLineInput line, IReadOnlyDictionary<string, decimal> rates, PurchaseKind kind, ForeignTerms? foreign)
    {
        DomainException Wrong(string what) => new($"Line {number}: {what}");

        var description = line.Description?.Trim() ?? "";
        if (description.Length == 0) throw Wrong("describe what is bought.");
        if (description.Length > TextMaxLength) throw Wrong($"a description is at most {TextMaxLength} characters.");

        var (quantity, price, discount) = (line.Quantity ?? 0, line.UnitPrice ?? 0, line.DiscountPercent ?? 0);
        if (quantity <= 0) throw Wrong("the quantity is above zero.");
        if (price < 0) throw Wrong("the price is not negative.");
        if (discount is < 0 or > 100) throw Wrong("a discount is 0 to 100 percent.");
        if (quantity > MaxAmount || price > MaxAmount) throw Wrong("the amount is too large.");
        if (decimal.Round(quantity, 4) != quantity) throw Wrong("a quantity has at most 4 decimals.");
        if (decimal.Round(price, 4) != price) throw Wrong("a price has at most 4 decimals.");
        if (decimal.Round(discount, 2) != discount) throw Wrong("a discount has at most 2 decimals.");

        string? order = null;
        int? orderLine = null;
        decimal? orderPrice = null;
        string account;
        string? project = null;
        if (!string.IsNullOrWhiteSpace(line.ProjectCode))
        {
            if (!string.IsNullOrWhiteSpace(line.Order)) throw Wrong("a line matched to an order takes no project.");
            project = Rules.ProjectCode(line.ProjectCode);
        }
        if (!string.IsNullOrWhiteSpace(line.Order))
        {
            if (kind != PurchaseKind.Bill) throw Wrong("only a bill is matched to an order.");
            if (foreign is not null) throw Wrong("a line matched to an order is in the company's currency; the document must be too.");
            if (line.OrderLine is null or <= 0) throw Wrong("choose the order line this bills.");
            if (line.OrderPrice is not { } given || given < 0 || given > MaxAmount || decimal.Round(given, 6) != given) throw Wrong("the order's price is missing.");
            (order, orderLine, orderPrice) = (line.Order.Trim().ToUpperInvariant(), line.OrderLine, given);
            account = ""; // goods received not invoiced takes the net amount, not an expense account
        }
        else
        {
            if (line.OrderLine is not null) throw Wrong("an order line goes with an order.");
            account = Rules.AccountCode(line.ExpenseAccount);
        }

        string? taxCode = null;
        var rate = 0m;
        if (!string.IsNullOrWhiteSpace(line.TaxCode))
        {
            taxCode = line.TaxCode.Trim().ToUpperInvariant();
            if (!rates.TryGetValue(taxCode, out rate)) throw Wrong($"there is no tax code {taxCode}.");
        }

        return new PurchaseLine(number, description, quantity, price, discount, taxCode, rate, account, order, orderLine, orderPrice, project, foreign);
    }
}

/// <summary>One document of a company, tracked, with its lines.</summary>
/// <summary>The posted bills dated up to a day that clear goods received (some line is matched to an order).</summary>
public sealed class PostedMatchedBillsSpec : Specification<PurchaseDocument>
{
    public PostedMatchedBillsSpec(string companyCode, DateOnly upTo) =>
        Query.Where(d => d.CompanyCode == companyCode && d.Kind == PurchaseKind.Bill && d.Status == PurchaseStatus.Posted && d.Date <= upTo
                         && d.Lines.Any(l => l.OrderNumber != null));
}

public sealed class PurchaseDocumentSpec : SingleResultSpecification<PurchaseDocument>
{
    public PurchaseDocumentSpec(string companyCode, int id) => Query.Where(d => d.CompanyCode == companyCode && d.Id == id);
}

/// <summary>A company's documents, newest first.</summary>
public sealed class PurchasePageSpec : Specification<PurchaseDocument>
{
    public PurchasePageSpec(string companyCode, PurchaseKind? kind, PurchaseStatus? status, string? partyCode, int skip, int take) =>
        Query.Where(d => d.CompanyCode == companyCode && (kind == null || d.Kind == kind) && (status == null || d.Status == status)
                         && (partyCode == null || d.PartyCode == partyCode))
            .OrderByDescending(d => d.Date).ThenByDescending(d => d.Id)
            .Skip(skip).Take(take)
            .AsNoTracking();
}

public sealed class PurchaseCountSpec : Specification<PurchaseDocument>
{
    public PurchaseCountSpec(string companyCode, PurchaseKind? kind, PurchaseStatus? status, string? partyCode) =>
        Query.Where(d => d.CompanyCode == companyCode && (kind == null || d.Kind == kind) && (status == null || d.Status == status)
                         && (partyCode == null || d.PartyCode == partyCode));
}

/// <summary>The debit notes taking back from a bill that are approved or posted, so they count against its total.</summary>
public sealed class DebitNotesAgainstSpec : Specification<PurchaseDocument>
{
    public DebitNotesAgainstSpec(string companyCode, int billId) =>
        Query.Where(d => d.CompanyCode == companyCode && d.Kind == PurchaseKind.DebitNote && d.OriginalId == billId
                         && d.Status != PurchaseStatus.Draft)
            .AsNoTracking();
}

/// <summary>A supplier's document of one kind with a number, apart from one document: to refuse the same number twice.</summary>
public sealed class SupplierNumberSpec : Specification<PurchaseDocument>
{
    public SupplierNumberSpec(string companyCode, string partyCode, PurchaseKind kind, string supplierNumber, int exceptId) =>
        Query.Where(d => d.CompanyCode == companyCode && d.PartyCode == partyCode && d.Kind == kind
                         && d.SupplierNumber == supplierNumber && d.Id != exceptId)
            .AsNoTracking();
}
