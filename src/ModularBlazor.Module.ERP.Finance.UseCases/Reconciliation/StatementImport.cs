using System.Globalization;
using ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;

/// <summary>
/// Turns the rows of a bank's file into statement lines. The first row names the columns: Date, Description, Reference
/// (optional), and either Amount (money in positive, out negative) or Debit and Credit. As on a bank's own statement,
/// Debit is money out of the account and Credit is money in.
/// </summary>
internal static class StatementImport
{
    private static readonly Dictionary<string, string[]> Headers = new()
    {
        ["date"] = ["date", "value date", "transaction date", "posting date", "التاريخ", "تاريخ"],
        ["description"] = ["description", "details", "narrative", "particulars", "البيان", "الوصف", "التفاصيل"],
        ["reference"] = ["reference", "ref", "reference number", "المرجع", "رقم المرجع"],
        ["debit"] = ["debit", "withdrawal", "withdrawals", "paid out", "مدين", "سحب", "مسحوبات"],
        ["credit"] = ["credit", "deposit", "deposits", "paid in", "دائن", "إيداع", "إيداعات"],
        ["amount"] = ["amount", "المبلغ"]
    };

    private static readonly string[] DateFormats =
        ["yyyy-MM-dd", "yyyy/MM/dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "dd.MM.yyyy", "d.M.yyyy"];

    public static (List<StatementLineInput> Lines, List<ImportProblem> Problems) Build(IReadOnlyList<IReadOnlyList<string>> sheet)
    {
        List<StatementLineInput> lines = [];
        List<ImportProblem> problems = [];
        if (sheet.Count == 0) return (lines, [new(1, "The file is empty.")]);

        var names = sheet[0].Select(c => c.Trim().ToLowerInvariant()).ToList();
        var columns = Headers.ToDictionary(h => h.Key, h => names.FindIndex(h.Value.Contains));
        if (columns["date"] < 0) problems.Add(new(1, "There is no Date column."));
        if (columns["amount"] < 0 && columns["debit"] < 0 && columns["credit"] < 0) problems.Add(new(1, "There is no Amount, or Debit and Credit, column."));
        if (problems.Count > 0) return (lines, problems);

        string Cell(IReadOnlyList<string> row, string key) => columns[key] >= 0 && columns[key] < row.Count ? row[columns[key]].Trim() : "";

        for (var i = 1; i < sheet.Count; i++)
        {
            var row = sheet[i];
            var number = i + 1;
            if (row.All(c => string.IsNullOrWhiteSpace(c))) continue;

            if (ParseDate(Cell(row, "date")) is not { } date)
            {
                problems.Add(new(number, $"The date \"{Cell(row, "date")}\" is not one this import reads (use yyyy-MM-dd or dd/MM/yyyy)."));
                continue;
            }

            decimal amount;
            if (columns["amount"] >= 0 && Cell(row, "amount").Length > 0)
            {
                if (ParseAmount(Cell(row, "amount")) is not { } value) { problems.Add(new(number, "The amount is not a number.")); continue; }
                amount = value;
            }
            else
            {
                var debit = Cell(row, "debit");
                var credit = Cell(row, "credit");
                decimal? out_ = debit.Length > 0 ? ParseAmount(debit) : 0m;
                decimal? in_ = credit.Length > 0 ? ParseAmount(credit) : 0m;
                if (out_ is null || in_ is null) { problems.Add(new(number, "An amount is not a number.")); continue; }
                if (out_ != 0 && in_ != 0) { problems.Add(new(number, "The line has both a debit and a credit.")); continue; }
                amount = Math.Abs(in_.Value) - Math.Abs(out_.Value);
            }
            if (amount == 0) { problems.Add(new(number, "The line has no amount.")); continue; }

            var description = Cell(row, "description");
            var reference = Cell(row, "reference");
            if (description.Length > BankStatement.DescriptionMaxLength || reference.Length > BankStatement.ReferenceMaxLength)
            {
                problems.Add(new(number, "A text on the line is too long."));
                continue;
            }
            lines.Add(new StatementLineInput(date, description, reference.Length == 0 ? null : reference, amount));
        }

        if (problems.Count == 0 && lines.Count == 0) problems.Add(new(1, "The file has no lines."));
        if (lines.Count > BankStatement.MaxLines) problems.Add(new(1, $"A statement has at most {BankStatement.MaxLines} lines."));
        return (lines, problems);
    }

    internal static DateOnly? ParseDate(string text)
    {
        text = text.Trim();
        if (DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
        // A date cell of an Excel workbook is its serial number.
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial) && serial is > 20_000 and < 80_000)
            return DateOnly.FromDateTime(DateTime.FromOADate(Math.Floor(serial)));
        return null;
    }

    internal static decimal? ParseAmount(string text)
    {
        text = text.Trim().Replace(",", "").Replace(" ", "");
        var negative = text.StartsWith('(') && text.EndsWith(')');
        if (negative) text = text[1..^1];
        return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? Math.Round(negative ? -value : value, 2, MidpointRounding.AwayFromZero)
            : null;
    }
}
