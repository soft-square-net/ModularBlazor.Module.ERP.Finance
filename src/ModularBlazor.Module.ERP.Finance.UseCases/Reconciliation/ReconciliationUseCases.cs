using soft.square.net.WebApi.Contracts.Messaging;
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
    decimal? OpeningBalance = null, decimal? ClosingBalance = null,
    string? SignedBy = null, DateTimeOffset? SignedAt = null, decimal? SignedDifference = null, string? SignedNote = null, string? ReopenedBy = null, DateTimeOffset? ReopenedAt = null, string? ReopenedReason = null)
{
    public static StatementSummaryDto Of(BankStatement s) => new(s.Id, s.BankAccountCode, s.FileName, s.FromDate, s.ToDate, s.ImportedAt,
        s.Lines.Count, s.Lines.Count(l => l.MatchedLineId is not null), s.Lines.Sum(l => l.Amount), s.Version, s.OpeningBalance, s.ClosingBalance,
        s.SignedBy, s.SignedAt, s.SignedDifference, s.SignedNote, s.ReopenedBy, s.ReopenedAt, s.ReopenedReason);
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
        foreach (var line in statement.Lines.Where(l => !statement.IsSigned && l.MatchedLineId is null && l.PendingEntryId is not null))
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

/// <summary>The draft entry of a statement line that has no match: the bank on one side, the other account on the other.</summary>
internal static class StatementEntries
{
    /// <summary>Why the account cannot take such an entry, or null when it can.</summary>
    public static string? Wrong(IReadOnlyList<Account> chart, BankAccount bank, string code)
    {
        var other = chart.FirstOrDefault(a => a.Code == code);
        if (other is null) return $"There is no account {code}.";
        return other.IsGroup || !other.IsActive || other.Control != AccountControl.None || code == bank.AccountCode
            ? $"{code} cannot take this entry: choose an active posting account that is not a control account or the bank itself." : null;
    }

    public static JournalEntry Draft(string company, string currency, StatementLine line, BankAccount bank, string code, string text, string? user)
    {
        var amount = Math.Abs(line.Amount);
        var moneyIn = line.Amount > 0;
        return JournalEntry.Create(company, currency, line.Date, text,
        [
            new LineInput(bank.AccountCode, text, moneyIn ? amount : null, moneyIn ? null : amount),
            new LineInput(code, text, moneyIn ? null : amount, moneyIn ? amount : null)
        ], user);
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
        if (StatementEntries.Wrong(await accounts.ListAsync(new ChartSpec(company), ct), bank, code) is { } wrong)
            return Result<StatementDetailDto>.Invalid(new ValidationError("account", wrong));

        var found = await companies.FindAsync(company, ct);
        if (!found.IsSuccess) return found.As<Core.CompanyAggregate.CompanyCopy, StatementDetailDto>();

        var text = string.IsNullOrWhiteSpace(command.Description) ? line.Description : command.Description.Trim();
        var entry = StatementEntries.Draft(company, found.Value.BaseCurrency, line, bank, code, text, access.UserId);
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
        if (statement.IsSigned) return Result.Conflict("The statement is signed off: reopen it first.");
        if (statement.HasMatches) return Result.Conflict("The statement has matched lines: undo them first.");

        await statements.DeleteAsync(statement, ct);
        return Result.Success();
    }
}

public sealed record MatchSuggestedCommand(string Company, int Id, int Version) : ICommand<Result<StatementDetailDto>>;

/// <summary>Matches every line to the ledger line the screen proposes (the same amount within a few days, each ledger line once). Nothing else is touched.</summary>
public sealed class MatchSuggestedHandler(IRepository<BankStatement> statements, StatementViews views, IAccessScopes access, TimeProvider clock)
    : ICommandHandler<MatchSuggestedCommand, Result<StatementDetailDto>>
{
    public async ValueTask<Result<StatementDetailDto>> Handle(MatchSuggestedCommand command, CancellationToken ct)
    {
        if (await statements.FirstOrDefaultAsync(new StatementSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } statement)
            return Result<StatementDetailDto>.NotFound("There is no such statement.");
        if (statement.Version != command.Version) return Result<StatementDetailDto>.Conflict(Stale.Message("The statement"));

        var shown = await views.BuildAsync(statement, ct);
        if (!shown.IsSuccess) return shown;
        foreach (var line in shown.Value.Lines.Where(l => l.Status == "open" && l.SuggestedLineId is not null))
            statement.Match(line.LineNumber, line.SuggestedLineId!.Value, access.UserId, clock.GetUtcNow());
        await statements.UpdateAsync(statement, ct);
        return await views.BuildAsync(statement, ct);
    }
}

public sealed record BankRuleDto(int Id, string BankAccountCode, string Contains, RuleDirection Direction, string AccountCode, string? Description, int Version)
{
    public static BankRuleDto From(BankRule r) => new(r.Id, r.BankAccountCode, r.Contains, r.Direction, r.AccountCode, r.Description, r.Version);
}

public sealed record ListBankRulesQuery(string Company, string? BankAccount) : IQuery<Result<IReadOnlyList<BankRuleDto>>>;

public sealed class ListBankRulesHandler(IReadRepository<BankRule> rules) : IQueryHandler<ListBankRulesQuery, Result<IReadOnlyList<BankRuleDto>>>
{
    public async ValueTask<Result<IReadOnlyList<BankRuleDto>>> Handle(ListBankRulesQuery query, CancellationToken ct) =>
        Result<IReadOnlyList<BankRuleDto>>.Success([.. (await rules.ListAsync(new BankRulesSpec(query.Company.ToUpperInvariant(), query.BankAccount?.Trim().ToUpperInvariant()), ct)).Select(BankRuleDto.From)]);
}

public sealed record SaveBankRuleCommand(string Company, int? Id, int Version, string BankAccount, string Contains, RuleDirection Direction, string Account, string? Description)
    : ICommand<Result<BankRuleDto>>;

/// <summary>Creates a rule (no <c>Id</c>) or changes one.</summary>
public sealed class SaveBankRuleHandler(IRepository<BankRule> rules, IReadRepository<BankAccount> banks, IReadRepository<Account> accounts)
    : ICommandHandler<SaveBankRuleCommand, Result<BankRuleDto>>
{
    public async ValueTask<Result<BankRuleDto>> Handle(SaveBankRuleCommand command, CancellationToken ct)
    {
        var company = command.Company.ToUpperInvariant();
        if (await banks.FirstOrDefaultAsync(new BankAccountSpec(company, command.BankAccount.Trim().ToUpperInvariant()), ct) is not { Kind: BankAccountKind.Bank } bank)
            return Result<BankRuleDto>.NotFound($"There is no bank account {command.BankAccount}.");
        var code = command.Account?.Trim().ToUpperInvariant() ?? "";
        if (StatementEntries.Wrong(await accounts.ListAsync(new ChartSpec(company), ct), bank, code) is { } wrong)
            return Result<BankRuleDto>.Invalid(new ValidationError("account", wrong));

        if (command.Id is null)
        {
            var created = BankRule.Create(company, bank.Code, command.Contains, command.Direction, code, command.Description);
            await rules.AddAsync(created, ct);
            return BankRuleDto.From(created);
        }
        if (await rules.FirstOrDefaultAsync(new BankRuleSpec(company, command.Id.Value), ct) is not { } rule) return Result<BankRuleDto>.NotFound("There is no such rule.");
        if (rule.Version != command.Version) return Result<BankRuleDto>.Conflict(Stale.Message("The rule"));
        rule.Update(command.Contains, command.Direction, code, command.Description);
        await rules.UpdateAsync(rule, ct);
        return BankRuleDto.From(rule);
    }
}

public sealed record DeleteBankRuleCommand(string Company, int Id, int Version) : ICommand<Result>;

public sealed class DeleteBankRuleHandler(IRepository<BankRule> rules) : ICommandHandler<DeleteBankRuleCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteBankRuleCommand command, CancellationToken ct)
    {
        if (await rules.FirstOrDefaultAsync(new BankRuleSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } rule) return Result.NotFound("There is no such rule.");
        if (rule.Version != command.Version) return Result.Conflict(Stale.Message("The rule"));
        await rules.DeleteAsync(rule, ct);
        return Result.Success();
    }
}

public sealed record ApplyRulesCommand(string Company, int Id, int Version) : ICommand<Result<StatementDetailDto>>;

/// <summary>
/// Drafts an entry for each open line (no match, no suggestion, no entry yet) that a bank rule fits, first rule first. A rule whose
/// account no longer takes entries is skipped. The drafts are in the journal; a line matches by itself once its draft is posted.
/// </summary>
public sealed class ApplyRulesHandler(
    IRepository<BankStatement> statements, IReadRepository<BankAccount> banks, IReadRepository<BankRule> rules, IReadRepository<Account> accounts,
    IRepository<JournalEntry> entries, CompanyDirectory companies, StatementViews views, IAccessScopes access)
    : ICommandHandler<ApplyRulesCommand, Result<StatementDetailDto>>
{
    public async ValueTask<Result<StatementDetailDto>> Handle(ApplyRulesCommand command, CancellationToken ct)
    {
        var company = command.Company.ToUpperInvariant();
        if (await statements.FirstOrDefaultAsync(new StatementSpec(company, command.Id), ct) is not { } statement)
            return Result<StatementDetailDto>.NotFound("There is no such statement.");
        if (statement.Version != command.Version) return Result<StatementDetailDto>.Conflict(Stale.Message("The statement"));
        if (await banks.FirstOrDefaultAsync(new BankAccountSpec(company, statement.BankAccountCode), ct) is not { } bank)
            return Result<StatementDetailDto>.NotFound($"There is no bank account {statement.BankAccountCode}.");
        var found = await companies.FindAsync(company, ct);
        if (!found.IsSuccess) return found.As<Core.CompanyAggregate.CompanyCopy, StatementDetailDto>();

        var shown = await views.BuildAsync(statement, ct);   // also settles drafts posted since
        if (!shown.IsSuccess) return shown;
        var suggested = shown.Value.Lines.Where(l => l.SuggestedLineId is not null).Select(l => l.LineNumber).ToHashSet();
        var chart = await accounts.ListAsync(new ChartSpec(company), ct);
        var list = (await rules.ListAsync(new BankRulesSpec(company, bank.Code), ct)).Where(r => StatementEntries.Wrong(chart, bank, r.AccountCode) is null).ToList();

        foreach (var line in statement.Lines.OrderBy(l => l.LineNumber).Where(l => l.MatchedLineId is null && l.PendingEntryId is null && !suggested.Contains(l.LineNumber)))
        {
            if (list.FirstOrDefault(r => r.Applies(line)) is not { } rule) continue;
            var entry = StatementEntries.Draft(company, found.Value.BaseCurrency, line, bank, rule.AccountCode, rule.Description ?? line.Description, access.UserId);
            await entries.AddAsync(entry, ct);
            statement.Pending(line.LineNumber, entry.Id);
        }
        await statements.UpdateAsync(statement, ct);
        return await views.BuildAsync(statement, ct);
    }
}

public sealed record SignStatementCommand(string Company, int Id, int Version, string? Note) : ICommand<Result<StatementDetailDto>>;

/// <summary>
/// Signs a statement off as reconciled, which locks it. It needs a closing balance, no draft entry still waiting to be posted, and
/// either no difference between the books and the bank or a note saying why the difference stands.
/// </summary>
public sealed class SignStatementHandler(IRepository<BankStatement> statements, StatementViews views, IAccessScopes access, IIntegrationEvents events, TimeProvider clock)
    : ICommandHandler<SignStatementCommand, Result<StatementDetailDto>>
{
    public async ValueTask<Result<StatementDetailDto>> Handle(SignStatementCommand command, CancellationToken ct)
    {
        if (await statements.FirstOrDefaultAsync(new StatementSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } statement)
            return Result<StatementDetailDto>.NotFound("There is no such statement.");
        if (statement.Version != command.Version) return Result<StatementDetailDto>.Conflict(Stale.Message("The statement"));
        if (statement.IsSigned) return Result<StatementDetailDto>.Conflict("The statement is signed off already.");
        if (statement.ClosingBalance is not { } closing)
            return Result<StatementDetailDto>.Invalid(new ValidationError("closingBalance", "Enter the statement's closing balance before signing."));

        var shown = await views.BuildAsync(statement, ct);   // settles drafts posted since, and the check
        if (!shown.IsSuccess) return shown;
        if (shown.Value.Lines.Any(l => l.Status == "entry-drafted"))
            return Result<StatementDetailDto>.Conflict("A draft entry made from a line is not posted yet: post it or undo the line first.");
        var difference = shown.Value.Check?.Difference ?? 0m;
        if (difference != 0m && string.IsNullOrWhiteSpace(command.Note))
            return Result<StatementDetailDto>.Invalid(new ValidationError("note", $"The books and the bank differ by {difference:0.00}: say why it stands, or fix it first."));

        var now = clock.GetUtcNow();
        statement.Sign(access.UserId, now, difference, command.Note);
        StatementEvents.Publish(events, statement, difference, true, now, statement.SignedNote);
        await statements.UpdateAsync(statement, ct);
        return await views.BuildAsync(statement, ct);
    }
}

public sealed record ReopenStatementCommand(string Company, int Id, int Version, string? Reason) : ICommand<Result<StatementDetailDto>>;

public sealed class ReopenStatementHandler(IRepository<BankStatement> statements, StatementViews views, IAccessScopes access, IIntegrationEvents events, TimeProvider clock)
    : ICommandHandler<ReopenStatementCommand, Result<StatementDetailDto>>
{
    public async ValueTask<Result<StatementDetailDto>> Handle(ReopenStatementCommand command, CancellationToken ct)
    {
        if (await statements.FirstOrDefaultAsync(new StatementSpec(command.Company.ToUpperInvariant(), command.Id), ct) is not { } statement)
            return Result<StatementDetailDto>.NotFound("There is no such statement.");
        if (statement.Version != command.Version) return Result<StatementDetailDto>.Conflict(Stale.Message("The statement"));
        if (!statement.IsSigned) return Result<StatementDetailDto>.Conflict("The statement is not signed off.");
        if (string.IsNullOrWhiteSpace(command.Reason)) return Result<StatementDetailDto>.Invalid(new ValidationError("reason", "Say why the statement is reopened."));

        var now = clock.GetUtcNow();
        statement.Reopen(access.UserId, now, command.Reason);
        StatementEvents.Publish(events, statement, statement.SignedDifference ?? 0m, false, now, statement.ReopenedReason);
        await statements.UpdateAsync(statement, ct);
        return await views.BuildAsync(statement, ct);
    }
}

internal static class StatementEvents
{
    /// <summary>Before the save: the repository saves, and the outbox row is written by that save. The version is the statement's after the change, so a reader keeps the latest.</summary>
    public static void Publish(IIntegrationEvents events, BankStatement s, decimal difference, bool signed, DateTimeOffset at, string? reason) => events.Publish(
        FinanceEvents.BankReconciled,
        new BankReconciled(s.CompanyCode, s.BankAccountCode, s.Id, s.FromDate, s.ToDate, s.OpeningBalance, s.ClosingBalance ?? 0m, difference, signed,
            signed ? s.SignedBy : s.ReopenedBy, at, reason, s.Version),
        $"bank-reconciled:{s.CompanyCode}:{s.BankAccountCode}:{s.Id}");
}

/// <param name="Unmatched">Statement lines not matched to the ledger: at the bank, not in the books.</param>
/// <param name="Outstanding">Ledger lines of the bank account up to the statement's last day that no statement line holds: in the books, not at the bank.</param>
public sealed record StatementReportDto(
    string Company, string BankAccount, string FileName, DateOnly From, DateOnly To, decimal? OpeningBalance, decimal? ClosingBalance, int Lines, int Matched,
    BalanceCheckDto? Check, string? SignedBy, DateTimeOffset? SignedAt, decimal? SignedDifference, string? SignedNote,
    IReadOnlyList<ReportStatementLine> Unmatched, IReadOnlyList<BookLine> Outstanding);

public sealed record ReportStatementLine(DateOnly Date, string Description, string? Reference, decimal Amount);

public sealed record StatementReportQuery(string Company, int Id) : IQuery<Result<StatementReportDto>>;

/// <summary>The reconciliation statement: what the books and the bank hold, and the lines on each side that explain the difference.</summary>
public sealed class StatementReportHandler(IReadRepository<BankStatement> statements, IReadRepository<BankAccount> banks, IBookLines book, StatementViews views)
    : IQueryHandler<StatementReportQuery, Result<StatementReportDto>>
{
    public async ValueTask<Result<StatementReportDto>> Handle(StatementReportQuery query, CancellationToken ct)
    {
        var company = query.Company.ToUpperInvariant();
        if (await statements.FirstOrDefaultAsync(new StatementSpec(company, query.Id), ct) is not { } s) return Result<StatementReportDto>.NotFound("There is no such statement.");
        if (await banks.FirstOrDefaultAsync(new BankAccountSpec(company, s.BankAccountCode), ct) is not { } bank) return Result<StatementReportDto>.NotFound($"There is no bank account {s.BankAccountCode}.");

        var outstanding = (await book.UnmatchedAsync(company, bank.AccountCode, DateOnly.MinValue, s.ToDate, ct)).OrderBy(b => b.Date).ThenBy(b => b.LineId).ToList();
        var unmatched = s.Lines.Where(l => l.MatchedLineId is null).OrderBy(l => l.LineNumber).Select(l => new ReportStatementLine(l.Date, l.Description, l.Reference, l.Amount)).ToList();
        return new StatementReportDto(company, s.BankAccountCode, s.FileName, s.FromDate, s.ToDate, s.OpeningBalance, s.ClosingBalance, s.Lines.Count,
            s.Lines.Count(l => l.MatchedLineId is not null), await views.CheckAsync(s, bank, ct), s.SignedBy, s.SignedAt, s.SignedDifference, s.SignedNote, unmatched, outstanding);
    }
}
