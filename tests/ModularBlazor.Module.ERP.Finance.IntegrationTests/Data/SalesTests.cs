using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Customer invoices and credit notes as the handlers run them, on PostgreSQL. Each test uses a tenant of its own.</summary>
public sealed class SalesTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Day = new(2027, 3, 15);

    private async Task SeedAsync(string tenant, bool withTaxRule = true, bool receivablesControl = true)
    {
        await using var context = database.For(tenant);
        context.Add(CompanyCopy.Create("HQ", "HQ", "HQ", "EGP", true, 1));
        var receivables = Account.Create("HQ", "1201", "Receivables", null, AccountType.Asset, false);
        if (receivablesControl) receivables.Update("Receivables", null, false, true, null, AccountControl.Receivables);
        context.Add(receivables);
        context.Add(Account.Create("HQ", "1101", "Cash", null, AccountType.Asset, false));
        context.Add(Account.Create("HQ", "2301", "Output VAT", null, AccountType.Liability, false));
        context.Add(Account.Create("HQ", "4101", "Services", null, AccountType.Revenue, false));
        context.Add(PostingRule.Create("HQ", "sales-invoice", "receivable", EntrySide.Debit, "1201"));
        if (withTaxRule) context.Add(PostingRule.Create("HQ", "sales-invoice", "tax-vat14", EntrySide.Credit, "2301"));
        context.Add(FiscalYear.Create("HQ", "2027", new DateOnly(2027, 1, 1), 12));
        await context.SaveChangesAsync(Ct);
    }

    private sealed class Books(FinanceDbContext context)
    {
        public readonly Caller Access = new();
        private readonly NoEvents _events = new();

        public Poster Poster => new(new EfRepository<Account>(context), new PostingPeriods(context), new DocumentNumbers(context), Access,
            _events, TimeProvider.System);

        public SalesBooking Booking => new(new EfRepository<PostingRule>(context), new EfRepository<Account>(context), new EfRepository<SalesDocument>(context));

        public SalesInputs Inputs => new(new Masters(), new Masters(), new Masters(), new EfRepository<Account>(context));

        public CreateSalesHandler Create => new(new EfRepository<SalesDocument>(context),
            new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoCompanies()), Inputs, Access);

        public ApproveSalesHandler Approve => new(new EfRepository<SalesDocument>(context), Booking, Access, TimeProvider.System);

        public PostSalesHandler Post => new(new EfRepository<SalesDocument>(context), new EfRepository<JournalEntry>(context), Booking, Poster,
            new DocumentNumbers(context), new Transactions(context), _events, Access, TimeProvider.System);

        public PostEntryHandler PostEntry => new(new EfRepository<JournalEntry>(context), Poster, new Transactions(context), new EfRepository<FiscalYear>(context));

        public ReverseEntryHandler ReverseEntry => new(new EfRepository<JournalEntry>(context), Poster, new Transactions(context), Access);
    }

    private static SalesLineInput Service(decimal quantity, decimal price, string? tax = "VAT14") => new("Consulting", quantity, price, null, tax, "4101");

    private async Task<Result<SalesDto>> DraftAsync(string tenant, SalesKind kind = SalesKind.Invoice, int? original = null, params SalesLineInput[] lines)
    {
        await using var context = database.For(tenant);
        return await new Books(context).Create.Handle(new CreateSalesCommand("HQ", kind, "C001", Day, null, null, "PO-7", null, original,
            lines.Length == 0 ? [Service(1, 100m)] : lines), Ct);
    }

    private async Task<Result<SalesDto>> ApproveAsync(string tenant, SalesDto draft)
    {
        await using var context = database.For(tenant);
        return await new Books(context).Approve.Handle(new ApproveSalesCommand("HQ", draft.Id, draft.Version), Ct);
    }

    private async Task<Result<SalesDto>> PostAsync(string tenant, SalesDto approved)
    {
        await using var context = database.For(tenant);
        return await new Books(context).Post.Handle(new PostSalesCommand("HQ", approved.Id, approved.Version), Ct);
    }

    private async Task<SalesDto> IssueAsync(string tenant, SalesKind kind = SalesKind.Invoice, int? original = null, params SalesLineInput[] lines)
    {
        var draft = await DraftAsync(tenant, kind, original, lines);
        draft.IsSuccess.ShouldBeTrue(Why(draft));
        var approved = await ApproveAsync(tenant, draft.Value);
        approved.IsSuccess.ShouldBeTrue(Why(approved));
        var posted = await PostAsync(tenant, approved.Value);
        posted.IsSuccess.ShouldBeTrue(Why(posted));
        return posted.Value;
    }

    private async Task<JournalEntry> EntryAsync(string tenant, string number)
    {
        await using var context = database.For(tenant);
        return await context.JournalEntries.Include(e => e.Lines).SingleAsync(e => e.Number == number, Ct);
    }

    private static string Why<T>(Result<T> result) => string.Join(' ', result.Errors.Concat(result.ValidationErrors.Select(v => v.ErrorMessage)));

    [Fact]
    public async Task PostingAnInvoiceNumbersItAndBooksReceivablesWithTheCustomer()
    {
        await SeedAsync("invoice");

        var posted = await IssueAsync("invoice", lines: [Service(3, 33.335m), Service(1, 50m, tax: null)]);

        posted.Number.ShouldBe("INV-2027-000001");
        (posted.Net, posted.Tax, posted.Gross).ShouldBe((150.01m, 14.00m, 164.01m));
        posted.DueDate.ShouldBe(Day);
        var entry = await EntryAsync("invoice", posted.EntryNumber!);
        entry.SourceType.ShouldBe("sales-invoice");
        entry.Lines.Single(l => l.AccountCode == "1201").Debit.ShouldBe(164.01m);
        entry.Lines.Single(l => l.AccountCode == "1201").PartyCode.ShouldBe("C001");
        entry.Lines.Single(l => l.AccountCode == "2301").Credit.ShouldBe(14.00m);
        entry.Lines.Single(l => l.AccountCode == "4101").Credit.ShouldBe(150.01m);
        entry.Lines.Sum(l => l.Debit).ShouldBe(entry.Lines.Sum(l => l.Credit));
    }

    [Fact]
    public async Task NumbersFollowOneAnotherAndAClosedPeriodUsesNone()
    {
        await SeedAsync("numbers");
        (await IssueAsync("numbers")).Number.ShouldBe("INV-2027-000001");

        var draft = (await DraftAsync("numbers")).Value;
        var approved = (await ApproveAsync("numbers", draft)).Value;
        await using (var context = database.For("numbers"))
        {
            var year = await context.FiscalYears.SingleAsync(Ct);
            year.SetStatus(Day.Month, PeriodStatus.Closed, "test");
            await context.SaveChangesAsync(Ct);
        }

        var refused = await PostAsync("numbers", approved);
        refused.IsSuccess.ShouldBeFalse();

        await using (var context = database.For("numbers"))
        {
            var year = await context.FiscalYears.SingleAsync(Ct);
            year.SetStatus(Day.Month, PeriodStatus.Open, "test");
            await context.SaveChangesAsync(Ct);
        }
        (await PostAsync("numbers", approved)).Value.Number.ShouldBe("INV-2027-000002");
    }

    [Fact]
    public async Task AYearMadeBeforeInvoicesStillNumbersThem()
    {
        await SeedAsync("old-year");
        await using (var context = database.For("old-year"))
        {
            await context.Set<NumberCounter>().Where(c => c.DocumentType != DocumentTypes.Journal).ExecuteDeleteAsync(Ct);
        }

        (await IssueAsync("old-year")).Number.ShouldBe("INV-2027-000001");
        (await IssueAsync("old-year")).Number.ShouldBe("INV-2027-000002");
    }

    [Fact]
    public async Task ApprovalIsRefusedWhenTheBooksCannotTakeTheDocument()
    {
        await SeedAsync("no-tax-rule", withTaxRule: false);
        var noRule = await ApproveAsync("no-tax-rule", (await DraftAsync("no-tax-rule")).Value);
        noRule.IsSuccess.ShouldBeFalse();
        Why(noRule).ShouldContain("tax-vat14");

        await SeedAsync("not-control", receivablesControl: false);
        var notControl = await ApproveAsync("not-control", (await DraftAsync("not-control")).Value);
        Why(notControl).ShouldContain("control account");
    }

    [Fact]
    public async Task AControlAccountTakesNoManualEntries()
    {
        await SeedAsync("manual");
        int id;
        await using (var context = database.For("manual"))
        {
            var entry = JournalEntry.Create("HQ", "EGP", Day, "By hand",
                [new LineInput("1201", "", 50m, null, null, "C001"), new LineInput("4101", "", null, 50m)], "mona");
            context.Add(entry);
            await context.SaveChangesAsync(Ct);
            id = entry.Id;
        }

        await using var posting = database.For("manual");
        var result = await new Books(posting).PostEntry.Handle(new PostEntryCommand("HQ", id, 0), Ct);

        result.IsSuccess.ShouldBeFalse();
        Why(result).ShouldContain("control account");
    }

    [Fact]
    public async Task ADocumentsEntryIsNotReversedByHand()
    {
        await SeedAsync("reverse");
        var posted = await IssueAsync("reverse");
        var entry = await EntryAsync("reverse", posted.EntryNumber!);

        await using var context = database.For("reverse");
        var result = await new Books(context).ReverseEntry.Handle(new ReverseEntryCommand("HQ", entry.Id, entry.Version, Day, null), Ct);

        result.IsSuccess.ShouldBeFalse();
        Why(result).ShouldContain("credit note");
    }

    [Fact]
    public async Task ACreditNoteTakesBackFromItsInvoiceAndNotMoreThanItBilled()
    {
        await SeedAsync("credit");
        var invoice = await IssueAsync("credit", lines: [Service(1, 100m)]); // 114.00 with tax

        var credit = await IssueAsync("credit", SalesKind.CreditNote, invoice.Id, Service(1, 50m)); // 57.00

        credit.Number.ShouldBe("CN-2027-000001");
        credit.OriginalNumber.ShouldBe(invoice.Number);
        credit.PartyCode.ShouldBe("C001");
        var entry = await EntryAsync("credit", credit.EntryNumber!);
        entry.Lines.Single(l => l.AccountCode == "1201").Credit.ShouldBe(57m);
        entry.Lines.Single(l => l.AccountCode == "1201").PartyCode.ShouldBe("C001");
        entry.Lines.Single(l => l.AccountCode == "4101").Debit.ShouldBe(50m);
        entry.Lines.Single(l => l.AccountCode == "2301").Debit.ShouldBe(7m);

        (await IssueAsync("credit", SalesKind.CreditNote, invoice.Id, Service(1, 50m))).Gross.ShouldBe(57m); // exactly the rest

        var tooMuch = await ApproveAsync("credit", (await DraftAsync("credit", SalesKind.CreditNote, invoice.Id, Service(1, 1m))).Value);
        tooMuch.IsSuccess.ShouldBeFalse();
        Why(tooMuch).ShouldContain("more than the invoice's");
    }

    [Fact]
    public async Task ACreditNoteNeedsAPostedInvoice()
    {
        await SeedAsync("credit-draft");
        var draftInvoice = (await DraftAsync("credit-draft")).Value;

        var credit = await DraftAsync("credit-draft", SalesKind.CreditNote, draftInvoice.Id);

        credit.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task OnlyADraftIsPostedAfterApprovalAndOnlyOnce()
    {
        await SeedAsync("states");
        var draft = (await DraftAsync("states")).Value;
        (await PostAsync("states", draft)).IsSuccess.ShouldBeFalse();

        var approved = (await ApproveAsync("states", draft)).Value;
        var posted = (await PostAsync("states", approved)).Value;

        (await PostAsync("states", posted)).IsSuccess.ShouldBeFalse();
    }

    private sealed class NoCompanies : ICompanyLookup
    {
        public Task<CompanyInfo?> FindAsync(string code, CancellationToken ct) => Task.FromResult<CompanyInfo?>(null);
    }

    /// <summary>MasterData, as the tests need it.</summary>
    private sealed class Masters : IPartyLookup, ITaxCodeLookup, IPaymentTermLookup
    {
        private static readonly PartyInfo Acme = new("C001", "Acme", "أكمي", true, false, "123-456-789", null, true);

        Task<PartyInfo?> IPartyLookup.FindAsync(string code, CancellationToken ct) => Task.FromResult<PartyInfo?>(code == "C001" ? Acme : null);

        public Task<IReadOnlyList<PartyInfo>> SearchCustomersAsync(string? text, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PartyInfo>>([Acme]);

        Task<IReadOnlyList<TaxCodeInfo>> ITaxCodeLookup.ListAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<TaxCodeInfo>>([new("VAT14", "VAT 14%", "ضريبة 14%", "Vat", 14m, true)]);

        Task<PaymentTermInfo?> IPaymentTermLookup.FindAsync(string code, CancellationToken ct) => Task.FromResult<PaymentTermInfo?>(null);
    }

    private sealed class Caller : IAccessScopes
    {
        public string? UserId => "mona";
        public Task<bool> HasPermissionAsync(string permission, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> HasPermissionAsync(string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) => Task.FromResult(true);
        public Task<IReadOnlyList<string>> ScopesAsync(string permission, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyCollection<string>> PermissionsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<string>>([]);
        public Task<bool> UserHasPermissionAsync(string userId, string permission, IReadOnlyCollection<string>? resourceScopes = null, CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class NoEvents : IIntegrationEvents
    {
        public IntegrationEnvelope Publish(string type, object data, string subject, string? unitPath = null, string? orgId = null) => null!;
    }
}
