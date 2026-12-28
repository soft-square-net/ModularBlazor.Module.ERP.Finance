namespace ModularBlazor.Module.ERP.Finance.UseCases;

public static class FinancePermissions
{
    public const string AccountsRead = "erp-finance.accounts.read";
    public const string AccountsWrite = "erp-finance.accounts.write";

    public const string PeriodsRead = "erp-finance.periods.read";
    public const string PeriodsWrite = "erp-finance.periods.write";
    public const string PeriodsClose = "erp-finance.periods.close";

    public const string JournalRead = "erp-finance.journal.read";
    public const string JournalWrite = "erp-finance.journal.write";
    public const string JournalPost = "erp-finance.journal.post";

    public const string PostingRead = "erp-finance.posting.read";
    public const string PostingWrite = "erp-finance.posting.write";

    public const string SalesRead = "erp-finance.sales.read";
    public const string SalesWrite = "erp-finance.sales.write";
    public const string SalesApprove = "erp-finance.sales.approve";
    public const string SalesPost = "erp-finance.sales.post";

    public const string PurchasesRead = "erp-finance.purchases.read";
    public const string PurchasesWrite = "erp-finance.purchases.write";
    public const string PurchasesApprove = "erp-finance.purchases.approve";
    public const string BankRead = "erp-finance.bank.read";
    public const string BankWrite = "erp-finance.bank.write";
    public const string TreasuryRead = "erp-finance.treasury.read";
    public const string TreasuryWrite = "erp-finance.treasury.write";
    public const string TreasuryApprove = "erp-finance.treasury.approve";
    public const string TreasuryPost = "erp-finance.treasury.post";
    public const string PurchasesPost = "erp-finance.purchases.post";

    public const string ReconciliationRead = "erp-finance.reconciliation.read";
    public const string ReconciliationWrite = "erp-finance.reconciliation.write";
    public const string ReconciliationSign = "erp-finance.reconciliation.sign";

    /// <summary>Send a company's posted documents, journal entries and bank accounts again as events, for a module that joined later or lost its copy.</summary>
    public const string Replay = "erp-finance.replay";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(AccountsRead, "View the chart of accounts"),
        new(AccountsWrite, "Change the chart of accounts"),
        new(PeriodsRead, "View fiscal years and periods"),
        new(PeriodsWrite, "Add and remove fiscal years and change document numbering"),
        new(PeriodsClose, "Close and reopen periods") { BlockedWhileActing = true },
        new(JournalRead, "View journal entries"),
        new(JournalWrite, "Write and remove draft journal entries"),
        new(JournalPost, "Post and reverse journal entries") { BlockedWhileActing = true },
        new(PostingRead, "View posting rules and requests from other modules"),
        new(PostingWrite, "Change posting rules") { BlockedWhileActing = true },
        new(SalesRead, "View customer invoices and credit notes"),
        new(SalesWrite, "Write and remove draft invoices and credit notes"),
        new(SalesApprove, "Approve invoices and credit notes") { BlockedWhileActing = true },
        new(SalesPost, "Post invoices and credit notes") { BlockedWhileActing = true },
        new(PurchasesRead, "View supplier bills and debit notes"),
        new(PurchasesWrite, "Write and remove draft bills and debit notes"),
        new(PurchasesApprove, "Approve bills and debit notes (never one's own)") { BlockedWhileActing = true },
        new(PurchasesPost, "Post bills and debit notes") { BlockedWhileActing = true },
        new(BankRead, "View bank accounts and cash boxes"),
        new(BankWrite, "Write bank accounts and cash boxes"),
        new(TreasuryRead, "View receipts and payments"),
        new(TreasuryWrite, "Write and remove draft receipts and payments"),
        new(TreasuryApprove, "Approve receipts and payments (a payment never by its writer)") { BlockedWhileActing = true },
        new(TreasuryPost, "Post receipts and payments") { BlockedWhileActing = true },
        new(ReconciliationRead, "View bank statements and their matches"),
        new(ReconciliationWrite, "Import bank statements, match their lines and draft entries from them"),
        new(ReconciliationSign, "Sign off a bank reconciliation as done, and reopen a signed one") { BlockedWhileActing = true },
        new(Replay, "Send posted documents, entries and bank accounts again to the modules that read them") { BlockedWhileActing = true }
    ];
}
