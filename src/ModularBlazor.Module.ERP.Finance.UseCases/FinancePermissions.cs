namespace ModularBlazor.Module.ERP.Finance.UseCases;

public static class FinancePermissions
{
    public const string AccountsRead = "erp-finance.accounts.read";
    public const string AccountsWrite = "erp-finance.accounts.write";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(AccountsRead, "View the chart of accounts"),
        new(AccountsWrite, "Change the chart of accounts")
    ];
}
