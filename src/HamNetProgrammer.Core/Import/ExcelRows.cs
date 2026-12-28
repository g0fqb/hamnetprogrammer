using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace HamNetProgrammer.Core.Import;

/// <summary>Reads the first sheet of an Excel (.xlsx) file as rows of text, enough for a downloaded frequency list.</summary>
public static class ExcelRows
{
    public static bool IsExcel(string path) => Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase);

    public static List<string[]> Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); // may be open in Excel
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var sheet = zip.GetEntry("xl/worksheets/sheet1.xml")
                ?? zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal) && e.Name.EndsWith(".xml", StringComparison.Ordinal)).OrderBy(e => e.FullName, StringComparer.Ordinal).FirstOrDefault()
                ?? throw new InvalidDataException();
            var shared = zip.GetEntry("xl/sharedStrings.xml") is { } strings
                ? Load(strings).Root!.Elements().Where(e => e.Name.LocalName == "si").Select(Text).ToList() : [];

            var rows = new List<string[]>();
            foreach (var row in Load(sheet).Descendants().Where(e => e.Name.LocalName == "row"))
            {
                var cells = new List<string>();
                foreach (var cell in row.Elements().Where(e => e.Name.LocalName == "c"))
                {
                    // Blank cells are left out of the file, so go by the cell's own column.
                    var column = ColumnIndex((string?)cell.Attribute("r")) ?? cells.Count;
                    while (cells.Count < column) cells.Add("");
                    cells.Add(CellText(cell, shared));
                }
                rows.Add(cells.ToArray());
            }
            return rows;
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException)
        {
            throw new InvalidOperationException($"{Path.GetFileName(path)} couldn't be read as an Excel file. Try the CSV File export instead.", ex);
        }
    }

    private static XDocument Load(ZipArchiveEntry entry)
    {
        using var s = entry.Open();
        return XDocument.Load(s);
    }

    private static string Text(XElement e) => string.Concat(e.Descendants().Where(d => d.Name.LocalName == "t").Select(t => t.Value));

    private static string CellText(XElement cell, List<string> shared)
    {
        var type = (string?)cell.Attribute("t");
        if (type == "inlineStr") return Text(cell);
        var value = cell.Elements().FirstOrDefault(e => e.Name.LocalName == "v")?.Value ?? "";
        if (type == "s") return int.TryParse(value, out var i) && i >= 0 && i < shared.Count ? shared[i] : "";
        // Excel may save a big number as 4.59525E8.
        if (type is null or "n" && value.Contains('E') && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return number.ToString("0.######", CultureInfo.InvariantCulture);
        return value;
    }

    private static int? ColumnIndex(string? reference)
    {
        var index = 0;
        foreach (var c in reference ?? "")
        {
            if (c is < 'A' or > 'Z') break;
            index = index * 26 + (c - 'A' + 1);
        }
        return index is > 0 and <= 16384 ? index - 1 : null;
    }
}
