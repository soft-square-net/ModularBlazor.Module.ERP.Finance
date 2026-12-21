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
        new(SalesPost, "Post invoices and credit notes") { BlockedWhileActing = true }
    ];
}
