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
}
