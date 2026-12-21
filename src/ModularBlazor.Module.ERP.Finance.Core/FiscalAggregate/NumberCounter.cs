namespace ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;

/// <summary>The documents Finance numbers. Later slices add bills and payments.</summary>
public static class DocumentTypes
{
    public const string Journal = "journal";
    public const string SalesInvoice = "sales-invoice";
    public const string CreditNote = "credit-note";
    public const string PurchaseBill = "purchase-bill";
    public const string DebitNote = "debit-note";
    public const string Receipt = "receipt";
    public const string Payment = "payment";

    public static IReadOnlyDictionary<string, string> DefaultPrefixes { get; } =
        new Dictionary<string, string> { [Journal] = "JV", [SalesInvoice] = "INV", [CreditNote] = "CN", [PurchaseBill] = "BILL", [DebitNote] = "DN", [Receipt] = "RCT", [Payment] = "PAY" };
}

/// <summary>
/// The numbers of one kind of document in one fiscal year. <see cref="LastNumber"/> only moves inside the transaction
/// that saves the numbered document, so there are no gaps.
/// </summary>
public sealed class NumberCounter : ITenantOwned
{
    public const int PrefixMaxLength = 10;
    public const int DocumentTypeMaxLength = 30;

    private NumberCounter() { } // EF Core

    internal NumberCounter(string documentType, string prefix) => (DocumentType, Prefix) = (documentType, CheckPrefix(prefix));

    public int Id { get; private set; }
    public string TenantId { get; set; } = "";
    public int FiscalYearId { get; private set; }
    public string DocumentType { get; private set; } = "";
    public string Prefix { get; internal set; } = "";
    public int LastNumber { get; private set; }

    public static string Format(string prefix, string yearCode, int number) => $"{prefix}-{yearCode}-{number:000000}";

    internal static string CheckPrefix(string? prefix)
    {
        var text = prefix?.Trim().ToUpperInvariant() ?? "";
        return text.Length is > 0 and <= PrefixMaxLength && text.All(char.IsAsciiLetterOrDigit)
            ? text
            : throw new DomainException($"A prefix is 1 to {PrefixMaxLength} English letters or digits.");
    }
}
