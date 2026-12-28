using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;

namespace ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<EntryStatus>))]
public enum EntryStatus
{
    Draft = 1,
    Posted = 2
}

/// <summary>A line as it is typed: one account, and a debit or a credit.</summary>
/// <param name="PartyCode">The customer, on a line of a control account; documents give it.</param>
/// <param name="ForeignCurrency">A line in another currency than the company's: its code, the amount in that currency and the rate (company currency per unit); then <c>Debit</c> or <c>Credit</c> is the amount in the company's currency, which must equal the foreign amount times the rate, rounded to 2 decimals.</param>
public sealed record LineInput(string? Account, string? Description, decimal? Debit, decimal? Credit, string? CostCentre = null, string? PartyCode = null,
    string? ForeignCurrency = null, decimal? ForeignAmount = null, decimal? Rate = null);

public sealed class JournalLine
{
    private JournalLine() { } // EF Core

    internal JournalLine(int number, string account, string description, decimal debit, decimal credit, string? costCentre, string? partyCode,
        string? foreignCurrency = null, decimal? foreignAmount = null, decimal? rate = null)
    {
        (LineNumber, AccountCode, Description, Debit, Credit, CostCentre, PartyCode) = (number, account, description, debit, credit, costCentre, partyCode);
        (ForeignCurrency, ForeignAmount, Rate) = (foreignCurrency, foreignAmount, rate);
    }

    public int Id { get; private set; }
    public int LineNumber { get; private set; }
    public string AccountCode { get; private set; } = "";
    public string Description { get; private set; } = "";
    public decimal Debit { get; private set; }
    public decimal Credit { get; private set; }

    /// <summary>The cost centre's code, as the sending module gave it.</summary>
    public string? CostCentre { get; private set; }

    /// <summary>The party (customer) this line is owed by or to, as MasterData codes it.</summary>
    public string? PartyCode { get; private set; }

    /// <summary>The currency the line was written in, when it is not the company's; null for a line in the company's currency.</summary>
    public string? ForeignCurrency { get; private set; }

    /// <summary>The amount in <see cref="ForeignCurrency"/>, positive; its side is the line's debit or credit.</summary>
    public decimal? ForeignAmount { get; private set; }

    /// <summary>Company currency per unit of the foreign currency, as used (typed by hand or taken from MasterData's rate of the day).</summary>
    public decimal? Rate { get; private set; }
}

/// <summary>
/// A journal entry in the company's currency. A draft can be changed, removed and need not balance; it has no number.
/// Posting gives it one and freezes it: a mistake is corrected by a reversing entry, never by a change.
/// </summary>
public sealed class JournalEntry : AggregateRoot<int>, ITenantOwned
{
    public const int MaxLines = 500;
    public const int DescriptionMaxLength = 500;
    public const int NumberMaxLength = 40;
    public const int CostCentreMaxLength = 50;
    public const int UserMaxLength = 200;

    /// <summary>The largest amount a decimal(19,4) column holds.</summary>
    public const decimal MaxAmount = 999_999_999_999_999.9999m;

    private readonly List<JournalLine> _lines = [];

    private JournalEntry() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string Currency { get; private set; } = "";
    public DateOnly Date { get; private set; }
    public string Description { get; private set; } = "";
    public EntryStatus Status { get; private set; }
    public string? Number { get; private set; }

    /// <summary>The number of the entry this one reverses.</summary>
    public string? ReversesNumber { get; private set; }

    /// <summary>The number of the entry that reversed this one.</summary>
    public string? ReversedByNumber { get; private set; }

    public string? CreatedBy { get; private set; }
    public string? PostedBy { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }
    public int Version { get; private set; }
    public IReadOnlyList<JournalLine> Lines => _lines;

    /// <summary>Balances brought from before the books started: reports count it as opening, not as movement.</summary>
    public bool IsOpening { get; private set; }

    /// <summary>The kind of document that made this entry (<c>sales-invoice</c>, <c>credit-note</c>), or null for one written by hand.</summary>
    public string? SourceType { get; private set; }

    /// <summary>The id of that document in this module.</summary>
    public int? SourceId { get; private set; }

    public bool IsDocumentEntry => SourceType is not null;

    /// <summary>The source type of the entry that moves a year's revenue and expense to equity: profit and loss leave it out.</summary>
    public const string YearEndClosing = "year-end-closing";

    public decimal Total => _lines.Sum(l => l.Debit);

    public static JournalEntry Create(string companyCode, string currency, DateOnly date, string? description, IReadOnlyList<LineInput> lines, string? user,
        bool opening = false, string? sourceType = null, int? sourceId = null, bool documentRounding = false)
    {
        var entry = new JournalEntry
        {
            CompanyCode = companyCode, Currency = currency, Status = EntryStatus.Draft, CreatedBy = user, IsOpening = opening,
            SourceType = sourceType, SourceId = sourceId
        };
        entry.Set(date, description, lines, documentRounding);
        return entry;
    }

    public void Update(DateOnly date, string? description, IReadOnlyList<LineInput> lines)
    {
        RequireDraft();
        Set(date, description, lines);
        Version++;
    }

    /// <summary>What still stops the entry from being posted, apart from its accounts and period; null when nothing.</summary>
    public string? Unbalanced()
    {
        if (_lines.Count < 2) return "An entry needs at least two lines.";
        var difference = _lines.Sum(l => l.Debit) - _lines.Sum(l => l.Credit);
        return difference == 0 ? null : $"Debit and credit differ by {Math.Abs(difference):0.####}.";
    }

    public void Post(string number, string? user, DateTimeOffset at)
    {
        RequireDraft();
        if (Unbalanced() is { } wrong) throw new DomainException(wrong);
        (Number, Status, PostedBy, PostedAt) = (number, EntryStatus.Posted, user, at);
        Version++;
    }

    /// <summary>A draft with debit and credit swapped. Post it, then call <see cref="MarkReversed"/> with it.</summary>
    public JournalEntry Reversal(DateOnly date, string? description, string? user)
    {
        if (Status != EntryStatus.Posted) throw new DomainException("Only a posted entry is reversed; change or remove a draft.");
        if (ReversedByNumber is not null) throw new DomainException($"{Number} is already reversed by {ReversedByNumber}.");
        if (date < Date) throw new DomainException($"A reversal is not dated before its entry ({Date:yyyy-MM-dd}).");

        if (IsOpening && date != Date) throw new DomainException($"Opening balances are reversed on their own date ({Date:yyyy-MM-dd}).");

        var reversal = Create(CompanyCode, Currency, date, string.IsNullOrWhiteSpace(description) ? Description : description,
            [.. _lines.OrderBy(l => l.LineNumber).Select(l => new LineInput(l.AccountCode, l.Description, l.Credit, l.Debit, l.CostCentre, l.PartyCode, l.ForeignCurrency, l.ForeignAmount, l.Rate))], user, IsOpening);
        reversal.ReversesNumber = Number;
        return reversal;
    }

    public void MarkReversed(JournalEntry reversal)
    {
        ReversedByNumber = reversal.Number ?? throw new InvalidOperationException("Post the reversal first.");
        Version++;
    }

    private void RequireDraft()
    {
        if (Status != EntryStatus.Draft) throw new DomainException($"{Number} is posted and cannot be changed; reverse it instead.");
    }

    private void Set(DateOnly date, string? description, IReadOnlyList<LineInput> lines, bool documentRounding = false)
    {
        var text = description?.Trim() ?? "";
        if (date.Year is < 1900 or > 2200) throw new DomainException("Check the entry's date.");
        if (text.Length > DescriptionMaxLength) throw new DomainException($"A description is at most {DescriptionMaxLength} characters.");
        if (lines.Count == 0) throw new DomainException("An entry needs at least one line.");
        if (lines.Count > MaxLines) throw new DomainException($"An entry is at most {MaxLines} lines.");

        var checkedLines = lines.Select((line, i) => Check(i + 1, line, documentRounding)).ToList();
        if (IsOpening && checkedLines.Any(l => l.ForeignCurrency is not null)) throw new DomainException("Opening balances are in the company's currency.");
        if (checkedLines.FirstOrDefault(l => string.Equals(l.ForeignCurrency, Currency, StringComparison.Ordinal)) is { } same)
            throw new DomainException($"Line {same.LineNumber}: {Currency} is the company's currency; leave the foreign fields empty.");
        (Date, Description) = (date, text);
        _lines.Clear();
        _lines.AddRange(checkedLines);
    }

    private static JournalLine Check(int number, LineInput line, bool documentRounding)
    {
        DomainException Wrong(string what) => new($"Line {number}: {what}");

        var account = line.Account?.Trim().ToUpperInvariant() ?? "";
        if (account.Length is 0 or > Rules.AccountCodeMaxLength) throw Wrong("choose an account.");
        var description = line.Description?.Trim() ?? "";
        if (description.Length > DescriptionMaxLength) throw Wrong($"a description is at most {DescriptionMaxLength} characters.");

        var (debit, credit) = (line.Debit ?? 0, line.Credit ?? 0);
        if (debit < 0 || credit < 0) throw Wrong("an amount is not negative.");
        if (debit != 0 && credit != 0) throw Wrong("a line is a debit or a credit, not both.");
        if (debit == 0 && credit == 0) throw Wrong("enter a debit or a credit.");
        if (debit > MaxAmount || credit > MaxAmount) throw Wrong("the amount is too large.");
        if (decimal.Round(debit, 4) != debit || decimal.Round(credit, 4) != credit) throw Wrong("an amount has at most 4 decimals.");

        var costCentre = string.IsNullOrWhiteSpace(line.CostCentre) ? null : line.CostCentre.Trim();
        if (costCentre?.Length > CostCentreMaxLength) throw Wrong($"a cost centre's code is at most {CostCentreMaxLength} characters.");

        var party = string.IsNullOrWhiteSpace(line.PartyCode) ? null : line.PartyCode.Trim().ToUpperInvariant();
        if (party?.Length > Rules.PartyCodeMaxLength) throw Wrong($"a party's code is at most {Rules.PartyCodeMaxLength} characters.");

        var (foreignCurrency, foreignAmount, rate) = CheckForeign(line, debit != 0 ? debit : credit, documentRounding, Wrong);
        return new JournalLine(number, account, description, debit, credit, costCentre, party, foreignCurrency, foreignAmount, rate);
    }

    private static (string?, decimal?, decimal?) CheckForeign(LineInput line, decimal baseAmount, bool documentRounding, Func<string, DomainException> wrong)
    {
        if (string.IsNullOrWhiteSpace(line.ForeignCurrency) && line.ForeignAmount is null && line.Rate is null) return (null, null, null);
        var code = Rules.Currency(line.ForeignCurrency);
        if (code.Length == 0) throw wrong("choose the line's currency (three letters).");
        if (line.ForeignAmount is not > 0) throw wrong("enter the amount in the foreign currency.");
        if (line.Rate is not > 0) throw wrong("enter the exchange rate.");
        var (amount, rate) = (line.ForeignAmount.Value, line.Rate.Value);
        if (amount > MaxAmount) throw wrong("the foreign amount is too large.");
        if (rate > Rules.MaxRate || decimal.Round(rate, 6) != rate) throw wrong("a rate has at most 6 decimals.");
        if (decimal.Round(amount, 4) != amount) throw wrong("a foreign amount has at most 4 decimals.");
        var expected = ForeignMoney.ToBase(amount, rate);
        // A document's lines are each rounded in the company's currency, so its total may differ from the rounded product by a few cents.
        if (documentRounding ? Math.Abs(expected - baseAmount) > 1m : expected != baseAmount) throw wrong($"{amount:0.####} {code} at {rate:0.######} is {expected:0.00} in the company's currency, not {baseAmount:0.####}.");
        return (code, amount, rate);
    }
}

/// <summary>One entry of a company, tracked, with its lines.</summary>
public sealed class JournalEntrySpec : SingleResultSpecification<JournalEntry>
{
    public JournalEntrySpec(string companyCode, int id) => Query.Where(e => e.CompanyCode == companyCode && e.Id == id);
}

/// <summary>A company's entries, newest first.</summary>
public sealed class JournalPageSpec : Specification<JournalEntry>
{
    public JournalPageSpec(string companyCode, EntryStatus? status, int skip, int take) =>
        Query.Where(e => e.CompanyCode == companyCode && (status == null || e.Status == status))
            .OrderByDescending(e => e.Date).ThenByDescending(e => e.Id)
            .Skip(skip).Take(take)
            .AsNoTracking();
}

public sealed class JournalCountSpec : Specification<JournalEntry>
{
    public JournalCountSpec(string companyCode, EntryStatus? status) =>
        Query.Where(e => e.CompanyCode == companyCode && (status == null || e.Status == status));
}

/// <summary>The entries, drafts too, with a line on an account.</summary>
public sealed class EntriesOnAccountSpec : Specification<JournalEntry>
{
    public EntriesOnAccountSpec(string companyCode, string accountCode) =>
        Query.Where(e => e.CompanyCode == companyCode && e.Lines.Any(l => l.AccountCode == accountCode));
}

/// <summary>A company's opening balances in force: the entry, or draft, that is neither reversed nor a reversal.</summary>
public sealed class OpeningEntriesSpec : Specification<JournalEntry>
{
    public OpeningEntriesSpec(string companyCode) =>
        Query.Where(e => e.CompanyCode == companyCode && e.IsOpening && e.ReversedByNumber == null && e.ReversesNumber == null)
            .AsNoTracking();
}

public sealed class DraftsInRangeSpec : Specification<JournalEntry>
{
    public DraftsInRangeSpec(string companyCode, DateOnly from, DateOnly to) =>
        Query.Where(e => e.CompanyCode == companyCode && e.Status == EntryStatus.Draft && e.Date >= from && e.Date <= to);
}

/// <summary>The year-end closing entry of a fiscal year, in any status.</summary>
public sealed class ClosingEntrySpec : SingleResultSpecification<JournalEntry>
{
    public ClosingEntrySpec(string companyCode, int fiscalYearId) =>
        Query.Where(e => e.CompanyCode == companyCode && e.SourceType == JournalEntry.YearEndClosing && e.SourceId == fiscalYearId);
}
