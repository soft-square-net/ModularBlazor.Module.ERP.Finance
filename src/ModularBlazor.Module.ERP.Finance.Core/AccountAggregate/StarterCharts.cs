namespace ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;

/// <summary>One account of a starter chart. An accountant adjusts the chart before using it.</summary>
public sealed record StarterAccount(string Code, string NameEn, string NameAr, AccountType Type, bool IsGroup, string? Parent);

public static class StarterCharts
{
    public const string Services = "services";
    public const string Trading = "trading";

    public static IReadOnlyList<string> Keys { get; } = [Services, Trading];

    /// <summary>Parents come before their accounts.</summary>
    public static IReadOnlyList<StarterAccount>? Find(string key) => key switch
    {
        Services => Common,
        Trading => [.. Common, .. Goods],
        _ => null
    };

    private static StarterAccount G(string code, string en, string ar, AccountType type, string? parent = null) => new(code, en, ar, type, true, parent);
    private static StarterAccount A(string code, string en, string ar, AccountType type, string parent) => new(code, en, ar, type, false, parent);

    private static readonly IReadOnlyList<StarterAccount> Common =
    [
        G("1", "Assets", "الأصول", AccountType.Asset),
        G("11", "Current assets", "الأصول المتداولة", AccountType.Asset, "1"),
        A("1101", "Cash on hand", "النقدية بالخزينة", AccountType.Asset, "11"),
        A("1102", "Banks", "البنوك", AccountType.Asset, "11"),
        A("1103", "Receivables", "العملاء", AccountType.Asset, "11"),
        A("1104", "Prepaid expenses", "مصروفات مدفوعة مقدماً", AccountType.Asset, "11"),
        A("1105", "Input tax", "ضريبة المدخلات", AccountType.Asset, "11"),
        G("12", "Fixed assets", "الأصول الثابتة", AccountType.Asset, "1"),
        A("1201", "Furniture and equipment", "الأثاث والمعدات", AccountType.Asset, "12"),
        A("1202", "Accumulated depreciation", "مجمع الإهلاك", AccountType.Asset, "12"),

        G("2", "Liabilities", "الخصوم", AccountType.Liability),
        G("21", "Current liabilities", "الخصوم المتداولة", AccountType.Liability, "2"),
        A("2101", "Payables", "الموردون", AccountType.Liability, "21"),
        A("2102", "Output tax", "ضريبة المخرجات", AccountType.Liability, "21"),
        A("2103", "Accrued expenses", "مصروفات مستحقة", AccountType.Liability, "21"),
        A("2104", "Net pay due", "أجور مستحقة", AccountType.Liability, "21"),
        A("2105", "Payroll tax due", "ضريبة كسب العمل المستحقة", AccountType.Liability, "21"),
        A("2106", "Social insurance due", "التأمينات الاجتماعية المستحقة", AccountType.Liability, "21"),

        G("3", "Equity", "حقوق الملكية", AccountType.Equity),
        A("3101", "Capital", "رأس المال", AccountType.Equity, "3"),
        A("3102", "Retained earnings", "الأرباح المرحلة", AccountType.Equity, "3"),

        G("4", "Revenue", "الإيرادات", AccountType.Revenue),
        A("4101", "Service revenue", "إيرادات الخدمات", AccountType.Revenue, "4"),
        A("4102", "Other revenue", "إيرادات أخرى", AccountType.Revenue, "4"),

        G("5", "Expenses", "المصروفات", AccountType.Expense),
        A("5101", "Salaries", "المرتبات", AccountType.Expense, "5"),
        A("5102", "Rent", "الإيجار", AccountType.Expense, "5"),
        A("5103", "Utilities", "المرافق", AccountType.Expense, "5"),
        A("5104", "Depreciation", "الإهلاك", AccountType.Expense, "5"),
        A("5105", "Bank charges", "مصاريف بنكية", AccountType.Expense, "5"),
        A("5106", "Exchange differences", "فروق العملة", AccountType.Expense, "5"),
        A("5107", "Rounding differences", "فروق التقريب", AccountType.Expense, "5"),
        A("5199", "Other expenses", "مصروفات أخرى", AccountType.Expense, "5")
    ];

    private static readonly IReadOnlyList<StarterAccount> Goods =
    [
        A("1106", "Inventory", "المخزون", AccountType.Asset, "11"),
        A("2107", "Goods received, not invoiced", "بضاعة مستلمة لم تصل فاتورتها", AccountType.Liability, "21"),
        A("4103", "Sales", "المبيعات", AccountType.Revenue, "4"),
        A("5108", "Cost of sales", "تكلفة المبيعات", AccountType.Expense, "5")
    ];
}
