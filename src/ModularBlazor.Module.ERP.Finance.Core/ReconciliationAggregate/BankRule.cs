namespace ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<RuleDirection>))]
public enum RuleDirection
{
    Any = 1,

    /// <summary>Money in (interest, refunds).</summary>
    In = 2,

    /// <summary>Money out (fees, charges).</summary>
    Out = 3
}

/// <summary>
/// A rule of a bank account for lines nobody matches: a statement line whose description or reference holds the text (and goes the
/// right way) gets a draft entry between the bank and the rule's account. Rules are tried oldest first; the first that fits wins.
/// The account is checked where the rule is written (it needs the chart).
/// </summary>
public sealed class BankRule : AggregateRoot<int>, ITenantOwned
{
    public const int ContainsMaxLength = 100;
    public const int DescriptionMaxLength = 200;

    private BankRule() { } // EF Core

    public string TenantId { get; set; } = "";
    public string CompanyCode { get; private set; } = "";
    public string BankAccountCode { get; private set; } = "";

    /// <summary>The text to look for, in capitals-insensitive form, in the line's description or reference.</summary>
    public string Contains { get; private set; } = "";

    public RuleDirection Direction { get; private set; }
    public string AccountCode { get; private set; } = "";

    /// <summary>The entry's text; the line's own description when empty.</summary>
    public string? Description { get; private set; }

    public int Version { get; private set; }

    public static BankRule Create(string companyCode, string bankAccountCode, string? contains, RuleDirection direction, string accountCode, string? description)
    {
        var rule = new BankRule { CompanyCode = companyCode, BankAccountCode = bankAccountCode };
        rule.Set(contains, direction, accountCode, description);
        return rule;
    }

    public void Update(string? contains, RuleDirection direction, string accountCode, string? description)
    {
        Set(contains, direction, accountCode, description);
        Version++;
    }

    private void Set(string? contains, RuleDirection direction, string accountCode, string? description)
    {
        var text = contains?.Trim() ?? "";
        if (text.Length == 0 || text.Length > ContainsMaxLength) throw new DomainException($"The text to look for is 1 to {ContainsMaxLength} characters.");
        if (!Enum.IsDefined(direction)) throw new DomainException("Choose money in, money out or either.");
        var note = description?.Trim() ?? "";
        if (note.Length > DescriptionMaxLength) throw new DomainException($"The entry text is at most {DescriptionMaxLength} characters.");
        (Contains, Direction, AccountCode, Description) = (text, direction, Rules.AccountCode(accountCode), note.Length == 0 ? null : note);
    }

    public bool Applies(StatementLine line) =>
        (Direction == RuleDirection.Any || (Direction == RuleDirection.In) == (line.Amount > 0))
        && line.Amount != 0
        && (line.Description.Contains(Contains, StringComparison.OrdinalIgnoreCase) || (line.Reference?.Contains(Contains, StringComparison.OrdinalIgnoreCase) ?? false));
}

public sealed class BankRulesSpec : Specification<BankRule>
{
    public BankRulesSpec(string companyCode, string? bankAccountCode) =>
        Query.Where(r => r.CompanyCode == companyCode && (bankAccountCode == null || r.BankAccountCode == bankAccountCode)).OrderBy(r => r.Id);
}

public sealed class BankRuleSpec : SingleResultSpecification<BankRule>
{
    public BankRuleSpec(string companyCode, int id) => Query.Where(r => r.CompanyCode == companyCode && r.Id == id);
}
