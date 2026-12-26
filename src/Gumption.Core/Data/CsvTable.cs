using System.Text;

namespace Gumption.Data;

/// <summary>A parsed CSV file: a header row and records, RFC 4180, its values separated by commas or by another <see cref="ListDelimiter"/>.</summary>
/// <remarks>
/// Handles what real exports contain: a byte-order mark, CRLF line ends, quoted fields
/// with embedded separators, doubled quotes and line breaks -- supplier ingredient
/// statements carry all of those. A file is read in its source's <c>encoding</c>, and a
/// byte that is not text in it is reported, never guessed at (<see cref="TextEncodings.Decode"/>).
/// It is read with the separator its source names, never one guessed; a header read as
/// one column holding another separator is reported, since the file was read with the wrong one.
/// </remarks>
public sealed class CsvTable
{
    private readonly Dictionary<string, int> _index;

    private CsvTable(string source, string[] header, List<string[]> rows, List<string> problems)
    {
        Source = source;
        Header = header;
        Rows = rows;
        Problems = problems;
        _index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < header.Length; i++)
        {
            _index.TryAdd(header[i], i);
        }
    }

    public string Source { get; }

    public IReadOnlyList<string> Header { get; }

    public IReadOnlyList<string[]> Rows { get; }

    /// <summary>Rows with the wrong number of fields, duplicate headers and the like.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>
    /// The problems that make it not a whole table. For a file of text, every one; a
    /// workbook's single cell that cannot be read is a problem and not a fault (D32).
    /// </summary>
    public IReadOnlyList<string> Faults { get => field ?? Problems; private init; }

    /// <summary>A table read from a sheet of a workbook.</summary>
    internal static CsvTable Of(ItemList list) => new(list.Source, [.. list.Header], [.. list.Rows], [.. list.Problems]) { Faults = list.Faults };

    public bool HasColumn(string name) => _index.ContainsKey(name);

    public string Get(string[] row, string column) =>
        _index.TryGetValue(column, out int i) && i < row.Length ? row[i] : string.Empty;

    /// <summary>A value as one CSV field: quoted, its quotes doubled, when it holds a comma, a quote or a line break.</summary>
    public static string Quote(string value) =>
        value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;

    /// <summary>
    /// The file at <paramref name="path"/>, read in <paramref name="encoding"/> (UTF-8 when
    /// null) unless a byte-order mark names another, its values separated by
    /// <paramref name="delimiter"/> (commas when null).
    /// </summary>
    public static CsvTable Load(string path, Encoding? encoding = null, ListDelimiter? delimiter = null)
    {
        byte[] file = File.ReadAllBytes(path);
        if (ExcelWorkbook.IsPacked(file))
        {
            return new CsvTable(path, [], [], [$"{path}: this is not a file of text, but a spreadsheet or another program's own file: save it as CSV, or a product list or a facts table as an Excel workbook (.xlsx)"]);
        }

        // The mark, which Excel and many exports write, is taken off rather than left
        // glued to the first header name.
        string text = TextEncodings.Decode(file, encoding ?? Encoding.UTF8, path, out string? problem);
        return Parse(text, path, problem is null ? [] : [problem], delimiter);
    }

    public static CsvTable Parse(string text, string source = "csv", ListDelimiter? delimiter = null) => Parse(text, source, [], delimiter);

    private static CsvTable Parse(string text, string source, List<string> problems, ListDelimiter? delimiter)
    {
        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            text = text[1..];
        }

        ListDelimiter read = delimiter ?? ListDelimiters.All[0];
        List<string[]> records = ParseRecords(text, source, problems, read.Character);

        if (records.Count == 0)
        {
            problems.Add($"{source}: the file is empty");
            return new CsvTable(source, [], [], problems);
        }

        string[] header = records[0].Select(h => h.Trim()).ToArray();
        if (header.Length == 1 && ListDelimiters.Other(read, header[0]) is { } other)
        {
            problems.Add($"{source}: its header reads as one column holding {other.Plural}: the file looks separated by {other.Plural}, and is read as separated by {read.Plural}");
        }

        foreach (var dup in header.GroupBy(h => h, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            problems.Add($"{source}: column \"{dup.Key}\" appears more than once; the first is used");
        }

        var rows = new List<string[]>(records.Count - 1);
        for (int r = 1; r < records.Count; r++)
        {
            string[] row = records[r];
            if (row.Length == 1 && row[0].Length == 0)
            {
                continue; // blank line
            }

            if (row.Length != header.Length)
            {
                problems.Add($"{source}: record {r + 1} has {row.Length} fields, the header has {header.Length}");
            }

            rows.Add(row);
        }

        return new CsvTable(source, header, rows, problems);
    }

    private static List<string[]> ParseRecords(string text, string source, List<string> problems, char separator)
    {
        var records = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;
        bool fieldWasQuoted = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }

                continue;
            }

            switch (c)
            {
                case '"' when field.Length == 0 && !fieldWasQuoted:
                    inQuotes = true;
                    fieldWasQuoted = true;
                    break;
                case var s when s == separator:
                    fields.Add(field.ToString());
                    field.Clear();
                    fieldWasQuoted = false;
                    break;
                case '\r':
                    break; // CRLF: the LF ends the record
                case '\n':
                    fields.Add(field.ToString());
                    field.Clear();
                    fieldWasQuoted = false;
                    records.Add([.. fields]);
                    fields.Clear();
                    break;
                default:
                    field.Append(c);
                    break;
            }
        }

        if (inQuotes)
        {
            problems.Add($"{source}: the file ends inside a quoted field");
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            records.Add([.. fields]);
        }

        return records;
    }
}
