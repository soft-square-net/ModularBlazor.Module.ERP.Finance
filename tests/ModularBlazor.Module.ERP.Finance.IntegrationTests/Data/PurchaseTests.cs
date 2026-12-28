using Ardalis.Result;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;
using ModularBlazor.Module.ERP.Finance.UseCases.Purchases;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Supplier bills and debit notes as the handlers run them, on PostgreSQL. Each test uses a tenant of its own.</summary>
public sealed partial class PurchaseTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Day = new(2027, 3, 15);

    private async Task SeedAsync(string tenant, bool payablesControl = true)
    {
        await using var context = database.For(tenant);
        context.Add(CompanyCopy.Create("HQ", "HQ", "HQ", "EGP", true, 1));
        var payables = Account.Create("HQ", "2101", "Payables", null, AccountType.Liability, false);
        if (payablesControl) payables.Update("Payables", null, false, true, null, AccountControl.Payables);
        context.Add(payables);
        context.Add(Account.Create("HQ", "1301", "Input VAT", null, AccountType.Asset, false));
        context.Add(Account.Create("HQ", "5101", "Office supplies", null, AccountType.Expense, false));
        context.Add(Account.Create("HQ", "4101", "Services", null, AccountType.Revenue, false));
        context.Add(PostingRule.Create("HQ", "purchase-bill", "payable", EntrySide.Credit, "2101"));
        context.Add(PostingRule.Create("HQ", "purchase-bill", "tax-vat14", EntrySide.Debit, "1301"));
        context.Add(FiscalYear.Create("HQ", "2027", new DateOnly(2027, 1, 1), 12));
        await context.SaveChangesAsync(Ct);
    }

    private sealed class Books(FinanceDbContext context, string user)
    {
        public readonly Caller Access = new(user);
        private readonly NoEvents _events = new();
        public List<(string Type, object Data)> Published => _events.Published;

        public Poster Poster => new(new EfRepository<Account>(context), new PostingPeriods(context), new DocumentNumbers(context), Access,
            _events, TimeProvider.System);

        public PurchaseBooking Booking => new(new EfRepository<PostingRule>(context), new EfRepository<Account>(context), new EfRepository<PurchaseDocument>(context));

        public PurchaseInputs Inputs => new(new Masters(), new Masters(), new Masters(), new EfRepository<Account>(context));

        public BillMatching Matching => new(new EfRepository<OrderCopy>(context));

        public CreatePurchaseHandler Create => new(new EfRepository<PurchaseDocument>(context),
            new CompanyDirectory(new EfRepository<CompanyCopy>(context), new NoCompanies()), Inputs, Booking, Matching, Access, new ModularBlazor.Module.ERP.Finance.UseCases.Currencies.DocumentCurrency(new EfRepository<ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate.CurrencyCopy>(context), new EfRepository<ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate.RateCopy>(context)));

        public UpdatePurchaseHandler Update => new(new EfRepository<PurchaseDocument>(context), Inputs, Booking, Matching, new ModularBlazor.Module.ERP.Finance.UseCases.Currencies.DocumentCurrency(new EfRepository<ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate.CurrencyCopy>(context), new EfRepository<ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate.RateCopy>(context)));

        public ApprovePurchaseHandler Approve => new(new EfRepository<PurchaseDocument>(context), Booking, Matching, Access, TimeProvider.System);

        public PostPurchaseHandler Post => new(new EfRepository<PurchaseDocument>(context), new EfRepository<JournalEntry>(context), Booking, Matching, Poster,
            new DocumentNumbers(context), new Transactions(context), _events, Access, TimeProvider.System);
    }

    private static PurchaseLineInput Item(decimal quantity, decimal price, string? tax = "VAT14", string account = "5101") =>
        new("Paper", quantity, price, null, tax, account);

    private async Task<Result<PurchaseDto>> DraftAsync(string tenant, string number = "SUP-1", PurchaseKind kind = PurchaseKind.Bill,
        int? original = null, string party = "S001", params PurchaseLineInput[] lines)
    {
        await using var context = database.For(tenant);
        return await new Books(context, "mona").Create.Handle(new CreatePurchaseCommand("HQ", kind, party, number, Day, null, null, "note", null, original,
            lines.Length == 0 ? [Item(1, 100m)] : lines), Ct);
    }

    private async Task<Result<PurchaseDto>> ApproveAsync(string tenant, PurchaseDto draft, string user = "sara")
    {
        await using var context = database.For(tenant);
        return await new Books(context, user).Approve.Handle(new ApprovePurchaseCommand("HQ", draft.Id, draft.Version), Ct);
    }

    private async Task<Result<PurchaseDto>> PostAsync(string tenant, PurchaseDto approved)
    {
        await using var context = database.For(tenant);
        return await new Books(context, "sara").Post.Handle(new PostPurchaseCommand("HQ", approved.Id, approved.Version), Ct);
    }

    private async Task<PurchaseDto> IssueAsync(string tenant, string number = "SUP-1", PurchaseKind kind = PurchaseKind.Bill, int? original = null,
        params PurchaseLineInput[] lines)
    {
        var draft = await DraftAsync(tenant, number, kind, original, "S001", lines);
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
    public async Task PostingABillNumbersItAndBooksPayablesWithTheSupplier()
    {
        await SeedAsync("bill");

        var posted = await IssueAsync("bill", lines: [Item(3, 33.335m), Item(1, 50m, tax: null)]);

        posted.Number.ShouldBe("BILL-2027-000001");
        posted.SupplierNumber.ShouldBe("SUP-1");
        (posted.Net, posted.Tax, posted.Gross).ShouldBe((150.01m, 14.00m, 164.01m));
        var entry = await EntryAsync("bill", posted.EntryNumber!);
        entry.SourceType.ShouldBe("purchase-bill");
        entry.Lines.Single(l => l.AccountCode == "2101").Credit.ShouldBe(164.01m);
        entry.Lines.Single(l => l.AccountCode == "2101").PartyCode.ShouldBe("S001");
        entry.Lines.Single(l => l.AccountCode == "1301").Debit.ShouldBe(14.00m);
        entry.Lines.Single(l => l.AccountCode == "5101").Debit.ShouldBe(150.01m);
        entry.Lines.Sum(l => l.Debit).ShouldBe(entry.Lines.Sum(l => l.Credit));
    }

    [Fact]
    public async Task ALineThatNamesAProjectIsBookedWithItAsCostCentreAndTheEventCarriesTheCostPerProject()
    {
        await SeedAsync("project");
        var line = new PurchaseLineInput("Hosting", 1, 100m, null, null, "5101", ProjectCode: "web-1");

        var posted = await IssueAsync("project", lines: [line, Item(1, 40m, tax: null), line with { UnitPrice = 25m }]);

        var entry = await EntryAsync("project", posted.EntryNumber!);
        entry.Lines.Where(l => l.AccountCode == "5101").Select(l => (l.Debit, l.CostCentre)).OrderBy(x => x.Debit).ToArray().ShouldBe([(40m, (string?)null), (125m, "WEB-1")]);
        posted.Lines.Select(l => l.ProjectCode).ToArray().ShouldBe(["WEB-1", null, "WEB-1"]);
        entry.Lines.Sum(l => l.Debit).ShouldBe(entry.Lines.Sum(l => l.Credit));
    }

    [Fact]
    public async Task AnApproverIsNeverTheWriter()
    {
        await SeedAsync("approver");
        var draft = (await DraftAsync("approver")).Value;

        var own = await ApproveAsync("approver", draft, user: "mona");

        own.IsSuccess.ShouldBeFalse();
        Why(own).ShouldContain("someone other than");
        (await ApproveAsync("approver", draft, user: "sara")).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ASuppliersNumberIsUsedOncePerKindOfDocument()
    {
        await SeedAsync("duplicate");
        (await DraftAsync("duplicate", "INV-77")).IsSuccess.ShouldBeTrue();

        var again = await DraftAsync("duplicate", " INV-77 ");

        again.IsSuccess.ShouldBeFalse();
        Why(again).ShouldContain("already entered");
        // The same number on the supplier's credit side is a different document.
        var bill = await IssueAsync("duplicate", "INV-78");
        (await DraftAsync("duplicate", "INV-77", PurchaseKind.DebitNote, bill.Id)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ChangingADraftToAnUsedNumberIsRefused()
    {
        await SeedAsync("rename");
        await DraftAsync("rename", "A-1");
        var second = (await DraftAsync("rename", "A-2")).Value;

        await using var context = database.For("rename");
        var result = await new Books(context, "mona").Update.Handle(new UpdatePurchaseCommand("HQ", second.Id, second.Version, "S001", "A-1", Day, null,
            null, null, null, [Item(1, 10m)]), Ct);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task OnlyASupplierIsChosenOnABill()
    {
        await SeedAsync("role");

        var result = await DraftAsync("role", party: "C001");

        result.IsSuccess.ShouldBeFalse();
        Why(result).ShouldContain("not a supplier");
    }

    [Fact]
    public async Task ABillCannotBookToARevenueAccount()
    {
        await SeedAsync("revenue");

        var result = await DraftAsync("revenue", lines: [Item(1, 10m, account: "4101")]);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task ApprovalIsRefusedWhenPayablesIsNotAControlAccount()
    {
        await SeedAsync("not-control", payablesControl: false);

        var result = await ApproveAsync("not-control", (await DraftAsync("not-control")).Value);

        result.IsSuccess.ShouldBeFalse();
        Why(result).ShouldContain("payables control account");
    }

    [Fact]
    public async Task ADebitNoteTakesBackFromItsBillAndNotMoreThanItCost()
    {
        await SeedAsync("debit");
        var bill = await IssueAsync("debit", "SUP-1", lines: [Item(1, 100m)]); // 114.00 with tax

        var debit = await IssueAsync("debit", "DN-1", PurchaseKind.DebitNote, bill.Id, Item(1, 50m)); // 57.00

        debit.Number.ShouldBe("DN-2027-000001");
        debit.OriginalNumber.ShouldBe(bill.Number);
        var entry = await EntryAsync("debit", debit.EntryNumber!);
        entry.Lines.Single(l => l.AccountCode == "2101").Debit.ShouldBe(57m);
        entry.Lines.Single(l => l.AccountCode == "2101").PartyCode.ShouldBe("S001");
        entry.Lines.Single(l => l.AccountCode == "5101").Credit.ShouldBe(50m);
        entry.Lines.Single(l => l.AccountCode == "1301").Credit.ShouldBe(7m);

        (await IssueAsync("debit", "DN-2", PurchaseKind.DebitNote, bill.Id, Item(1, 50m))).Gross.ShouldBe(57m);
        var tooMuch = await ApproveAsync("debit", (await DraftAsync("debit", "DN-3", PurchaseKind.DebitNote, bill.Id, "S001", Item(1, 1m))).Value);
        tooMuch.IsSuccess.ShouldBeFalse();
        Why(tooMuch).ShouldContain("more than the bill's");
    }

    [Fact]
    public async Task ABillsEntryIsNotWrittenByHandOnPayables()
    {
        await SeedAsync("manual");
        int id;
        await using (var context = database.For("manual"))
        {
            var entry = JournalEntry.Create("HQ", "EGP", Day, "By hand",
                [new LineInput("2101", "", null, 50m, null, "S001"), new LineInput("5101", "", 50m, null)], "mona");
            context.Add(entry);
            await context.SaveChangesAsync(Ct);
            id = entry.Id;
        }

        await using var posting = database.For("manual");
        var books = new Books(posting, "mona");
        var result = await new PostEntryHandler(new EfRepository<JournalEntry>(posting), books.Poster, new Transactions(posting),
            new EfRepository<FiscalYear>(posting)).Handle(new PostEntryCommand("HQ", id, 0), Ct);

        result.IsSuccess.ShouldBeFalse();
        Why(result).ShouldContain("control account");
    }

    private sealed class NoCompanies : ICompanyLookup
    {
        public Task<CompanyInfo?> FindAsync(string code, CancellationToken ct) => Task.FromResult<CompanyInfo?>(null);
    }

    private sealed class Caller(string user) : IAccessScopes
    {
        public string? UserId => user;
        public Task<bool> HasPermissionAsync(string permission, CancellationToken ct = default) => Task.FromResult(true);
        public Task<bool> HasPermissionAsync(string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) => Task.FromResult(true);
        public Task<IReadOnlyList<string>> ScopesAsync(string permission, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyCollection<string>> PermissionsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyCollection<string>>([]);
        public Task<bool> UserHasPermissionAsync(string userId, string permission, IReadOnlyCollection<string>? resourceScopes = null, CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class NoEvents : IIntegrationEvents
    {
        public List<(string Type, object Data)> Published { get; } = [];

        public IntegrationEnvelope Publish(string type, object data, string subject, string? unitPath = null, string? orgId = null)
        {
            Published.Add((type, data));
            return null!;
        }
    }
}
