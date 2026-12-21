namespace ModularBlazor.Module.ERP.Finance.UseCases;

/// <summary>
/// The module's integration events. Never change a published version's data: add a <c>v2</c> next to it.
/// </summary>
public static class FinanceEvents
{
    public const string AccountChanged = "erp-finance.account-changed.v1";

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

    /// <summary>The answers to a module's posting request.</summary>
    public const string EntryPosted = "erp-finance.entry-posted.v1";
    public const string PostingRejected = "erp-finance.posting-rejected.v1";

    /// <summary>What modules ask Finance to book.</summary>
    public const string PostingRequested = "erp-*.posting-requested.v1";

    /// <summary>MasterData's companies, to keep this module's copy.</summary>
    public const string CompanyChanged = "erp-masterdata.company-changed.v1";

    /// <summary>The patterns this module handles (the manifest's <c>Subscriptions</c>).</summary>
    public static IReadOnlyList<string> Subscriptions { get; } = [CompanyChanged, PostingRequested];
}

/// <summary><see cref="Removed"/>: the company's chart no longer has the account.</summary>
public sealed record AccountChanged(
    string CompanyCode, string Code, string NameEn, string NameAr, string Type, string? ParentCode, bool IsGroup,
    bool IsActive, bool Removed, int Version);

public sealed record PeriodChanged(string CompanyCode, string Year, int Number, DateOnly StartDate, DateOnly EndDate, string Status);

public sealed record JournalPostedLine(string Account, decimal Debit, decimal Credit);

public sealed record JournalPosted(
    string CompanyCode, string Number, DateOnly Date, string Currency, string? ReversesNumber, IReadOnlyList<JournalPostedLine> Lines);

/// <param name="Kind">"invoice" or "credit-note".</param>
public sealed record SalesPosted(
    string CompanyCode, string Kind, string Number, DateOnly Date, DateOnly DueDate, string PartyCode, string Currency,
    decimal Net, decimal Tax, decimal Gross, string EntryNumber, string? OriginalNumber);

/// <param name="Kind">"bill" or "debit-note".</param>
/// <param name="SupplierNumber">The number on the supplier's own document.</param>
public sealed record PurchasePosted(
    string CompanyCode, string Kind, string Number, string SupplierNumber, DateOnly Date, DateOnly DueDate, string PartyCode, string Currency,
    decimal Net, decimal Tax, decimal Gross, string EntryNumber, string? OriginalNumber);

/// <param name="Kind">"receipt" or "payment".</param>
/// <param name="Amount">The money through the bank account.</param>
/// <param name="Advance">What no invoice or bill took.</param>
public sealed record TreasuryPosted(
    string CompanyCode, string Kind, string Number, DateOnly Date, string PartyCode, string BankAccountCode, string Currency, decimal Amount,
    decimal WithholdingAmount, decimal Advance, string EntryNumber, IReadOnlyList<Treasury.AllocationDto> Allocations);
