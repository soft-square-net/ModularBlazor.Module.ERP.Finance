namespace ModularBlazor.Module.ERP.Finance.UseCases;

/// <summary>
/// The module's integration events. Never change a published version's data: add a <c>v2</c> next to it.
/// </summary>
public static class FinanceEvents
{
    public const string AccountChanged = "erp-finance.account-changed.v1";

    /// <summary>A bank account or cash box was made or changed: which ledger account holds its balance (bank accounts cannot be deleted).</summary>
    public const string BankAccountChanged = "erp-finance.bank-account-changed.v1";

    /// <summary>A bank statement was signed off as reconciled, or a signed one was reopened.</summary>
    public const string BankReconciled = "erp-finance.bank-reconciled.v1";

    /// <summary>A period was made or its status changed.</summary>
    public const string PeriodChanged = "erp-finance.period-changed.v1";

    /// <summary>A journal entry was posted, a reversal too.</summary>
    public const string JournalPosted = "erp-finance.journal-posted.v1";

    /// <summary>A customer invoice or credit note was posted.</summary>
    public const string SalesPosted = "erp-finance.sales-posted.v1";

    /// <summary>A receipt or payment was posted.</summary>
    public const string TreasuryPosted = "erp-finance.treasury-posted.v1";

    /// <summary>A supplier bill or debit note was posted.</summary>
    public const string PurchasePosted = "erp-finance.purchase-posted.v1";

    /// <summary>The tax of a posted supplier bill or debit note, or the withholding of a posted receipt or payment, by tax code (for the Tax module; <c>purchase-posted</c> and <c>treasury-posted</c> carry totals only).</summary>
    public const string TaxPosted = "erp-finance.tax-posted.v1";

    /// <summary>A draft sales document that had a reference was deleted (its maker, a module that asked for it through the API, frees what it billed).</summary>
    public const string SalesDraftRemoved = "erp-finance.sales-draft-removed.v1";

    /// <summary>A posted bill billed received goods of Purchasing orders.</summary>
    public const string OrderBilled = "erp-finance.order-billed.v1";

    /// <summary>A posted invoice billed delivered goods of Sales orders.</summary>
    public const string OrderInvoiced = "erp-finance.order-invoiced.v1";

    /// <summary>Sales' orders, to match invoices to them.</summary>
    public const string SalesOrderChanged = "erp-sales.order-changed.v1";

    /// <summary>Purchasing's orders, to match bills to them.</summary>
    public const string PurchasingOrderChanged = "erp-purchasing.order-changed.v1";

    /// <summary>The answers to a module's posting request.</summary>
    public const string EntryPosted = "erp-finance.entry-posted.v1";
    public const string PostingRejected = "erp-finance.posting-rejected.v1";

    /// <summary>What modules ask Finance to book.</summary>
    public const string PostingRequested = "erp-*.posting-requested.v1";

    /// <summary>MasterData's companies, to keep this module's copy.</summary>
    public const string CompanyChanged = "erp-masterdata.company-changed.v1";

    /// <summary>MasterData's currencies and daily rates, to keep this module's copies for foreign-currency entries.</summary>
    public const string CurrencyChanged = "erp-masterdata.currency-changed.v1";
    public const string ExchangeRateChanged = "erp-masterdata.exchange-rate-changed.v1";

    /// <summary>Where e-invoicing's submission of a posted sales document ended (valid, rejected, cancelled); kept on the document.</summary>
    public const string EtaDocumentDecided = "erp-einvoicing.document-decided.v1";

    /// <summary>The patterns this module handles (the manifest's <c>Subscriptions</c>).</summary>
    public static IReadOnlyList<string> Subscriptions { get; } = [CompanyChanged, CurrencyChanged, ExchangeRateChanged, PurchasingOrderChanged, SalesOrderChanged, PostingRequested, EtaDocumentDecided];
}

/// <summary><see cref="Removed"/>: the company's chart no longer has the account.</summary>
public sealed record AccountChanged(
    string CompanyCode, string Code, string NameEn, string NameAr, string Type, string? ParentCode, bool IsGroup,
    bool IsActive, bool Removed, int Version);

/// <param name="LedgerAccount">The ledger account that holds the balance.</param>
public sealed record BankAccountChanged(
    string CompanyCode, string Code, string NameEn, string NameAr, string LedgerAccount, bool IsActive, int Version);

/// <summary>
/// A bank statement's reconciliation was signed off (<paramref name="Signed"/> true) or reopened (false). <paramref name="Difference"/> is what the books and the bank
/// differed by at sign-off (zero when they agreed; the signer's <paramref name="Reason"/> says why when not), and for a reopening the reason it was reopened.
/// </summary>
public sealed record BankReconciled(
    string CompanyCode, string BankAccountCode, int StatementId, DateOnly FromDate, DateOnly ToDate, decimal? OpeningBalance, decimal ClosingBalance,
    decimal Difference, bool Signed, string? By, DateTimeOffset At, string? Reason, int Version);

public sealed record PeriodChanged(string CompanyCode, string Year, int Number, DateOnly StartDate, DateOnly EndDate, string Status);

public sealed record JournalPostedLine(string Account, decimal Debit, decimal Credit);

public sealed record JournalPosted(
    string CompanyCode, string Number, DateOnly Date, string Currency, string? ReversesNumber, IReadOnlyList<JournalPostedLine> Lines);

/// <param name="Kind">"invoice" or "credit-note".</param>
/// <param name="Replayed">True when the event is sent again by an admin's replay of what was already posted (not when the document was posted). A module that acts on a
/// new document (queueing it for the tax authority, say) must not act on a replayed one.</param>
public sealed record SalesPosted(
    string CompanyCode, string Kind, string Number, DateOnly Date, DateOnly DueDate, string PartyCode, string Currency,
    decimal Net, decimal Tax, decimal Gross, string EntryNumber, string? OriginalNumber,
    IReadOnlyList<SalesPostedLine>? Lines = null, string? PartyNameEn = null, string? PartyNameAr = null, string? PartyTaxNumber = null,
    DateTimeOffset? PostedAt = null, bool? Replayed = null, string? Reference = null,
    string? ForeignCurrency = null, decimal? ForeignGross = null, decimal? ExchangeRate = null);

/// <summary><c>erp-finance.sales-draft-removed.v1</c>: a draft invoice or credit note with a reference was deleted.</summary>
public sealed record SalesDraftRemoved(string CompanyCode, string Reference);

/// <summary>A line of a posted sales document. <c>ItemCode</c> is MasterData's item, null for a line that names none.</summary>
public sealed record SalesPostedLine(
    int LineNumber, string? ItemCode, string Description, decimal Quantity, decimal UnitPrice, decimal DiscountPercent, string? TaxCode, decimal TaxRate,
    decimal Net, decimal Tax);

/// <param name="Kind">"bill" or "debit-note".</param>
/// <param name="SupplierNumber">The number on the supplier's own document.</param>
public sealed record PurchasePosted(
    string CompanyCode, string Kind, string Number, string SupplierNumber, DateOnly Date, DateOnly DueDate, string PartyCode, string Currency,
    decimal Net, decimal Tax, decimal Gross, string EntryNumber, string? OriginalNumber, IReadOnlyList<PurchasePostedProject>? Projects = null,
    string? ForeignCurrency = null, decimal? ForeignGross = null, decimal? ExchangeRate = null);

/// <summary>What the bill's lines that name a project cost that project, before tax. A debit note takes it back, so its amount is negative.</summary>
public sealed record PurchasePostedProject(string ProjectCode, decimal Net);

/// <param name="Kind">"receipt" or "payment".</param>
/// <param name="Amount">The money through the bank account.</param>
/// <param name="Advance">What no invoice or bill took.</param>
public sealed record TreasuryPosted(
    string CompanyCode, string Kind, string Number, DateOnly Date, string PartyCode, string BankAccountCode, string Currency, decimal Amount,
    decimal WithholdingAmount, decimal Advance, string EntryNumber, IReadOnlyList<Treasury.AllocationDto> Allocations);

/// <summary>One line of a bill or debit note: its tax code (null when none was set), the rate kept on the line and its net and tax, always positive (the kind says whether it adds or takes back).</summary>
public sealed record TaxPostedLine(int LineNumber, string? TaxCode, decimal Rate, decimal Net, decimal Tax);

/// <summary>The withholding of a receipt or payment: the code, its rate (a percentage), the amount the rate was applied to and the amount withheld.</summary>
public sealed record TaxPostedWithholding(string Code, decimal Rate, decimal Base, decimal Amount);

/// <summary>
/// <c>erp-finance.tax-posted.v1</c>: sent for every posted bill and debit note (<paramref name="Lines"/>, even when no line has tax) and for every posted receipt and payment that withheld tax
/// (<paramref name="Withholding"/>). Amounts are in the company's currency (Finance books in it only). <paramref name="Replayed"/> is true when an admin's replay sends it again.
/// </summary>
/// <param name="Kind">"bill", "debit-note", "receipt" or "payment".</param>
public sealed record TaxPosted(
    string CompanyCode, string Kind, string Number, DateOnly Date, string PartyCode, string? PartyNameEn, string? PartyNameAr, string? PartyTaxNumber,
    string Currency, string EntryNumber, IReadOnlyList<TaxPostedLine> Lines, TaxPostedWithholding? Withholding, DateTimeOffset? PostedAt, bool? Replayed);

/// <summary>This module's copy of <c>erp-purchasing.order-changed.v1</c> (lines with what was received).</summary>
public sealed record PurchasingOrderLine(int LineNumber, string ItemCode, string? Description, decimal Quantity, decimal UnitPrice, decimal ReceivedQuantity);

public sealed record PurchasingOrderChanged(
    string CompanyCode, string Number, int Revision, string Status, string SupplierCode, string Currency, DateOnly OrderDate, DateOnly? ExpectedDate,
    decimal Total, IReadOnlyList<PurchasingOrderLine> Lines, int Version);

/// <param name="Net">What the bill line charged (after discount, before tax).</param>
/// <param name="MatchedValue">What it cleared of goods received not invoiced: the quantity at the order's price.</param>
public sealed record OrderBilledLine(string OrderNumber, int OrderLine, decimal Quantity, decimal Net, decimal MatchedValue);

/// <summary><c>erp-finance.order-billed.v1</c>: the posted bill, and for each matched line the order line, the quantity and the amounts.</summary>
public sealed record OrderBilled(string CompanyCode, string BillNumber, string SupplierNumber, string PartyCode, IReadOnlyList<OrderBilledLine> Lines);

/// <summary>This module's copy of <c>erp-sales.order-changed.v1</c> (lines with what was delivered).</summary>
public sealed record SalesOrderLineChanged(int LineNumber, string ItemCode, string? Description, decimal Quantity, decimal UnitPrice, decimal DeliveredQuantity = 0m);

public sealed record SalesOrderChanged(
    string CompanyCode, string Number, int Revision, string Status, string CustomerCode, string Currency, DateOnly OrderDate, DateOnly? PromisedDate,
    decimal Total, IReadOnlyList<SalesOrderLineChanged> Lines, int Version);

/// <param name="Net">What the invoice line charged (after discount, before tax).</param>
public sealed record OrderInvoicedLine(string OrderNumber, int OrderLine, decimal Quantity, decimal Net);

/// <summary><c>erp-finance.order-invoiced.v1</c>: the posted invoice, and for each matched line the order line, the quantity and the amount.</summary>
public sealed record OrderInvoiced(string CompanyCode, string InvoiceNumber, string PartyCode, IReadOnlyList<OrderInvoicedLine> Lines);

/// <summary>This module's copy of <c>erp-einvoicing.document-decided.v1</c>.</summary>
/// <param name="Status">"valid", "rejected" or "cancelled".</param>
public sealed record EtaDocumentDecided(
    string CompanyCode, string DocumentNumber, string Kind, string Status, string? EtaUuid, string? EtaLongId, string? ShareUrl, string? Reasons, DateTimeOffset DecidedAt);
