using System.Text;
using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;
using ModularBlazor.Module.ERP.Finance.UseCases.Treasury;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Bank statements: import, suggested and confirmed matches, entries made from lines.</summary>
public sealed partial class TreasuryTests
{
    private const string Statement = "Date,Description,Reference,Debit,Credit\n2027-03-16,Transfer Nile Trading,R1,,50.00\n2027-03-17,Bank fee,,5.00,\n";

    private async Task<Result<ImportStatementResult>> ImportAsync(string tenant, string csv, bool preview = false, string bank = "CIB")
    {
        await using var context = database.For(tenant);
        return await new Books(context, "mona").ImportStatement.Handle(new ImportStatementCommand("HQ", bank, "march.csv", Encoding.UTF8.GetBytes(csv), preview), Ct);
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
