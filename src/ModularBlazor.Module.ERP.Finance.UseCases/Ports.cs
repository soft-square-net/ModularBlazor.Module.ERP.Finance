using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;

namespace ModularBlazor.Module.ERP.Finance.UseCases;

public sealed record CompanyInfo(string Code, string NameEn, string NameAr, string BaseCurrency, bool IsActive, int Version);

public interface ICompanyLookup
{
    /// <summary>Null: MasterData has no such company, or the caller may not see it.</summary>
    /// <exception cref="MasterDataUnavailableException">MasterData could not be asked.</exception>
    Task<CompanyInfo?> FindAsync(string code, CancellationToken ct);
}

public sealed class MasterDataUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>What Inventory holds at the end of a day: the stock's value, and the value of the receipts against orders (goods received, not invoiced).</summary>
public sealed record StockTotals(decimal StockValue, decimal ReceivedValue);

/// <summary>Inventory's stock value, asked through its API as the caller, when a period is checked for closing.</summary>
public interface IStockValueSource
{
    /// <summary>Null: Inventory has no such company, or the caller may not see it.</summary>
    /// <exception cref="InventoryUnavailableException">Inventory could not be asked.</exception>
    Task<StockTotals?> TotalsAsync(string company, DateOnly asOf, CancellationToken ct);
}

public sealed class InventoryUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

internal static class Stale
{
    public static string Message(string what) => $"{what} was changed by someone else; reload it and try again.";
}

/// <summary>Gives documents their numbers (journal entries first), per company, kind and fiscal year, without gaps.</summary>
public interface IDocumentNumbers
{
    /// <summary>
    /// The next number, such as "JV-2027-000001". Call it inside the transaction that saves the document: the counter
    /// stays locked until that commits, and a rollback gives the number back.
    /// </summary>
    Task<string> NextAsync(string companyCode, string documentType, DateOnly date, CancellationToken ct);
}

/// <summary>A database transaction around several reads and writes.</summary>
public interface ITransactions
{
    /// <summary>Commits when the result is a success; anything else, and any exception, rolls everything back.</summary>
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct) where T : Ardalis.Result.IResult;
}

public sealed record PostingPeriod(string Year, int Number, PeriodStatus Status);

public interface IPostingPeriods
{
    /// <summary>
    /// The period holding a date, or null. Inside a transaction: the year stays locked until it ends, so a change of
    /// the period's status waits for the entry being posted.
    /// </summary>
    Task<PostingPeriod?> LockAsync(string companyCode, DateOnly date, CancellationToken ct);
}
