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
using ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.Infrastructure.Data;
using ModularBlazor.Module.ERP.Finance.UseCases;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;
using ModularBlazor.Module.ERP.Finance.UseCases.Banking;
using ModularBlazor.Module.ERP.Finance.UseCases.Journal;
using ModularBlazor.Module.ERP.Finance.UseCases.Purchases;
using ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;
using ModularBlazor.Module.ERP.Finance.UseCases.Reports;
using ModularBlazor.Module.ERP.Finance.UseCases.Sales;
using ModularBlazor.Module.ERP.Finance.UseCases.Treasury;

namespace ModularBlazor.Module.ERP.Finance.IntegrationTests.Data;

/// <summary>Receipts and payments as the handlers run them, on PostgreSQL. Each test uses a tenant of its own.</summary>
public sealed partial class TreasuryTests(PostgreSqlDatabase database) : IClassFixture<PostgreSqlDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateOnly Day = new(2027, 3, 15);

    private async Task SeedAsync(string tenant, bool withholdingRules = true)
    {
        await using var context = database.For(tenant);
        context.Add(CompanyCopy.Create("HQ", "HQ", "HQ", "EGP", true, 1));
        var receivables = Account.Create("HQ", "1201", "Receivables", null, AccountType.Asset, false);
        receivables.Update("Receivables", null, false, true, null, AccountControl.Receivables);
        var payables = Account.Create("HQ", "2101", "Payables", null, AccountType.Liability, false);
        payables.Update("Payables", null, false, true, null, AccountControl.Payables);
        context.AddRange(receivables, payables);
        context.Add(Account.Create("HQ", "1101", "Bank", null, AccountType.Asset, false));
        context.Add(Account.Create("HQ", "1102", "Cash box", null, AccountType.Asset, false));
        context.Add(Account.Create("HQ", "1302", "Withholding credit", null, AccountType.Asset, false));
        context.Add(Account.Create("HQ", "2302", "Withholding payable", null, AccountType.Liability, false));
        context.Add(Account.Create("HQ", "2301", "Output VAT", null, AccountType.Liability, false));
        context.Add(Account.Create("HQ", "1301", "Input VAT", null, AccountType.Asset, false));
        context.Add(Account.Create("HQ", "4101", "Services", null, AccountType.Revenue, false));
        context.Add(Account.Create("HQ", "5101", "Supplies", null, AccountType.Expense, false));
        context.Add(PostingRule.Create("HQ", "sales-invoice", "receivable", EntrySide.Debit, "1201"));
        context.Add(PostingRule.Create("HQ", "sales-invoice", "tax-vat14", EntrySide.Credit, "2301"));
        context.Add(PostingRule.Create("HQ", "purchase-bill", "payable", EntrySide.Credit, "2101"));
        context.Add(PostingRule.Create("HQ", "purchase-bill", "tax-vat14", EntrySide.Debit, "1301"));
        context.Add(PostingRule.Create("HQ", "receipt", "receivable", EntrySide.Credit, "1201"));
        context.Add(PostingRule.Create("HQ", "payment", "payable", EntrySide.Debit, "2101"));
        if (withholdingRules)
        {
            context.Add(PostingRule.Create("HQ", "receipt", "withholding-wht5", EntrySide.Debit, "1302"));
            context.Add(PostingRule.Create("HQ", "payment", "withholding-wht5", EntrySide.Credit, "2302"));
        }
        context.Add(BankAccount.Create("HQ", "CIB", "CIB current", null, BankAccountKind.Bank, "1101", "EG12"));
        context.Add(FiscalYear.Create("HQ", "2027", new DateOnly(2027, 1, 1), 12));
        await context.SaveChangesAsync(Ct);
    }

    private sealed class Books(FinanceDbContext context, string user)
    {
        public readonly Caller Access = new(user);
        private readonly NoEvents _events = new();
        public List<(string Type, object Data)> Published => _events.Published;
        private CompanyDirectory Companies => new(new EfRepository<CompanyCopy>(context), new NoCompanies());

        public Poster Poster => new(new EfRepository<Account>(context), new PostingPeriods(context), new DocumentNumbers(context), Access, _events, TimeProvider.System);

        // Invoices and bills, to have something to settle.
        private SalesBooking SalesBooking => new(new EfRepository<PostingRule>(context), new EfRepository<Account>(context), new EfRepository<SalesDocument>(context));
        private PurchaseBooking PurchaseBooking => new(new EfRepository<PostingRule>(context), new EfRepository<Account>(context), new EfRepository<PurchaseDocument>(context));
        public CreateSalesHandler CreateInvoice => new(new EfRepository<SalesDocument>(context), Companies,
            new SalesInputs(new Masters(), new Masters(), new Masters(), new EfRepository<Account>(context)), InvoiceMatching, Access, new ModularBlazor.Module.ERP.Finance.UseCases.Currencies.DocumentCurrency(new EfRepository<ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate.CurrencyCopy>(context), new EfRepository<ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate.RateCopy>(context)));
        private InvoiceMatching InvoiceMatching => new(new EfRepository<SalesOrderCopy>(context));
        public ApproveSalesHandler ApproveInvoice => new(new EfRepository<SalesDocument>(context), SalesBooking, InvoiceMatching, Access, TimeProvider.System);
        public PostSalesHandler PostInvoice => new(new EfRepository<SalesDocument>(context), new EfRepository<JournalEntry>(context), SalesBooking, InvoiceMatching, Poster,
            new DocumentNumbers(context), new Transactions(context), _events, Access, TimeProvider.System);
        public CreatePurchaseHandler CreateBill => new(new EfRepository<PurchaseDocument>(context), Companies,
            new PurchaseInputs(new Masters(), new Masters(), new Masters(), new EfRepository<Account>(context)), PurchaseBooking, new BillMatching(new EfRepository<OrderCopy>(context)), Access, new ModularBlazor.Module.ERP.Finance.UseCases.Currencies.DocumentCurrency(new EfRepository<ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate.CurrencyCopy>(context), new EfRepository<ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate.RateCopy>(context)));
        public ApprovePurchaseHandler ApproveBill => new(new EfRepository<PurchaseDocument>(context), PurchaseBooking, new BillMatching(new EfRepository<OrderCopy>(context)), Access, TimeProvider.System);
        public PostPurchaseHandler PostBill => new(new EfRepository<PurchaseDocument>(context), new EfRepository<JournalEntry>(context), PurchaseBooking, new BillMatching(new EfRepository<OrderCopy>(context)), Poster,
            new DocumentNumbers(context), new Transactions(context), _events, Access, TimeProvider.System);

        public StatementViews Views => new(new BookLines(context), new EfRepository<BankAccount>(context), new EfRepository<BankStatement>(context), TimeProvider.System);
        public ImportStatementHandler ImportStatement => new(new EfRepository<BankStatement>(context), new EfRepository<BankAccount>(context), Companies, Access, TimeProvider.System);
        public GetStatementHandler GetStatement => new(new EfRepository<BankStatement>(context), Views);
        public MatchLineHandler MatchLine => new(new EfRepository<BankStatement>(context), new EfRepository<BankAccount>(context), new BookLines(context), Views, Access, TimeProvider.System);
        public MatchSuggestedHandler MatchSuggested => new(new EfRepository<BankStatement>(context), Views, Access, TimeProvider.System);
        public SaveBankRuleHandler SaveRule => new(new EfRepository<BankRule>(context), new EfRepository<BankAccount>(context), new EfRepository<Account>(context));
        public DeleteBankRuleHandler DeleteRule => new(new EfRepository<BankRule>(context));
        public ApplyRulesHandler ApplyRules => new(new EfRepository<BankStatement>(context), new EfRepository<BankAccount>(context), new EfRepository<BankRule>(context),
            new EfRepository<Account>(context), new EfRepository<JournalEntry>(context), Companies, Views, Access);
        public SignStatementHandler SignStatement => new(new EfRepository<BankStatement>(context), Views, Access, _events, TimeProvider.System);
        public ReopenStatementHandler ReopenStatement => new(new EfRepository<BankStatement>(context), Views, Access, _events, TimeProvider.System);
        public StatementReportHandler StatementReport => new(new EfRepository<BankStatement>(context), new EfRepository<BankAccount>(context), new BookLines(context), Views);
        public DeleteStatementHandler DeleteStatement => new(new EfRepository<BankStatement>(context));
        public SetBalancesHandler SetBalances => new(new EfRepository<BankStatement>(context), Views);
        public UnmatchLineHandler UnmatchLine => new(new EfRepository<BankStatement>(context), Views);
        public EntryFromLineHandler EntryFromLine => new(new EfRepository<BankStatement>(context), new EfRepository<BankAccount>(context), new EfRepository<Account>(context),
            new EfRepository<JournalEntry>(context), Companies, Views, Access);

        public CreateClosingEntryHandler CloseYear => new(new EfRepository<FiscalYear>(context), new EfRepository<Account>(context), new EfRepository<JournalEntry>(context),
            new LedgerData(context), Companies, Access);

        public OpenItems Open => new(context);
        public TreasuryInputs Inputs => new(new Masters(), new Masters(), new EfRepository<BankAccount>(context), Open);
        public TreasuryBooking Booking => new(new EfRepository<PostingRule>(context), new EfRepository<Account>(context), new EfRepository<BankAccount>(context), Open);
        public CreateTreasuryHandler Create => new(new EfRepository<TreasuryDocument>(context), Companies, Inputs, Access);
        public ApproveTreasuryHandler Approve => new(new EfRepository<TreasuryDocument>(context), Booking, Access, TimeProvider.System);
        public PostTreasuryHandler Post => new(new EfRepository<TreasuryDocument>(context), new EfRepository<JournalEntry>(context), Booking, Poster,
            new DocumentNumbers(context), new Transactions(context), _events, Access, TimeProvider.System);
        public CreateBankAccountHandler CreateBank => new(new EfRepository<BankAccount>(context), new EfRepository<BankAccount>(context), new EfRepository<Account>(context), Companies, _events);
        public UpdateBankAccountHandler UpdateBank => new(new EfRepository<BankAccount>(context), new EfRepository<BankAccount>(context), new EfRepository<Account>(context),
            new EfRepository<TreasuryDocument>(context), _events);
    }

    private static string Why<T>(Result<T> result) => string.Join(' ', result.Errors.Concat(result.ValidationErrors.Select(v => v.ErrorMessage)));

    /// <summary>A posted invoice of C001 for 100 per unit, with 14% VAT: 114.00 for one unit.</summary>
    private async Task<SalesDto> InvoiceAsync(string tenant, decimal price = 100m)
    {
        await using var context = database.For(tenant);
        var books = new Books(context, "mona");
        var draft = await books.CreateInvoice.Handle(new CreateSalesCommand("HQ", SalesKind.Invoice, "C001", Day, null, null, null, null, null,
            [new SalesLineInput("Consulting", 1, price, null, "VAT14", "4101")]), Ct);
        draft.IsSuccess.ShouldBeTrue(Why(draft));
        var approved = await books.ApproveInvoice.Handle(new ApproveSalesCommand("HQ", draft.Value.Id, draft.Value.Version), Ct);
        approved.IsSuccess.ShouldBeTrue(Why(approved));
        var posted = await books.PostInvoice.Handle(new PostSalesCommand("HQ", approved.Value.Id, approved.Value.Version), Ct);
        posted.IsSuccess.ShouldBeTrue(Why(posted));
        return posted.Value;
    }

    /// <summary>A posted bill of S001: 114.00 for one unit at 100 with 14% VAT.</summary>
    private async Task<PurchaseDto> BillAsync(string tenant, string supplierNumber = "SUP-1")
    {
        await using (var context = database.For(tenant))
        {
            var created = await new Books(context, "mona").CreateBill.Handle(new CreatePurchaseCommand("HQ", PurchaseKind.Bill, "S001", supplierNumber, Day, null, null, null,
                null, null, [new PurchaseLineInput("Paper", 1, 100m, null, "VAT14", "5101")]), Ct);
            created.IsSuccess.ShouldBeTrue(Why(created));
            await using var other = database.For(tenant);
            var approved = await new Books(other, "sara").ApproveBill.Handle(new ApprovePurchaseCommand("HQ", created.Value.Id, created.Value.Version), Ct);
            approved.IsSuccess.ShouldBeTrue(Why(approved));
            await using var last = database.For(tenant);
            var posted = await new Books(last, "sara").PostBill.Handle(new PostPurchaseCommand("HQ", approved.Value.Id, approved.Value.Version), Ct);
            posted.IsSuccess.ShouldBeTrue(Why(posted));
            return posted.Value;
        }
    }

    private async Task<Result<TreasuryDto>> DraftAsync(string tenant, TreasuryKind kind, decimal amount, string? party = null, string? withholding = null,
        decimal? withholdingBase = null, params AllocationLine[] parts)
    {
        await using var context = database.For(tenant);
        return await new Books(context, "mona").Create.Handle(new CreateTreasuryCommand("HQ", kind, party ?? (kind == TreasuryKind.Receipt ? "C001" : "S001"), "CIB",
            Day, amount, withholding, withholdingBase, parts, "ref", null), Ct);
    }

    private async Task<Result<TreasuryDto>> ApproveAsync(string tenant, TreasuryDto draft, string user = "sara")
    {
        await using var context = database.For(tenant);
        return await new Books(context, user).Approve.Handle(new ApproveTreasuryCommand("HQ", draft.Id, draft.Version), Ct);
    }

    private async Task<Result<TreasuryDto>> PostAsync(string tenant, TreasuryDto approved)
    {
        await using var context = database.For(tenant);
        return await new Books(context, "sara").Post.Handle(new PostTreasuryCommand("HQ", approved.Id, approved.Version), Ct);
    }

    private async Task<TreasuryDto> SettleAsync(string tenant, TreasuryKind kind, decimal amount, string? withholding = null, decimal? withholdingBase = null,
        params AllocationLine[] parts)
    {
        var draft = await DraftAsync(tenant, kind, amount, null, withholding, withholdingBase, parts);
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

    private async Task<IReadOnlyList<OpenItem>> OpenAsync(string tenant, TreasuryKind kind)
    {
        await using var context = database.For(tenant);
        return await new Books(context, "mona").Open.ListAsync("HQ", kind, kind == TreasuryKind.Receipt ? "C001" : "S001", 0, Ct);
    }

    [Fact]
    public async Task AReceiptPaysPartOfAnInvoiceAndTheRestStaysOpen()
    {
        await SeedAsync("part");
        var invoice = await InvoiceAsync("part"); // 114.00

        var receipt = await SettleAsync("part", TreasuryKind.Receipt, 50m, parts: new AllocationLine(invoice.Id, 50m));

        receipt.Number.ShouldBe("RCT-2027-000001");
        var entry = await EntryAsync("part", receipt.EntryNumber!);
        entry.SourceType.ShouldBe("receipt");
        entry.Lines.Single(l => l.AccountCode == "1101").Debit.ShouldBe(50m);
        entry.Lines.Single(l => l.AccountCode == "1201").Credit.ShouldBe(50m);
        entry.Lines.Single(l => l.AccountCode == "1201").PartyCode.ShouldBe("C001");
        (await OpenAsync("part", TreasuryKind.Receipt)).Single().Open.ShouldBe(64m);
    }

    [Fact]
    public async Task PostingAReceiptWithWithholdingPublishesTheTaxEventAndOneWithoutDoesNot()
    {
        await SeedAsync("taxev");
        var invoice = await InvoiceAsync("taxev", price: 1000m);
        var draft = await DraftAsync("taxev", TreasuryKind.Receipt, 1090m, null, "WHT5", 1000m, new AllocationLine(invoice.Id, 1140m));
        var approved = await ApproveAsync("taxev", draft.Value);
        await using var context = database.For("taxev");
        var books = new Books(context, "sara");

        var posted = await books.Post.Handle(new PostTreasuryCommand("HQ", approved.Value.Id, approved.Value.Version), Ct);

        posted.IsSuccess.ShouldBeTrue(Why(posted));
        var tax = (TaxPosted)books.Published.Single(e => e.Type == FinanceEvents.TaxPosted).Data;
        (tax.Kind, tax.Number, tax.PartyCode, tax.EntryNumber, tax.Lines.Count, tax.Replayed).ShouldBe(("receipt", posted.Value.Number!, "C001", posted.Value.EntryNumber!, 0, (bool?)null));
        tax.Withholding.ShouldBe(new TaxPostedWithholding("WHT5", 5m, 1000m, 50m));

        var plain = await SettleAsync("taxev", TreasuryKind.Receipt, 10m);
        plain.WithholdingAmount.ShouldBe(0m);
    }

    [Fact]
    public async Task WithholdingCountsTowardsTheInvoiceButIsNotMoney()
    {
        await SeedAsync("wht");
        var invoice = await InvoiceAsync("wht", price: 1000m); // 1,140.00

        var receipt = await SettleAsync("wht", TreasuryKind.Receipt, 1090m, "WHT5", 1000m, new AllocationLine(invoice.Id, 1140m));

        (receipt.WithholdingAmount, receipt.Settled, receipt.Advance).ShouldBe((50m, 1140m, 0m));
        var entry = await EntryAsync("wht", receipt.EntryNumber!);
        entry.Lines.Single(l => l.AccountCode == "1101").Debit.ShouldBe(1090m);
        entry.Lines.Single(l => l.AccountCode == "1302").Debit.ShouldBe(50m);
        entry.Lines.Single(l => l.AccountCode == "1201").Credit.ShouldBe(1140m);
        (await OpenAsync("wht", TreasuryKind.Receipt)).ShouldBeEmpty();
    }

    [Fact]
    public async Task WhatNoInvoiceTakesStaysAsAnAdvanceOnTheCustomer()
    {
        await SeedAsync("advance");

        var receipt = await SettleAsync("advance", TreasuryKind.Receipt, 500m);

        receipt.Advance.ShouldBe(500m);
        var entry = await EntryAsync("advance", receipt.EntryNumber!);
        entry.Lines.Single(l => l.AccountCode == "1201").Credit.ShouldBe(500m);
        entry.Lines.Single(l => l.AccountCode == "1201").PartyCode.ShouldBe("C001");
    }

    [Fact]
    public async Task MoreThanIsOpenCannotBeSettled()
    {
        await SeedAsync("over");
        var invoice = await InvoiceAsync("over"); // 114.00

        var result = await DraftAsync("over", TreasuryKind.Receipt, 200m, parts: new AllocationLine(invoice.Id, 114.01m));

        result.IsSuccess.ShouldBeFalse();
        Why(result).ShouldContain("left to settle");
    }

    [Fact]
    public async Task TwoReceiptsCannotBothTakeTheSameMoney()
    {
        await SeedAsync("race");
        var invoice = await InvoiceAsync("race"); // 114.00
        var first = (await DraftAsync("race", TreasuryKind.Receipt, 100m, parts: new AllocationLine(invoice.Id, 100m))).Value;
        var second = (await DraftAsync("race", TreasuryKind.Receipt, 100m, parts: new AllocationLine(invoice.Id, 100m))).Value;

        (await ApproveAsync("race", first)).IsSuccess.ShouldBeTrue();
        var refused = await ApproveAsync("race", second);

        refused.IsSuccess.ShouldBeFalse();
        Why(refused).ShouldContain("left to settle");
    }

    [Fact]
    public async Task APaymentIsNotApprovedByItsWriter()
    {
        await SeedAsync("approver");
        var bill = await BillAsync("approver");
        var draft = (await DraftAsync("approver", TreasuryKind.Payment, 114m, parts: new AllocationLine(bill.Id, 114m))).Value;

        var own = await ApproveAsync("approver", draft, user: "mona");

        own.IsSuccess.ShouldBeFalse();
        Why(own).ShouldContain("someone other than");
        (await ApproveAsync("approver", draft, user: "sara")).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task APaymentWithWithholdingPaysTheBillAndOwesTheTax()
    {
        await SeedAsync("pay");
        var bill = await BillAsync("pay"); // 114.00

        var payment = await SettleAsync("pay", TreasuryKind.Payment, 108.30m, "WHT5", 114m, new AllocationLine(bill.Id, 114m));

        payment.Number.ShouldBe("PAY-2027-000001");
        payment.WithholdingAmount.ShouldBe(5.70m);
        var entry = await EntryAsync("pay", payment.EntryNumber!);
        entry.Lines.Single(l => l.AccountCode == "2101").Debit.ShouldBe(114m);
        entry.Lines.Single(l => l.AccountCode == "2101").PartyCode.ShouldBe("S001");
        entry.Lines.Single(l => l.AccountCode == "1101").Credit.ShouldBe(108.30m);
        entry.Lines.Single(l => l.AccountCode == "2302").Credit.ShouldBe(5.70m);
        (await OpenAsync("pay", TreasuryKind.Payment)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ApprovalIsRefusedWithoutARuleForTheWithholdingAccount()
    {
        await SeedAsync("no-rule", withholdingRules: false);

        var draft = (await DraftAsync("no-rule", TreasuryKind.Receipt, 95m, withholding: "WHT5", withholdingBase: 100m)).Value;
        var result = await ApproveAsync("no-rule", draft);

        result.IsSuccess.ShouldBeFalse();
        Why(result).ShouldContain("withholding-wht5");
    }

    [Fact]
    public async Task OnlyAWithholdingCodeIsAcceptedAsWithholding()
    {
        await SeedAsync("code");

        var result = await DraftAsync("code", TreasuryKind.Receipt, 100m, withholding: "VAT14", withholdingBase: 100m);

        result.IsSuccess.ShouldBeFalse();
        Why(result).ShouldContain("withholding tax code");
    }

    [Fact]
    public async Task AReceiptComesFromACustomerAndAPaymentGoesToASupplier()
    {
        await SeedAsync("role");

        var receipt = await DraftAsync("role", TreasuryKind.Receipt, 10m, party: "S001");
        var payment = await DraftAsync("role", TreasuryKind.Payment, 10m, party: "C001");

        receipt.IsSuccess.ShouldBeFalse();
        payment.IsSuccess.ShouldBeFalse();
        Why(receipt).ShouldContain("not a customer");
        Why(payment).ShouldContain("not a supplier");
    }

    [Fact]
    public async Task ABankAccountNeedsAnAssetLedgerAccountOfItsOwn()
    {
        await SeedAsync("bank");
        await using var context = database.For("bank");
        var books = new Books(context, "mona");

        var onControl = await books.CreateBank.Handle(new CreateBankAccountCommand("HQ", "X1", "X", null, BankAccountKind.Bank, "1201", null), Ct);
        var onLiability = await books.CreateBank.Handle(new CreateBankAccountCommand("HQ", "X2", "X", null, BankAccountKind.Bank, "2101", null), Ct);
        var taken = await books.CreateBank.Handle(new CreateBankAccountCommand("HQ", "X3", "X", null, BankAccountKind.Bank, "1101", null), Ct);
        var cash = await books.CreateBank.Handle(new CreateBankAccountCommand("HQ", "BOX", "Cash box", null, BankAccountKind.Cash, "1102", "ignored"), Ct);

        onControl.IsSuccess.ShouldBeFalse();
        onLiability.IsSuccess.ShouldBeFalse();
        taken.IsSuccess.ShouldBeFalse();
        Why(taken).ShouldContain("already the ledger account");
        cash.IsSuccess.ShouldBeTrue(Why(cash));
        cash.Value.AccountNumber.ShouldBeNull();
    }

    [Fact]
    public async Task ABankAccountKeepsItsLedgerAccountOnceUsed()
    {
        await SeedAsync("used");
        await DraftAsync("used", TreasuryKind.Receipt, 10m);
        await using var context = database.For("used");

        var bank = (await context.BankAccounts.AsNoTracking().SingleAsync(Ct));
        var result = await new Books(context, "mona").UpdateBank.Handle(
            new UpdateBankAccountCommand("HQ", "CIB", bank.Version, "CIB", null, BankAccountKind.Bank, "1102", null, true), Ct);

        result.IsSuccess.ShouldBeFalse();
        Why(result).ShouldContain("stays 1101");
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
