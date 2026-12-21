namespace ModularBlazor.Module.ERP.Finance.UseCases.Sales;

/// <summary>A party as MasterData describes it; Finance keeps no copy, it asks as the caller.</summary>
public sealed record PartyInfo(
    string Code, string NameEn, string NameAr, bool IsCustomer, bool IsSupplier, string? TaxRegistrationNumber,
    string? PaymentTermCode, bool IsActive);

/// <param name="Kind">"Vat", "Exempt" or "Withholding".</param>
public sealed record TaxCodeInfo(string Code, string NameEn, string NameAr, string Kind, decimal Rate, bool IsActive);

public sealed record PaymentTermInfo(string Code, string NameEn, string NameAr, int DueDays, bool FromEndOfMonth, bool IsActive)
{
    public DateOnly DueDate(DateOnly date)
    {
        var start = FromEndOfMonth ? new DateOnly(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month)) : date;
        return start.AddDays(DueDays);
    }
}

public interface IPartyLookup
{
    /// <summary>Null: MasterData has no such party, or the caller may not see it.</summary>
    /// <exception cref="MasterDataUnavailableException">MasterData could not be asked.</exception>
    Task<PartyInfo?> FindAsync(string code, CancellationToken ct);

    /// <summary>Active customers matching a text in their code or name, a page of them.</summary>
    Task<IReadOnlyList<PartyInfo>> SearchCustomersAsync(string? text, int take, CancellationToken ct);

    /// <summary>Active suppliers matching a text in their code or name.</summary>
    Task<IReadOnlyList<PartyInfo>> SearchSuppliersAsync(string? text, int take, CancellationToken ct);
}

public interface ITaxCodeLookup
{
    /// <exception cref="MasterDataUnavailableException">MasterData could not be asked.</exception>
    Task<IReadOnlyList<TaxCodeInfo>> ListAsync(CancellationToken ct);
}

public interface IPaymentTermLookup
{
    /// <exception cref="MasterDataUnavailableException">MasterData could not be asked.</exception>
    Task<PaymentTermInfo?> FindAsync(string code, CancellationToken ct);
}
