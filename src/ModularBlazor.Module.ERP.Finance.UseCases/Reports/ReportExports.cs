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
}
