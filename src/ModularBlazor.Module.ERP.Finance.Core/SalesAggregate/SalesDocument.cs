using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;

namespace ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<SalesKind>))]
public enum SalesKind
{
    Invoice = 1,
    CreditNote = 2
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<SalesStatus>))]
public enum SalesStatus
{
    Draft = 1,
    Approved = 2,
    Posted = 3
}

/// <summary>A line as it is typed. The tax code gives the rate; the revenue account is where the net amount is booked.</summary>
/// <param name="Order">An invoice line can bill delivered goods of a Sales order line (<paramref name="OrderLine"/>), at the order's price.</param>
/// <param name="ItemCode">The MasterData item sold, for e-invoicing (the tax authority wants an item on every line). A matched line takes its order line's item.</param>
/// <param name="OrderPrice">The order's price, set by the server from its copy of the order; whatever is sent is replaced, and the line's price is this one.</param>
public sealed record SalesLineInput(
    string? Description, decimal? Quantity, decimal? UnitPrice, decimal? DiscountPercent, string? TaxCode, string? RevenueAccount,
    string? Order = null, int? OrderLine = null, decimal? OrderPrice = null, string? ItemCode = null);

/// <summary>The customer as MasterData described them when the document was written, kept on the document for good.</summary>
public sealed record PartySnapshot(string Code, string NameEn, string NameAr, string? TaxNumber);

public sealed class SalesLine
{
    private SalesLine() { } // EF Core

    internal SalesLine(int number, string description, decimal quantity, decimal unitPrice, decimal discount, string? taxCode,
        decimal taxRate, string revenueAccount, string? order = null, int? orderLine = null, decimal? orderPrice = null, string? itemCode = null, ForeignTerms? foreign = null)
    {
        ItemCode = itemCode;
        (LineNumber, Description, Quantity, UnitPrice, DiscountPercent, TaxCode, TaxRate, RevenueAccount) =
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

    /// <summary>The item sold, as MasterData codes it; null for a line that names none (a service typed by hand).</summary>
    public string? ItemCode { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal DiscountPercent { get; private set; }
    public string? TaxCode { get; private set; }

    /// <summary>The tax code's rate (a percentage) when the line was written; a later change of the code does not touch it.</summary>
    public decimal TaxRate { get; private set; }

    public string RevenueAccount { get; private set; } = "";
    public decimal Net { get; private set; }
    public decimal Tax { get; private set; }
    public decimal Total { get; private set; }

    /// <summary>In a foreign-currency document: the price as typed and the line's amounts in that currency (<c>UnitPrice</c>, <c>Net</c>, <c>Tax</c> and <c>Total</c> are in the company's currency). Null otherwise.</summary>
    public decimal? ForeignUnitPrice { get; private set; }

    public decimal? ForeignNet { get; private set; }
    public decimal? ForeignTax { get; private set; }
    public decimal? ForeignTotal { get; private set; }

    /// <summary>The Sales order and line this line invoices delivered goods of (null: an ordinary line).</summary>
    public string? OrderNumber { get; private set; }

    public int? OrderLine { get; private set; }

    /// <summary>The order's price when the line was written; it is also the line's price.</summary>
    public decimal? OrderUnitPrice { get; private set; }

    public bool IsMatched => OrderNumber is not null;
}

/// <summary>
/// A customer invoice or credit note, in the company's currency. A draft can be changed and removed; approving it
/// freezes the lines for review; posting it gives it its number and its journal entry, and nothing changes after that:
/// a mistake is corrected by a credit note.
/// </summary>
public sealed class SalesDocument : AggregateRoot<int>, ITenantOwned
{
    public const int MaxLines = 200;
    public const int TextMaxLength = 500;
    public const int NumberMaxLength = 40;
    public const int UserMaxLength = 200;
    public const int ReferenceMaxLength = 100;

    /// <summary>The largest amount a decimal(19,4) column holds, kept well under so sums fit.</summary>
    public const decimal MaxAmount = 999_999_999_999m;

    private readonly List<SalesLine> _lines = [];

    private SalesDocument() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public SalesKind Kind { get; private set; }
    public SalesStatus Status { get; private set; }
    public string Currency { get; private set; } = "";
    public string? Number { get; private set; }

    public string PartyCode { get; private set; } = "";
    public string PartyNameEn { get; private set; } = "";
    public string PartyNameAr { get; private set; } = "";
    public string? PartyTaxNumber { get; private set; }

    public DateOnly Date { get; private set; }
    public DateOnly DueDate { get; private set; }
    public string? PaymentTermCode { get; private set; }
    public string? Reference { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>For a credit note: the invoice it takes back from.</summary>
    public int? OriginalId { get; private set; }

    public string? OriginalNumber { get; private set; }

    /// <summary>Where the tax authority (ETA) left the document: "valid", "rejected" or "cancelled"; null while e-invoicing has not decided it (or is off).</summary>
    public string? EtaStatus { get; private set; }

    public string? EtaUuid { get; private set; }
    public string? EtaLongId { get; private set; }

    /// <summary>The address on ETA's portal the printed QR code holds (valid documents only).</summary>
    public string? EtaShareUrl { get; private set; }

    /// <summary>ETA's reasons for a rejection, or the reason a document was cancelled.</summary>
    public string? EtaReasons { get; private set; }

    public DateTimeOffset? EtaDecidedAt { get; private set; }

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
    public IReadOnlyList<SalesLine> Lines => _lines;

    /// <param name="rates">The rate of every tax code the lines may use, as MasterData gives it.</param>
    public static SalesDocument Create(
        SalesKind kind, string companyCode, string currency, PartySnapshot party, DateOnly date, DateOnly dueDate, string? paymentTermCode,
        string? reference, string? notes, int? originalId, string? originalNumber, IReadOnlyList<SalesLineInput> lines,
        IReadOnlyDictionary<string, decimal> rates, string? user, ForeignTerms? foreign = null)
    {
        if (!Enum.IsDefined(kind)) throw new DomainException("A document is an invoice or a credit note.");
        if (kind == SalesKind.CreditNote && originalId is null) throw new DomainException("A credit note takes back from an invoice: choose it.");
        if (kind == SalesKind.Invoice && originalId is not null) throw new DomainException("An invoice does not refer to another invoice.");

        var document = new SalesDocument
        {
            CompanyCode = companyCode, Currency = currency, Kind = kind, Status = SalesStatus.Draft, CreatedBy = user,
            OriginalId = originalId, OriginalNumber = originalNumber
        };
        document.Set(party, date, dueDate, paymentTermCode, reference, notes, lines, rates, foreign);
        return document;
    }

    public void Update(
        PartySnapshot party, DateOnly date, DateOnly dueDate, string? paymentTermCode, string? reference, string? notes,
        IReadOnlyList<SalesLineInput> lines, IReadOnlyDictionary<string, decimal> rates, ForeignTerms? foreign = null)
    {
        RequireStatus(SalesStatus.Draft, "changed");
        Set(party, date, dueDate, paymentTermCode, reference, notes, lines, rates, foreign);
        Version++;
    }

    public void Approve(string? user, DateTimeOffset at)
    {
        RequireStatus(SalesStatus.Draft, "approved");
        if (_lines.Count == 0 || GrossTotal <= 0) throw new DomainException("A document to approve has a total above zero.");
        (Status, ApprovedBy, ApprovedAt) = (SalesStatus.Approved, user, at);
        Version++;
    }

    /// <summary>Takes an approved document back to a draft, to change it.</summary>
    public void ReturnToDraft()
    {
        RequireStatus(SalesStatus.Approved, "returned to a draft");
        (Status, ApprovedBy, ApprovedAt) = (SalesStatus.Draft, null, null);
        Version++;
    }

    public void Post(string number, string entryNumber, string? user, DateTimeOffset at)
    {
        RequireStatus(SalesStatus.Approved, "posted");
        (Number, EntryNumber, Status, PostedBy, PostedAt) = (number, entryNumber, SalesStatus.Posted, user, at);
        Version++;
    }

    public const int EtaTextMaxLength = 4000;

    /// <summary>
    /// What e-invoicing says happened to the document at ETA. An annotation: the posted document itself never changes, so the version stays.
    /// An older decision than the one kept (events can arrive out of order) is ignored; returns whether this one was kept.
    /// </summary>
    public bool RecordEta(string status, string? uuid, string? longId, string? shareUrl, string? reasons, DateTimeOffset decidedAt)
    {
        if (Status != SalesStatus.Posted) throw new DomainException("Only a posted document has an ETA status.");
        if (status is not ("valid" or "rejected" or "cancelled")) throw new DomainException($"{status} is not an ETA status.");
        if (EtaDecidedAt is { } kept && decidedAt < kept) return false;
        (EtaStatus, EtaUuid, EtaLongId, EtaShareUrl, EtaDecidedAt) = (status, uuid, longId, shareUrl, decidedAt);
        EtaReasons = reasons is { Length: > EtaTextMaxLength } ? reasons[..EtaTextMaxLength] : reasons;
        return true;
    }

    public void RequireDraftToDelete()
    {
        if (Status != SalesStatus.Draft) throw new DomainException($"{Number ?? "The document"} is not a draft and stays; correct it with a credit note.");
    }

    private void RequireStatus(SalesStatus status, string what)
    {
        if (Status != status) throw new DomainException($"{Number ?? "The document"} is {Status.ToString().ToLowerInvariant()}, so it cannot be {what}.");
    }

    private void Set(
        PartySnapshot party, DateOnly date, DateOnly dueDate, string? paymentTermCode, string? reference, string? notes,
        IReadOnlyList<SalesLineInput> lines, IReadOnlyDictionary<string, decimal> rates, ForeignTerms? foreign)
    {
        if (date.Year is < 1900 or > 2200) throw new DomainException("Check the document's date.");
        if (dueDate < date) throw new DomainException("The due date is not before the document's date.");
        if (lines.Count == 0) throw new DomainException("A document needs at least one line.");
        if (lines.Count > MaxLines) throw new DomainException($"A document is at most {MaxLines} lines.");

        var text = reference?.Trim() ?? "";
        var note = notes?.Trim() ?? "";
        if (text.Length > ReferenceMaxLength) throw new DomainException($"A reference is at most {ReferenceMaxLength} characters.");
        if (note.Length > TextMaxLength) throw new DomainException($"Notes are at most {TextMaxLength} characters.");

        var checkedLines = lines.Select((line, i) => Check(i + 1, line, rates, Kind, foreign)).ToList();
        var term = string.IsNullOrWhiteSpace(paymentTermCode) ? null : paymentTermCode.Trim().ToUpperInvariant();

        (PartyCode, PartyNameEn, PartyNameAr, PartyTaxNumber) = (party.Code, party.NameEn, party.NameAr, party.TaxNumber);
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

    private static SalesLine Check(int number, SalesLineInput line, IReadOnlyDictionary<string, decimal> rates, SalesKind kind, ForeignTerms? foreign)
    {
        DomainException Wrong(string what) => new($"Line {number}: {what}");

        var description = line.Description?.Trim() ?? "";
        if (description.Length == 0) throw Wrong("describe what is sold.");
        if (description.Length > TextMaxLength) throw Wrong($"a description is at most {TextMaxLength} characters.");

        var (quantity, price, discount) = (line.Quantity ?? 0, line.UnitPrice ?? 0, line.DiscountPercent ?? 0);
        if (quantity <= 0) throw Wrong("the quantity is above zero.");
        if (price < 0) throw Wrong("the price is not negative.");
        if (discount is < 0 or > 100) throw Wrong("a discount is 0 to 100 percent.");
        if (quantity > MaxAmount || price > MaxAmount) throw Wrong("the amount is too large.");
        if (decimal.Round(quantity, 4) != quantity) throw Wrong("a quantity has at most 4 decimals.");
        if (decimal.Round(price, 4) != price) throw Wrong("a price has at most 4 decimals.");
        if (decimal.Round(discount, 2) != discount) throw Wrong("a discount has at most 2 decimals.");

        var account = Rules.AccountCode(line.RevenueAccount);

        var itemCode = string.IsNullOrWhiteSpace(line.ItemCode) ? null : line.ItemCode.Trim().ToUpperInvariant();
        if (itemCode is { Length: > 30 } || (itemCode is not null && !itemCode.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')))
            throw Wrong("an item code is up to 30 English letters, digits or hyphens.");

        string? order = null;
        int? orderLine = null;
        decimal? orderPrice = null;
        if (!string.IsNullOrWhiteSpace(line.Order))
        {
            if (foreign is not null) throw Wrong("a line matched to an order is in the company's currency; the document must be too.");
            if (line.OrderLine is null or <= 0) throw Wrong(kind == SalesKind.Invoice ? "choose the order line this invoices." : "choose the order line this credits.");
            if (line.OrderPrice is not { } given || given < 0 || given > MaxAmount || decimal.Round(given, 6) != given) throw Wrong("the order's price is missing.");
            if (price != given) throw Wrong(kind == SalesKind.Invoice ? "an order's goods are invoiced at the order's price." : "an order's goods are credited at the order's price.");
            (order, orderLine, orderPrice) = (line.Order.Trim().ToUpperInvariant(), line.OrderLine, given);
        }
        else if (line.OrderLine is not null) throw Wrong("an order line goes with an order.");

        string? taxCode = null;
        var rate = 0m;
        if (!string.IsNullOrWhiteSpace(line.TaxCode))
        {
            taxCode = line.TaxCode.Trim().ToUpperInvariant();
            if (!rates.TryGetValue(taxCode, out rate)) throw Wrong($"there is no tax code {taxCode}.");
        }

        return new SalesLine(number, description, quantity, price, discount, taxCode, rate, account, order, orderLine, orderPrice, itemCode, foreign);
    }
}

/// <summary>One document of a company, tracked, with its lines.</summary>
public sealed class SalesDocumentSpec : SingleResultSpecification<SalesDocument>
{
    public SalesDocumentSpec(string companyCode, int id) => Query.Where(d => d.CompanyCode == companyCode && d.Id == id);
}

/// <summary>A company's documents, newest first.</summary>
/// <summary>A posted document by its number.</summary>
public sealed class SalesDocumentByNumberSpec : SingleResultSpecification<SalesDocument>
{
    public SalesDocumentByNumberSpec(string companyCode, string number) => Query.Where(d => d.CompanyCode == companyCode && d.Number == number);
}

public sealed class SalesPageSpec : Specification<SalesDocument>
{
    public SalesPageSpec(string companyCode, SalesKind? kind, SalesStatus? status, string? partyCode, int skip, int take) =>
        Query.Where(d => d.CompanyCode == companyCode && (kind == null || d.Kind == kind) && (status == null || d.Status == status)
                         && (partyCode == null || d.PartyCode == partyCode))
            .OrderByDescending(d => d.Date).ThenByDescending(d => d.Id)
            .Skip(skip).Take(take)
            .AsNoTracking();
}

public sealed class SalesCountSpec : Specification<SalesDocument>
{
    public SalesCountSpec(string companyCode, SalesKind? kind, SalesStatus? status, string? partyCode) =>
        Query.Where(d => d.CompanyCode == companyCode && (kind == null || d.Kind == kind) && (status == null || d.Status == status)
                         && (partyCode == null || d.PartyCode == partyCode));
}

/// <summary>The credit notes taking back from an invoice that are approved or posted, so they count against its total.</summary>
public sealed class CreditsAgainstSpec : Specification<SalesDocument>
{
    public CreditsAgainstSpec(string companyCode, int invoiceId) =>
        Query.Where(d => d.CompanyCode == companyCode && d.Kind == SalesKind.CreditNote && d.OriginalId == invoiceId
                         && d.Status != SalesStatus.Draft)
            .AsNoTracking();
}
