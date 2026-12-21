namespace ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<BankAccountKind>))]
public enum BankAccountKind
{
    Bank = 1,
    Cash = 2
}

/// <summary>
/// A bank account or a cash box of a company. It names the ledger account that holds its balance; receipts and payments
/// are made through it. The ledger account is checked where the account is written (it needs the chart).
/// </summary>
public sealed class BankAccount : AggregateRoot<int>, ITenantOwned
{
    public const int AccountNumberMaxLength = 50;

    private BankAccount() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string Code { get; private set; } = "";
    public string NameEn { get; private set; } = "";
    public string NameAr { get; private set; } = "";
    public BankAccountKind Kind { get; private set; }

    /// <summary>The ledger account that holds the balance.</summary>
    public string AccountCode { get; private set; } = "";

    /// <summary>The number at the bank (an IBAN, for example); empty for a cash box.</summary>
    public string? AccountNumber { get; private set; }

    public bool IsActive { get; private set; }
    public int Version { get; private set; }

    public static BankAccount Create(string companyCode, string code, string? nameEn, string? nameAr, BankAccountKind kind, string accountCode, string? accountNumber)
    {
        var bank = new BankAccount { CompanyCode = companyCode, Code = Rules.AccountCode(code), IsActive = true };
        bank.Set(nameEn, nameAr, kind, accountCode, accountNumber);
        return bank;
    }

    public void Update(string? nameEn, string? nameAr, BankAccountKind kind, string accountCode, string? accountNumber, bool isActive)
    {
        Set(nameEn, nameAr, kind, accountCode, accountNumber);
        IsActive = isActive;
        Version++;
    }

    private void Set(string? nameEn, string? nameAr, BankAccountKind kind, string accountCode, string? accountNumber)
    {
        if (!Enum.IsDefined(kind)) throw new DomainException("Choose a bank account or a cash box.");
        var number = accountNumber?.Trim() ?? "";
        if (number.Length > AccountNumberMaxLength) throw new DomainException($"The account number is at most {AccountNumberMaxLength} characters.");
        (NameEn, NameAr) = Rules.Names(nameEn, nameAr);
        (Kind, AccountCode, AccountNumber) = (kind, Rules.AccountCode(accountCode), kind == BankAccountKind.Cash || number.Length == 0 ? null : number);
    }
}

public sealed class BankAccountsSpec : Specification<BankAccount>
{
    public BankAccountsSpec(string companyCode) => Query.Where(b => b.CompanyCode == companyCode).OrderBy(b => b.Code);
}

public sealed class BankAccountSpec : SingleResultSpecification<BankAccount>
{
    public BankAccountSpec(string companyCode, string code) => Query.Where(b => b.CompanyCode == companyCode && b.Code == code);
}
