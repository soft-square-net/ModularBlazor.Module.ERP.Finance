namespace ModularBlazor.Module.ERP.Finance.UseCases;

public sealed record CompanyInfo(string Code, string NameEn, string NameAr, string BaseCurrency, bool IsActive, int Version);

public interface ICompanyLookup
{
    /// <summary>Null: MasterData has no such company, or the caller may not see it.</summary>
    /// <exception cref="MasterDataUnavailableException">MasterData could not be asked.</exception>
    Task<CompanyInfo?> FindAsync(string code, CancellationToken ct);
}

public sealed class MasterDataUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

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
