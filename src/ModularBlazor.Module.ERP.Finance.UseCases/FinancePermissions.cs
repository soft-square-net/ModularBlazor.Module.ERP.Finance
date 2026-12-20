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
        new(PostingWrite, "Change posting rules") { BlockedWhileActing = true }
    ];
}
