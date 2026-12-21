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

/// <summary>What a control account holds the total of: only documents post to it, each line with its party.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<AccountControl>))]
public enum AccountControl
{
    /// <summary>An ordinary account.</summary>
    None = 0,
    Receivables = 1,
    Payables = 2,

    /// <summary>The stock Inventory holds: only Inventory's postings reach it, and the period close compares it with Inventory's stock value.</summary>
    Inventory = 3,

    /// <summary>Goods received, not invoiced: credited by Inventory's receipts against an order, debited by the bills that match them.</summary>
    GoodsReceived = 4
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

    /// <summary>Set for a control account: manual entries are refused, and every line has a party.</summary>
    public AccountControl Control { get; private set; }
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

    public void Update(string? nameEn, string? nameAr, bool isGroup, bool isActive, string? parentCode, AccountControl control = AccountControl.None)
    {
        if (!Enum.IsDefined(control)) throw new DomainException("Choose a control kind that exists.");
        if (control == AccountControl.Receivables && Type != AccountType.Asset)
            throw new DomainException("Receivables are an asset, so only an asset account is their control account.");
        if (control == AccountControl.Payables && Type != AccountType.Liability)
            throw new DomainException("Payables are a liability, so only a liability account is their control account.");
        if (control == AccountControl.Inventory && Type != AccountType.Asset)
            throw new DomainException("Stock is an asset, so only an asset account is an inventory control account.");
        if (control == AccountControl.GoodsReceived && Type != AccountType.Liability)
            throw new DomainException("Goods received, not invoiced, is owed to suppliers, so only a liability account is its control account.");
        if (control != AccountControl.None && isGroup) throw new DomainException("A group takes no entries, so it cannot be a control account.");
        Control = control;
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
