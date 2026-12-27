using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Gumption.Data;

/// <summary>
/// An item list on a sheet of an Excel workbook, its columns named by the first row with
/// anything in it (D32).
/// </summary>
/// <param name="path">The workbook, an <c>.xlsx</c> or <c>.xlsm</c> file.</param>
/// <param name="sheet">The sheet holding the products, or null for the only one with anything on it.</param>
/// <remarks>
/// What makes the workbook not a whole list -- damaged, cut short, saved with a password,
/// several sheets and none named, a doubled column -- is a fault
/// (<see cref="ItemList.Faults"/>), so the station prints from its copy. One cell that
/// cannot be read is not: the other products' new prices still reach the counter, and a
/// label that needs that cell is refused.
/// </remarks>
public sealed class ExcelItemSource(string path, string? sheet = null) : IItemSource
{
    private readonly string? _sheet = string.IsNullOrWhiteSpace(sheet) ? null : sheet.Trim();

    /// <summary>The workbook and the sheet named: another sheet is another list, whose offline copy is not this one's.</summary>
    public string Source => _sheet is null ? path : $"{path} [{_sheet}]";

    public ItemList Load() => ExcelWorkbook.List(path, _sheet, Source, "choose the one that holds the products");
}

/// <summary>
/// An Excel workbook, read for the text its cells show: ECMA-376's SpreadsheetML, in its
/// transitional and its strict form, as Excel, LibreOffice and Google Sheets write it.
/// </summary>
/// <remarks>
/// <para>
/// Read here rather than by a library, because what a label needs is not only the values
/// but which of them cannot be told: a formula saved with no result, an error, a damaged
/// file. The readers looked at give such a cell as an empty one (D32).
/// </para>
/// <para>
/// The file is read at once and let go, and shared for writing and deleting meanwhile:
/// Excel holds a workbook open for as long as somebody has it on screen, and saves by
/// deleting the old file and renaming the new one, which a reader holding it would stop.
/// </para>
/// </remarks>
public sealed partial class ExcelWorkbook
{
    /// <summary>The most one part of a workbook may unpack to, and the most a file may be: far past any list, and well within a station's memory.</summary>
    private const int MostBytes = 256 * 1024 * 1024;

    private static readonly string[] Main =
    [
        "http://schemas.openxmlformats.org/spreadsheetml/2006/main",
        "http://purl.oclc.org/ooxml/spreadsheetml/main",
    ];

    private static readonly byte[] ZipStart = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] CompoundStart = [0xD0, 0xCF, 0x11, 0xE0];

    private readonly Dictionary<string, ZipArchiveEntry> _parts = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Sheet> _sheets = [];
    private readonly List<ExcelText> _strings = [];
    private readonly List<ExcelNumberFormat?> _formats = [];
    private readonly List<int> _formatIds = [];
    private readonly List<bool> _struck = [];
    private readonly bool _from1904;
    private IReadOnlyList<string>? _filled;

    private ExcelWorkbook(byte[] file)
    {
        foreach (ZipArchiveEntry entry in Unpacking(() => new ZipArchive(new MemoryStream(file, writable: false)).Entries))
        {
            _parts.TryAdd(entry.FullName.Replace('\\', '/').TrimStart('/'), entry);
        }

        string book = Relations(string.Empty).FirstOrDefault(r => r.Type == "officeDocument").Part ?? "xl/workbook.xml";
        if (book.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("it is a binary workbook: save it as Excel Workbook (.xlsx)");
        }

        XElement workbook = Document(book) is { } root && root.Name.LocalName == "workbook" && Main.Contains(root.Name.NamespaceName)
            ? root
            : throw new InvalidDataException("it is not an Excel workbook, though its name says so");
        _from1904 = Child(workbook, "workbookPr")?.Attribute("date1904")?.Value is "1" or "true";

        var relations = Relations(book).ToList();
        foreach (XElement sheet in Child(workbook, "sheets")?.Elements() ?? [])
        {
            string? id = sheet.Attributes().FirstOrDefault(a => a.Name.LocalName == "id" && a.Name.NamespaceName.Length > 0)?.Value;
            if (relations.FirstOrDefault(r => r.Id == id) is { Type: "worksheet", Part: { } part } && sheet.Attribute("name")?.Value is { } name)
            {
                _sheets.Add(new Sheet(name, part, sheet.Attribute("state")?.Value is null or "visible"));
            }
        }

        if (relations.FirstOrDefault(r => r.Type == "sharedStrings").Part is { } strings && _parts.ContainsKey(strings))
        {
            ReadStrings(strings);
        }

        if (relations.FirstOrDefault(r => r.Type == "styles").Part is { } styles && Document(styles) is { } sheetStyles)
        {
            ReadFormats(sheetStyles);
        }
    }

    /// <summary>Whether a file of this name is read as a workbook: one named <c>.xlsx</c> or <c>.xlsm</c>.</summary>
    public static bool IsNamed(string? path) =>
        Path.GetExtension(path?.Trim())?.ToUpperInvariant() is ".XLSX" or ".XLSM";

    /// <summary>Whether a file beginning with these bytes is a workbook or another program's packed file, which no list of text is.</summary>
    internal static bool IsPacked(ReadOnlySpan<byte> file) => file.StartsWith(ZipStart) || file.StartsWith(CompoundStart);

    /// <summary>
    /// The workbook at <paramref name="path"/>. Throws <see cref="InvalidDataException"/>,
    /// whose message says what to do, for a file that is no workbook or not a whole one, and
    /// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> for one that
    /// cannot be reached.
    /// </summary>
    public static ExcelWorkbook Open(string path)
    {
        byte[] file;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            if (stream.Length > MostBytes)
            {
                throw new InvalidDataException($"it is larger than the {MostBytes / 1024 / 1024} MB Gumption reads");
            }

            file = new byte[stream.Length];
            stream.ReadExactly(file);
        }

        if (file.AsSpan().StartsWith(CompoundStart))
        {
            throw new InvalidDataException("it has a password to open it, or is an older Excel workbook: save it as Excel Workbook (.xlsx) with no password");
        }

        if (!file.AsSpan().StartsWith(ZipStart))
        {
            throw new InvalidDataException("it is not an Excel workbook, though its name says so");
        }

        return Reading(() => new ExcelWorkbook(file));
    }

    /// <summary>
    /// The list on a sheet of the workbook at <paramref name="path"/>, or an empty one whose
    /// fault says why there is none. Throws only for a file that cannot be reached.
    /// </summary>
    /// <param name="path">The workbook.</param>
    /// <param name="sheet">The sheet, or null for the only one with anything on it.</param>
    /// <param name="source">What the list's problems call it.</param>
    /// <param name="choose">What to do when several sheets have something on them and none is named.</param>
    internal static ItemList List(string path, string? sheet, string source, string choose)
    {
        try
        {
            return Open(path).Read(sheet, source, choose);
        }
        catch (InvalidDataException ex)
        {
            string fault = $"{source}: {ex.Message}";
            return new ItemList(source, [], [], [fault]) { Faults = [fault] };
        }
    }

    /// <summary>The sheets a person sees that have anything on them, in the workbook's order.</summary>
    public IReadOnlyList<string> Sheets => _filled ??= Reading(() => _sheets.Where(s => s.Visible && Rows(s).Any(r => r.Any(HasAnything))).Select(s => s.Name).ToList());

    /// <summary>
    /// The list on <paramref name="sheet"/>, or on the only sheet with anything on it when
    /// null. Which of several holds the products is asked, never guessed: the first, or the
    /// one last looked at, changes when somebody moves a tab or saves on another.
    /// </summary>
    private ItemList Read(string? sheet, string source, string choose)
    {
        Sheet read;
        if (sheet is not null)
        {
            read = _sheets.FirstOrDefault(s => s.Name.Trim().Equals(sheet, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException($"it has no sheet called \"{sheet}\", only {Names(_sheets.Where(s => s.Visible).Select(s => s.Name))}");
        }
        else
        {
            read = Sheets.Count switch
            {
                0 => throw new InvalidDataException("it has nothing on any sheet"),
                1 => _sheets.First(s => s.Name == Sheets[0]),
                _ => throw new InvalidDataException($"it has more than one sheet, {Names(Sheets)}: {choose}"),
            };
        }

        return Reading(() => List(read, source));
    }

    private ItemList List(Sheet sheet, string source)
    {
        List<Cell>? header = null;
        var columns = new Dictionary<int, int>(); // the sheet's column to the list's
        var names = new List<string>();
        var rows = new List<string[]>();
        var problems = new List<string>();
        var unread = new Dictionary<(int Column, string Why), (int Count, string First)>();
        foreach (List<Cell> cells in Rows(sheet).Where(r => r.Any(HasAnything)))
        {
            if (header is null)
            {
                header = cells;
                foreach (Cell cell in cells.Where(HasAnything))
                {
                    if (cell.Read.Problem is { } why)
                    {
                        problems.Add($"{source}: the column at {cell.Name} has no name that can be read, so it is left out: its cell holds {why}");
                    }
                    else if (columns.TryAdd(cell.Column, names.Count))
                    {
                        names.Add(cell.Read.Text.Trim());
                    }
                }

                continue;
            }

            string[] row = new string[names.Count];
            Array.Fill(row, string.Empty);
            bool any = false;
            foreach (Cell cell in cells)
            {
                // A column with no name is nothing a station can read: a note beside the list.
                if (!columns.TryGetValue(cell.Column, out int at) || !HasAnything(cell))
                {
                    continue;
                }

                any = true;
                row[at] = cell.Read.Text;
                if (cell.Read.Problem is { } why)
                {
                    (int count, string first) = unread.GetValueOrDefault((at, why), (0, cell.Name));
                    unread[(at, why)] = (count + 1, first);
                }
            }

            if (any)
            {
                rows.Add(row);
            }
        }

        if (header is null)
        {
            throw new InvalidDataException($"its sheet \"{sheet.Name}\" is empty");
        }

        List<string> faults = [.. names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .Select(g => $"{source}: column \"{g.Key}\" appears more than once; the first is used")];
        if (names.Count == 0)
        {
            faults.AddRange(problems);
            problems.Clear();
        }

        problems.InsertRange(0, faults);
        problems.AddRange(unread.OrderBy(u => u.Key.Column).Select(u =>
            $"{source}: column \"{names[u.Key.Column]}\" has {Counted.Of(u.Value.Count, "cell")} that cannot be read, {(u.Value.Count == 1 ? "at" : "the first at")} {u.Value.First}: {u.Key.Why}. A label that needs one is refused"));
        return new ItemList(source, names, rows, problems) { Faults = faults };
    }

    private static bool HasAnything(Cell cell) => !string.IsNullOrWhiteSpace(cell.Read.Text);

    /// <summary>The sheets by name, the first few of a workbook of many.</summary>
    private static string Names(IEnumerable<string> sheets)
    {
        const int Most = 8;
        string[] all = [.. sheets.Select(s => $"\"{s.Trim()}\"")];
        return string.Join(", ", all.Take(Most)) + (all.Length > Most ? $" and {all.Length - Most} more" : string.Empty);
    }

    /// <summary>A sheet's rows, each its cells with a value, in the order written.</summary>
    private IEnumerable<List<Cell>> Rows(Sheet sheet)
    {
        using XmlReader? xml = Part(sheet.Part);
        if (xml is null)
        {
            throw new InvalidDataException($"its sheet \"{sheet.Name}\" is missing: open it in Excel and save it again");
        }

        List<Cell>? row = null;
        int rowNumber = 0;
        int column = -1;
        string? type = null;
        string? value = null;
        bool struck = false;
        int style = 0;
        bool formula = false;
        bool more = xml.Read();
        while (more)
        {
            if (xml.NodeType == XmlNodeType.Element && Main.Contains(xml.NamespaceURI))
            {
                switch (xml.LocalName)
                {
                    case "row":
                        rowNumber = Number(xml.GetAttribute("r")) ?? rowNumber + 1;
                        column = -1;
                        row = [];
                        break;
                    case "c":
                        column = ColumnOf(xml.GetAttribute("r")) ?? column + 1;
                        type = xml.GetAttribute("t");
                        style = Number(xml.GetAttribute("s")) ?? 0;
                        value = null;
                        struck = false;
                        formula = false;
                        break;
                    case "f":
                        formula = true;
                        break;
                    case "v":
                        value = xml.ReadElementContentAsString();
                        continue; // already at what follows it
                    case "is":
                        value = TextOf(xml, out struck);
                        break;
                }
            }
            else if (xml.NodeType == XmlNodeType.EndElement && Main.Contains(xml.NamespaceURI))
            {
                switch (xml.LocalName)
                {
                    case "c" when value is not null || formula:
                        row?.Add(new Cell(column, rowNumber, struck ? Struck : ReadCell(type, value, style)));
                        break;
                    case "row" when row is { Count: > 0 }:
                        yield return row;
                        row = null;
                        break;
                    case "sheetData":
                        yield break;
                }
            }

            more = xml.Read();
        }
    }

    /// <summary>
    /// A cell with anything struck through: crossed out by somebody who left it to be seen,
    /// so whether it is meant to print cannot be told.
    /// </summary>
    private static ExcelText Struck => ExcelText.Unread("text struck through, which may not be meant to print: delete that text, or take the strikethrough off");

    private ExcelText ReadCell(string? type, string? value, int style)
    {
        if (value is null)
        {
            return ExcelText.Unread("a formula with no result saved in the file: open the workbook in Excel and save it");
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            return new ExcelText(string.Empty);
        }

        if (style < _struck.Count && _struck[style])
        {
            return Struck;
        }

        switch (type)
        {
            case "s":
                return Number(value) is { } index && index < _strings.Count
                    ? _strings[index]
                    : throw new InvalidDataException("it is damaged: a cell names a text it does not hold. Open it in Excel and save it again");
            case "str":
                return new ExcelText(Unescape(value));
            case "inlineStr":
                return new ExcelText(value);
            case "b":
                return new ExcelText(value.Trim() is "1" or "true" ? "TRUE" : "FALSE");
            case "e":
                return ExcelText.Unread($"an error, {value.Trim()}");
        }

        if (style >= _formats.Count && _formats.Count > 0)
        {
            throw new InvalidDataException("it is damaged: a cell names a format it does not hold. Open it in Excel and save it again");
        }

        ExcelNumberFormat? format = _formats.Count == 0 ? ExcelNumberFormat.General : _formats[style];
        if (format is null)
        {
            return ExcelText.Unread($"a number in a format Gumption does not know, number {_formatIds[style]}: format the cells as Number or as Text");
        }

        if (type == "d")
        {
            return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime date)
                ? format.Read(date)
                : ExcelText.Unread($"a date that cannot be read, {value.Trim()}");
        }

        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            ? format.Read(number, _from1904)
            : ExcelText.Unread($"a number that cannot be read, {value.Trim()}");
    }

    private void ReadStrings(string part)
    {
        using XmlReader xml = Part(part)!;
        while (xml.Read())
        {
            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "si" && Main.Contains(xml.NamespaceURI))
            {
                string text = TextOf(xml, out bool struck);
                _strings.Add(struck ? Struck : new ExcelText(text));
            }
        }
    }

    /// <summary>
    /// The text of the string <paramref name="xml"/> is at the start of, its runs together
    /// whatever their fonts, without the reading aid (<c>rPh</c>) an East Asian text may
    /// carry. Leaves <paramref name="xml"/> at the string's end. <paramref name="struck"/> says
    /// whether any run with something in it is struck through.
    /// </summary>
    private static string TextOf(XmlReader xml, out bool struck)
    {
        struck = false;
        if (xml.IsEmptyElement)
        {
            return string.Empty;
        }

        int depth = xml.Depth;
        var text = new StringBuilder();
        bool run = false; // whether the run being read is struck through
        bool more = xml.Read();
        while (more && !(xml.NodeType == XmlNodeType.EndElement && xml.Depth == depth))
        {
            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "rPh")
            {
                xml.Skip();
                continue;
            }

            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "t")
            {
                string part = Unescape(xml.ReadElementContentAsString());
                struck |= run && !string.IsNullOrWhiteSpace(part);
                text.Append(part);
                continue;
            }

            if (xml.NodeType == XmlNodeType.Element && xml.LocalName is "r" or "strike")
            {
                run = xml.LocalName == "strike" && IsOn(xml.GetAttribute("val"));
            }

            more = xml.Read();
        }

        return text.ToString();
    }

    /// <summary>Whether an element that turns something on, as <c>strike</c> does, does: with no value it does.</summary>
    private static bool IsOn(string? value) => value is null or "1" or "true";

    private void ReadFormats(XElement styles)
    {
        bool[] struck = [.. Child(styles, "fonts")?.Elements().Select(font => Child(font, "strike") is { } strike && IsOn(strike.Attribute("val")?.Value)) ?? []];
        var own = new Dictionary<int, string>();
        foreach (XElement format in Child(styles, "numFmts")?.Elements() ?? [])
        {
            if (Number(format.Attribute("numFmtId")?.Value) is { } id && format.Attribute("formatCode")?.Value is { } code)
            {
                own[id] = code;
            }
        }

        var read = new Dictionary<int, ExcelNumberFormat?>();
        foreach (XElement cell in Child(styles, "cellXfs")?.Elements() ?? [])
        {
            int id = Number(cell.Attribute("numFmtId")?.Value) ?? 0;
            if (!read.TryGetValue(id, out ExcelNumberFormat? format))
            {
                read[id] = format = own.TryGetValue(id, out string? code) ? ExcelNumberFormat.Of(code) : ExcelNumberFormat.BuiltIn(id);
            }

            _formats.Add(format);
            _formatIds.Add(id);
            _struck.Add(Number(cell.Attribute("fontId")?.Value) is { } font && font < struck.Length && struck[font]);
        }
    }

    private static XElement? Child(XElement parent, string name) => parent.Elements().FirstOrDefault(e => e.Name.LocalName == name);

    /// <summary>What <paramref name="part"/> names in its relationships: each one's kind, the last word of its address, and the part it is.</summary>
    private IEnumerable<(string Id, string Type, string Part)> Relations(string part)
    {
        int slash = part.LastIndexOf('/');
        string folder = part[..(slash + 1)];
        foreach (XElement relation in Document($"{folder}_rels/{part[(slash + 1)..]}.rels")?.Elements() ?? [])
        {
            if (relation.Attribute("Target")?.Value is { } target && relation.Attribute("TargetMode")?.Value != "External")
            {
                string type = relation.Attribute("Type")?.Value ?? string.Empty;
                yield return (relation.Attribute("Id")?.Value ?? string.Empty, type[(type.LastIndexOf('/') + 1)..], Resolve(folder, target.Replace('\\', '/')));
            }
        }
    }

    private static string Resolve(string folder, string target)
    {
        var path = new List<string>();
        foreach (string step in (target.StartsWith('/') ? target : folder + target).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (step == "..")
            {
                path.RemoveRange(Math.Max(path.Count - 1, 0), Math.Min(path.Count, 1));
            }
            else if (step != ".")
            {
                path.Add(step);
            }
        }

        return string.Join('/', path);
    }

    private XElement? Document(string part)
    {
        using XmlReader? xml = Part(part);
        return xml is null ? null : XDocument.Load(xml).Root;
    }

    /// <summary>
    /// One part of the workbook, unpacked and checked against the checksum the file keeps of
    /// it, or null when it has none of that name. .NET's reader does not make that check: a
    /// price with one byte wrong would be read as another price.
    /// </summary>
    private XmlReader? Part(string name)
    {
        if (!_parts.TryGetValue(name, out ZipArchiveEntry? entry))
        {
            return null;
        }

        var unpacked = new MemoryStream();
        Unpacking(() =>
        {
            using Stream packed = entry.Open();
            byte[] block = new byte[81_920];
            int read;
            while (unpacked.Length <= MostBytes && (read = packed.Read(block)) > 0)
            {
                unpacked.Write(block, 0, read);
            }

            return unpacked;
        });
        if (unpacked.Length > MostBytes)
        {
            throw new InvalidDataException($"it unpacks to more than the {MostBytes / 1024 / 1024} MB Gumption reads");
        }

        if (Checksum(unpacked.GetBuffer().AsSpan(0, (int)unpacked.Length)) != entry.Crc32)
        {
            throw new InvalidDataException("it is damaged, or was read as it was being saved: open it in Excel and save it again");
        }

        unpacked.Position = 0;
        return XmlReader.Create(unpacked, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true });
    }

    private static readonly uint[] ChecksumTable = [.. Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int bit = 0; bit < 8; bit++)
        {
            c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }

        return c;
    })];

    /// <summary>The CRC-32 a zip file keeps of each part.</summary>
    private static uint Checksum(ReadOnlySpan<byte> bytes)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in bytes)
        {
            c = ChecksumTable[(c ^ b) & 0xFF] ^ (c >> 8);
        }

        return ~c;
    }

    /// <summary>What <paramref name="unpack"/> gives, or what .NET says of a zip file that is not whole.</summary>
    private static T Unpacking<T>(Func<T> unpack)
    {
        try
        {
            return unpack();
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"it is not whole, or was read as it was being saved ({ex.Message})", ex);
        }
    }

    /// <summary>What <paramref name="read"/> gives, or that the workbook is damaged where its XML does not read.</summary>
    private static T Reading<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"it is damaged: open it in Excel and save it again ({ex.Message})", ex);
        }
    }

    private static int? Number(string? text) =>
        int.TryParse(text, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int number) ? number : null;

    /// <summary>The column a cell's address names, counted from 0: 1 for B7. Null for none, as some programs write.</summary>
    private static int? ColumnOf(string? address)
    {
        int column = 0;
        foreach (char c in address ?? string.Empty)
        {
            if (!char.IsAsciiLetter(c) || column > 20_000)
            {
                break;
            }

            column = (column * 26) + (char.ToUpperInvariant(c) - 'A' + 1);
        }

        return column == 0 ? null : column - 1;
    }

    /// <summary>A text with the characters XML cannot hold put back: Excel writes a return as <c>_x000D_</c>, and an underscore that would read as one as <c>_x005F_</c>.</summary>
    private static string Unescape(string text) =>
        text.Contains("_x", StringComparison.Ordinal)
            ? Escaped().Replace(text, m => ((char)int.Parse(m.Groups[1].ValueSpan, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString())
            : text;

    [GeneratedRegex("_x([0-9A-Fa-f]{4})_")]
    private static partial Regex Escaped();

    private sealed record Sheet(string Name, string Part, bool Visible);

    private readonly record struct Cell(int Column, int Row, ExcelText Read)
    {
        /// <summary>Its address, as Excel shows it: D7.</summary>
        public string Name
        {
            get
            {
                string letters = string.Empty;
                for (int c = Column + 1; c > 0; c = (c - 1) / 26)
                {
                    letters = (char)('A' + ((c - 1) % 26)) + letters;
                }

                return letters + Row.ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
