using System.Security.Cryptography;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;

/// <summary>A line of a posted entry on the bank account's ledger account. Money in is positive (debit minus credit).</summary>
public sealed record BookLine(int LineId, int EntryId, string Number, DateOnly Date, string Description, decimal Amount);

/// <summary>The ledger side of a reconciliation: posted lines of one account, apart from those matched already.</summary>
public interface IBookLines
{
    /// <summary>Lines dated from <paramref name="from"/> to <paramref name="to"/> that no statement line is matched to.</summary>
    Task<IReadOnlyList<BookLine>> UnmatchedAsync(string company, string accountCode, DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Debit minus credit of every posted line of the account dated up to <paramref name="to"/>, opening entries too: the balance the bank account holds in the books that day.</summary>
    Task<decimal> BalanceAsync(string company, string accountCode, DateOnly to, CancellationToken ct);

    Task<IReadOnlyDictionary<int, BookLine>> FindAsync(string company, IReadOnlyCollection<int> lineIds, CancellationToken ct);

    /// <summary>The line of a posted entry on the account; null while the entry is a draft.</summary>
    Task<BookLine?> OfPostedEntryAsync(string company, int entryId, string accountCode, CancellationToken ct);
}

public sealed record StatementSummaryDto(
    int Id, string BankAccountCode, string FileName, DateOnly From, DateOnly To, DateTimeOffset ImportedAt, int Lines, int Matched, decimal Net, int Version,
    decimal? OpeningBalance = null, decimal? ClosingBalance = null)
{
    public static StatementSummaryDto Of(BankStatement s) => new(s.Id, s.BankAccountCode, s.FileName, s.FromDate, s.ToDate, s.ImportedAt,
        s.Lines.Count, s.Lines.Count(l => l.MatchedLineId is not null), s.Lines.Sum(l => l.Amount), s.Version, s.OpeningBalance, s.ClosingBalance);
}

/// <param name="Status">open, matched or entry-drafted.</param>
/// <param name="Match">The ledger line it is matched to (the first one, when several).</param>
/// <param name="Matches">Every ledger line it is matched to, the first one first; empty when open.</param>
/// <param name="SuggestedLineId">A ledger line with the same amount near the same date, proposed and not matched.</param>
public sealed record StatementLineDto(
    int LineNumber, DateOnly Date, string Description, string? Reference, decimal Amount, string Status, BookLine? Match, int? PendingEntryId, int? SuggestedLineId, IReadOnlyList<BookLine>? Matches = null);

/// <summary>
/// Whether the books and the bank agree on the statement's last day. <paramref name="BookBalance"/> is the bank account's ledger balance that day and <paramref name="StatementBalance"/> the closing balance.
/// Ledger lines not yet matched to any statement line (booked, not at the bank) and statement lines not matched to the ledger (at the bank, not booked) explain the difference:
/// <c>Difference = (BookBalance + UnmatchedStatement) - (StatementBalance + UnmatchedBook)</c>, and zero means reconciled. Shown, never forced.
/// </summary>
public sealed record BalanceCheckDto(
    DateOnly Date, decimal BookBalance, decimal StatementBalance, decimal UnmatchedBook, int UnmatchedBookLines, decimal UnmatchedStatement, int UnmatchedStatementLines,
    decimal AdjustedBook, decimal AdjustedStatement, decimal Difference, bool Reconciled);

/// <param name="Candidates">Ledger lines still unmatched around the statement's dates, for choosing by hand.</param>
public sealed record StatementDetailDto(
    StatementSummaryDto Summary, IReadOnlyList<StatementLineDto> Lines, IReadOnlyList<BookLine> Candidates, decimal UnmatchedStatement, decimal UnmatchedBook, BalanceCheckDto? Check = null);

public sealed record ImportStatementResult(int Lines, decimal Net, IReadOnlyList<ImportProblem> Problems, bool Saved, int? StatementId);

/// <summary>Builds what a screen shows of a statement, and settles lines whose draft entry has been posted since.</summary>
public sealed class StatementViews(IBookLines book, IReadRepository<BankAccount> banks, IRepository<BankStatement> statements, TimeProvider clock)
{
    /// <summary>Days around the statement's range in which ledger lines are offered.</summary>
    public const int Slack = 7;

    /// <summary>The same amount within this many days is proposed.</summary>
    public const int SuggestDays = 5;

    public async Task<Result<StatementDetailDto>> BuildAsync(BankStatement statement, CancellationToken ct)
    {
        if (await banks.FirstOrDefaultAsync(new BankAccountSpec(statement.CompanyCode, statement.BankAccountCode), ct) is not { } bank)
            return Result<StatementDetailDto>.NotFound($"There is no bank account {statement.BankAccountCode}.");

        // A line whose draft entry is posted now is matched to the entry's line on the bank account.
        var settled = false;
        foreach (var line in statement.Lines.Where(l => l.MatchedLineId is null && l.PendingEntryId is not null))
            if (await book.OfPostedEntryAsync(statement.CompanyCode, line.PendingEntryId!.Value, bank.AccountCode, ct) is { } posted
                && !(await Taken(statement.CompanyCode, posted.LineId, ct)))
            {
                statement.Match(line.LineNumber, posted.LineId, "entry", clock.GetUtcNow());
                settled = true;
            }
        if (settled) await statements.UpdateAsync(statement, ct);

        var candidates = (await book.UnmatchedAsync(statement.CompanyCode, bank.AccountCode,
            statement.FromDate.AddDays(-Slack), statement.ToDate.AddDays(Slack), ct)).OrderBy(b => b.Date).ThenBy(b => b.LineId).ToList();
        var matched = await book.FindAsync(statement.CompanyCode, [.. statement.Lines.SelectMany(l => l.MatchedLineIds).Distinct()], ct);

        var suggested = Suggest(statement.Lines.Where(l => l.MatchedLineId is null && l.PendingEntryId is null).ToList(), candidates);
        var lines = statement.Lines.OrderBy(l => l.LineNumber).Select(l => new StatementLineDto(
            l.LineNumber, l.Date, l.Description, l.Reference, l.Amount,
            l.MatchedLineId is not null ? "matched" : l.PendingEntryId is not null ? "entry-drafted" : "open",
            l.MatchedLineId is { } id ? matched.GetValueOrDefault(id) : null, l.PendingEntryId, suggested.TryGetValue(l.LineNumber, out var pick) ? pick : null,
            [.. l.MatchedLineIds.Where(matched.ContainsKey).Select(i => matched[i])])).ToList();

        return new StatementDetailDto(StatementSummaryDto.Of(statement), lines, candidates,
            statement.Lines.Where(l => l.MatchedLineId is null).Sum(l => l.Amount), candidates.Sum(c => c.Amount), await CheckAsync(statement, bank, ct));
    }

    /// <summary>The balance check, when the statement has a closing balance. Every ledger line up to the statement's last day that no statement line holds counts, older ones too.</summary>
    internal async Task<BalanceCheckDto?> CheckAsync(BankStatement statement, BankAccount bank, CancellationToken ct)
    {
        if (statement.ClosingBalance is not { } closing) return null;
        var date = statement.ToDate;
        var ledger = await book.BalanceAsync(statement.CompanyCode, bank.AccountCode, date, ct);
        var unmatchedBook = await book.UnmatchedAsync(statement.CompanyCode, bank.AccountCode, DateOnly.MinValue, date, ct);
        var open = statement.Lines.Where(l => l.MatchedLineId is null).ToList();
        return Balance(date, ledger, closing, unmatchedBook, open);
    }

    internal static BalanceCheckDto Balance(DateOnly date, decimal book, decimal closing, IReadOnlyList<BookLine> unmatchedBook, IReadOnlyList<StatementLine> unmatchedStatement)
    {
        var (ub, us) = (unmatchedBook.Sum(b => b.Amount), unmatchedStatement.Sum(l => l.Amount));
        var (adjustedBook, adjustedStatement) = (book + us, closing + ub);
        return new BalanceCheckDto(date, book, closing, ub, unmatchedBook.Count, us, unmatchedStatement.Count, adjustedBook, adjustedStatement, adjustedBook - adjustedStatement, adjustedBook == adjustedStatement);
    }

    private async Task<bool> Taken(string company, int journalLineId, CancellationToken ct) =>
        (await statements.ListAsync(new StatementsMatchingSpec(company, [journalLineId]), ct)).Count > 0;

    /// <summary>
    /// The same amount, nearest date first, each ledger line proposed once. Only a proposal: a person confirms it.
    /// </summary>
    internal static Dictionary<int, int> Suggest(IReadOnlyList<StatementLine> open, IReadOnlyList<BookLine> candidates)
    {
        var result = new Dictionary<int, int>();
        var used = new HashSet<int>();
        var pairs = from line in open
                    from c in candidates
                    where c.Amount == line.Amount && Math.Abs(c.Date.DayNumber - line.Date.DayNumber) <= SuggestDays
                    orderby Math.Abs(c.Date.DayNumber - line.Date.DayNumber), line.LineNumber, c.LineId
                    select (line.LineNumber, c.LineId);
        foreach (var (number, lineId) in pairs)
            if (!result.ContainsKey(number) && used.Add(lineId)) result.Add(number, lineId);
        return result;
    }
}

public sealed record ListStatementsQuery(string Company, string? BankAccount) : IQuery<Result<IReadOnlyList<StatementSummaryDto>>>;

public sealed class ListStatementsHandler(IReadRepository<BankStatement> statements)
    : IQueryHandler<ListStatementsQuery, Result<IReadOnlyList<StatementSummaryDto>>>
{
    public async ValueTask<Result<IReadOnlyList<StatementSummaryDto>>> Handle(ListStatementsQuery query, CancellationToken ct) =>
        Result<IReadOnlyList<StatementSummaryDto>>.Success([.. (await statements.ListAsync(new StatementsSpec(
            query.Company.ToUpperInvariant(), string.IsNullOrWhiteSpace(query.BankAccount) ? null : query.BankAccount.Trim().ToUpperInvariant()), ct))
            .Select(StatementSummaryDto.Of)]);
}

public sealed record GetStatementQuery(string Company, int Id) : IQuery<Result<StatementDetailDto>>;

public sealed class GetStatementHandler(IReadRepository<BankStatement> statements, StatementViews views) : IQueryHandler<GetStatementQuery, Result<StatementDetailDto>>
{
    public async ValueTask<Result<StatementDetailDto>> Handle(GetStatementQuery query, CancellationToken ct) =>
        await statements.FirstOrDefaultAsync(new StatementSpec(query.Company.ToUpperInvariant(), query.Id), ct) is { } statement
            ? await views.BuildAsync(statement, ct)
            : Result<StatementDetailDto>.NotFound("There is no such statement.");
}

/// <param name="Preview">Check the file and report, saving nothing.</param>
/// <param name="OpeningBalance">The bank's balance before the first line (optional).</param>
/// <param name="ClosingBalance">The bank's balance after the last line (optional); with the opening one it must agree with the lines.</param>
public sealed record ImportStatementCommand(string Company, string BankAccount, string FileName, byte[] File, bool Preview, decimal? OpeningBalance = null, decimal? ClosingBalance = null) : ICommand<Result<ImportStatementResult>>;

public sealed class ImportStatementHandler(
    IRepository<BankStatement> statements, IReadRepository<BankAccount> banks, CompanyDirectory companies, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<ImportStatementCommand, Result<ImportStatementResult>>
{
    public async ValueTask<Result<ImportStatementResult>> Handle(ImportStatementCommand command, CancellationToken ct)
    {
        var found = await companies.FindAsync(command.Company, ct);
        if (!found.IsSuccess) return found.As<Core.CompanyAggregate.CompanyCopy, ImportStatementResult>();
        var company = found.Value.Code;

        var bankCode = command.BankAccount?.Trim().ToUpperInvariant() ?? "";
        if (await banks.FirstOrDefaultAsync(new BankAccountSpec(company, bankCode), ct) is not { } bank)
            return Result<ImportStatementResult>.Invalid(new ValidationError("bankAccount", $"There is no bank account {bankCode}."));
        if (bank.Kind != BankAccountKind.Bank) return Result<ImportStatementResult>.Invalid(new ValidationError("bankAccount", "Only a bank account has a statement."));

        IReadOnlyList<IReadOnlyList<string>> sheet;
        try { sheet = SheetReader.Read(command.File); }
        catch (SheetException e) { return Result<ImportStatementResult>.Invalid(new ValidationError("file", e.Message)); }

        var (lines, problems) = StatementImport.Build(sheet);
        var hash = Convert.ToHexString(SHA256.HashData(command.File));
        if (problems.Count == 0 && await statements.FirstOrDefaultAsync(new StatementByHashSpec(company, bank.Code, hash), ct) is { } same)
            return Result<ImportStatementResult>.Conflict($"This file was imported already (statement {same.Id}).");

        var net = lines.Sum(l => l.Amount);
        if (command.OpeningBalance is { } o && command.ClosingBalance is { } c && o + net != c)
            return Result<ImportStatementResult>.Invalid(new ValidationError("closingBalance", $"The opening balance {o:0.00} and the lines ({net:0.00}) make {o + net:0.00}, not the closing balance {c:0.00}."));
        if (command.Preview || problems.Count > 0) return new ImportStatementResult(lines.Count, net, problems, false, null);

        var statement = BankStatement.Create(company, bank.Code, command.FileName, hash, lines, access.UserId, clock.GetUtcNow(), command.OpeningBalance, command.ClosingBalance);
        await statements.AddAsync(statement, ct);
        return new ImportStatementResult(lines.Count, net, problems, true, statement.Id);
    }
}

/// <param name="MoreBookLineIds">Further ledger lines of the same match: together with <paramref name="BookLineId"/> they must add up to the statement line's amount.</param>
public sealed record MatchLineCommand(string Company, int Id, int Line, int Version, int BookLineId, IReadOnlyList<int>? MoreBookLineIds = null) : ICommand<Result<StatementDetailDto>>;

public sealed class MatchLineHandler(
    IRepository<BankStatement> statements, IReadRepository<BankAccount> banks, IBookLines book, StatementViews views, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<MatchLineCommand, Result<StatementDetailDto>>
{
    public async ValueTask<Result<StatementDetailDto>> Handle(MatchLineCommand command, CancellationToken ct)
    {
        var company = command.Company.ToUpperInvariant();
        if (await statements.FirstOrDefaultAsync(new StatementSpec(company, command.Id), ct) is not { } statement)
            return Result<StatementDetailDto>.NotFound("There is no such statement.");
        if (statement.Version != command.Version) return Result<StatementDetailDto>.Conflict(Stale.Message("The statement"));
        if (statement.Lines.FirstOrDefault(l => l.LineNumber == command.Line) is not { } line)
            return Result<StatementDetailDto>.NotFound($"The statement has no line {command.Line}.");
        var bank = await banks.FirstOrDefaultAsync(new BankAccountSpec(company, statement.BankAccountCode), ct);
        if (bank is null) return Result<StatementDetailDto>.NotFound($"There is no bank account {statement.BankAccountCode}.");

        // The ledger lines must be posted ones of the bank's ledger account, free, and together make the statement line's amount.
        int[] ids = [command.BookLineId, .. command.MoreBookLineIds ?? []];
        if (ids.Distinct().Count() != ids.Length) return Result<StatementDetailDto>.Conflict("A ledger line can be chosen once.");
        var found = await book.FindAsync(company, ids, ct);
        if (ids.Any(i => !found.ContainsKey(i))) return Result<StatementDetailDto>.Conflict("That ledger line is not posted.");
        var free = (await book.UnmatchedAsync(company, bank.AccountCode, found.Values.Min(b => b.Date), found.Values.Max(b => b.Date), ct)).Select(b => b.LineId).ToHashSet();
        if (ids.Any(i => !free.Contains(i)))
            return Result<StatementDetailDto>.Conflict("That ledger line is not a free line of this bank account.");
        var total = ids.Sum(i => found[i].Amount);
        if (total != line.Amount)
            return Result<StatementDetailDto>.Conflict(ids.Length == 1
                ? $"The statement line is {line.Amount:0.00} and the ledger line {total:0.00}: they must be equal to match."
                : $"The statement line is {line.Amount:0.00} and the {ids.Length} ledger lines add up to {total:0.00}: they must be equal to match.");

        statement.MatchMany(command.Line, ids, access.UserId, clock.GetUtcNow());
        await statements.UpdateAsync(statement, ct);
        return await views.BuildAsync(statement, ct);
    }
}

public sealed record UnmatchLineCommand(string Company, int Id, int Line, int Version) : ICommand<Result<StatementDetailDto>>;

public sealed class UnmatchLineHandler(IRepository<BankStatement> statements, StatementViews views) : ICommandHandler<UnmatchLineCommand, Result<StatementDetailDto>>
{
    public async ValueTask<Result<StatementDetailDto>> Handle(UnmatchLineCommand command, CancellationToken ct)
    {
        if (await statements.FirstOrDefaultAsync(new StatementSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } statement)
            return Result<StatementDetailDto>.NotFound("There is no such statement.");
        if (statement.Version != command.Version) return Result<StatementDetailDto>.Conflict(Stale.Message("The statement"));

        statement.Unmatch(command.Line);
        await statements.UpdateAsync(statement, ct);
        return await views.BuildAsync(statement, ct);
    }
}

/// <summary>Makes a draft entry from a statement line (a bank fee, interest): the bank on one side, the chosen account on the other.</summary>
public sealed record EntryFromLineCommand(string Company, int Id, int Line, int Version, string Account, string? Description) : ICommand<Result<StatementDetailDto>>;

public sealed class EntryFromLineHandler(
    IRepository<BankStatement> statements, IReadRepository<BankAccount> banks, IReadRepository<Account> accounts, IRepository<JournalEntry> entries,
    CompanyDirectory companies, StatementViews views, IAccessScopes access)
    : ICommandHandler<EntryFromLineCommand, Result<StatementDetailDto>>
{
    public async ValueTask<Result<StatementDetailDto>> Handle(EntryFromLineCommand command, CancellationToken ct)
    {
        var company = command.Company.ToUpperInvariant();
        if (await statements.FirstOrDefaultAsync(new StatementSpec(company, command.Id), ct) is not { } statement)
            return Result<StatementDetailDto>.NotFound("There is no such statement.");
        if (statement.Version != command.Version) return Result<StatementDetailDto>.Conflict(Stale.Message("The statement"));
        if (statement.Lines.FirstOrDefault(l => l.LineNumber == command.Line) is not { } line)
            return Result<StatementDetailDto>.NotFound($"The statement has no line {command.Line}.");
        if (line.MatchedLineId is not null || line.PendingEntryId is not null)
            return Result<StatementDetailDto>.Conflict("The line is matched or has an entry already.");

        var bank = await banks.FirstOrDefaultAsync(new BankAccountSpec(company, statement.BankAccountCode), ct);
        if (bank is null) return Result<StatementDetailDto>.NotFound($"There is no bank account {statement.BankAccountCode}.");
        var code = command.Account?.Trim().ToUpperInvariant() ?? "";
        var other = (await accounts.ListAsync(new ChartSpec(company), ct)).FirstOrDefault(a => a.Code == code);
        if (other is null) return Result<StatementDetailDto>.Invalid(new ValidationError("account", $"There is no account {code}."));
        if (other.IsGroup || !other.IsActive || other.Control != AccountControl.None || code == bank.AccountCode)
            return Result<StatementDetailDto>.Invalid(new ValidationError("account", $"{code} cannot take this entry: choose an active posting account that is not a control account or the bank itself."));

        var found = await companies.FindAsync(company, ct);
        if (!found.IsSuccess) return found.As<Core.CompanyAggregate.CompanyCopy, StatementDetailDto>();

        var text = string.IsNullOrWhiteSpace(command.Description) ? line.Description : command.Description.Trim();
        var amount = Math.Abs(line.Amount);
        var moneyIn = line.Amount > 0;
        var entry = JournalEntry.Create(company, found.Value.BaseCurrency, line.Date, text,
        [
            new LineInput(bank.AccountCode, text, moneyIn ? amount : null, moneyIn ? null : amount),
            new LineInput(code, text, moneyIn ? null : amount, moneyIn ? amount : null)
        ], access.UserId);
        await entries.AddAsync(entry, ct);

        statement.Pending(command.Line, entry.Id);
        await statements.UpdateAsync(statement, ct);
        return await views.BuildAsync(statement, ct);
    }
}

public sealed record SetBalancesCommand(string Company, int Id, int Version, decimal? OpeningBalance, decimal? ClosingBalance) : ICommand<Result<StatementDetailDto>>;

/// <summary>Types or corrects the statement's opening and closing balances. Both given, they must agree with the lines.</summary>
public sealed class SetBalancesHandler(IRepository<BankStatement> statements, StatementViews views) : ICommandHandler<SetBalancesCommand, Result<StatementDetailDto>>
{
    public async ValueTask<Result<StatementDetailDto>> Handle(SetBalancesCommand command, CancellationToken ct)
    {
        if (await statements.FirstOrDefaultAsync(new StatementSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } statement)
            return Result<StatementDetailDto>.NotFound("There is no such statement.");
        if (statement.Version != command.Version) return Result<StatementDetailDto>.Conflict(Stale.Message("The statement"));

        statement.SetBalances(command.OpeningBalance, command.ClosingBalance);
        await statements.UpdateAsync(statement, ct);
        return await views.BuildAsync(statement, ct);
    }
}

public sealed record DeleteStatementCommand(string Company, int Id, int Version) : ICommand<Result>;

public sealed class DeleteStatementHandler(IRepository<BankStatement> statements) : ICommandHandler<DeleteStatementCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteStatementCommand command, CancellationToken ct)
    {
        if (await statements.FirstOrDefaultAsync(new StatementSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } statement)
            return Result.NotFound("There is no such statement.");
        if (statement.Version != command.Version) return Result.Conflict(Stale.Message("The statement"));
        if (statement.HasMatches) return Result.Conflict("The statement has matched lines: undo them first.");

        await statements.DeleteAsync(statement, ct);
        return Result.Success();
    }
}
