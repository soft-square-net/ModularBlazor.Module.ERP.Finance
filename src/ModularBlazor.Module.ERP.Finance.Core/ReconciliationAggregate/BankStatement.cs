using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;

namespace ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;

/// <summary>A line of a bank statement as the file gives it. Money in is positive, money out is negative.</summary>
public sealed record StatementLineInput(DateOnly Date, string Description, string? Reference, decimal Amount);

/// <summary>One more ledger line matched to a statement line (a deposit of several receipts).</summary>
public sealed class StatementLineMatch
{
    private StatementLineMatch() { } // EF Core

    internal StatementLineMatch(int journalLineId) => JournalLineId = journalLineId;

    public int Id { get; private set; }
    public int JournalLineId { get; private set; }
}

/// <summary>One line of a statement, and the ledger line of the bank account it is matched to (none yet, or none to be).</summary>
public sealed class StatementLine
{
    private StatementLine() { } // EF Core

    internal StatementLine(int number, StatementLineInput input) =>
        (LineNumber, Date, Description, Reference, Amount) = (number, input.Date, input.Description, input.Reference, input.Amount);

    public int Id { get; private set; }
    public int LineNumber { get; private set; }
    public DateOnly Date { get; private set; }
    public string Description { get; private set; } = "";
    public string? Reference { get; private set; }
    public decimal Amount { get; private set; }

    /// <summary>The journal line (of the bank account's ledger account) this statement line is the other side of.</summary>
    public int? MatchedLineId { get; internal set; }
    /// <summary>The other ledger lines of the same match, when several together make the statement line's amount. Empty for a one-to-one match.</summary>
    public List<StatementLineMatch> Extra { get; private set; } = [];

    /// <summary>Every ledger line this statement line is matched to, the first one first.</summary>
    public IReadOnlyList<int> MatchedLineIds => MatchedLineId is { } first ? [first, .. Extra.Select(e => e.JournalLineId)] : [];

    public string? MatchedBy { get; internal set; }
    public DateTimeOffset? MatchedAt { get; internal set; }

    /// <summary>A draft entry made from this line (a bank fee): it matches by itself once posted.</summary>
    public int? PendingEntryId { get; internal set; }
}

/// <summary>
/// An imported bank statement. Its lines never change; only what each is matched to does. A line matches one ledger line
/// of the bank account, and a ledger line matches one statement line (the use case checks that across statements).
/// </summary>
public sealed class BankStatement : AggregateRoot<int>, ITenantOwned
{
    public const int FileNameMaxLength = 260;
    public const int DescriptionMaxLength = 500;
    public const int ReferenceMaxLength = 100;
    public const int MaxLines = 5000;
    public const int NoteMaxLength = 500;

    private readonly List<StatementLine> _lines = [];

    private BankStatement() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string BankAccountCode { get; private set; } = "";
    public string FileName { get; private set; } = "";

    /// <summary>SHA-256 of the file, in hex: the same file is not imported twice.</summary>
    public string FileHash { get; private set; } = "";

    public DateOnly FromDate { get; private set; }
    public DateOnly ToDate { get; private set; }

    /// <summary>The balance the bank gives before the first line and after the last one (money in is positive). Optional; with the closing one the reconciliation can prove the books agree with the bank.</summary>
    public decimal? OpeningBalance { get; private set; }
    public decimal? ClosingBalance { get; private set; }
    public string? ImportedBy { get; private set; }
    public DateTimeOffset ImportedAt { get; private set; }
    /// <summary>Who signed the statement off as reconciled, and when. A signed statement is locked: no match, undo or balance change until it is reopened.</summary>
    public string? SignedBy { get; private set; }
    public DateTimeOffset? SignedAt { get; private set; }

    /// <summary>The difference the books and the bank had when it was signed (zero, or the reason's justification below).</summary>
    public decimal? SignedDifference { get; private set; }
    public string? SignedNote { get; private set; }

    /// <summary>The last time a signed statement was reopened: by whom, when and why. A new sign-off leaves it as history.</summary>
    public string? ReopenedBy { get; private set; }
    public DateTimeOffset? ReopenedAt { get; private set; }
    public string? ReopenedReason { get; private set; }

    public bool IsSigned => SignedAt is not null;

    public int Version { get; private set; }
    public IReadOnlyList<StatementLine> Lines => _lines;

    public static BankStatement Create(
        string companyCode, string bankAccountCode, string fileName, string fileHash, IReadOnlyList<StatementLineInput> lines, string? user, DateTimeOffset now,
        decimal? openingBalance = null, decimal? closingBalance = null)
    {
        if (lines.Count == 0) throw new DomainException("The statement has no lines.");
        if (lines.Count > MaxLines) throw new DomainException($"A statement has at most {MaxLines} lines.");
        var name = (fileName ?? "").Trim();
        var statement = new BankStatement
        {
            CompanyCode = companyCode, BankAccountCode = bankAccountCode, FileName = name.Length > FileNameMaxLength ? name[..FileNameMaxLength] : name,
            FileHash = fileHash, FromDate = lines.Min(l => l.Date), ToDate = lines.Max(l => l.Date), ImportedBy = user, ImportedAt = now
        };
        foreach (var (line, index) in lines.Select((l, i) => (l, i)))
        {
            if (line.Amount == 0) throw new DomainException($"Line {index + 1} has no amount.");
            if (Math.Abs(line.Amount) > JournalEntry.MaxAmount) throw new DomainException($"Line {index + 1}: the amount is too large.");
            if (line.Description.Length > DescriptionMaxLength || line.Reference?.Length > ReferenceMaxLength)
                throw new DomainException($"Line {index + 1} has a text that is too long.");
            statement._lines.Add(new StatementLine(index + 1, line));
        }
        statement.SetBalancesCore(openingBalance, closingBalance);
        return statement;
    }

    /// <summary>Opening plus the lines must make the closing balance, when both are given.</summary>
    private void SetBalancesCore(decimal? opening, decimal? closing)
    {
        if (opening is { } o && Math.Abs(o) > JournalEntry.MaxAmount || closing is { } c && Math.Abs(c) > JournalEntry.MaxAmount) throw new DomainException("A balance is too large.");
        if (opening is { } open && closing is { } close && open + _lines.Sum(l => l.Amount) != close)
            throw new DomainException($"The opening balance {open:0.00} and the statement's lines ({_lines.Sum(l => l.Amount):0.00}) make {open + _lines.Sum(l => l.Amount):0.00}, not the closing balance {close:0.00}.");
        (OpeningBalance, ClosingBalance) = (opening, closing);
    }

    private void EnsureOpen()
    {
        if (IsSigned) throw new DomainException("The statement is signed off: reopen it to change it.");
    }

    /// <summary>Signs the statement off. Whether it may be (balances agree, or a reason is given; nothing waits for a posting) is the use case's check.</summary>
    public void Sign(string? user, DateTimeOffset now, decimal difference, string? note)
    {
        EnsureOpen();
        var text = note?.Trim() ?? "";
        if (text.Length > NoteMaxLength) throw new DomainException($"The note is at most {NoteMaxLength} characters.");
        (SignedBy, SignedAt, SignedDifference, SignedNote) = (user, now, difference, text.Length == 0 ? null : text);
        Version++;
    }

    public void Reopen(string? user, DateTimeOffset now, string? reason)
    {
        if (!IsSigned) throw new DomainException("The statement is not signed off.");
        var text = reason?.Trim() ?? "";
        if (text.Length == 0) throw new DomainException("Say why the statement is reopened.");
        if (text.Length > NoteMaxLength) throw new DomainException($"The reason is at most {NoteMaxLength} characters.");
        (SignedBy, SignedAt, SignedDifference, SignedNote) = (null, null, null, null);
        (ReopenedBy, ReopenedAt, ReopenedReason) = (user, now, text);
        Version++;
    }

    public void SetBalances(decimal? opening, decimal? closing)
    {
        EnsureOpen();
        SetBalancesCore(opening, closing);
        Version++;
    }

    private StatementLine Line(int number) =>
        _lines.FirstOrDefault(l => l.LineNumber == number) ?? throw new DomainException($"The statement has no line {number}.");

    public void Match(int number, int journalLineId, string? user, DateTimeOffset now)
    {
        EnsureOpen();
        var line = Line(number);
        if (line.MatchedLineId is not null) throw new DomainException($"Line {number} is matched already.");
        (line.MatchedLineId, line.MatchedBy, line.MatchedAt, line.PendingEntryId) = (journalLineId, user, now, null);
        line.Extra.Clear();
        Version++;
    }

    /// <summary>Matches a line to several ledger lines at once. Whether their amounts add up is the use case's check.</summary>
    public void MatchMany(int number, IReadOnlyList<int> journalLineIds, string? user, DateTimeOffset now)
    {
        if (journalLineIds.Count == 0) throw new DomainException("Choose at least one ledger line.");
        if (journalLineIds.Distinct().Count() != journalLineIds.Count) throw new DomainException("A ledger line can be chosen once.");
        Match(number, journalLineIds[0], user, now);
        Line(number).Extra.AddRange(journalLineIds.Skip(1).Select(id => new StatementLineMatch(id)));
    }

    public void Unmatch(int number)
    {
        EnsureOpen();
        var line = Line(number);
        if (line.MatchedLineId is null && line.PendingEntryId is null) throw new DomainException($"Line {number} is not matched.");
        (line.MatchedLineId, line.MatchedBy, line.MatchedAt, line.PendingEntryId) = (null, null, null, null);
        line.Extra.Clear();
        Version++;
    }

    /// <summary>Remembers the draft entry made for a line, so the line is not given a second one.</summary>
    public void Pending(int number, int entryId)
    {
        EnsureOpen();
        var line = Line(number);
        if (line.MatchedLineId is not null) throw new DomainException($"Line {number} is matched already.");
        if (line.PendingEntryId is not null) throw new DomainException($"Line {number} has an entry already.");
        line.PendingEntryId = entryId;
        Version++;
    }

    public bool HasMatches => _lines.Any(l => l.MatchedLineId is not null);
}

public sealed class StatementsSpec : Specification<BankStatement>
{
    public StatementsSpec(string companyCode, string? bankAccountCode)
    {
        Query.Where(s => s.CompanyCode == companyCode && (bankAccountCode == null || s.BankAccountCode == bankAccountCode))
            .Include(s => s.Lines).OrderByDescending(s => s.ImportedAt);
    }
}

public sealed class StatementSpec : SingleResultSpecification<BankStatement>
{
    public StatementSpec(string companyCode, int id) => Query.Where(s => s.CompanyCode == companyCode && s.Id == id).Include(s => s.Lines);
}

public sealed class StatementByHashSpec : SingleResultSpecification<BankStatement>
{
    public StatementByHashSpec(string companyCode, string bankAccountCode, string hash) =>
        Query.Where(s => s.CompanyCode == companyCode && s.BankAccountCode == bankAccountCode && s.FileHash == hash);
}

/// <summary>The statements that were signed off or reopened at some time, without their lines: what a replay of <c>bank-reconciled</c> sends.</summary>
public sealed class SignedStatementsSpec : Specification<BankStatement>
{
    public SignedStatementsSpec(string companyCode) =>
        Query.Where(s => s.CompanyCode == companyCode && (s.SignedAt != null || s.ReopenedAt != null)).OrderBy(s => s.Id);
}

/// <summary>The statements of a company that hold a match to any of these ledger lines.</summary>
public sealed class StatementsMatchingSpec : Specification<BankStatement>
{
    public StatementsMatchingSpec(string companyCode, IReadOnlyCollection<int> journalLineIds) =>
        Query.Where(s => s.CompanyCode == companyCode && s.Lines.Any(l => (l.MatchedLineId != null && journalLineIds.Contains(l.MatchedLineId.Value)) || l.Extra.Any(x => journalLineIds.Contains(x.JournalLineId))))
            .Include(s => s.Lines);
}
