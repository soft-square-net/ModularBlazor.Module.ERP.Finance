using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;

namespace ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<TreasuryKind>))]
public enum TreasuryKind
{
    /// <summary>Money in from a customer.</summary>
    Receipt = 1,

    /// <summary>Money out to a supplier.</summary>
    Payment = 2
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<TreasuryStatus>))]
public enum TreasuryStatus
{
    Draft = 1,
    Approved = 2,
    Posted = 3
}

/// <summary>A part of a receipt or payment set against one invoice (a receipt) or one bill (a payment).</summary>
public sealed record AllocationInput(int DocumentId, string DocumentNumber, decimal Amount);

/// <summary>Withholding tax on a receipt or payment: the code, its rate (a percentage) and the amount the rate is applied to.</summary>
public sealed record WithholdingInput(string Code, decimal Rate, decimal Base);

public sealed class TreasuryAllocation
{
    private TreasuryAllocation() { } // EF Core

    internal TreasuryAllocation(int documentId, string documentNumber, decimal amount) =>
        (DocumentId, DocumentNumber, Amount) = (documentId, documentNumber, amount);

    public int Id { get; private set; }
    public int DocumentId { get; private set; }
    public string DocumentNumber { get; private set; } = "";
    public decimal Amount { get; private set; }
}

/// <summary>
/// A receipt (money in from a customer) or a payment (money out to a supplier), through one bank account or cash box,
/// in the company's currency. It <b>settles</b> the invoices or bills it names, in whole or in part; what it does not
/// allocate stays as an advance on the party. Withholding tax is part of what is settled but not of the money moved:
/// settled = money + withholding. A draft can be changed and removed; a payment is approved by someone other than its
/// writer; posting gives the number and the journal entry, and nothing changes after that.
/// </summary>
public sealed class TreasuryDocument : AggregateRoot<int>, ITenantOwned
{
    public const int MaxAllocations = 100;
    public const int TextMaxLength = 500;
    public const int NumberMaxLength = 40;
    public const int UserMaxLength = 200;
    public const int ReferenceMaxLength = 100;
    public const decimal MaxAmount = 999_999_999_999m;

    private readonly List<TreasuryAllocation> _allocations = [];

    private TreasuryDocument() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public TreasuryKind Kind { get; private set; }
    public TreasuryStatus Status { get; private set; }
    public string Currency { get; private set; } = "";
    public string? Number { get; private set; }

    public string BankAccountCode { get; private set; } = "";
    public string PartyCode { get; private set; } = "";
    public string PartyNameEn { get; private set; } = "";
    public string PartyNameAr { get; private set; } = "";
    public string? PartyTaxNumber { get; private set; }

    public DateOnly Date { get; private set; }

    /// <summary>The money that moves through the bank account.</summary>
    public decimal Amount { get; private set; }

    public string? WithholdingCode { get; private set; }
    public decimal WithholdingRate { get; private set; }
    public decimal WithholdingBase { get; private set; }
    public decimal WithholdingAmount { get; private set; }

    public string? Reference { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>The journal entry that booked it.</summary>
    public string? EntryNumber { get; private set; }

    public string? CreatedBy { get; private set; }
    public string? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public string? PostedBy { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public int Version { get; private set; }
    public IReadOnlyList<TreasuryAllocation> Allocations => _allocations;

    /// <summary>What the document settles: the money and the withholding.</summary>
    public decimal Settled => Amount + WithholdingAmount;

    public decimal Allocated => _allocations.Sum(a => a.Amount);

    /// <summary>What no invoice or bill takes: it stays as a credit on the party.</summary>
    public decimal Advance => Settled - Allocated;

    public static TreasuryDocument Create(
        TreasuryKind kind, string companyCode, string currency, PartySnapshot party, string bankAccountCode, DateOnly date, decimal amount,
        WithholdingInput? withholding, IReadOnlyList<AllocationInput> allocations, string? reference, string? notes, string? user)
    {
        if (!Enum.IsDefined(kind)) throw new DomainException("A document is a receipt or a payment.");
        var document = new TreasuryDocument { CompanyCode = companyCode, Currency = currency, Kind = kind, Status = TreasuryStatus.Draft, CreatedBy = user };
        document.Set(party, bankAccountCode, date, amount, withholding, allocations, reference, notes);
        return document;
    }

    public void Update(
        PartySnapshot party, string bankAccountCode, DateOnly date, decimal amount, WithholdingInput? withholding,
        IReadOnlyList<AllocationInput> allocations, string? reference, string? notes)
    {
        RequireStatus(TreasuryStatus.Draft, "changed");
        Set(party, bankAccountCode, date, amount, withholding, allocations, reference, notes);
        Version++;
    }

    /// <summary>A payment is approved by someone other than the one who wrote it; a receipt may be approved by its writer.</summary>
    public void Approve(string? user, DateTimeOffset at)
    {
        RequireStatus(TreasuryStatus.Draft, "approved");
        if (Kind == TreasuryKind.Payment && (user is null || string.Equals(user, CreatedBy, StringComparison.Ordinal)))
            throw new DomainException("A payment is approved by someone other than the one who wrote it.");
        (Status, ApprovedBy, ApprovedAt) = (TreasuryStatus.Approved, user, at);
        Version++;
    }

    public void ReturnToDraft()
    {
        RequireStatus(TreasuryStatus.Approved, "returned to a draft");
        (Status, ApprovedBy, ApprovedAt) = (TreasuryStatus.Draft, null, null);
        Version++;
    }

    public void Post(string number, string entryNumber, string? user, DateTimeOffset at)
    {
        RequireStatus(TreasuryStatus.Approved, "posted");
        (Number, EntryNumber, Status, PostedBy, PostedAt) = (number, entryNumber, TreasuryStatus.Posted, user, at);
        Version++;
    }

    private void RequireStatus(TreasuryStatus status, string what)
    {
        if (Status != status) throw new DomainException($"{Number ?? "The document"} is {Status.ToString().ToLowerInvariant()}, so it cannot be {what}.");
    }

    private void Set(
        PartySnapshot party, string bankAccountCode, DateOnly date, decimal amount, WithholdingInput? withholding,
        IReadOnlyList<AllocationInput> allocations, string? reference, string? notes)
    {
        if (date.Year is < 1900 or > 2200) throw new DomainException("Check the document's date.");
        if (amount <= 0) throw new DomainException("The amount is above zero.");
        if (decimal.Round(amount, Rules.MoneyDecimals) != amount) throw new DomainException($"An amount has at most {Rules.MoneyDecimals} decimals.");

        var text = reference?.Trim() ?? "";
        var note = notes?.Trim() ?? "";
        if (text.Length > ReferenceMaxLength) throw new DomainException($"A reference is at most {ReferenceMaxLength} characters.");
        if (note.Length > TextMaxLength) throw new DomainException($"Notes are at most {TextMaxLength} characters.");
        if (allocations.Count > MaxAllocations) throw new DomainException($"A document settles at most {MaxAllocations} documents.");

        string? withheldCode = null;
        decimal rate = 0, basis = 0, withheld = 0;
        if (withholding is not null)
        {
            if (withholding.Base <= 0 || decimal.Round(withholding.Base, Rules.MoneyDecimals) != withholding.Base)
                throw new DomainException("The withholding base is above zero, with at most 2 decimals.");
            if (withholding.Rate <= 0 || withholding.Rate > 100) throw new DomainException("A withholding rate is above 0 and at most 100.");
            withheldCode = withholding.Code.Trim().ToUpperInvariant();
            (rate, basis, withheld) = (withholding.Rate, withholding.Base, Rules.Money(withholding.Base * withholding.Rate / 100m));
            if (withheld <= 0) throw new DomainException("The withholding comes to nothing; check the base.");
        }

        var parts = new List<TreasuryAllocation>();
        foreach (var part in allocations)
        {
            if (part.Amount <= 0 || decimal.Round(part.Amount, Rules.MoneyDecimals) != part.Amount)
                throw new DomainException($"{part.DocumentNumber}: the amount settled is above zero, with at most 2 decimals.");
            if (parts.Any(p => p.DocumentId == part.DocumentId)) throw new DomainException($"{part.DocumentNumber} is listed twice; settle it once.");
            parts.Add(new TreasuryAllocation(part.DocumentId, part.DocumentNumber, part.Amount));
        }

        var settled = amount + withheld;
        if (settled > MaxAmount) throw new DomainException("The amount is too large.");
        var allocated = parts.Sum(p => p.Amount);
        if (allocated > settled)
            throw new DomainException($"The documents settled come to {allocated:0.00}, more than the {settled:0.00} the {Kind.ToString().ToLowerInvariant()} settles.");

        (PartyCode, PartyNameEn, PartyNameAr, PartyTaxNumber) = (party.Code, party.NameEn, party.NameAr, party.TaxNumber);
        (BankAccountCode, Date, Amount) = (Rules.AccountCode(bankAccountCode), date, amount);
        (WithholdingCode, WithholdingRate, WithholdingBase, WithholdingAmount) = (withheldCode, rate, basis, withheld);
        (Reference, Notes) = (text.Length == 0 ? null : text, note.Length == 0 ? null : note);
        _allocations.Clear();
        _allocations.AddRange(parts);
    }
}

public sealed class TreasuryDocumentSpec : SingleResultSpecification<TreasuryDocument>
{
    public TreasuryDocumentSpec(string companyCode, int id) => Query.Where(d => d.CompanyCode == companyCode && d.Id == id);
}

public sealed class TreasuryPageSpec : Specification<TreasuryDocument>
{
    public TreasuryPageSpec(string companyCode, TreasuryKind? kind, TreasuryStatus? status, string? partyCode, int skip, int take) =>
        Query.Where(d => d.CompanyCode == companyCode && (kind == null || d.Kind == kind) && (status == null || d.Status == status)
                         && (partyCode == null || d.PartyCode == partyCode))
            .OrderByDescending(d => d.Date).ThenByDescending(d => d.Id)
            .Skip(skip).Take(take)
            .AsNoTracking();
}

public sealed class TreasuryCountSpec : Specification<TreasuryDocument>
{
    public TreasuryCountSpec(string companyCode, TreasuryKind? kind, TreasuryStatus? status, string? partyCode) =>
        Query.Where(d => d.CompanyCode == companyCode && (kind == null || d.Kind == kind) && (status == null || d.Status == status)
                         && (partyCode == null || d.PartyCode == partyCode));
}

/// <summary>The documents made through a bank account, drafts included.</summary>
public sealed class TreasuryUsingBankSpec : Specification<TreasuryDocument>
{
    public TreasuryUsingBankSpec(string companyCode, string bankAccountCode) =>
        Query.Where(d => d.CompanyCode == companyCode && d.BankAccountCode == bankAccountCode).AsNoTracking();
}
