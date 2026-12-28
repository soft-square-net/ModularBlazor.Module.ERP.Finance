using System.Text;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.SharedKernel;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;
using ModularBlazor.Module.ERP.Finance.UseCases.Treasury;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Bank statements: import, suggested and confirmed matches, entries made from lines.</summary>
public sealed partial class TreasuryTests
{
    private const string Statement = "Date,Description,Reference,Debit,Credit\n2027-03-16,Transfer Nile Trading,R1,,50.00\n2027-03-17,Bank fee,,5.00,\n";

    private async Task<Result<ImportStatementResult>> ImportAsync(string tenant, string csv, bool preview = false, string bank = "CIB", decimal? opening = null, decimal? closing = null)
    {
        await using var context = database.For(tenant);
        return await new Books(context, "mona").ImportStatement.Handle(new ImportStatementCommand("HQ", bank, "march.csv", Encoding.UTF8.GetBytes(csv), preview, opening, closing), Ct);
    }

    private async Task<StatementDetailDto> OpenStatementAsync(string tenant, int id)
    {
        await using var context = database.For(tenant);
        var result = await new Books(context, "mona").GetStatement.Handle(new GetStatementQuery("HQ", id), Ct);
        result.IsSuccess.ShouldBeTrue(Why(result));
        return result.Value;
    }

    private async Task<Result<StatementDetailDto>> MatchAsync(string tenant, StatementDetailDto statement, int line, int bookLineId)
    {
        await using var context = database.For(tenant);
        return await new Books(context, "mona").MatchLine.Handle(new MatchLineCommand("HQ", statement.Summary.Id, line, statement.Summary.Version, bookLineId), Ct);
    }

    /// <summary>A receipt of 50 on 2027-03-15 for an invoice, so the bank ledger has a line to match.</summary>
    private async Task SeedBookAsync(string tenant)
    {
        await SeedAsync(tenant);
        var invoice = await InvoiceAsync(tenant);
        await SettleAsync(tenant, TreasuryKind.Receipt, 50m, parts: new AllocationLine(invoice.Id, 50m));
    }

    [Fact]
    public async Task AStatementIsImportedOnceAndItsLinesAreRead()
    {
        await SeedBookAsync("import");

        var preview = (await ImportAsync("import", Statement, preview: true)).Value;
        (preview.Lines, preview.Net, preview.Saved).ShouldBe((2, 45m, false));

        var saved = (await ImportAsync("import", Statement)).Value;
        saved.Saved.ShouldBeTrue();
        var statement = await OpenStatementAsync("import", saved.StatementId!.Value);
        statement.Lines.Select(l => (l.Amount, l.Reference, l.Status)).ShouldBe([(50m, "R1", "open"), (-5m, null, "open")]);

        (await ImportAsync("import", Statement)).Status.ShouldBe(ResultStatus.Conflict);
    }

    [Fact]
    public async Task SeveralLedgerLinesMatchOneStatementLineWhenTheyAddUpAndAreFreedTogether()
    {
        await SeedBookAsync("many");   // a receipt of 50
        var second = await InvoiceAsync("many", 30m);
        await SettleAsync("many", TreasuryKind.Receipt, 30m, parts: new AllocationLine(second.Id, 30m));
        var id = (await ImportAsync("many", "Date,Description,Amount\n2027-03-16,Deposit of two receipts,80\n2027-03-17,Other,10\n", opening: 0m, closing: 90m)).Value.StatementId!.Value;
        var statement = await OpenStatementAsync("many", id);
        var both = statement.Candidates.Select(c => c.LineId).ToList();
        both.Count.ShouldBe(2);
        statement.Lines[0].SuggestedLineId.ShouldBeNull();   // no single line makes 80

        await using var context = database.For("many");
        var books = new Books(context, "mona");
        (await books.MatchLine.Handle(new MatchLineCommand("HQ", id, 1, statement.Summary.Version, both[0]), Ct)).Status.ShouldBe(ResultStatus.Conflict);   // one alone is 50 or 30
        (await books.MatchLine.Handle(new MatchLineCommand("HQ", id, 1, statement.Summary.Version, both[0], [both[0]]), Ct)).Status.ShouldBe(ResultStatus.Conflict);   // twice

        var matched = await books.MatchLine.Handle(new MatchLineCommand("HQ", id, 1, statement.Summary.Version, both[0], [both[1]]), Ct);
        matched.IsSuccess.ShouldBeTrue(Why(matched));
        matched.Value.Lines[0].Matches!.Select(m => m.LineId).ShouldBe(both);
        (matched.Value.Lines[0].Status, matched.Value.Candidates.Count, matched.Value.UnmatchedBook).ShouldBe(("matched", 0, 0m));

        // Another statement cannot take either of them again.
        var other = (await ImportAsync("many", "Date,Description,Amount\n2027-03-16,again,30\n")).Value.StatementId!.Value;
        (await books.MatchLine.Handle(new MatchLineCommand("HQ", other, 1, 1, both[1]), Ct)).Status.ShouldBe(ResultStatus.Conflict);

        var undone = await books.UnmatchLine.Handle(new UnmatchLineCommand("HQ", id, 1, matched.Value.Summary.Version), Ct);
        undone.Value.Candidates.Select(c => c.LineId).Order().ShouldBe(both.Order());
        undone.Value.Lines[0].Matches.ShouldBeEmpty();
    }

    [Fact]
    public async Task MatchAllSuggestedMatchesOnlyTheProposedPairs()
    {
        await SeedBookAsync("all");
        var id = (await ImportAsync("all", "Date,Description,Amount\n2027-03-16,Transfer,50\n2027-03-17,Unknown,12\n")).Value.StatementId!.Value;
        var statement = await OpenStatementAsync("all", id);
        await using var context = database.For("all");

        var done = await new Books(context, "mona").MatchSuggested.Handle(new MatchSuggestedCommand("HQ", id, statement.Summary.Version), Ct);

        done.IsSuccess.ShouldBeTrue(Why(done));
        done.Value.Lines.Select(l => l.Status).ShouldBe(["matched", "open"]);
        (await new Books(context, "mona").MatchSuggested.Handle(new MatchSuggestedCommand("HQ", id, 99), Ct)).Status.ShouldBe(ResultStatus.Conflict);   // stale
    }

    [Fact]
    public async Task BankRulesDraftEntriesForTheLinesTheyFitAndLeaveTheRestAlone()
    {
        await SeedBookAsync("rules");
        var id = (await ImportAsync("rules", "Date,Description,Amount\n2027-03-16,Transfer,50\n2027-03-17,Monthly BANK FEE,-5\n2027-03-18,Card charge,-3\n2027-03-19,Interest credit,2\n2027-03-20,Mystery,-9\n")).Value.StatementId!.Value;
        await using (var context = database.For("rules"))
        {
            var books = new Books(context, "mona");
            (await books.SaveRule.Handle(new SaveBankRuleCommand("HQ", null, 0, "CIB", "bank fee", RuleDirection.Out, "5101", "Bank fees"), Ct)).IsSuccess.ShouldBeTrue();
            (await books.SaveRule.Handle(new SaveBankRuleCommand("HQ", null, 0, "CIB", "interest", RuleDirection.In, "5101", null), Ct)).IsSuccess.ShouldBeTrue();
            (await books.SaveRule.Handle(new SaveBankRuleCommand("HQ", null, 0, "CIB", "charge", RuleDirection.Any, "5101", null), Ct)).IsSuccess.ShouldBeTrue();
            (await books.SaveRule.Handle(new SaveBankRuleCommand("HQ", null, 0, "CIB", "x", RuleDirection.Any, "1201", null), Ct)).Status.ShouldBe(ResultStatus.Invalid);   // a control account
            (await books.SaveRule.Handle(new SaveBankRuleCommand("HQ", null, 0, "CIB", "", RuleDirection.Any, "5101", null), Ct).AsTask().ContinueWith(t => t.Exception is not null)).ShouldBeTrue();   // no text
        }

        var statement = await OpenStatementAsync("rules", id);
        await using var applyContext = database.For("rules");
        var applied = await new Books(applyContext, "mona").ApplyRules.Handle(new ApplyRulesCommand("HQ", id, statement.Summary.Version), Ct);

        applied.IsSuccess.ShouldBeTrue(Why(applied));
        applied.Value.Lines.Select(l => l.Status).ShouldBe(["open", "entry-drafted", "entry-drafted", "entry-drafted", "open"]);   // the transfer has a suggestion; the mystery fits no rule
        (await applyContext.JournalEntries.Include(e => e.Lines).Where(e => e.Status == EntryStatus.Draft).ToListAsync(Ct)).Select(e => e.Description).Order().ShouldBe(["Bank fees", "Card charge", "Interest credit"]);

        // Run again: nothing new.
        var again = await new Books(applyContext, "mona").ApplyRules.Handle(new ApplyRulesCommand("HQ", id, applied.Value.Summary.Version), Ct);
        again.Value.Lines.Count(l => l.Status == "entry-drafted").ShouldBe(3);
        (await applyContext.JournalEntries.CountAsync(e => e.Status == EntryStatus.Draft, Ct)).ShouldBe(3);
    }

    [Fact]
    public async Task ASignedStatementIsLockedUntilReopenedWithAReasonAndEachStepIsAnnounced()
    {
        await SeedBookAsync("sign");
        var id = (await ImportAsync("sign", "Date,Description,Amount\n2027-03-16,Transfer,50\n", opening: 0m, closing: 50m)).Value.StatementId!.Value;
        var statement = await OpenStatementAsync("sign", id);
        await using var context = database.For("sign");
        var books = new Books(context, "mona");

        (await books.SignStatement.Handle(new SignStatementCommand("HQ", id, 99, null), Ct)).Status.ShouldBe(ResultStatus.Conflict);   // stale
        var signed = await books.SignStatement.Handle(new SignStatementCommand("HQ", id, statement.Summary.Version, null), Ct);
        signed.IsSuccess.ShouldBeTrue(Why(signed));
        (signed.Value.Summary.SignedBy, signed.Value.Summary.SignedDifference).ShouldBe(("mona", 0m));
        books.Published.Select(e => e.Type).ShouldBe(["erp-finance.bank-reconciled.v1"]);
        var announced = (BankReconciled)books.Published[0].Data;
        (announced.Signed, announced.ClosingBalance, announced.Difference, announced.StatementId).ShouldBe((true, 50m, 0m, id));

        // Locked: no match, undo, balances or delete; and it cannot be signed twice.
        var version = signed.Value.Summary.Version;
        (await Should.ThrowAsync<DomainException>(async () => await books.MatchLine.Handle(new MatchLineCommand("HQ", id, 1, version, signed.Value.Candidates[0].LineId), Ct))).Message.ShouldContain("signed");
        (await Should.ThrowAsync<DomainException>(async () => await books.SetBalances.Handle(new SetBalancesCommand("HQ", id, version, 0m, 50m), Ct))).Message.ShouldContain("signed");
        (await books.DeleteStatement.Handle(new DeleteStatementCommand("HQ", id, version), Ct)).Status.ShouldBe(ResultStatus.Conflict);
        (await books.SignStatement.Handle(new SignStatementCommand("HQ", id, version, null), Ct)).Status.ShouldBe(ResultStatus.Conflict);

        // Reopening needs a reason.
        (await books.ReopenStatement.Handle(new ReopenStatementCommand("HQ", id, version, "  "), Ct)).Status.ShouldBe(ResultStatus.Invalid);
        var reopened = await books.ReopenStatement.Handle(new ReopenStatementCommand("HQ", id, version, "Bank corrected the file"), Ct);
        reopened.IsSuccess.ShouldBeTrue(Why(reopened));
        (reopened.Value.Summary.SignedBy, reopened.Value.Summary.ReopenedReason).ShouldBe((null, "Bank corrected the file"));
        ((BankReconciled)books.Published[1].Data).Signed.ShouldBeFalse();
        (await books.MatchLine.Handle(new MatchLineCommand("HQ", id, 1, reopened.Value.Summary.Version, reopened.Value.Candidates[0].LineId), Ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ADifferenceCanOnlyBeSignedWithAReasonAndADraftStillWaitingBlocksSigning()
    {
        await SeedBookAsync("diff");
        var id = (await ImportAsync("diff", "Date,Description,Amount\n2027-03-16,Transfer,50\n2027-03-17,Bank fee,-5\n", opening: 1000m, closing: 1045m)).Value.StatementId!.Value;
        var statement = await OpenStatementAsync("diff", id);
        await using var context = database.For("diff");
        var books = new Books(context, "mona");

        (await books.SignStatement.Handle(new SignStatementCommand("HQ", id, statement.Summary.Version, null), Ct)).Status.ShouldBe(ResultStatus.Invalid);   // 1000 unexplained
        var withDraft = await books.EntryFromLine.Handle(new EntryFromLineCommand("HQ", id, 2, statement.Summary.Version, "5101", null), Ct);
        (await books.SignStatement.Handle(new SignStatementCommand("HQ", id, withDraft.Value.Summary.Version, "Opening balance not booked yet"), Ct)).Status.ShouldBe(ResultStatus.Conflict);   // a draft waits

        var undone = await books.UnmatchLine.Handle(new UnmatchLineCommand("HQ", id, 2, withDraft.Value.Summary.Version), Ct);
        var signed = await books.SignStatement.Handle(new SignStatementCommand("HQ", id, undone.Value.Summary.Version, "Opening balance not booked yet"), Ct);

        signed.IsSuccess.ShouldBeTrue(Why(signed));
        (signed.Value.Summary.SignedDifference, signed.Value.Summary.SignedNote).ShouldBe((-1000m, "Opening balance not booked yet"));
        (await books.SignStatement.Handle(new SignStatementCommand("HQ", 9999, 0, null), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task TheReconciliationReportListsWhatIsOnlyOnOneSideAndExportsToExcel()
    {
        await SeedBookAsync("report");
        var id = (await ImportAsync("report", "Date,Description,Amount\n2027-03-17,Bank fee,-5\n", opening: 0m, closing: -5m)).Value.StatementId!.Value;
        await using var context = database.For("report");
        var books = new Books(context, "mona");

        var report = await books.StatementReport.Handle(new StatementReportQuery("HQ", id), Ct);

        report.IsSuccess.ShouldBeTrue(Why(report));
        report.Value.Unmatched.Select(l => l.Amount).ShouldBe([-5m]);
        report.Value.Outstanding.Select(l => l.Amount).ShouldBe([50m]);
        report.Value.Check!.Difference.ShouldBe(0m);
        ReportExports.Reconciliation(report.Value, arabic: true).Content.Length.ShouldBeGreaterThan(500);
        (await books.StatementReport.Handle(new StatementReportQuery("HQ", 9999), Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task ABalanceCheckComparesTheBooksWithTheBankAndNamesWhatIsLeftOver()
    {
        await SeedBookAsync("balance");
        (await ImportAsync("balance", Statement, opening: 0m, closing: 99m)).Status.ShouldBe(ResultStatus.Invalid);   // 0 + 45 is not 99
        (await OpenStatementAsync("balance", (await ImportAsync("balance", Statement)).Value.StatementId!.Value)).Check.ShouldBeNull();   // no balance, no check

        // The bank said 1000 before these lines; the books know nothing of it, so 1000 stays unexplained.
        var id = (await ImportAsync("balance", "Date,Description,Amount\n2027-03-16,Transfer,50\n2027-03-17,Fee,-5\n", opening: 1000m, closing: 1045m)).Value.StatementId!.Value;
        var statement = await OpenStatementAsync("balance", id);
        var check = statement.Check!;
        (check.Date, check.BookBalance, check.StatementBalance, check.UnmatchedBook, check.UnmatchedStatement, check.Difference, check.Reconciled)
            .ShouldBe((new DateOnly(2027, 3, 17), 50m, 1045m, 50m, 45m, -1000m, false));
        (statement.Summary.OpeningBalance, statement.Summary.ClosingBalance).ShouldBe((1000m, 1045m));

        // Corrected to what the books agree with, and it stays reconciled as lines are matched.
        await using var context = database.For("balance");
        var fixedUp = await new Books(context, "mona").SetBalances.Handle(new SetBalancesCommand("HQ", id, statement.Summary.Version, 0m, 45m), Ct);
        fixedUp.IsSuccess.ShouldBeTrue(Why(fixedUp));
        fixedUp.Value.Check!.Reconciled.ShouldBeTrue();
        var matched = await new Books(context, "mona").MatchLine.Handle(new MatchLineCommand("HQ", id, 1, fixedUp.Value.Summary.Version, fixedUp.Value.Lines[0].SuggestedLineId!.Value), Ct);
        (matched.Value.Check!.UnmatchedBook, matched.Value.Check.UnmatchedStatement, matched.Value.Check.Difference, matched.Value.Check.Reconciled).ShouldBe((0m, -5m, 0m, true));
        (await Should.ThrowAsync<DomainException>(async () => await new Books(context, "mona").SetBalances.Handle(new SetBalancesCommand("HQ", id, matched.Value.Summary.Version, 0m, 46m), Ct))).Message.ShouldContain("45.00");
    }

    [Fact]
    public async Task ABadFileIsReportedRowByRowAndNothingIsSaved()
    {
        await SeedBookAsync("bad");

        var result = (await ImportAsync("bad", "Date,Description,Debit,Credit\nnot a date,x,,5\n2027-03-17,y,3,4\n")).Value;

        result.Saved.ShouldBeFalse();
        result.Problems.Select(p => p.Row).ShouldBe([2, 3]);
        (await ImportAsync("bad", "Description,Amount\nx,5\n")).Value.Problems.Single().Message.ShouldContain("Date");
        (await ImportAsync("bad", Statement, bank: "NOPE")).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task ALineIsSuggestedByAmountAndDateAndMatchedOnlyWhenConfirmed()
    {
        await SeedBookAsync("match");
        var id = (await ImportAsync("match", Statement)).Value.StatementId!.Value;

        var statement = await OpenStatementAsync("match", id);

        var suggestion = statement.Lines[0].SuggestedLineId!.Value;
        statement.Candidates.Single().LineId.ShouldBe(suggestion); // the receipt's bank line is the only free one
        statement.Lines[1].SuggestedLineId.ShouldBeNull();
        statement.Lines[0].Status.ShouldBe("open");

        (await MatchAsync("match", statement, 2, suggestion)).Status.ShouldBe(ResultStatus.Conflict); // the amounts differ

        var matched = await MatchAsync("match", statement, 1, suggestion);
        matched.IsSuccess.ShouldBeTrue(Why(matched));
        matched.Value.Lines[0].Match!.Number.ShouldStartWith("JV-");
        matched.Value.Candidates.ShouldBeEmpty();
        (matched.Value.Summary.Matched, matched.Value.UnmatchedStatement, matched.Value.UnmatchedBook).ShouldBe((1, -5m, 0m));

        // The same ledger line cannot be matched twice.
        var other = (await ImportAsync("match", "Date,Description,Amount\n2027-03-16,again,50\n")).Value.StatementId!.Value;
        (await MatchAsync("match", await OpenStatementAsync("match", other), 1, suggestion)).Status.ShouldBe(ResultStatus.Conflict);

        // Undone, it is free again.
        await using var context = database.For("match");
        var undone = await new Books(context, "mona").UnmatchLine.Handle(new UnmatchLineCommand("HQ", id, 1, matched.Value.Summary.Version), Ct);
        undone.Value.Candidates.Single().LineId.ShouldBe(suggestion);
    }

    [Fact]
    public async Task AFeeBecomesADraftEntryThatMatchesOncePosted()
    {
        await SeedBookAsync("fee");
        var id = (await ImportAsync("fee", Statement)).Value.StatementId!.Value;
        var statement = await OpenStatementAsync("fee", id);

        await using (var context = database.For("fee"))
        {
            var created = await new Books(context, "mona").EntryFromLine.Handle(new EntryFromLineCommand("HQ", id, 2, statement.Summary.Version, "5101", null), Ct);
            created.IsSuccess.ShouldBeTrue(Why(created));
            created.Value.Lines[1].Status.ShouldBe("entry-drafted");
        }

        await using (var context = database.For("fee"))
        {
            var entry = await context.JournalEntries.Include(e => e.Lines).SingleAsync(e => e.Description == "Bank fee", Ct);
            entry.Date.ShouldBe(new DateOnly(2027, 3, 17));
            (entry.Lines.Single(l => l.AccountCode == "1101").Credit, entry.Lines.Single(l => l.AccountCode == "5101").Debit).ShouldBe((5m, 5m));
            entry.Post("JV-2027-000077", "sara", DateTimeOffset.UnixEpoch);
            await context.SaveChangesAsync(Ct);
        }

        var after = await OpenStatementAsync("fee", id);
        (after.Lines[1].Status, after.Lines[1].Match!.Number).ShouldBe(("matched", "JV-2027-000077"));
    }

    [Fact]
    public async Task AnEntryNeedsAnAccountThatTakesEntries()
    {
        await SeedBookAsync("account");
        var id = (await ImportAsync("account", Statement)).Value.StatementId!.Value;
        var statement = await OpenStatementAsync("account", id);
        await using var context = database.For("account");

        (await new Books(context, "mona").EntryFromLine.Handle(new EntryFromLineCommand("HQ", id, 2, statement.Summary.Version, "1201", null), Ct)).IsSuccess.ShouldBeFalse(); // control
        (await new Books(context, "mona").EntryFromLine.Handle(new EntryFromLineCommand("HQ", id, 2, statement.Summary.Version, "1101", null), Ct)).IsSuccess.ShouldBeFalse(); // the bank itself
        (await new Books(context, "mona").EntryFromLine.Handle(new EntryFromLineCommand("HQ", id, 2, statement.Summary.Version, "9999", null), Ct)).IsSuccess.ShouldBeFalse();
    }
}
