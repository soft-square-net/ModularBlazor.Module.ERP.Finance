using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Reports;

/// <param name="Key">assets, liabilities, equity, revenue or expenses.</param>
public sealed record StatementSection(string Key, IReadOnlyList<FinancialRow> Rows, decimal Current, decimal Previous);

/// <summary>
/// One row of a statement: an account or a group of the chart, indented by its depth. A group's amounts are its children's.
/// The row without an account is the result of years no closing entry has moved to equity yet.
/// </summary>
public sealed record FinancialRow(string Account, string NameEn, string NameAr, int Level, bool IsGroup, decimal Current, decimal Previous);

/// <summary>Assets equal liabilities plus equity. Amounts are positive on their natural side.</summary>
public sealed record BalanceSheetDto(DateOnly AsOf, DateOnly PreviousAsOf, IReadOnlyList<StatementSection> Sections, bool Balanced);

/// <param name="Net">Revenue less expenses.</param>
public sealed record ProfitLossDto(
    DateOnly From, DateOnly To, DateOnly PreviousFrom, DateOnly PreviousTo, IReadOnlyList<StatementSection> Sections, decimal Net, decimal PreviousNet);

/// <summary>The balance sheet and the profit and loss, laid out as the chart is, with the same dates a year earlier beside them.</summary>
public sealed class FinancialStatements(IReadRepository<Account> accounts, ILedgerData data)
{
    private static readonly (string Key, AccountType Type)[] BalanceSections =
        [("assets", AccountType.Asset), ("liabilities", AccountType.Liability), ("equity", AccountType.Equity)];

    private static readonly (string Key, AccountType Type)[] ResultSections = [("revenue", AccountType.Revenue), ("expenses", AccountType.Expense)];

    /// <summary>Debit minus credit of each account, up to a date.</summary>
    private async Task<Dictionary<string, decimal>> BalancesAsync(string company, DateOnly date, CancellationToken ct) =>
        (await data.SumsAsync(new ReportFilter(company, date, date, DateOnly.MinValue, null), ct)).ToDictionary(s => s.Account, s => s.Before + s.Debit - s.Credit);

    /// <summary>Debit minus credit of each account's movement in a range, apart from closing entries.</summary>
    private async Task<Dictionary<string, decimal>> MovementsAsync(string company, DateOnly from, DateOnly to, CancellationToken ct) =>
        (await data.SumsAsync(new ReportFilter(company, from, to, from, null, ExcludeClosing: true), ct)).ToDictionary(s => s.Account, s => s.Debit - s.Credit);

    /// <summary>The chart's accounts of one type as a tree; only rows that hold something, or have a child that does.</summary>
    private static (List<FinancialRow> Rows, decimal Current, decimal Previous) Section(
        IReadOnlyList<Account> chart, AccountType type, Dictionary<string, decimal> current, Dictionary<string, decimal> previous, int sign)
    {
        var ofType = chart.Where(a => a.Type == type).ToList();
        var codes = ofType.Select(a => a.Code).ToHashSet();
        var children = ofType.Where(a => a.ParentCode != null && codes.Contains(a.ParentCode)).GroupBy(a => a.ParentCode!).ToDictionary(g => g.Key, g => g.OrderBy(a => a.Code, StringComparer.Ordinal).ToList());
        var roots = ofType.Where(a => a.ParentCode == null || !codes.Contains(a.ParentCode)).OrderBy(a => a.Code, StringComparer.Ordinal);

        var rows = new List<FinancialRow>();
        (decimal, decimal) Walk(Account account, int level)
        {
            var at = rows.Count;
            rows.Add(null!); // the group's row goes before its children, once their sums are known
            decimal c = sign * current.GetValueOrDefault(account.Code), p = sign * previous.GetValueOrDefault(account.Code);
            foreach (var child in children.GetValueOrDefault(account.Code) ?? [])
            {
                var (cc, pp) = Walk(child, level + 1);
                (c, p) = (c + cc, p + pp);
            }
            if (c == 0 && p == 0 && rows.Count == at + 1) rows.RemoveAt(at);
            else rows[at] = new FinancialRow(account.Code, account.NameEn, account.NameAr, level, account.IsGroup, c, p);
            return (c, p);
        }

        decimal totalCurrent = 0, totalPrevious = 0;
        foreach (var root in roots)
        {
            var (c, p) = Walk(root, 0);
            (totalCurrent, totalPrevious) = (totalCurrent + c, totalPrevious + p);
        }
        return (rows, totalCurrent, totalPrevious);
    }

    public async Task<Result<BalanceSheetDto>> BalanceSheetAsync(string company, DateOnly asOf, CancellationToken ct)
    {
        var code = company.ToUpperInvariant();
        var previousDate = asOf.AddYears(-1);
        var chart = await accounts.ListAsync(new ChartSpec(code), ct);
        var now = await BalancesAsync(code, asOf, ct);
        var before = await BalancesAsync(code, previousDate, ct);

        var sections = new List<StatementSection>();
        foreach (var (key, type) in BalanceSections)
        {
            // Assets are debit balances; liabilities and equity are credit balances, shown positive.
            var (rows, c, p) = Section(chart, type, now, before, key == "assets" ? 1 : -1);
            if (key == "equity")
            {
                // Revenue and expense not closed to equity yet are equity too: what the books earned so far.
                var open = chart.Where(a => a.Type is AccountType.Revenue or AccountType.Expense).ToList();
                var unclosedNow = -open.Sum(a => now.GetValueOrDefault(a.Code));
                var unclosedBefore = -open.Sum(a => before.GetValueOrDefault(a.Code));
                if (unclosedNow != 0 || unclosedBefore != 0)
                {
                    rows.Add(new FinancialRow("", "Profit or loss not yet closed to equity", "أرباح أو خسائر لم تُقفل في حقوق الملكية", 0, false, unclosedNow, unclosedBefore));
                    (c, p) = (c + unclosedNow, p + unclosedBefore);
                }
            }
            sections.Add(new StatementSection(key, rows, c, p));
        }

        bool Equal(Func<StatementSection, decimal> pick) => pick(sections[0]) == pick(sections[1]) + pick(sections[2]);
        return new BalanceSheetDto(asOf, previousDate, sections, Equal(s => s.Current) && Equal(s => s.Previous));
    }

    public async Task<Result<ProfitLossDto>> ProfitLossAsync(string company, DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (from > to) return Result<ProfitLossDto>.Invalid(new ValidationError("to", "The range ends before it starts."));
        var code = company.ToUpperInvariant();
        var (previousFrom, previousTo) = (from.AddYears(-1), to.AddYears(-1));
        var chart = await accounts.ListAsync(new ChartSpec(code), ct);
        var now = await MovementsAsync(code, from, to, ct);
        var before = await MovementsAsync(code, previousFrom, previousTo, ct);

        var sections = new List<StatementSection>();
        foreach (var (key, type) in ResultSections)
        {
            // Revenue is a credit and an expense a debit, each shown positive.
            var (rows, c, p) = Section(chart, type, now, before, key == "revenue" ? -1 : 1);
            sections.Add(new StatementSection(key, rows, c, p));
        }
        return new ProfitLossDto(from, to, previousFrom, previousTo, sections,
            sections[0].Current - sections[1].Current, sections[0].Previous - sections[1].Previous);
    }
}

/// <summary>
/// Makes the draft entry that moves a fiscal year's revenue and expense to retained earnings. A person reviews and posts
/// it like any entry; reports leave it out of that year's profit and loss, and the trial balance stops carrying the year
/// as "not yet closed" once it is posted.
/// </summary>
public sealed record CreateClosingEntryCommand(string Company, string Year, string RetainedEarningsAccount) : ICommand<Result<EntryDto>>;

public sealed class CreateClosingEntryHandler(
    IReadRepository<FiscalYear> years, IReadRepository<Account> accounts, IRepository<JournalEntry> entries, ILedgerData data,
    CompanyDirectory companies, IAccessScopes access)
    : ICommandHandler<CreateClosingEntryCommand, Result<EntryDto>>
{
    public async ValueTask<Result<EntryDto>> Handle(CreateClosingEntryCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<CompanyCopy, EntryDto>();
        var company = found.Value.Code;

        var year = (await years.ListAsync(new FiscalYearsSpec(company), ct)).FirstOrDefault(y => y.Code == command.Year.Trim().ToUpperInvariant());
        if (year is null) return Result<EntryDto>.NotFound($"There is no year {command.Year}.");
        if (await entries.FirstOrDefaultAsync(new ClosingEntrySpec(company, year.Id), ct) is { } existing)
            return Result<EntryDto>.Conflict(existing.Number is null ? $"The year {year.Code} has a draft closing entry already: post or remove it." : $"The year {year.Code} is closed by {existing.Number}.");

        var chart = (await accounts.ListAsync(new ChartSpec(company), ct)).ToDictionary(a => a.Code);
        var retainedCode = command.RetainedEarningsAccount?.Trim().ToUpperInvariant() ?? "";
        if (!chart.TryGetValue(retainedCode, out var retained))
            return Result<EntryDto>.Invalid(new ValidationError("retainedEarningsAccount", $"There is no account {retainedCode}."));
        if (retained.Type != AccountType.Equity || retained.IsGroup || !retained.IsActive || retained.Control != AccountControl.None)
            return Result<EntryDto>.Invalid(new ValidationError("retainedEarningsAccount", $"{retainedCode} must be an active equity account that takes entries."));

        // The year's own balance of each revenue and expense account: what the year moved, closing entries included.
        var sums = await data.SumsAsync(new ReportFilter(company, year.StartDate, year.EndDate, year.StartDate, null), ct);
        var lines = new List<LineInput>();
        decimal net = 0;
        foreach (var s in sums.OrderBy(s => s.Account, StringComparer.Ordinal))
        {
            if (!chart.TryGetValue(s.Account, out var account) || account.Type is not (AccountType.Revenue or AccountType.Expense)) continue;
            var balance = s.Before - s.BeforeThisYear + s.Debit - s.Credit;
            if (balance == 0) continue;
            net += balance;
            lines.Add(new LineInput(account.Code, $"Closing {year.Code}", balance < 0 ? -balance : null, balance > 0 ? balance : null));
        }
        if (lines.Count == 0) return Result<EntryDto>.Conflict($"The year {year.Code} has no revenue or expense to close.");

        lines.Add(new LineInput(retained.Code, $"Closing {year.Code}", net > 0 ? net : null, net < 0 ? -net : null));
        var entry = JournalEntry.Create(company, found.Value.BaseCurrency, year.EndDate, $"Year-end closing {year.Code}", lines, access.UserId,
            sourceType: JournalEntry.YearEndClosing, sourceId: year.Id);
        await entries.AddAsync(entry, ct);
        return EntryDto.From(entry);
    }
}
