using System.IO.Compression;
using System.Text;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

namespace ModularBlazor.Module.ERP.Finance.UnitTests;

public sealed class ChartTests
{
    private static Account Group(string code, string? parent = null, AccountType type = AccountType.Asset) =>
        Account.Create("HQ", code, code, null, type, true, parent);

    private static Dictionary<string, Account> Chart(params Account[] accounts) => accounts.ToDictionary(a => a.Code);

    [Theory]
    [InlineData("services")]
    [InlineData("trading")]
    public void AStarterChartIsSound(string key)
    {
        var accounts = StarterCharts.Find(key)!.Select(a => Account.Create("HQ", a.Code, a.NameEn, a.NameAr, a.Type, a.IsGroup, a.Parent)).ToList();
        var chart = accounts.ToDictionary(a => a.Code); // also proves the codes are unique

        accounts.Select(a => ChartRules.Check(a, chart)).ShouldAllBe(m => m == null);
    }

    [Fact]
    public void AnAccountSitsUnderAGroupOfItsType()
    {
        var posting = Account.Create("HQ", "2", "Two", null, AccountType.Asset, false);
        var under = Account.Create("HQ", "21", "Below", null, AccountType.Asset, false, "2");
        ChartRules.Check(under, Chart(posting, under))!.ShouldContain("posting account");

        var liability = Account.Create("HQ", "11", "Wrong", null, AccountType.Liability, false, "1");
        ChartRules.Check(liability, Chart(Group("1"), liability))!.ShouldContain("another type");

        var orphan = Account.Create("HQ", "31", "Orphan", null, AccountType.Asset, false, "3");
        ChartRules.Check(orphan, Chart(orphan))!.ShouldContain("no account 3");
    }

    [Fact]
    public void AnAccountIsNeverUnderItself()
    {
        var a = Group("A", "B");
        ChartRules.Check(a, Chart(a, Group("B", "A")))!.ShouldContain("under itself");
    }

    [Fact]
    public void AGroupWithAccountsStaysAGroup()
    {
        var one = Group("1");
        var chart = Chart(one, Group("11", "1"));
        one.Update("One", null, isGroup: false, isActive: true, parentCode: null);

        ChartRules.Check(one, chart)!.ShouldContain("stays a group");
    }

    private static (List<Account> Accounts, List<string> Skipped, List<ImportProblem> Problems) Import(string csv, params Account[] existing) =>
        ChartImport.Build("HQ", SheetReader.Read(Encoding.UTF8.GetBytes(csv)), Chart(existing));

    [Fact]
    public void ImportTakesChildrenBeforeTheirParentsAndInheritsTheType()
    {
        var (accounts, skipped, problems) = Import("Code,Name (English),Parent,Type\n1101,Cash,11,\n11,\"Current, assets\",1,\n2,Debts,,Liability\n", Group("1"));

        problems.ShouldBeEmpty();
        skipped.ShouldBeEmpty();
        accounts.Single(a => a.Code == "1101").Type.ShouldBe(AccountType.Asset);
        accounts.Single(a => a.Code == "11").IsGroup.ShouldBeTrue();
        accounts.Single(a => a.Code == "11").NameEn.ShouldBe("Current, assets");
        accounts.Single(a => a.Code == "2").Type.ShouldBe(AccountType.Liability);
    }

    [Fact]
    public void ImportReportsEachBadRowAndSkipsWhatExists()
    {
        var (_, skipped, problems) = Import("الكود;اسم الحساب;النوع\n1;الأصول;أصول\n9;س;غير معروف\n5;أ;مصروفات\n5;ب;مصروفات\n", Group("1"));

        skipped.ShouldBe(["1"]);
        problems.Select(p => p.Row).ShouldBe([3, 5]);
    }

    [Fact]
    public void ImportNeedsTheColumns() => Import("a,b\n1,2\n").Problems.ShouldHaveSingleItem().Message.ShouldContain("Code column");

    private static byte[] Workbook(string sheet, string shared)
    {
        var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write("xl/worksheets/sheet1.xml", $"<worksheet><sheetData>{sheet}</sheetData></worksheet>");
            Write("xl/sharedStrings.xml", $"<sst>{shared}</sst>");

            void Write(string name, string xml)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(xml);
            }
        }
        return buffer.ToArray();
    }

    [Fact]
    public void ReadsAWorkbookWithSharedInlineAndNumberCellsAndGaps()
    {
        var rows = SheetReader.Read(Workbook(
            """<row r="1"><c r="A1" t="s"><v>0</v></c><c r="C1" t="inlineStr"><is><t>Name</t></is></c></row><row r="2"><c r="A2"><v>1101</v></c></row>""",
            "<si><r><t>Co</t></r><r><t>de</t></r></si>"));

        rows[0].ShouldBe(["Code", "", "Name"]);
        rows[1].ShouldBe(["1101"]);
    }

    [Fact]
    public void RefusesAFileItCannotRead()
    {
        Should.Throw<SheetException>(() => SheetReader.Read([0x50, 0x4B, 1, 2, 3]));
        Should.Throw<SheetException>(() => SheetReader.Read(new byte[SheetReader.MaxFileBytes + 1]));
    }
}
