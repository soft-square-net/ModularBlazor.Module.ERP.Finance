using ModularBlazor.Module.ERP.Finance.UseCases.Reconciliation;
namespace ModularBlazor.Module.ERP.Finance.UseCases.Reports;

/// <summary>The reports as Excel workbooks, in Arabic (right to left) or English.</summary>
public static class ReportExports
{
    private static decimal? Debit(decimal signed) => signed > 0 ? signed : null;
    private static decimal? Credit(decimal signed) => signed < 0 ? -signed : null;

    public static ExportDto TrialBalance(string company, TrialBalanceDto report, bool arabic)
    {
        string T(string en, string ar) => arabic ? ar : en;
        var rows = new List<object?[]>
        {
            new object?[]
            {
                T("Account", "الحساب"), T("Name", "الاسم"), T("Opening debit", "أول المدة مدين"), T("Opening credit", "أول المدة دائن"),
                T("Debit", "مدين"), T("Credit", "دائن"), T("Closing debit", "آخر المدة مدين"), T("Closing credit", "آخر المدة دائن")
            }
        };
        rows.AddRange(report.Rows.Select(r => new object?[]
        {
            r.Account, arabic ? r.NameAr : r.NameEn, Debit(r.Opening), Credit(r.Opening), r.Debit, r.Credit, Debit(r.Closing), Credit(r.Closing)
        }));
        var t = report.Totals;
        rows.Add([T("Total", "الإجمالي"), null, t.OpeningDebit, t.OpeningCredit, t.Debit, t.Credit, t.ClosingDebit, t.ClosingCredit]);
        return new ExportDto($"trial-balance-{company}-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.xlsx", SheetWriter.Write(rows, arabic));
    }

    public static ExportDto Ledger(string company, LedgerDto report, bool arabic)
    {
        string T(string en, string ar) => arabic ? ar : en;
        var rows = new List<object?[]>
        {
            new object?[] { $"{report.Account} - {(arabic ? report.NameAr : report.NameEn)}" },
            new object?[]
            {
                T("Date", "التاريخ"), T("Number", "الرقم"), T("Description", "البيان"), T("Cost centre", "مركز التكلفة"),
                T("Debit", "مدين"), T("Credit", "دائن"), T("Balance", "الرصيد")
            },
            new object?[] { null, null, T("Opening balance", "رصيد أول المدة"), null, null, null, report.Opening }
        };
        rows.AddRange(report.Rows.Select(r => new object?[] { r.Date, r.Number, r.Description, r.CostCentre, r.Debit, r.Credit, r.Balance }));
        rows.Add([null, null, T("Total", "الإجمالي"), null, report.Debit, report.Credit, report.Closing]);
        return new ExportDto($"ledger-{company}-{report.Account}-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.xlsx", SheetWriter.Write(rows, arabic));
    }

    public static ExportDto Ageing(string company, AgeingDto report, bool arabic)
    {
        string T(string en, string ar) => arabic ? ar : en;
        var rows = new List<object?[]>
        {
            new object?[]
            {
                T("Code", "الكود"), T("Name", "الاسم"), T("Not due", "لم يستحق"), T("1-30 days", "١-٣٠ يوماً"), T("31-60 days", "٣١-٦٠ يوماً"),
                T("61-90 days", "٦١-٩٠ يوماً"), T("Over 90 days", "أكثر من ٩٠ يوماً"), T("Unapplied", "غير مخصص"), T("Total", "الإجمالي")
            }
        };
        rows.AddRange(report.Rows.Select(r => new object?[]
        {
            r.PartyCode, arabic ? r.NameAr : r.NameEn, r.NotDue, r.Days1To30, r.Days31To60, r.Days61To90, r.Over90, r.Unapplied, r.Total
        }));
        var t = report.Totals;
        rows.Add([T("Total", "الإجمالي"), null, t.NotDue, t.Days1To30, t.Days31To60, t.Days61To90, t.Over90, t.Unapplied, t.Total]);
        return new ExportDto($"ageing-{report.Kind}-{company}-{report.AsOf:yyyyMMdd}.xlsx", SheetWriter.Write(rows, arabic));
    }

    public static ExportDto Statement(string company, StatementDto report, bool arabic)
    {
        string T(string en, string ar) => arabic ? ar : en;
        string Type(string type) => type switch
        {
            "invoice" => T("Invoice", "فاتورة"), "credit-note" => T("Credit note", "إشعار دائن"), "receipt" => T("Receipt", "إيصال قبض"),
            "bill" => T("Bill", "فاتورة مورد"), "debit-note" => T("Debit note", "إشعار مدين"), "payment" => T("Payment", "سند صرف"), _ => type
        };
        var rows = new List<object?[]>
        {
            new object?[] { $"{report.PartyCode} - {(arabic ? report.NameAr : report.NameEn)}" },
            new object?[]
            {
                T("Date", "التاريخ"), T("Type", "النوع"), T("Number", "الرقم"), T("Reference", "المرجع"), T("Debit", "مدين"), T("Credit", "دائن"),
                T("Balance", "الرصيد"), T("Left to settle", "المتبقي")
            },
            new object?[] { null, null, T("Opening balance", "رصيد أول المدة"), null, null, null, report.Opening, null }
        };
        rows.AddRange(report.Rows.Select(r => new object?[] { r.Date, Type(r.Type), r.Number, r.Reference, r.Debit, r.Credit, r.Balance, r.Open }));
        rows.Add([null, null, T("Total", "الإجمالي"), null, report.Debit, report.Credit, report.Closing, null]);
        return new ExportDto($"statement-{company}-{report.PartyCode}-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.xlsx", SheetWriter.Write(rows, arabic));
    }

    private static decimal? Percent(decimal current, decimal previous) => previous == 0 ? null : Math.Round((current - previous) / Math.Abs(previous) * 100, 1, MidpointRounding.AwayFromZero);

    private static List<object?[]> Sections(IReadOnlyList<StatementSection> sections, bool arabic, Func<string, string> title)
    {
        string T(string en, string ar) => arabic ? ar : en;
        var rows = new List<object?[]>();
        foreach (var section in sections)
        {
            rows.Add([title(section.Key)]);
            rows.AddRange(section.Rows.Select(r => new object?[]
            {
                r.Account, new string(' ', r.Level * 2) + (arabic ? r.NameAr : r.NameEn), r.Current, r.Previous, r.Current - r.Previous, Percent(r.Current, r.Previous)
            }));
            rows.Add([null, T("Total", "الإجمالي"), section.Current, section.Previous, section.Current - section.Previous, Percent(section.Current, section.Previous)]);
        }
        return rows;
    }

    private static string SectionTitle(string key, bool arabic) => key switch
    {
        "assets" => arabic ? "الأصول" : "Assets",
        "liabilities" => arabic ? "الخصوم" : "Liabilities",
        "equity" => arabic ? "حقوق الملكية" : "Equity",
        "revenue" => arabic ? "الإيرادات" : "Revenue",
        _ => arabic ? "المصروفات" : "Expenses"
    };

    public static ExportDto BalanceSheet(string company, BalanceSheetDto report, bool arabic)
    {
        string T(string en, string ar) => arabic ? ar : en;
        var rows = new List<object?[]>
        {
            new object?[] { T("Balance sheet", "الميزانية العمومية"), null, report.AsOf, report.PreviousAsOf },
            new object?[] { T("Account", "الحساب"), T("Name", "الاسم"), T("Current", "الحالي"), T("A year earlier", "قبل سنة"), T("Change", "التغيير"), T("Change %", "التغيير %") }
        };
        rows.AddRange(Sections(report.Sections, arabic, k => SectionTitle(k, arabic)));
        return new ExportDto($"balance-sheet-{company}-{report.AsOf:yyyyMMdd}.xlsx", SheetWriter.Write(rows, arabic));
    }

    public static ExportDto ProfitLoss(string company, ProfitLossDto report, bool arabic)
    {
        string T(string en, string ar) => arabic ? ar : en;
        var rows = new List<object?[]>
        {
            new object?[] { T("Profit and loss", "قائمة الدخل"), null, $"{report.From:yyyy-MM-dd} - {report.To:yyyy-MM-dd}", $"{report.PreviousFrom:yyyy-MM-dd} - {report.PreviousTo:yyyy-MM-dd}" },
            new object?[] { T("Account", "الحساب"), T("Name", "الاسم"), T("Current", "الحالي"), T("A year earlier", "قبل سنة"), T("Change", "التغيير"), T("Change %", "التغيير %") }
        };
        rows.AddRange(Sections(report.Sections, arabic, k => SectionTitle(k, arabic)));
        rows.Add([null, T("Net profit", "صافي الربح"), report.Net, report.PreviousNet, report.Net - report.PreviousNet, Percent(report.Net, report.PreviousNet)]);
        return new ExportDto($"profit-loss-{company}-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.xlsx", SheetWriter.Write(rows, arabic));
    }

    public static ExportDto Reconciliation(StatementReportDto report, bool arabic)
    {
        string T(string en, string ar) => arabic ? ar : en;
        var rows = new List<object?[]>
        {
            new object?[] { T("Bank reconciliation", "تسوية البنك"), $"{report.Company} · {report.BankAccount}" },
            new object?[] { T("Statement", "الكشف"), report.FileName, report.From, report.To },
            new object?[] { T("Opening balance", "رصيد أول المدة"), report.OpeningBalance },
            new object?[] { T("Closing balance", "رصيد الإقفال"), report.ClosingBalance },
        };
        if (report.Check is { } c)
        {
            rows.Add([T("Ledger balance", "رصيد الدفاتر") + $" {c.Date:yyyy-MM-dd}", c.BookBalance]);
            rows.Add([T("Plus statement lines not in the ledger", "يضاف: سطور الكشف غير الموجودة في الدفاتر"), c.UnmatchedStatement]);
            rows.Add([T("Statement closing balance", "رصيد إقفال الكشف"), c.StatementBalance]);
            rows.Add([T("Plus ledger lines not on the statement", "يضاف: سطور الدفاتر غير الموجودة في الكشف"), c.UnmatchedBook]);
            rows.Add([T("Difference", "الفرق"), c.Difference]);
        }
        rows.Add(report.SignedAt is { } at
            ? [T("Signed off", "تم الاعتماد"), report.SignedBy, at.ToString("yyyy-MM-dd HH:mm"), report.SignedNote]
            : [T("Not signed off", "غير معتمد")]);
        rows.Add([]);
        rows.Add([T("At the bank, not in the books", "في البنك وليس في الدفاتر")]);
        rows.Add([T("Date", "التاريخ"), T("Description", "البيان"), T("Reference", "المرجع"), T("Amount", "المبلغ")]);
        rows.AddRange(report.Unmatched.Select(l => new object?[] { l.Date, l.Description, l.Reference, l.Amount }));
        rows.Add([]);
        rows.Add([T("In the books, not at the bank", "في الدفاتر وليس في البنك")]);
        rows.Add([T("Date", "التاريخ"), T("Number", "الرقم"), T("Description", "البيان"), T("Amount", "المبلغ")]);
        rows.AddRange(report.Outstanding.Select(l => new object?[] { l.Date, l.Number, l.Description, l.Amount }));
        return new ExportDto($"bank-reconciliation-{report.Company}-{report.BankAccount}-{report.To:yyyyMMdd}.xlsx", SheetWriter.Write(rows, arabic));
    }
}
