namespace ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<AccountType>))]
public enum AccountType
{
    Asset = 1,
    Liability = 2,
    Equity = 3,
    Revenue = 4,
    Expense = 5
}

/// <summary>
/// One account of a company's chart. A group holds other accounts and takes no entries; a posting account takes entries
/// and holds nothing. The code and the type never change: documents and reports rely on them.
/// </summary>
public sealed class Account : AggregateRoot<int>, ITenantOwned
{
    public const int MaxDepth = 8;

    private Account() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string Code { get; private set; } = "";
    public string NameEn { get; private set; } = "";
    public string NameAr { get; private set; } = "";
    public AccountType Type { get; private set; }
    public string? ParentCode { get; private set; }
    public bool IsGroup { get; private set; }
    public bool IsActive { get; private set; }
    public int Version { get; private set; }

    public static Account Create(string companyCode, string code, string? nameEn, string? nameAr, AccountType type, bool isGroup, string? parentCode = null)
    {
        if (!Enum.IsDefined(type)) throw new DomainException("An account is an asset, liability, equity, revenue or expense.");
        var account = new Account
        {
            CompanyCode = companyCode, Code = Rules.AccountCode(code), Type = type, IsGroup = isGroup, IsActive = true,
            ParentCode = string.IsNullOrWhiteSpace(parentCode) ? null : Rules.AccountCode(parentCode)
        };
        (account.NameEn, account.NameAr) = Rules.Names(nameEn, nameAr);
        return account;
    }

    public void Update(string? nameEn, string? nameAr, bool isGroup, bool isActive, string? parentCode)
    {
        (NameEn, NameAr) = Rules.Names(nameEn, nameAr);
        ParentCode = string.IsNullOrWhiteSpace(parentCode) ? null : Rules.AccountCode(parentCode);
        (IsGroup, IsActive) = (isGroup, isActive);
        Version++;
    }
}

/// <summary>The rules that need the whole chart. <c>chart</c> is every account of one company, as it would be saved.</summary>
public static class ChartRules
{
    /// <summary>The first thing wrong with <paramref name="account"/> in its chart, or null.</summary>
    public static string? Check(Account account, IReadOnlyDictionary<string, Account> chart)
    {
        var depth = 1;
        var seen = new HashSet<string> { account.Code };
        for (var current = account; current.ParentCode is { } parentCode; depth++)
        {
            if (!chart.TryGetValue(parentCode, out var parent)) return $"There is no account {parentCode}.";
            if (!parent.IsGroup) return $"{parent.Code} is a posting account, so it cannot hold accounts.";
            if (parent.Type != account.Type) return $"{account.Code} is under {parent.Code}, which is of another type.";
            if (!seen.Add(parent.Code)) return $"{account.Code} would be under itself.";
            current = parent;
        }
        if (depth > Account.MaxDepth) return $"A chart is at most {Account.MaxDepth} levels deep.";
        return !account.IsGroup && chart.Values.Any(a => a.ParentCode == account.Code)
            ? $"{account.Code} holds accounts, so it stays a group."
            : null;
    }
}

/// <summary>A company's chart, by code, tracked.</summary>
public sealed class ChartSpec : Specification<Account>
{
    public ChartSpec(string companyCode) => Query.Where(a => a.CompanyCode == companyCode).OrderBy(a => a.Code);
}
