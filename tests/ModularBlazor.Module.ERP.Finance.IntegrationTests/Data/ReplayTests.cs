using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Replay;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>
/// Replay with the platform's real outbox: what is posted is sent again, drafts are not, one company's documents never ride with another's, and every page is saved
/// (a handler that publishes and does not save leaves the outbox empty, which the recording fakes of other tests cannot show).
/// </summary>
public sealed class ReplayTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Day = new(2027, 3, 15);
    private static readonly PartySnapshot Customer = new("C001", "Acme", "أكمي", "123-456-789");
    private static readonly Dictionary<string, decimal> Rates = new() { ["VAT14"] = 14m };

    private sealed class NoCompanies : ICompanyLookup
    {
        public Task<CompanyInfo?> FindAsync(string code, CancellationToken ct) => Task.FromResult<CompanyInfo?>(null);
    }

    private static IntegrationEvents<FinanceDbContext> RealEvents(FinanceDbContext context) =>
        new(context, new IntegrationEventContext(), new IntegrationEventsSettings<FinanceDbContext>(new IntegrationEventsOptions { Source = "erp-finance" }));

    private static ReplayHandler HandlerFor(FinanceDbContext context) =>
        new(new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoCompanies()),
            new EfRepository<Account>(context), new EfRepository<BankAccount>(context), new EfRepository<SalesDocument>(context), new EfRepository<PurchaseDocument>(context),
            new EfRepository<TreasuryDocument>(context), new EfRepository<JournalEntry>(context), new EfRepository<BankStatement>(context), new EfRepository<BankAccount>(context), RealEvents(context));

    private static SalesDocument Invoice(string company, string number, bool post)
    {
        var d = SalesDocument.Create(SalesKind.Invoice, company, "EGP", Customer, Day, Day.AddDays(30), "NET30", null, null, null, null,
            [new SalesLineInput("Consulting", 2, 500m, 10m, "VAT14", "4101")], Rates, "mona");
        if (!post) return d;
        d.Approve("sara", DateTimeOffset.UnixEpoch);
        d.Post(number, "JV-" + number, "sara", DateTimeOffset.UnixEpoch);
        return d;
    }

    private static PurchaseDocument Bill(string number, bool post)
    {
        var d = PurchaseDocument.Create(PurchaseKind.Bill, "HQ", "EGP", new PartySnapshot("S001", "Paper Co", "شركة الورق", "987-654-321"), "SUP-" + number, Day, Day.AddDays(30),
            null, null, null, null, null, [new PurchaseLineInput("Paper", 3, 33.335m, null, "VAT14", "5101", ProjectCode: "web-1")], Rates, "mona");
        if (!post) return d;
        d.Approve("sara", DateTimeOffset.UnixEpoch);
        d.Post(number, "JV-" + number, "sara", DateTimeOffset.UnixEpoch);
        return d;
    }

    private static TreasuryDocument Receipt(string number, bool post)
    {
        var d = TreasuryDocument.Create(TreasuryKind.Receipt, "HQ", "EGP", Customer, "CIB", Day, 500m, new WithholdingInput("WHT5", 5m, 100m), [new AllocationInput(5, "INV-1", 120m)], null, null, "mona");
        if (!post) return d;
        d.Approve("sara", DateTimeOffset.UnixEpoch);
        d.Post(number, "JV-" + number, "sara", DateTimeOffset.UnixEpoch);
        return d;
    }

    private static JournalEntry Entry(string company, string? number)
    {
        var e = JournalEntry.Create(company, "EGP", Day, "Sale", [new LineInput("1101", "", 100m, null), new LineInput("4101", "", null, 100m)], "mona");
        if (number is not null) e.Post(number, "sara", DateTimeOffset.UnixEpoch);
        return e;
    }

    /// <summary>The class shares one database, so a test reads only the rows of its own tenant.</summary>
    private static async Task<List<OutboxMessage>> WrittenAsync(FinanceDbContext context, string tenant, CancellationToken ct)
    {
        context.ChangeTracker.Clear(); // what the handler saved, and nothing more
        return await context.Set<OutboxMessage>().Where(m => m.TenantId == tenant).ToListAsync(ct);
    }

    private static T Data<T>(OutboxMessage m) => JsonSerializer.Deserialize<IntegrationEnvelope>(m.Envelope, IntegrationEnvelope.JsonOptions)!.DataAs<T>();

    private static async Task SeedAsync(FinanceDbContext context)
    {
        context.Add(CompanyCopy.Create("HQ", "Nile Press", "دار النيل", "EGP", true, 1));
        context.Add(CompanyCopy.Create("BR", "Branch", "فرع", "EGP", true, 1));
        context.Add(Account.Create("HQ", "5110", "Travel", null, AccountType.Expense, false));
        context.Add(Account.Create("HQ", "1101", "Cash", null, AccountType.Asset, false));
        context.Add(Account.Create("BR", "5110", "Travel", null, AccountType.Expense, false)); // another company's
        context.Add(BankAccount.Create("HQ", "CIB", "CIB", null, BankAccountKind.Bank, "1102", null));
        context.Add(BankAccount.Create("BR", "NBE", "NBE", null, BankAccountKind.Bank, "1102", null));
        context.Add(Invoice("HQ", "INV-2027-000001", post: true));
        context.Add(Invoice("HQ", "INV-2027-000002", post: false)); // a draft
        context.Add(Invoice("BR", "INV-2027-000001", post: true)); // another company's
        context.Add(Bill("BILL-2027-000001", post: true));
        context.Add(Bill("BILL-2027-000002", post: false));
        context.Add(Receipt("RCV-2027-000001", post: true));
        context.Add(Receipt("RCV-2027-000002", post: false));
        context.Add(Entry("HQ", "JV-2027-000001"));
        context.Add(Entry("HQ", null)); // a draft
        context.Add(Entry("BR", "JV-2027-000001"));
        await context.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task NamingNothingSendsWhatIsPostedForOneCompanyAndNoInvoices()
    {
        await using var context = database.For("replay-default");
        await SeedAsync(context);

        var result = (await HandlerFor(context).Handle(new ReplayCommand("hq", null), Ct)).Value;

        result.Company.ShouldBe("HQ");
        result.Sent.Select(s => (s.Event, s.Sent)).ShouldBe(
            [(ReplayKinds.Accounts, 2), (ReplayKinds.BankAccounts, 1), (ReplayKinds.Purchases, 1), (ReplayKinds.Treasury, 1), (ReplayKinds.Journal, 1), (ReplayKinds.Tax, 2), (ReplayKinds.Reconciliations, 0)]);
        result.NotSent.ShouldBe([ReplayKinds.Sales]);

        var written = await WrittenAsync(context, "replay-default", Ct);
        written.Count(m => m.Type == FinanceEvents.AccountChanged).ShouldBe(2);
        written.Count(m => m.Type == FinanceEvents.BankAccountChanged).ShouldBe(1);
        written.Count(m => m.Type == FinanceEvents.PurchasePosted).ShouldBe(1);
        written.Count(m => m.Type == FinanceEvents.TreasuryPosted).ShouldBe(1);
        written.Count(m => m.Type == FinanceEvents.JournalPosted).ShouldBe(1);
        written.Count(m => m.Type == FinanceEvents.SalesPosted).ShouldBe(0);
        written.Count(m => m.Type == FinanceEvents.TaxPosted).ShouldBe(2);

        Data<BankAccountChanged>(written.Single(m => m.Type == FinanceEvents.BankAccountChanged)).Code.ShouldBe("CIB");
        var bill = Data<PurchasePosted>(written.Single(m => m.Type == FinanceEvents.PurchasePosted));
        bill.Number.ShouldBe("BILL-2027-000001");
        bill.Projects.ShouldBe([new PurchasePostedProject("WEB-1", 100.01m)]);
        Data<TreasuryPosted>(written.Single(m => m.Type == FinanceEvents.TreasuryPosted)).Number.ShouldBe("RCV-2027-000001");
        Data<JournalPosted>(written.Single(m => m.Type == FinanceEvents.JournalPosted)).CompanyCode.ShouldBe("HQ");

        var tax = written.Where(m => m.Type == FinanceEvents.TaxPosted).Select(Data<TaxPosted>).OrderBy(t => t.Kind).ToList();
        var taxBill = tax[0];
        (taxBill.Kind, taxBill.Number, taxBill.PartyTaxNumber, taxBill.Replayed, taxBill.Withholding).ShouldBe(("bill", "BILL-2027-000001", "987-654-321", true, null));
        taxBill.Lines.ShouldBe([new TaxPostedLine(1, "VAT14", 14m, 100.01m, 14.00m)]);
        var taxReceipt = tax[1];
        (taxReceipt.Kind, taxReceipt.Number, taxReceipt.Lines.Count).ShouldBe(("receipt", "RCV-2027-000001", 0));
        taxReceipt.Withholding.ShouldBe(new TaxPostedWithholding("WHT5", 5m, 100m, 5m));
    }

    [Fact]
    public async Task SignedAndReopenedStatementsAreSentAgainAsTheirLatestState()
    {
        await using var context = database.For("replay-recon");
        await SeedAsync(context);
        BankStatement Make(string hash, string company = "HQ") => BankStatement.Create(company, "CIB", hash + ".csv", hash, [new StatementLineInput(Day, "x", null, 5m)], "mona", DateTimeOffset.UnixEpoch, 0m, 5m);
        var signed = Make("a"); signed.Sign("mona", DateTimeOffset.UnixEpoch.AddDays(1), 0m, null);
        var reopened = Make("b"); reopened.Sign("mona", DateTimeOffset.UnixEpoch, 2m, "late fee"); reopened.Reopen("sara", DateTimeOffset.UnixEpoch.AddDays(2), "wrong file");
        context.AddRange(signed, reopened, Make("c"), Make("d", "BR"));   // an untouched one and another company's are not sent
        context.Add(BankAccount.Create("BR", "CIB", "CIB", null, BankAccountKind.Bank, "1103", null));
        await context.SaveChangesAsync(Ct);

        var result = (await HandlerFor(context).Handle(new ReplayCommand("HQ", ["bank-reconciled"]), Ct)).Value;

        result.Sent.ShouldBe([new ReplayCount(ReplayKinds.Reconciliations, 2)]);
        var sent = (await WrittenAsync(context, "replay-recon", Ct)).Select(Data<BankReconciled>).OrderBy(e => e.StatementId).ToList();
        sent.Select(e => (e.Signed, e.By, e.Reason)).ShouldBe([(true, "mona", null), (false, "sara", "wrong file")]);
        sent.All(e => e.CompanyCode == "HQ" && e.ClosingBalance == 5m).ShouldBeTrue();
    }

    [Fact]
    public async Task InvoicesAreSentOnlyWhenNamedAndSayTheyAreReplayed()
    {
        await using var context = database.For("replay-sales");
        await SeedAsync(context);

        var result = (await HandlerFor(context).Handle(new ReplayCommand("HQ", ["sales-posted"]), Ct)).Value;

        result.Sent.ShouldBe([new ReplayCount(ReplayKinds.Sales, 1)]);
        var written = await WrittenAsync(context, "replay-sales", Ct);
        written.Count.ShouldBe(1);
        var sent = Data<SalesPosted>(written.Single());
        (sent.CompanyCode, sent.Number, sent.EntryNumber, sent.Kind, sent.Replayed).ShouldBe(("HQ", "INV-2027-000001", "JV-INV-2027-000001", "invoice", true));
        sent.Lines!.Count.ShouldBe(1);
        (sent.Net, sent.Tax, sent.Gross).ShouldBe((900m, 126m, 1026m));
        sent.PartyNameEn.ShouldBe("Acme");
        written.Single().Envelope.ShouldContain("sales:HQ:INV-2027-000001"); // the subject of the event posting sends
    }

    [Fact]
    public async Task AReplayedEventIsTheEventPostingSendsExceptForItsFlag()
    {
        await using var context = database.For("replay-same");
        var invoice = Invoice("HQ", "INV-2027-000009", post: true);
        context.Add(CompanyCopy.Create("HQ", "Nile Press", "دار النيل", "EGP", true, 1));
        context.Add(invoice);
        await context.SaveChangesAsync(Ct);
        context.ChangeTracker.Clear();
        UseCases.PostedEvents.Sales(RealEvents(context), invoice); // the call the post handler makes
        await context.SaveChangesAsync(Ct); // what posting wrote
        await HandlerFor(context).Handle(new ReplayCommand("HQ", ["sales-posted"]), Ct);

        var written = await WrittenAsync(context, "replay-same", Ct);
        written.Count.ShouldBe(2);
        var posted = Data<SalesPosted>(written.Single(m => !m.Envelope.Contains("\"replayed\":true")));
        var replayed = Data<SalesPosted>(written.Single(m => m.Envelope.Contains("\"replayed\":true")));
        replayed.Replayed.ShouldBe(true);
        posted.Replayed.ShouldBeNull();
        replayed.Lines.ShouldBe(posted.Lines); // the lines are lists: a record compares them by reference, so compare them by value
        (replayed with { Lines = null, Replayed = null }).ShouldBe(posted with { Lines = null });
    }

    [Fact]
    public async Task EveryPageIsSaved()
    {
        await using var context = database.For("replay-pages");
        context.Add(CompanyCopy.Create("HQ", "Nile Press", "دار النيل", "EGP", true, 1));
        var total = ReplayHandler.PageSize * 2 + 5;
        for (var i = 1; i <= total; i++) context.Add(Entry("HQ", $"JV-2027-{i:000000}"));
        await context.SaveChangesAsync(Ct);

        var result = (await HandlerFor(context).Handle(new ReplayCommand("HQ", ["journal-posted"]), Ct)).Value;

        result.Sent.ShouldBe([new ReplayCount(ReplayKinds.Journal, total)]);
        var numbers = (await WrittenAsync(context, "replay-pages", Ct)).Select(m => Data<JournalPosted>(m).Number).ToList();
        numbers.Count.ShouldBe(total);
        numbers.Distinct().Count().ShouldBe(total); // no entry missed or sent twice by the paging
    }

    [Fact]
    public async Task ACompanyWithNothingPostedSendsNothingAndAnUnknownEventOrCompanyIsRefused()
    {
        await using var context = database.For("replay-empty");
        context.Add(CompanyCopy.Create("HQ", "Nile Press", "دار النيل", "EGP", true, 1));
        await context.SaveChangesAsync(Ct);
        var handler = HandlerFor(context);

        var empty = (await handler.Handle(new ReplayCommand("HQ", ReplayKinds.All), Ct)).Value;
        empty.Sent.ShouldAllBe(s => s.Sent == 0);
        (await WrittenAsync(context, "replay-empty", Ct)).ShouldBeEmpty();

        (await handler.Handle(new ReplayCommand("HQ", ["order-billed"]), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.Invalid);
        (await handler.Handle(new ReplayCommand("NOPE", null), Ct)).Status.ShouldBe(Ardalis.Result.ResultStatus.NotFound);
    }
}
