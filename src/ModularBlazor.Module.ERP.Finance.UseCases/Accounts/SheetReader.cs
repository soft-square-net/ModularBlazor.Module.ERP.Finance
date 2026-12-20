using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ModularBlazor.Module.ERP.Finance.UseCases.Accounts;

public sealed class SheetException(string message) : Exception(message);

/// <summary>
/// The rows of an Excel workbook's first sheet, or of a CSV file, as text. Only what an import needs, so the module
/// carries no spreadsheet library. Limits keep a hostile file from filling memory.
/// </summary>
public static class SheetReader
{
    public const int MaxFileBytes = 2 * 1024 * 1024;
    public const int MaxRows = 5000;
    private const int MaxColumns = 50;
    private const long MaxPartBytes = 20 * 1024 * 1024;

    public static IReadOnlyList<IReadOnlyList<string>> Read(byte[] file)
    {
        if (file.Length > MaxFileBytes) throw new SheetException("The file is larger than 2 MB.");
        // An .xlsx file is a zip archive; anything else is read as CSV text.
        return file is [0x50, 0x4B, ..] ? Xlsx(file) : Csv(file);
    }

    private static List<IReadOnlyList<string>> Xlsx(byte[] file)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
            var shared = Part(zip, "xl/sharedStrings.xml") is { } strings
                ? strings.Root!.Elements().Where(e => e.Name.LocalName == "si").Select(Text).ToList()
                : [];
            var sheet = Part(zip, FirstSheet(zip)) ?? throw new SheetException("The workbook has no sheet.");

            var rows = new List<IReadOnlyList<string>>();
            foreach (var row in sheet.Descendants().Where(e => e.Name.LocalName == "row"))
            {
                var cells = new List<string>();
                foreach (var cell in row.Elements().Where(e => e.Name.LocalName == "c"))
                {
                    var column = Column((string?)cell.Attribute("r")) ?? cells.Count;
                    if (column >= MaxColumns) break;
                    while (cells.Count < column) cells.Add("");
                    var type = (string?)cell.Attribute("t");
                    var value = cell.Elements().FirstOrDefault(e => e.Name.LocalName == "v")?.Value ?? "";
                    cells.Add(type switch
                    {
                        "s" => int.TryParse(value, out var i) && i >= 0 && i < shared.Count ? shared[i] : "",
                        "inlineStr" => Text(cell),
                        _ => value
                    });
                }
                Add(rows, cells);
            }
            return rows;
        }
        catch (Exception e) when (e is InvalidDataException or XmlException)
        {
            throw new SheetException("The file is not a readable Excel workbook.");
        }
    }

    private static string Text(XElement element) => string.Concat(element.Descendants()
        .Where(e => e.Name.LocalName == "t" && e.Parent?.Name.LocalName != "rPh")
        .Select(e => e.Value));

    private static string FirstSheet(ZipArchive zip)
    {
        var workbook = Part(zip, "xl/workbook.xml");
        var id = workbook?.Descendants().FirstOrDefault(e => e.Name.LocalName == "sheet")?
            .Attributes().FirstOrDefault(a => a.Name.LocalName == "id")?.Value;
        var target = Part(zip, "xl/_rels/workbook.xml.rels")?.Root!.Elements()
            .FirstOrDefault(e => (string?)e.Attribute("Id") == id)?.Attribute("Target")?.Value;
        if (target is null) return "xl/worksheets/sheet1.xml";
        return target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
    }

    private static XDocument? Part(ZipArchive zip, string name)
    {
        if (zip.GetEntry(name) is not { } entry) return null;
        if (entry.Length > MaxPartBytes) throw new SheetException("The workbook is too large.");
        using var stream = entry.Open();
        return XDocument.Load(stream);
    }

    /// <summary>"C7" is the third column.</summary>
    private static int? Column(string? reference)
    {
        var column = 0;
        foreach (var c in reference ?? "")
        {
            if (!char.IsAsciiLetterUpper(c)) break;
            column = Math.Min(column * 26 + (c - 'A' + 1), MaxColumns + 1);
        }
        return column == 0 ? null : column - 1;
    }

    private static List<IReadOnlyList<string>> Csv(byte[] file)
    {
        var text = Encoding.UTF8.GetString(file).TrimStart('\uFEFF');
        // Excel writes ';' or tabs in some regions; the header line says which.
        var header = text.AsSpan(0, text.IndexOf('\n') is var end && end >= 0 ? end : text.Length);
        var separator = header.Contains('\t') ? '\t' : header.Contains(';') && !header.Contains(',') ? ';' : ',';

        var rows = new List<IReadOnlyList<string>>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') cell.Append(text[++i]);
                else quoted = false;
            }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == separator) End();
            else if (c == '\n') { End(); Add(rows, cells); cells = []; }
            else if (c != '\r') cell.Append(c);
        }
        if (cell.Length > 0 || cells.Count > 0) { End(); Add(rows, cells); }
        return rows;

        void End()
        {
            if (cells.Count < MaxColumns) cells.Add(cell.ToString());
            cell.Clear();
        }
    }

    private static void Add(List<IReadOnlyList<string>> rows, List<string> cells)
    {
        if (cells.All(string.IsNullOrWhiteSpace)) return;
        if (rows.Count > MaxRows) throw new SheetException($"The file has more than {MaxRows} rows.");
        rows.Add(cells);
    }
}
