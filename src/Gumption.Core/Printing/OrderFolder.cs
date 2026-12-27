using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Printing;

/// <summary>One product an order asks labels for (D42).</summary>
/// <param name="Row">Which of the file's rows it is, from 0: what is remembered once it has printed.</param>
/// <param name="Item">The item number, as the file has it.</param>
/// <param name="Quantity">How many labels.</param>
/// <param name="Design">The design it names, or empty for the product's own.</param>
/// <param name="Values">The row's other columns: a lot, where the design asks for one by the column's name.</param>
/// <param name="Problem">Why the row cannot be read, or null.</param>
public sealed record OrderLine(int Row, string Item, int Quantity, string Design, IReadOnlyDictionary<string, string> Values, string? Problem = null);

/// <summary>A file of labels to print, as it was read.</summary>
/// <param name="Name">The file's name.</param>
/// <param name="Written">When it was last written.</param>
/// <param name="Hash">The hash of what it held, so that one written again under its name is another order.</param>
/// <param name="Lines">What it asks for. A row that asks for none is not one.</param>
/// <param name="Printed">The rows already printed.</param>
/// <param name="Problem">Why none of it can be opened, or null.</param>
public sealed record Order(string Name, DateTime Written, string Hash, IReadOnlyList<OrderLine> Lines, IReadOnlySet<int> Printed, string? Problem = null)
{
    public IReadOnlyList<OrderLine> Waiting => [.. Lines.Where(l => !Printed.Contains(l.Row))];
}

/// <summary>
/// The folder other programs leave a station's orders in (D42): each file a list of items and
/// how many labels of each. Nothing here prints. A file stays until every row of it has
/// printed or somebody puts it away, and then moves to <see cref="Done"/>; which rows have
/// printed is kept in <paramref name="statePath"/>, so an order half printed when Gumption
/// closes is not printed twice.
/// </summary>
public sealed class OrderFolder(OrderSpec spec, string folder, string statePath)
{
    /// <summary>The folder, inside the orders', that a finished file moves to.</summary>
    public const string Done = "done";

    /// <summary>More products than this is some other list, such as the store's whole stock.</summary>
    public const int MostLines = 1000;

    public const string CurrentFormat = "gumption.orders-printed/1";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private sealed record Kept(string Format, IReadOnlyList<PartPrinted> Orders);

    private sealed record PartPrinted(string Name, string Hash, IReadOnlyList<int> Rows)
    {
        public bool Is(string name, string hash) => Name.Equals(name, StringComparison.OrdinalIgnoreCase) && Hash == hash;
    }

    public string Folder => folder;

    /// <summary>
    /// The files waiting, by name, oldest first. Only these names are read: another program
    /// that writes an order under any other, and then renames it, is never read half way.
    /// Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> for a
    /// folder that cannot be reached.
    /// </summary>
    public IReadOnlyList<string> Names() =>
    [
        .. new DirectoryInfo(folder).EnumerateFiles()
            .Where(f => (f.Extension.Equals(".csv", StringComparison.OrdinalIgnoreCase) || ExcelWorkbook.IsNamed(f.Name))
                && !f.Name.StartsWith("~$", StringComparison.Ordinal)) // Excel's own, beside a workbook that is open.
            .OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(f => f.Name),
    ];

    /// <summary>The orders waiting. Throws as <see cref="Names"/> does, and <see cref="InvalidDataException"/> when what has printed cannot be read.</summary>
    public IReadOnlyList<Order> Load()
    {
        IReadOnlyList<PartPrinted> printed = Printed();
        return [.. Names().Select(name => Read(name, printed)).OfType<Order>()];
    }

    /// <summary>One order as it is now, or null when it is gone. Throws as <see cref="Load"/> does.</summary>
    public Order? Read(string name) => Read(name, Printed());

    private Order? Read(string name, IReadOnlyList<PartPrinted> printed)
    {
        string path = Path.Combine(folder, name);
        DateTime written = File.GetLastWriteTime(path);
        try
        {
            string hash = HashOf(path);
            CsvTable table = ExcelWorkbook.IsNamed(name)
                ? CsvTable.Of(ExcelWorkbook.List(path, null, name, "keep one, with what to print"))
                : CsvTable.Load(path, TextEncodings.Find(spec.Encoding), ListDelimiters.Find(spec.Delimiter));
            var none = new HashSet<int>();
            if (HashOf(path) != hash)
            {
                return new Order(name, written, hash, [], none, "It is still being written");
            }

            // Every problem, not only the faults: a quantity that cannot be read would look like none.
            string? problem = table.Problems.Count > 0 ? Plain(table.Problems[0], table.Source)
                : new[] { spec.Columns.Item, spec.Columns.Quantity }.FirstOrDefault(c => !table.HasColumn(c)) is { } missing ? $"It has no column headed \"{missing}\""
                : null;
            List<OrderLine> lines = problem is null ? [.. table.Rows.Select((row, i) => Line(table, row, i)).OfType<OrderLine>()] : [];
            problem ??= lines.Count == 0 ? "It asks for no labels"
                : lines.Count > MostLines ? $"It has {lines.Count} products, and an order has at most {MostLines}: is it another list?"
                : null;
            return new Order(name, written, hash, lines, printed.FirstOrDefault(p => p.Is(name, hash))?.Rows.ToHashSet() ?? none, problem);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Order(name, written, string.Empty, [], new HashSet<int>(), $"It cannot be read, and may be open in another program: {ex.Message}");
        }
    }

    /// <summary>A problem as said beside the file's name, which it begins with.</summary>
    private static string Plain(string problem, string source) =>
        problem.StartsWith($"{source}: ", StringComparison.Ordinal) && problem.Length > source.Length + 2
            ? $"{char.ToUpperInvariant(problem[source.Length + 2])}{problem[(source.Length + 3)..]}"
            : problem;

    private OrderLine? Line(CsvTable table, string[] row, int at)
    {
        string item = table.Get(row, spec.Columns.Item).Trim();
        string quantity = table.Get(row, spec.Columns.Quantity).Trim();
        if (quantity.Length == 0)
        {
            return null; // A list of everything made, with a quantity beside today's.
        }

        // Some programs write a count as 12.000.
        bool read = decimal.TryParse(quantity, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal n);
        if (read && n == 0)
        {
            return null;
        }

        string? problem = item.Length == 0 ? $"a row with no item number, for {quantity}"
            : !read || n != decimal.Truncate(n) ? $"\"{quantity}\" is not a number of labels"
            : n > MostOfOne ? $"{quantity} is more than the {MostOfOne} a station prints of one label"
            : null;
        Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
        foreach (string column in table.Header)
        {
            values.TryAdd(column, table.Get(row, column).Trim());
        }

        return new OrderLine(at, item, problem is null ? (int)n : 0, table.Get(row, spec.Columns.Design).Trim(), values, problem);
    }

    /// <summary>The most labels of one product at once, as at the counter.</summary>
    public const int MostOfOne = 999;

    /// <summary>
    /// Remembers that a row of <paramref name="order"/> has printed, and puts the file away
    /// once every row has. Throws as <see cref="Load"/> does.
    /// </summary>
    public void MarkPrinted(Order order, int row)
    {
        IReadOnlyList<PartPrinted> kept = Printed();
        HashSet<int> rows = [.. kept.FirstOrDefault(p => p.Is(order.Name, order.Hash))?.Rows ?? [], row];
        Write([.. kept.Where(p => !p.Is(order.Name, order.Hash) && File.Exists(Path.Combine(folder, p.Name))), new PartPrinted(order.Name, order.Hash, [.. rows.Order()])]);
        if (order.Lines.All(l => rows.Contains(l.Row)))
        {
            PutAway(order);
        }
    }

    /// <summary>
    /// Moves the order's file to <see cref="Done"/>, over no other there. One written again
    /// since is another order, and stays.
    /// </summary>
    public void PutAway(Order order)
    {
        string path = Path.Combine(folder, order.Name);
        if (File.Exists(path) && (order.Hash.Length == 0 || HashOf(path) == order.Hash))
        {
            string done = Path.Combine(folder, Done);
            Directory.CreateDirectory(done);
            string to = Path.Combine(done, order.Name);
            for (int n = 2; File.Exists(to); n++)
            {
                to = Path.Combine(done, $"{Path.GetFileNameWithoutExtension(order.Name)} ({n}){Path.GetExtension(order.Name)}");
            }

            File.Move(path, to);
        }

        IReadOnlyList<PartPrinted> kept = Printed();
        if (kept.Any(p => p.Is(order.Name, order.Hash)))
        {
            Write([.. kept.Where(p => !p.Is(order.Name, order.Hash))]);
        }
    }

    private static string HashOf(string path)
    {
        // As a workbook is read: one open in Excel is as it was last saved.
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, ExcelWorkbook.IsNamed(path) ? FileShare.ReadWrite | FileShare.Delete : FileShare.Read);
        return Convert.ToHexStringLower(SHA256.HashData(file));
    }

    private IReadOnlyList<PartPrinted> Printed()
    {
        if (!File.Exists(statePath))
        {
            return [];
        }

        try
        {
            Kept kept = JsonSerializer.Deserialize<Kept>(File.ReadAllBytes(statePath), Json) ?? throw new InvalidDataException($"{statePath} is empty");
            return kept.Format == CurrentFormat
                ? kept.Orders
                : throw new InvalidDataException($"{statePath} is in format \"{kept.Format}\"; this version of Gumption reads \"{CurrentFormat}\"");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{statePath}, which says what has printed, is damaged: {ex.Message}", ex);
        }
    }

    private void Write(IReadOnlyList<PartPrinted> orders)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(statePath)!);
        string temp = statePath + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Kept(CurrentFormat, orders), Json));
        File.Move(temp, statePath, overwrite: true);
    }
}
