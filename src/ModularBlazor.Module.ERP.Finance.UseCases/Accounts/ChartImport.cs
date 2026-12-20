using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

public sealed record ImportProblem(int Row, string Message);

/// <param name="Added">Accounts the file adds (or added).</param>
/// <param name="Skipped">Codes already in the chart, left as they are.</param>
/// <param name="Problems">Anything here means nothing was saved.</param>
public sealed record ImportResult(int Added, IReadOnlyList<string> Skipped, IReadOnlyList<ImportProblem> Problems, bool Saved);

/// <summary>
/// Turns rows into accounts. The first row names the columns: Code, Name (English), Name (Arabic), Parent, Type, Group.
/// A child may come before its parent. The type may be left out under a parent, and an account that others name as
/// their parent is a group.
/// </summary>
internal static class ChartImport
{
    private sealed record Row(int Number, string Code, string NameEn, string NameAr, string Parent, string Type, string Group);

    private static readonly Dictionary<string, string[]> Headers = new()
    {
        ["code"] = ["code", "account code", "رقم الحساب", "الكود"],
        ["en"] = ["name (english)", "name", "english name", "nameen", "الاسم بالإنجليزية"],
        ["ar"] = ["name (arabic)", "arabic name", "namear", "الاسم", "اسم الحساب", "الاسم بالعربية"],
        ["parent"] = ["parent", "parent code", "الحساب الرئيسي"],
        ["type"] = ["type", "النوع"],
        ["group"] = ["group", "is group", "رئيسي", "تجميعي"]
    };

    public static (List<Account> Accounts, List<string> Skipped, List<ImportProblem> Problems) Build(
        string company, IReadOnlyList<IReadOnlyList<string>> sheet, IReadOnlyDictionary<string, Account> chart)
    {
        List<Account> accounts = [];
        List<string> skipped = [];
        List<ImportProblem> problems = [];
        if (sheet.Count < 2) return (accounts, skipped, [new(1, "The file has no accounts.")]);

        var names = sheet[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        var columns = Headers.ToDictionary(h => h.Key, h => names.FindIndex(h.Value.Contains));
        if (columns["code"] < 0 || (columns["en"] < 0 && columns["ar"] < 0))
            return (accounts, skipped, [new(1, "The first row must name a Code column and a name column.")]);

        string Cell(IReadOnlyList<string> row, string column) =>
            columns[column] >= 0 && columns[column] < row.Count ? row[columns[column]].Trim() : "";

        Dictionary<string, Row> rows = new(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < sheet.Count; i++)
        {
            var row = new Row(i + 1, Cell(sheet[i], "code").ToUpperInvariant(), Cell(sheet[i], "en"), Cell(sheet[i], "ar"),
                Cell(sheet[i], "parent").ToUpperInvariant(), Cell(sheet[i], "type"), Cell(sheet[i], "group"));
            if (row.Code.Length == 0) problems.Add(new(row.Number, "The code is missing."));
            else if (chart.ContainsKey(row.Code)) skipped.Add(row.Code);
            else if (!rows.TryAdd(row.Code, row)) problems.Add(new(row.Number, $"{row.Code} is in the file twice."));
        }

        var parents = rows.Values.Select(r => r.Parent).Where(p => p.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Account> result = new(chart);
        List<(int Row, Account Account)> added = [];
        foreach (var row in rows.Values)
        {
            var type = TypeOf(row);
            if (type is null)
            {
                problems.Add(new(row.Number, row.Type.Length == 0
                    ? "The type is missing, and no parent gives one."
                    : $"'{row.Type}' is not a type: asset, liability, equity, revenue or expense."));
                continue;
            }
            try
            {
                var isGroup = parents.Contains(row.Code) || row.Group.ToLowerInvariant() is "yes" or "true" or "1" or "نعم";
                var account = Account.Create(company, row.Code, row.NameEn, row.NameAr, type.Value, isGroup, row.Parent);
                result[account.Code] = account;
                added.Add((row.Number, account));
            }
            catch (DomainException e)
            {
                problems.Add(new(row.Number, e.Message));
            }
        }

        // A row that failed would also fail its children with "no such account": report the causes first.
        if (problems.Count == 0)
            foreach (var (number, account) in added)
                if (ChartRules.Check(account, result) is { } wrong) problems.Add(new(number, wrong));

        accounts.AddRange(added.Select(a => a.Account));
        return (accounts, skipped, [.. problems.OrderBy(p => p.Row)]);

        AccountType? TypeOf(Row row)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (seen.Add(row.Code))
            {
                if (row.Type.Length > 0) return Parse(row.Type);
                if (chart.TryGetValue(row.Parent, out var existing)) return existing.Type;
                if (!rows.TryGetValue(row.Parent, out var parent)) break;
                row = parent;
            }
            return null;
        }
    }

    private static AccountType? Parse(string type) => type.Trim().ToLowerInvariant() switch
    {
        "asset" or "assets" or "أصول" or "الأصول" => AccountType.Asset,
        "liability" or "liabilities" or "خصوم" or "الخصوم" => AccountType.Liability,
        "equity" or "حقوق ملكية" or "حقوق الملكية" => AccountType.Equity,
        "revenue" or "income" or "إيرادات" or "الإيرادات" => AccountType.Revenue,
        "expense" or "expenses" or "مصروفات" or "المصروفات" => AccountType.Expense,
        _ => null
    };
}
