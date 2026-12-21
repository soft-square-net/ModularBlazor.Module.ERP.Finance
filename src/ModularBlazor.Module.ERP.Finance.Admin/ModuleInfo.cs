using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Shell;

// Default settings of this client module: read by the WebApi's client-modules core module when the file is uploaded.
// Open to every signed-in user: what each one may do is decided by the API (erp-finance.* permissions in the user's
// tenant), and the page shows its answer.
[assembly: ClientModule(Name = "Finance", Layout = "default", RoutePrefixes = new[] { "erp-finance" },
    Dependencies = new[] { "ModularBlazor.Module.ERP.Finance.Client" }, Styles = new[] { "erp-finance.css" })]

// Its group in the main menu. The title is English; i18n/ar.json translates it.
[assembly: MenuGroup("finance", "Finance", Icon = "notebook-pen", Order = 51)]
[assembly: MenuLink("erp-finance", "Chart of accounts", "erp-finance", Parent = "finance", Order = 1)]
[assembly: MenuLink("erp-finance-journal", "Journal", "erp-finance/journal", Parent = "finance", Order = 2)]
[assembly: MenuLink("erp-finance-sales", "Customer invoices", "erp-finance/sales", Parent = "finance", Order = 3)]
[assembly: MenuLink("erp-finance-purchases", "Supplier bills", "erp-finance/purchases", Parent = "finance", Order = 4)]
[assembly: MenuLink("erp-finance-treasury", "Receipts and payments", "erp-finance/treasury", Parent = "finance", Order = 5)]
[assembly: MenuLink("erp-finance-bank-accounts", "Bank accounts", "erp-finance/bank-accounts", Parent = "finance", Order = 6)]
[assembly: MenuLink("erp-finance-periods", "Fiscal periods", "erp-finance/periods", Parent = "finance", Order = 7)]
[assembly: MenuLink("erp-finance-posting", "Posting from other modules", "erp-finance/posting", Parent = "finance", Order = 8)]
[assembly: MenuLink("erp-finance-trial-balance", "Trial balance", "erp-finance/trial-balance", Parent = "finance", Order = 9)]
[assembly: MenuLink("erp-finance-ledger", "General ledger", "erp-finance/ledger", Parent = "finance", Order = 10)]
[assembly: MenuLink("erp-finance-ageing", "Ageing", "erp-finance/ageing", Parent = "finance", Order = 11)]
[assembly: MenuLink("erp-finance-statements", "Party statement", "erp-finance/statements", Parent = "finance", Order = 12)]
[assembly: MenuLink("erp-finance-reconciliation", "Bank reconciliation", "erp-finance/reconciliation", Parent = "finance", Order = 13)]
[assembly: MenuLink("erp-finance-balance-sheet", "Balance sheet", "erp-finance/balance-sheet", Parent = "finance", Order = 14)]
[assembly: MenuLink("erp-finance-profit-loss", "Profit and loss", "erp-finance/profit-loss", Parent = "finance", Order = 15)]
