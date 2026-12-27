using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace Gumption.Tests;

/// <summary>One cell of a <see cref="TestWorkbook"/>, as Excel writes it: its type, its value, its number format and its formula.</summary>
internal sealed record XCell(string? Type, string? Value, string? Format = null, string? Formula = null)
{
    public static implicit operator XCell(string text) => new("s", text);

    /// <summary>A number as stored, in the format it is shown in.</summary>
    public static XCell Number(string stored, string? format = null) => new(null, stored, format);

    public static XCell Error(string error) => new("e", error, Formula: "VLOOKUP(1,A:A,1)");

    /// <summary>A formula, with the result saved with it, or none, as a program that does not work formulas out writes one.</summary>
    public static XCell Worked(string formula, string? result, string? type = null) => new(type, result, Formula: formula);

    public static XCell None { get; } = new(null, null);

    /// <summary>Whether the whole cell is struck through.</summary>
    public bool Struck { get; init; }
}

/// <summary>
/// An Excel workbook made in a test, with the parts Excel writes: its text in a table shared
/// by the sheets, its formats in a table of styles.
/// </summary>
internal sealed class TestWorkbook
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Package = "http://schemas.openxmlformats.org/package/2006/relationships";

    private readonly List<(string Name, string State, XCell[][] Rows)> _sheets = [];
    private readonly List<string> _strings = [];
    private readonly List<(string Code, bool Struck)> _formats = [];

    /// <summary>Whether the workbook counts its dates from 1904, as Excel for the Mac once did.</summary>
    public bool From1904 { get; init; }

    /// <summary>Changes a part's XML as it is written, for what Excel would not write.</summary>
    public Func<string, string, string> Written { get; init; } = (_, xml) => xml;

    /// <summary>Adds a sheet of <paramref name="rows"/>, from row 1; an empty one is left out, as Excel leaves out a blank row.</summary>
    public TestWorkbook Sheet(string name, params XCell[][] rows) => Sheet(name, "visible", rows);

    public TestWorkbook Sheet(string name, string state, XCell[][] rows)
    {
        _sheets.Add((name, state, rows));
        return this;
    }

    public string Save(string path)
    {
        File.WriteAllBytes(path, ToBytes());
        return path;
    }

    public byte[] ToBytes(CompressionLevel level = CompressionLevel.Optimal)
    {
        string[] sheets = [.. _sheets.Select(s => $"<worksheet xmlns=\"{Main}\"><sheetData>{Rows(s.Rows)}</sheetData></worksheet>")];
        var parts = new Dictionary<string, string>
        {
            ["_rels/.rels"] = $"<Relationships xmlns=\"{Package}\"><Relationship Id=\"rId1\" Type=\"{Office}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>",
            ["xl/workbook.xml"] = $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Office}\"><workbookPr{(From1904 ? " date1904=\"1\"" : string.Empty)}/><sheets>" +
                string.Concat(_sheets.Select((s, i) => $"<sheet name=\"{SecurityElement.Escape(s.Name)}\" sheetId=\"{i + 1}\" state=\"{s.State}\" r:id=\"rId{i + 1}\"/>")) + "</sheets></workbook>",
            ["xl/_rels/workbook.xml.rels"] = $"<Relationships xmlns=\"{Package}\">" +
                string.Concat(_sheets.Select((_, i) => $"<Relationship Id=\"rId{i + 1}\" Type=\"{Office}/worksheet\" Target=\"worksheets/sheet{i + 1}.xml\"/>")) +
                $"<Relationship Id=\"rId98\" Type=\"{Office}/styles\" Target=\"styles.xml\"/><Relationship Id=\"rId99\" Type=\"{Office}/sharedStrings\" Target=\"sharedStrings.xml\"/></Relationships>",
            ["xl/sharedStrings.xml"] = $"<sst xmlns=\"{Main}\">" + string.Concat(_strings.Select(s => $"<si><t xml:space=\"preserve\">{SecurityElement.Escape(s)}</t></si>")) + "</sst>",
            ["xl/styles.xml"] = $"<styleSheet xmlns=\"{Main}\"><numFmts>" +
                string.Concat(_formats.Select((f, i) => $"<numFmt numFmtId=\"{164 + i}\" formatCode=\"{SecurityElement.Escape(f.Code)}\"/>")) + "</numFmts><fonts><font/><font><strike/></font></fonts><cellXfs><xf numFmtId=\"0\"/>" +
                string.Concat(_formats.Select((f, i) => $"<xf numFmtId=\"{164 + i}\" fontId=\"{(f.Struck ? 1 : 0)}\"/>")) + "</cellXfs></styleSheet>",
        };
        for (int i = 0; i < sheets.Length; i++)
        {
            parts[$"xl/worksheets/sheet{i + 1}.xml"] = sheets[i];
        }

        var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string xml) in parts)
            {
                using Stream part = zip.CreateEntry(name, level).Open();
                part.Write(Encoding.UTF8.GetBytes(Written(name, "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n" + xml)));
            }
        }

        return file.ToArray();
    }

    private string Rows(XCell[][] rows)
    {
        var xml = new StringBuilder();
        for (int r = 0; r < rows.Length; r++)
        {
            if (rows[r].Length > 0)
            {
                xml.Append(CultureInfo.InvariantCulture, $"<row r=\"{r + 1}\">").AppendJoin(string.Empty, rows[r].Select((cell, c) => Cell(cell, $"{(char)('A' + c)}{r + 1}"))).Append("</row>");
            }
        }

        return xml.ToString();
    }

    private string Cell(XCell cell, string address)
    {
        string? value = cell.Value;
        if (cell.Type == "s")
        {
            int at = _strings.IndexOf(value!);
            if (at < 0)
            {
                at = _strings.Count;
                _strings.Add(value!);
            }

            value = at.ToString(CultureInfo.InvariantCulture);
        }

        int style = 0;
        if (cell.Format is not null || cell.Struck)
        {
            (string, bool) format = (cell.Format ?? "General", cell.Struck);
            style = _formats.IndexOf(format) + 1;
            if (style == 0)
            {
                _formats.Add(format);
                style = _formats.Count;
            }
        }

        return $"<c r=\"{address}\" s=\"{style}\"{(cell.Type is null ? string.Empty : $" t=\"{cell.Type}\"")}>" +
            (cell.Formula is null ? string.Empty : $"<f>{SecurityElement.Escape(cell.Formula)}</f>") +
            (value is null ? string.Empty : $"<v>{SecurityElement.Escape(value)}</v>") + "</c>";
    }
}
