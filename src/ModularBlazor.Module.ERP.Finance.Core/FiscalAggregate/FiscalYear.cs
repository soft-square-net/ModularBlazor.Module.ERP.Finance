namespace ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;

/// <summary>
/// <see cref="Open"/> takes entries. <see cref="SoftClosed"/> takes them from accountants only (those who may close
/// periods). <see cref="Closed"/> takes none.
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PeriodStatus>))]
public enum PeriodStatus
{
    Open = 1,
    SoftClosed = 2,
    Closed = 3
}

/// <summary>One month of a fiscal year, by its number in the year.</summary>
public sealed class FiscalPeriod
{
    private FiscalPeriod() { } // EF Core

    internal FiscalPeriod(int number, DateOnly start, DateOnly end) =>
        (Number, StartDate, EndDate, Status) = (number, start, end, PeriodStatus.Open);

    public int Number { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public PeriodStatus Status { get; internal set; }

    /// <summary>Why it was last reopened after being closed.</summary>
    public string? ReopenReason { get; internal set; }
}

/// <summary>
/// A company's fiscal year, cut into months. The code (e.g. "2027") goes into document numbers, so it and the dates
/// never change: a year made by mistake is removed while nothing was numbered in it.
/// </summary>
public sealed class FiscalYear : AggregateRoot<int>, ITenantOwned
{
    public const int MaxMonths = 18;
    public const int CodeMaxLength = 10;
    public const int ReasonMaxLength = 500;

    private readonly List<FiscalPeriod> _periods = [];
    private readonly List<NumberCounter> _numbering = [];

    private FiscalYear() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string Code { get; private set; } = "";
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public int Version { get; private set; }
    public IReadOnlyList<FiscalPeriod> Periods => _periods;

    /// <summary>One counter for each kind of document.</summary>
    public IReadOnlyList<NumberCounter> Numbering => _numbering;

    /// <param name="previous">The company's year before this one, whose prefixes are kept.</param>
    public static FiscalYear Create(string companyCode, string? code, DateOnly start, int months, FiscalYear? previous = null)
    {
        var text = code?.Trim().ToUpperInvariant() ?? "";
        if (text.Length is 0 or > CodeMaxLength || !text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-'))
            throw new DomainException($"A year's code is 1 to {CodeMaxLength} English digits, letters or hyphens, such as 2027.");
        if (start.Day != 1) throw new DomainException("A fiscal year starts on the first day of a month.");
        if (start.Year is < 1900 or > 2200) throw new DomainException("Check the start date.");
        if (months is < 1 or > MaxMonths) throw new DomainException($"A fiscal year has 1 to {MaxMonths} months.");

        var year = new FiscalYear { CompanyCode = companyCode, Code = text, StartDate = start, EndDate = start.AddMonths(months).AddDays(-1) };
        for (var i = 0; i < months; i++)
            year._periods.Add(new FiscalPeriod(i + 1, start.AddMonths(i), start.AddMonths(i + 1).AddDays(-1)));
        // Numbers start at 1 each year.
        foreach (var (type, prefix) in DocumentTypes.DefaultPrefixes)
            year._numbering.Add(new NumberCounter(type, previous?.Numbering.FirstOrDefault(c => c.DocumentType == type)?.Prefix ?? prefix));
        return year;
    }

    /// <summary>
    /// Adds a counter for every kind of document this year does not number yet, with the usual prefix: years made before a
    /// kind of document existed. Returns whether it added any.
    /// </summary>
    public bool EnsureNumbering()
    {
        var added = false;
        foreach (var (type, prefix) in DocumentTypes.DefaultPrefixes.Where(d => _numbering.All(c => c.DocumentType != d.Key)))
        {
            _numbering.Add(new NumberCounter(type, prefix));
            added = true;
        }
        return added;
    }

    public bool Overlaps(FiscalYear other) => StartDate <= other.EndDate && other.StartDate <= EndDate;

    /// <summary>The period a date falls in, or null when it is outside the year.</summary>
    public FiscalPeriod? PeriodOf(DateOnly date) => _periods.FirstOrDefault(p => p.StartDate <= date && date <= p.EndDate);

    /// <summary>A prefix changes only while no number was given: the numbers of a year all look alike.</summary>
    public void SetPrefix(string documentType, string? prefix)
    {
        var counter = _numbering.FirstOrDefault(c => c.DocumentType == documentType)
            ?? throw new DomainException($"The year {Code} does not number '{documentType}'.");
        if (counter.LastNumber > 0) throw new DomainException($"Numbers were already given in {Code}, so its prefix stays {counter.Prefix}.");
        counter.Prefix = NumberCounter.CheckPrefix(prefix);
        Version++;
    }

    /// <summary>Changes a period's status. Reopening a closed period needs a reason.</summary>
    public FiscalPeriod SetStatus(int number, PeriodStatus status, string? reason)
    {
        if (!Enum.IsDefined(status)) throw new DomainException("A period is open, soft closed or closed.");
        var period = _periods.FirstOrDefault(p => p.Number == number)
            ?? throw new DomainException($"The year {Code} has no period {number}.");
        if (period.Status == status) return period;

        if (period.Status == PeriodStatus.Closed)
        {
            var why = reason?.Trim() ?? "";
            if (why.Length == 0) throw new DomainException("Say why the closed period is reopened.");
            if (why.Length > ReasonMaxLength) throw new DomainException($"A reason is at most {ReasonMaxLength} characters.");
            period.ReopenReason = why;
        }
        period.Status = status;
        Version++;
        return period;
    }
}

/// <summary>A company's fiscal years, oldest first, tracked, with their periods and numbering.</summary>
public sealed class FiscalYearsSpec : Specification<FiscalYear>
{
    public FiscalYearsSpec(string companyCode) => Query.Where(y => y.CompanyCode == companyCode).Include(y => y.Numbering).OrderBy(y => y.StartDate);
}
