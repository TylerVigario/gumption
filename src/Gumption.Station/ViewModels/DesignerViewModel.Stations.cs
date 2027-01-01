using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Data;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Typography.Rules;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.ViewModels;

/// <summary>A product field a design reads, and the list's column it comes from: one, or <c>a|b</c> for the first not empty.</summary>
public sealed partial class StationColumn(string field, string column, Action<StationColumn> changed) : ObservableObject
{
    public string Field { get; } = field;

    [ObservableProperty]
    public partial string Column { get; set; } = column;

    partial void OnColumnChanged(string value) => changed(this);

    /// <summary>What a rule does to the field, if one gives it (D17); empty if none.</summary>
    [ObservableProperty]
    public partial string Note { get; set; } = string.Empty;

    /// <summary>What the list shows, and so what UI Automation, and a screen reader, names the row.</summary>
    public override string ToString() => Column.Length == 0 ? Field : $"{Field}: {Column}";
}

/// <summary>A column of the item values that holds the station's item numbers, offered to be read as theirs (D71).</summary>
public sealed record ItemNumberColumn(string Column, int Held, int Of)
{
    public string Use => $"Use {Column}";

    public string Says => Held == Of ? $"\"{Column}\" has all {Of} of the station's item numbers" : $"\"{Column}\" has {Held} of the station's {Of} item numbers";

    /// <summary>What the button is read as, alone, by a screen reader.</summary>
    public string Spoken => $"Use {Column} for the item number: {Says}";

    public override string ToString() => Spoken;
}

/// <summary>A value a design names as <c>{station.&lt;key&gt;}</c>, such as the packer line.</summary>
public sealed partial class StationValue(string key, string value, Action<StationValue> changed, bool regulated = false) : ObservableObject
{
    public string Key { get; } = key;

    /// <summary>
    /// Whether a design the station prints names it in a regulated line, so a label without
    /// it lacks a statement the law requires: it has no default, and the guided setup asks
    /// for it (D15).
    /// </summary>
    public bool Regulated { get; } = regulated;

    [ObservableProperty]
    public partial string Value { get; set; } = value;

    partial void OnValueChanged(string value) => changed(this);

    /// <summary>What the list shows, and so what UI Automation, and a screen reader, names the row.</summary>
    public override string ToString() => $"{Key}: {Value}";
}

/// <summary>A state whose date-label law a station's labels keep, to choose; or, with no law, none of them.</summary>
public sealed partial class DateLawChoice(StateDateLabels? law, Action<DateLawChoice> changed) : ObservableObject
{
    private bool _showing;

    /// <summary>The state's code, as the station's file names it; null for none of them.</summary>
    public string? Id { get; } = law?.Id;

    /// <summary>The state, and the day its law starts while that is still to come.</summary>
    public string Name { get; } =
        law is null ? "None of these states"
        : law.From.Value > DateOnly.FromDateTime(DateTime.Today) ? $"{law.Name}, from {law.From.Value:yyyy-MM-dd}"
        : law.Name;

    [ObservableProperty]
    public partial bool Chosen { get; set; }

    /// <summary>Sets it as the station has it, which is not a person choosing.</summary>
    internal void Show(bool chosen)
    {
        _showing = true;
        Chosen = chosen;
        _showing = false;
    }

    partial void OnChosenChanged(bool value)
    {
        if (!_showing)
        {
            changed(this);
        }
    }

    public override string ToString() => Name;
}

/// <summary>
/// A value of the column that names a product's design, such as a department, and the
/// design a product with it prints with at this station: empty for the station's own.
/// </summary>
public sealed partial class StationDesignCode(string code, int products, string designId, Action<StationDesignCode> changed) : ObservableObject
{
    public string Code { get; } = code;

    /// <summary>How many of the list's products carry the value.</summary>
    public int Products { get; } = products;

    /// <summary>What the row is headed with: the value, and how many products have it.</summary>
    public string Label => Products switch
    {
        0 => $"{Code}: no product in the list has it now",
        1 => $"{Code}: 1 product",
        _ => $"{Code}: {Products} products",
    };

    [ObservableProperty]
    public partial string DesignId { get; set; } = designId;

    // A drop-down whose choices are being replaced writes null; that is no choice.
    partial void OnDesignIdChanged(string value)
    {
        if (value is not null)
        {
            changed(this);
        }
    }

    /// <summary>What the list shows, and so what UI Automation, and a screen reader, names the row.</summary>
    public override string ToString() => Label;
}

/// <summary>A design to choose for a value: one of the site's, or, with no id, the station's own.</summary>
public sealed record DesignChoice(string Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Stations (D14): the station shown, which the Design screen's preview is for too, as a file Gumption writes.</summary>
public sealed partial class DesignerViewModel
{
    /// <summary>More different values than this, and the column is not one of kinds of product; its rows are not offered.</summary>
    private const int MostDesignCodes = 40;

    /// <summary>Each value of the column that names a product's design, and the design it gets here.</summary>
    public ObservableCollection<StationDesignCode> DesignCodes { get; } = [];

    /// <summary>The designs a value may be given: the station's own first, then the site's.</summary>
    public ObservableCollection<DesignChoice> DesignChoices { get; } = [];

    /// <summary>What the rows below the column say, or why there are none.</summary>
    [ObservableProperty]
    public partial string DesignCodesNote { get; set; } = string.Empty;

    /// <summary>
    /// The list's column whose value chooses a product's design, such as a department: the
    /// station's <c>template</c> field. Empty for none, and every product prints with the
    /// station's design unless it is switched at the counter.
    /// </summary>
    public string DesignColumn
    {
        get => SelectedStation?.Products.Columns.GetValueOrDefault(DesignFields.TemplateField) ?? string.Empty;
        set
        {
            string column = value.Trim();
            EditProducts(p =>
            {
                if (column.Length == 0)
                {
                    p.Columns.Remove(DesignFields.TemplateField);
                }
                else
                {
                    p.Columns[DesignFields.TemplateField] = column;
                }
            }, refill: false);
            ShowDesignCodes();
        }
    }

    /// <summary>
    /// Fills the rows for the column that names a product's design: each value the list's
    /// products carry, with how many do, and each the station gives a design though no
    /// product carries it now, so it can be taken away.
    /// </summary>
    private void ShowDesignCodes()
    {
        // The rows go before their choices change, so no drop-down writes the change back.
        DesignCodes.Clear();
        DesignChoice[] choices = [new(string.Empty, "The station's design, above"), .. Templates.Select(t => new DesignChoice(t.Id, t.Name))];
        if (!DesignChoices.SequenceEqual(choices))
        {
            DesignChoices.Clear();
            foreach (DesignChoice choice in choices)
            {
                DesignChoices.Add(choice);
            }
        }

        DesignCodesNote = string.Empty;
        if (SelectedStation is not { } s)
        {
            return;
        }

        Dictionary<string, int> counts = Products
            .Where(p => p.TemplateCode.Length > 0)
            .GroupBy(p => p.TemplateCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        // With none chosen, a column headed with the field's own name is read, as every field's is.
        string column = DesignColumn.Length > 0 ? DesignColumn : DesignFields.TemplateField;
        if (counts.Count > MostDesignCodes)
        {
            DesignCodesNote = $"{column} has {counts.Count} different values, too many to be kinds of product: choose a column such as a department or a category.";
            counts.Clear();
        }
        else if (DesignColumn.Length == 0 && counts.Count == 0)
        {
            DesignCodesNote = "Every product prints with the station's design. To give some another, choose the column of the list that says which kind each is.";
        }
        else if (DesignColumn.Length == 0)
        {
            DesignCodesNote = $"Read from the list's {column} column, which has the name of the field.";
        }
        else if (counts.Count == 0)
        {
            DesignCodesNote = ListUnread
                ? $"The list has not been read yet: Test it to see the values of {column}."
                : $"No product in the list has a value in {column}.";
        }

        foreach (string code in counts.Keys.Union(s.TemplateCodes.Keys, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            DesignCodes.Add(new StationDesignCode(code, counts.GetValueOrDefault(code), s.TemplateCodes.GetValueOrDefault(code) ?? string.Empty, OnDesignCodeEdited));
        }
    }

    private void OnDesignCodeEdited(StationDesignCode row) => EditStation(s =>
    {
        if (row.DesignId.Length == 0)
        {
            s.TemplateCodes.Remove(row.Code);
        }
        else
        {
            s.TemplateCodes[row.Code] = row.DesignId;
        }
    });

    /// <summary>Stations still written in <c>gumption.jsonc</c>; Save moves one to its own file.</summary>
    private readonly HashSet<StationProfile> _inConfigFile = new(ReferenceEqualityComparer.Instance);

    /// <summary>Stations deleted here, taken out of their file or <c>gumption.jsonc</c> on Save.</summary>
    private readonly List<StationProfile> _deletedStations = [];

    /// <summary>
    /// Set while the station the preview is for is chosen again, unchanged, so a list that
    /// drew its name when it was chosen draws the new one; nothing else is done again.
    /// </summary>
    private bool _reselecting;

    /// <summary>The encodings offered for a product list; another, written by hand, is kept and shown too.</summary>
    private static readonly string[] CommonEncodings = ["utf-8", "windows-1252"];

    /// <summary>Each product field the designs read, and the column it comes from.</summary>
    public ObservableCollection<StationColumn> StationColumns { get; } = [];

    /// <summary>Each value the designs name as <c>{station.…}</c>.</summary>
    public ObservableCollection<StationValue> StationValues { get; } = [];

    /// <summary>Each state whose date-label law Gumption holds, and none of them (D24).</summary>
    public ObservableCollection<DateLawChoice> DateLaws { get; } = [];

    /// <summary>The columns of the station's product list, to choose from.</summary>
    public ObservableCollection<string> ListColumns { get; } = [];

    /// <summary>The encodings to choose from: the common ones, and the station's own if it is another.</summary>
    public ObservableCollection<string> Encodings { get; } = [];

    /// <summary>What may separate a list file's values: every one Gumption reads, since a name it does not read is a configuration error.</summary>
    public IReadOnlyList<ListDelimiter> Delimiters => ListDelimiters.All;

    [ObservableProperty]
    public partial string? StationError { get; set; }

    public string StationName
    {
        get => SelectedStation?.Name ?? string.Empty;
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                StationError = "A station needs a name.";
                OnPropertyChanged(nameof(StationName));
                return;
            }

            StationError = null;
            EditStation(s => s.Name = value.Trim());
            CollectionViewSource.GetDefaultView(Stations).Refresh();
            Reselect();
        }
    }

    private void Reselect()
    {
        _reselecting = true;
        try
        {
            StationProfile? station = SelectedStation;
            SelectedStation = null;
            SelectedStation = station;
        }
        finally
        {
            _reselecting = false;
        }
    }

    /// <summary>The station's id, and why it never changes.</summary>
    public string StationIdNote => SelectedStation is { } s
        ? $"Id \"{s.Id}\". It never changes: each computer's settings, its offline copies of the items and the facts, and the print log name the station by it."
        : string.Empty;

    /// <summary>The design a product prints with when it does not name one.</summary>
    public string StationTemplate
    {
        get => SelectedStation?.Template ?? string.Empty;
        set
        {
            if (!string.IsNullOrEmpty(value))
            {
                EditStation(s => s.Template = value);
            }
        }
    }

    /// <summary>The station's list as a file; naming one reads it in place of a database the station names.</summary>
    public string ProductsPath
    {
        get => SelectedStation?.Products.Path ?? string.Empty;
        set => EditProducts(p =>
        {
            string path = value.Trim();
            if (path.Length > 0 || p.Kind != ProductSourceKind.Odbc)
            {
                p.ReadFile(path);
            }
        });
    }

    /// <summary>Whether the station reads its list from a file, whose encoding is asked; a database's driver knows its own.</summary>
    public bool ProductsIsFile => SelectedStation?.Products.Kind != ProductSourceKind.Odbc;

    /// <summary>Whether the station's file is an Excel workbook, whose sheet is asked; it says itself how its text is saved.</summary>
    public bool ProductsIsWorkbook => SelectedStation?.Products.Kind == ProductSourceKind.Excel;

    /// <summary>Whether the station's file is one of text, whose encoding and separator are asked.</summary>
    public bool ProductsIsText => ProductsIsFile && !ProductsIsWorkbook;

    /// <summary>The sheets of the station's workbook with anything on them, and the one it names even when that is not among them.</summary>
    public ObservableCollection<string> ListSheets { get; } = [];

    /// <summary>
    /// The sheet the products are on: the one named, or the only one there is, which is read
    /// without being named. Null while there are several and none is chosen.
    /// </summary>
    public string? ProductsSheet
    {
        get => SelectedStation?.Products.Sheet is { Length: > 0 } named
            ? ListSheets.FirstOrDefault(s => SameSheet(s, named)) ?? named
            : ListSheets.Count == 1 ? ListSheets[0] : null;
        set
        {
            if (!string.IsNullOrEmpty(value) && value != ProductsSheet)
            {
                EditProducts(p => p.Sheet = value);
            }
        }
    }

    /// <summary>Whether two names are one sheet's: Excel does not let a workbook have two that differ only in case.</summary>
    private static bool SameSheet(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Each workbook's sheets as read, by its path, until Test reads the list again.</summary>
    private readonly Dictionary<string, string[]> _sheets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the station reads its list from a database, whose connection and query the panel shows.</summary>
    public bool ProductsIsDatabase => !ProductsIsFile;

    /// <summary>Where a station's list can come from, as the panel offers them.</summary>
    public IReadOnlyList<string> ListSources { get; } = [FromFile, FromDatabase];

    private const string FromFile = "A file";
    private const string FromDatabase = "A database";

    /// <summary>
    /// Where the station's list comes from. Choosing a database keeps the file's path, and
    /// choosing the file again keeps the database's settings, so either can be gone back to.
    /// </summary>
    public string ProductsSource
    {
        get => ProductsIsFile ? FromFile : FromDatabase;
        set
        {
            if (value == FromDatabase && ProductsIsFile)
            {
                EditProducts(p =>
                {
                    p.Kind = ProductSourceKind.Odbc;
                    p.Odbc ??= new OdbcSpec();
                });
            }
            else if (value == FromFile && !ProductsIsFile)
            {
                EditProducts(p => p.ReadFile(p.Path));
            }
        }
    }

    /// <summary>
    /// The database's ODBC connection string, taken as it is typed, and so checked as it is
    /// typed. Kept exactly as typed: trimmed, the field would lose a space as soon as it was
    /// typed. Not read until Test: a database may keep the screen waiting. The panel is not
    /// filled again for it, as for a new file, since a database's columns are known only
    /// from Test.
    /// </summary>
    public string ProductsConnection
    {
        get => SelectedStation?.Products.Odbc?.Connection ?? string.Empty;
        set => EditProducts(p => (p.Odbc ??= new OdbcSpec()).Connection = value, refill: false);
    }

    /// <summary>The database's query, one SELECT, taken as it is typed, as the connection is.</summary>
    public string ProductsQuery
    {
        get => SelectedStation?.Products.Odbc?.Query ?? string.Empty;
        set => EditProducts(p => (p.Odbc ??= new OdbcSpec()).Query = value, refill: false);
    }

    /// <summary>Why the connection cannot be used, or null; said as it is typed, before any Test.</summary>
    public string? ConnectionProblem => ProductsIsFile || string.IsNullOrWhiteSpace(ProductsConnection) ? null : OdbcChecks.Connection(ProductsConnection);

    /// <summary>Why the query is refused, or null; said as it is typed, before any Test.</summary>
    public string? QueryProblem => ProductsIsFile || string.IsNullOrWhiteSpace(ProductsQuery) ? null : OdbcChecks.Query(ProductsQuery);

    /// <summary>What Test read, or why it could not; null until Test is pressed for these settings.</summary>
    [ObservableProperty]
    public partial string? ListTest { get; set; }

    /// <summary>
    /// The first products the station's list gives, as this panel sets it: the station's own
    /// list, which every computer at it reads, not a file this computer's Settings name instead.
    /// </summary>
    public ObservableCollection<Product> ListProducts { get; } = [];

    /// <summary>How many products the station's list gave, or why none were read; empty while it names no list.</summary>
    [ObservableProperty]
    public partial string ListSummary { get; set; } = string.Empty;

    /// <summary>Whether no product could be read from the station's list: the guided setup's Next stays until one can.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ListKind))]
    public partial bool ListUnread { get; set; }

    /// <summary>
    /// How <see cref="ListSummary"/> is shown. A list this computer cannot read is worth a
    /// look and no more, since the station's own may read it: the guided setup, which needs
    /// it read, says itself that it will not go on.
    /// </summary>
    public NoticeKind ListKind => !ListUnread ? NoticeKind.None : _listAwaited ? NoticeKind.Waiting : NoticeKind.Caution;

    private bool _listAwaited;

    /// <summary>Whether the site has Gumption's made-up sample products to offer, as one copied from the starter does.</summary>
    public bool CanUseSample => Config is { } config && SampleProducts.In(config);

    /// <summary>
    /// Gumption's made-up sample products, to try the designs with: a file, read in its own
    /// encoding, with no column of the station's mapped, since the sample's columns are
    /// named as the designs read them.
    /// </summary>
    [RelayCommand]
    private void UseSample()
    {
        ProductsSource = FromFile;
        foreach (StationColumn column in StationColumns.ToList())
        {
            column.Column = string.Empty;
        }

        ProductsEncoding = TextEncodings.Default;
        ProductsDelimiter = ListDelimiters.Find(ListDelimiters.Default);
        ProductsPath = SampleProducts.ListPath;
    }

    /// <summary>A file chosen for the station's list, kept relative to the site when it is inside it.</summary>
    public void ChooseList(string path) => ProductsPath = RelativeToConfig(path);

    /// <summary>
    /// After this computer's settings were saved elsewhere, as the guided setup saves which
    /// station this computer is: they are read again, so this computer's station, its own
    /// product file and its database password are the ones saved.
    /// </summary>
    public void LocalSettingsChanged()
    {
        _local = LocalSettings.Load(_options.SettingsPath, out _);
        _localEdited = false;
        NewDatabasePassword = string.Empty;
        _products.Clear();
        if (SelectedStation is { } s)
        {
            ShowProducts(s);
            SelectedProduct = Products.FirstOrDefault();
        }

        ShowStation();
    }

    /// <summary>
    /// Reads the station's list as set, for what the panel says it gave: a file at once, a
    /// database only once Test has read it with these settings, since one that does not
    /// answer would hold the screen until its timeout.
    /// </summary>
    private void ShowListRead()
    {
        ReadListShown();
        ShowAlsoShown();
    }

    private void ReadListShown()
    {
        ListProducts.Clear();
        _listRead = [];
        _listAwaited = false;
        ListUnread = false;
        ListSummary = string.Empty;
        if (Config is not { } config || SelectedStation is not { } station || !station.Products.HasList)
        {
            return;
        }

        ProductSourceSpec spec = station.Products;
        string key = ListKey(spec);
        if (spec.Kind == ProductSourceKind.Odbc && !_lists.ContainsKey(key))
        {
            (_listAwaited, ListUnread) = (true, true);
            ListSummary = IsReading(spec) ? ReadingList : "Not read with these settings yet: press Test.";
            return;
        }

        if (IsUnread(spec))
        {
            (_listAwaited, ListUnread) = (true, true);
            ListSummary = ReadingList;
            _ = ReadElsewhereAsync(spec);
            return;
        }

        try
        {
            ProductLoadResult read = ProductLoader.Load(spec, ItemsLoad.Read(ReadList(spec)), FactsOf(spec), ProductSources.ItemValues(config, spec));
            _listRead = read.Products;
            foreach (Product p in read.Products.Take(5))
            {
                ListProducts.Add(p);
            }

            ListUnread = read.Products.Count == 0;
            string problems = read.Problems.Count switch
            {
                0 => string.Empty,
                1 => $" One problem: {read.Problems[0]}",
                int n => $" {n} problems, the first: {read.Problems[0]}",
            };
            ListSummary = read.Products.Count == 0
                ? $"No products were read from it.{problems}"
                : $"{Counted.Of(read.Products.Count, "product")} read; the first {ListProducts.Count} are below.{problems}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            ListUnread = true;
            ListSummary = $"It cannot be read: {ex.Message}";
        }
    }

    /// <summary>
    /// Read the station's list as this tab sets it, away from the screen, and say what came
    /// back: how many items, their columns, and what is not right. What it read becomes the
    /// preview's and the column choices'. This computer's own station is read with the
    /// database password as typed, or as this computer keeps it; another station's password
    /// is kept by its own computers, so a login that needs one is said to be tested there.
    /// </summary>
    [RelayCommand]
    private async Task TestListAsync()
    {
        if (Config is null || SelectedStation is not { } s)
        {
            return;
        }

        ProductSourceSpec spec = DesignStore.Clone(s.Products);
        bool own = IsThisStation(s);
        if (own && spec.Odbc is { } odbc)
        {
            odbc.ProtectedPassword = NewDatabasePassword.Length > 0 ? SecretStore.Protect(NewDatabasePassword, SecretUse.Database) : _local.DatabasePassword;
        }

        ListTest = ReadingList;
        ItemListTestResult result = await ItemListTest.RunAsync(Config, spec);
        string said = result.Said;
        if (result.Failed is not null && spec.Odbc is { ProtectedPassword: null } database && OdbcChecks.NamesUser(database.Connection))
        {
            said += own
                ? " This computer keeps no password for its database user: type it under Database password, and Test again."
                : " The database user's password is kept by each of the station's own computers: test it on one of them.";
        }

        ListTest = said;
        PasswordTested = own && result.List is not null && NewDatabasePassword.Length > 0 ? "The password is not kept yet: press Keep password." : null;
        if (result.List is null && result.Failed is null)
        {
            return;
        }

        _sheets.Clear();
        _lists[ListKey(spec)] = (result.List, result.Failed);
        if (IsUnread(spec) || ProductSources.ItemsAreElsewhere(Config, spec) && spec.Kind == ProductSourceKind.Excel)
        {
            LabelConfig config = Config;
            await ReadElsewhereAsync(spec, sheets: true);
            if (!ReferenceEquals(config, Config))
            {
                return;
            }
        }

        if (ReferenceEquals(SelectedStation, s))
        {
            _products.Remove(s.Id);
            ShowProductsKept(s);
            ShowStation();
        }
    }

    /// <summary>A list as read before (by the preview, the column choices or Test), or read now.</summary>
    private ItemList ReadList(ProductSourceSpec spec)
    {
        string key = ListKey(spec);
        if (!_lists.TryGetValue(key, out (ItemList? List, Exception? Failed) read))
        {
            try
            {
                read = (ProductSources.Items(Config!, spec).Load(), null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                read = (null, ex);
            }

            _lists[key] = read;
        }

        return read.List ?? throw read.Failed!;
    }

    /// <summary>Where a list is read from, and how: what makes two reads the same read.</summary>
    private string ListKey(ProductSourceSpec spec) => spec.Kind == ProductSourceKind.Odbc
        ? $"odbc\n{spec.Odbc?.Connection}\n{spec.Odbc?.Query}\n{spec.Odbc?.TimeoutSeconds}"
        : $"{spec.Kind}\n{Config!.ResolvePath(spec.Path)}\n{spec.Sheet}\n{spec.Encoding}\n{spec.Delimiter}";

    /// <summary>What separates the values in the station's list file, as its file names it.</summary>
    public ListDelimiter? ProductsDelimiter
    {
        get => ListDelimiters.Find(SelectedStation?.Products.Delimiter);
        set
        {
            if (value is not null)
            {
                EditProducts(p => p.Delimiter = value.Name);
            }
        }
    }

    public string ProductsEncoding
    {
        get => SelectedStation?.Products.Encoding ?? string.Empty;
        set
        {
            if (!string.IsNullOrEmpty(value))
            {
                EditProducts(p => p.Encoding = value);
            }
        }
    }

    /// <summary>
    /// Said while the station is this computer's and its settings name a product file of its
    /// own, as Settings could set before 2026-12-15: it takes the place of the station's list
    /// on this computer, so its labels and its preview read that, and the list here is for
    /// the station's other computers. <see cref="UseStationListCommand"/> drops it.
    /// </summary>
    public string? ItemsNote =>
        SelectedStation is { } s && IsThisStation(s) && !string.IsNullOrWhiteSpace(_local.ItemsPath)
            ? $"This computer reads a product file of its own in place of the list here, {_local.ItemsPath}, as an earlier Gumption's Settings set it: its labels and its preview show that file's products. The station's other computers read the list here."
            : null;

    /// <summary>
    /// Drops this computer's own product file, so it reads the station's list as its other
    /// computers do. Kept in this computer's settings on Save.
    /// </summary>
    [RelayCommand]
    private void UseStationList()
    {
        _local.ItemsPath = null;
        _localEdited = true;
        OnPropertyChanged(nameof(HasLocalChanges));
        _products.Clear();
        if (SelectedStation is { } s)
        {
            ShowProducts(s);
            SelectedProduct = Products.FirstOrDefault();
        }

        ShowStation();
    }

    /// <summary>
    /// What the file's path means for the station's computers. One in the setup's folder goes
    /// with the setup; a full path elsewhere is read by each computer where it is, as a
    /// register's export on each computer is; a full path into the setup's folder is refused
    /// when a shared setup is published (D8), since each computer would look on its own disk.
    /// </summary>
    public string? ProductsPathNote
    {
        get
        {
            if (Config is null || !ProductsIsFile || SelectedStation?.Products.Path is not { Length: > 0 } path)
            {
                return null;
            }

            if (!Path.IsPathRooted(path))
            {
                return "In the setup's folder, so the file goes with the setup: if the setup is shared, the computers following it read the file as it was when the setup was last saved.";
            }

            return SiteFolder.IsInside(Path.GetFullPath(path), Path.GetFullPath(Config.BaseDirectory))
                ? $"A full path into the setup's folder: name it from the folder instead, as {RelativeToConfig(path)}, or a shared setup is not published."
                : "A full path outside the setup: each computer at the station reads the file there, on its own disk or a share, such as where its register saves an export. The file does not go with the setup.";
        }
    }

    // ---- what this computer keeps of the list: its database password ----

    /// <summary>Whether this computer's own settings were changed here, as by dropping its own file: kept on Save.</summary>
    private bool _localEdited;

    /// <summary>
    /// A database password typed to replace the one this computer keeps, set by the panel from
    /// its password field; empty keeps the one saved. It is this computer's, encrypted for it
    /// into its own settings by Keep password or Save, never into the station's file, which
    /// every computer shares in plain text. Test reads with it as typed. It stays while
    /// another station is looked at, and is asked about before it would be lost (D61).
    /// </summary>
    public string NewDatabasePassword
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            _passwordProblem = null;
            PasswordTested = null;
            OnPropertyChanged();
            OnDatabasePasswordChanged();
        }
    } = string.Empty;

    /// <summary>Whether the station is this computer's and reads a database, whose user's password this computer keeps.</summary>
    public bool AsksDatabasePassword => SelectedStation is { Products.Kind: ProductSourceKind.Odbc } s && IsThisStation(s);

    /// <summary>Whether this computer keeps a database password, which it may be told to forget.</summary>
    public bool HasSavedDatabasePassword => _local.DatabasePassword is not null;

    /// <summary>
    /// Whether the panel asks for the password in a field. One already kept is shown as kept,
    /// with buttons to change and forget it: an empty field looks as if there were none (D61).
    /// </summary>
    public bool TypesDatabasePassword => !HasSavedDatabasePassword || _changesPassword || NewDatabasePassword.Length > 0;

    /// <summary>Whether a password typed in place of the one kept can be given up, and the one kept left as it is.</summary>
    public bool CanLeaveDatabasePassword => HasSavedDatabasePassword && TypesDatabasePassword;

    private bool _changesPassword;

    /// <summary>Why the password was not kept or forgotten, until the next try or the next letter.</summary>
    private string? _passwordProblem;

    /// <summary>Where the password stands: kept, typed and not kept, or none.</summary>
    public string DatabasePasswordHint =>
        _passwordProblem is { } problem ? $"Not done: {problem}"
        : (HasSavedDatabasePassword, NewDatabasePassword.Length > 0) switch
        {
            (true, true) => "Not kept yet: press Keep password. Until then the station signs in with the one already kept.",
            (false, true) => "Not kept yet: press Keep password.",
            (true, false) when _changesPassword => "The station signs in with the one already kept until another is.",
            (true, false) => "Kept on this computer.",
            _ => "None kept on this computer yet.",
        };

    /// <summary>Said of another station's database, whose password its own computers keep.</summary>
    public string? DatabasePasswordNote => SelectedStation is { Products.Kind: ProductSourceKind.Odbc } s && !IsThisStation(s)
        ? "If the database user needs a password, each computer at this station keeps its own, encrypted for that computer: enter it on each, in its guided setup or on Stations there."
        : null;

    /// <summary>Said under a Test that read the list with the password typed, until it is kept, given up or typed over.</summary>
    [ObservableProperty]
    public partial string? PasswordTested { get; set; }

    partial void OnListTestChanged(string? value) => PasswordTested = null;

    private bool CanKeepDatabasePassword => NewDatabasePassword.Length > 0;

    /// <summary>
    /// Keep the password typed, at once and on this computer alone. Save keeps it too, but on
    /// a computer following a shared setup that button says Publish, which a password never is.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanKeepDatabasePassword))]
    private void KeepDatabasePassword() => SavePassword(() => SecretStore.Protect(NewDatabasePassword, SecretUse.Database));

    /// <summary>Type a password in place of the one kept, which stays in use until another is kept.</summary>
    [RelayCommand]
    private void ChangeDatabasePassword()
    {
        _changesPassword = true;
        OnDatabasePasswordChanged();
    }

    /// <summary>Give up what was typed, and leave the password kept as it is.</summary>
    [RelayCommand]
    private void LeaveDatabasePassword()
    {
        _changesPassword = false;
        _passwordProblem = null;
        NewDatabasePassword = string.Empty;
        OnDatabasePasswordChanged();
    }

    /// <summary>Forget the password this computer keeps, at once, as it is kept, once asked.</summary>
    [RelayCommand]
    private void ForgetDatabasePassword()
    {
        if (Confirm("Forget the database password this computer keeps? Its station cannot read the database until one is entered again."))
        {
            SavePassword(() => null);
        }
    }

    /// <summary>Puts the database password in this computer's settings, and nothing else that is not saved yet.</summary>
    private void SavePassword(Func<string?> password)
    {
        try
        {
            LocalSettings saved = LocalSettings.Load(_options.SettingsPath, out _);
            saved.DatabasePassword = password();
            saved.Save(_options.SettingsPath);
            _local.DatabasePassword = saved.DatabasePassword;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            _logger.LogError(ex, "The database password was not saved");
            _passwordProblem = ex.Message;
            OnDatabasePasswordChanged();
            return;
        }

        SavedAny = true; // The station loaded with the one before.
        LeaveDatabasePassword();
    }

    private void OnDatabasePasswordChanged()
    {
        foreach (string p in new[] { nameof(HasSavedDatabasePassword), nameof(TypesDatabasePassword), nameof(CanLeaveDatabasePassword), nameof(DatabasePasswordHint), nameof(HasLocalChanges) })
        {
            OnPropertyChanged(p);
        }

        KeepDatabasePasswordCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Whether Save has something of this computer's own to keep: a password typed, or its own file dropped.</summary>
    public bool HasLocalChanges => _localEdited || NewDatabasePassword.Length > 0;

    /// <summary>
    /// Keeps what the panel changed of this computer's own settings: the database password,
    /// encrypted for it, and its own file dropped. The rest are kept as they are on disk,
    /// since Settings may have saved them since. Null when saved, or why not.
    /// </summary>
    private string? SaveLocal()
    {
        try
        {
            LocalSettings saved = LocalSettings.Load(_options.SettingsPath, out _);
            if (NewDatabasePassword.Length > 0)
            {
                _local.DatabasePassword = SecretStore.Protect(NewDatabasePassword, SecretUse.Database);
            }
            else
            {
                _local.DatabasePassword = saved.DatabasePassword; // It may have been kept elsewhere since.
            }

            saved.DatabasePassword = _local.DatabasePassword;
            saved.ItemsPath = _local.ItemsPath;
            saved.Save(_options.SettingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            _logger.LogError(ex, "This computer's settings were not saved");
            return ex.Message;
        }

        _localEdited = false;
        LeaveDatabasePassword();
        return null;
    }

    /// <summary>
    /// Whether the panel changes the station's list. The guided setup on a computer following
    /// a shared setup shows it as it is, since the list is changed where that setup is
    /// published (D15), and asks only for what this computer keeps: its database password,
    /// and a Test.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FollowedListNote))]
    public partial bool CanChangeList { get; set; } = true;

    /// <summary>Said while the panel only shows the station's list, for a computer following a shared setup.</summary>
    public string? FollowedListNote => CanChangeList
        ? null
        : "The shared setup's list, changed where the shared setup is published. This computer keeps only the password of its database user: enter it below, then Test.";

    /// <summary>Where Save writes the station, and who it reaches.</summary>
    public string StationSaveNote
    {
        get
        {
            if (Config is null || SelectedStation is not { } s)
            {
                return string.Empty;
            }

            string file = s.SourceFile is { } f
                ? Path.GetRelativePath(Config.BaseDirectory, f)
                : Path.Combine(StationStore.Folder, s.Id + ".json");
            string where = _inConfigFile.Contains(s)
                ? $"Written in {SiteFolder.ConfigFileName}. {(IsShared ? "Publish" : "Save")} moves it to {file}, and takes it and its comments out of {SiteFolder.ConfigFileName}."
                : $"Saved as {file}.";
            return _shared is { } shared
                ? $"{where} Publish sends it to every station that follows {shared.Follower.Location}."
                : where;
        }
    }

    /// <summary>Fills Stations for the station shown.</summary>
    private void ShowStation()
    {
        StationError = null;
        PackDaysNote = string.Empty;
        StationColumns.Clear();
        StationValues.Clear();

        // The columns to choose from first: a row's choice is never left without its list.
        TakeFacts();
        ShowListColumns();
        if (Config is not null && SelectedStation is { } s)
        {
            foreach (string field in DesignFields.ProductFields(Config, s))
            {
                StationColumns.Add(new StationColumn(field, s.Products.Columns.GetValueOrDefault(field) ?? string.Empty, OnColumnEdited));
            }

            var regulated = new HashSet<string>(StationSetup.RegulatedValues(Config, s), StringComparer.OrdinalIgnoreCase);
            foreach (string key in DesignFields.StationValues(Config, s))
            {
                StationValues.Add(new StationValue(key, s.Values.GetValueOrDefault(key) ?? string.Empty, OnValueEdited, regulated.Contains(key)));
            }
        }

        ShowDateLaws();

        // Made again only when it differs: a list made again under the encoding chosen in it
        // loses that choice on screen, as choosing another product list did.
        string[] encodings = Config is not null && SelectedStation is { } station
            ? [.. CommonEncodings.Append(station.Products.Encoding).Distinct(StringComparer.OrdinalIgnoreCase)]
            : [];
        if (!Encodings.SequenceEqual(encodings))
        {
            Encodings.Clear();
            foreach (string encoding in encodings)
            {
                Encodings.Add(encoding);
            }
        }

        ShowSheets();
        ShowListRead();
        ShowDesignCodes();
        ShowRuleEditors();
        ShowRulePreview();
        OnStationPropertiesChanged();
    }

    /// <summary>The sheets to choose from, read from the workbook now; made again only when they differ, as the encodings are.</summary>
    private void ShowSheets()
    {
        string[] sheets = [];
        if (Config is not null && ProductsIsWorkbook && SelectedStation is { } s)
        {
            string path = Config.ResolvePath(s.Products.Path);
            if (!_sheets.TryGetValue(path, out string[]? read))
            {
                if (ProductSources.ItemsAreElsewhere(Config, s.Products))
                {
                    read = []; // read with the list, which shows them when it is
                }
                else
                {
                    _sheets[path] = read = SheetsOf(path);
                }
            }

            sheets = read;
            if (s.Products.Sheet is { Length: > 0 } named && !sheets.Any(name => SameSheet(name, named)))
            {
                sheets = [.. sheets, named];
            }
        }

        if (!ListSheets.SequenceEqual(sheets))
        {
            ListSheets.Clear();
            foreach (string sheet in sheets)
            {
                ListSheets.Add(sheet);
            }
        }
    }

    /// <summary>
    /// The columns the station's list has, and its facts table's. A database's are those it gave
    /// when last read; settings not read yet wait for Test.
    /// </summary>
    private void ShowListColumns()
    {
        if (Config is null || SelectedStation is not { } s)
        {
            ListColumns.Clear();
            OwnColumns.Clear();
            return;
        }

        IEnumerable<string> header = [];
        ProductSourceSpec spec = AsPrinted(s).Products;
        try
        {
            if (!IsUnread(spec))
            {
                header = ReadList(spec).Header;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            _logger.LogDebug(ex, "The columns of {Station}'s list could not be read", s.Id);
        }

        // The facts' own header, so a column is offered before any product has found its row.
        IEnumerable<string> facts = (_factsNow?.Facts.Header ?? []).Select(c => $"facts.{c}")
            .Concat(Products.SelectMany(p => p.Fields.Keys).Where(k => k.StartsWith("facts.", StringComparison.OrdinalIgnoreCase)));
        Refill(ListColumns, [.. header.Concat(facts).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)]);
        Refill(OwnColumns, [.. (ItemsRead(s.Products)?.Header ?? []).Where(c => c.Length > 0).Distinct(StringComparer.Ordinal)]);
    }

    private void OnColumnEdited(StationColumn row)
    {
        string column = row.Column.Trim();
        EditProducts(p =>
        {
            if (column.Length == 0)
            {
                p.Columns.Remove(row.Field);
            }
            else
            {
                p.Columns[row.Field] = column;
            }
        }, refill: false);
    }

    private void OnValueEdited(StationValue row) => EditStation(s =>
    {
        if (row.Value.Length == 0)
        {
            s.Values.Remove(row.Key);
        }
        else
        {
            s.Values[row.Key] = row.Value;
        }
    });

    /// <summary>How many days before today staff may date a label, as typed (D25).</summary>
    public string PackDaysBack
    {
        get => (SelectedStation?.PackDaysBack ?? 0).ToString(CultureInfo.InvariantCulture);
        set => SetPackDays(value, (s, days) => s.PackDaysBack = days);
    }

    /// <summary>How many days after today staff may date a label, as typed (D25).</summary>
    public string PackDaysAhead
    {
        get => (SelectedStation?.PackDaysAhead ?? 0).ToString(CultureInfo.InvariantCulture);
        set => SetPackDays(value, (s, days) => s.PackDaysAhead = days);
    }

    /// <summary>What was typed for a number of days and is not one; empty otherwise.</summary>
    [ObservableProperty]
    public partial string PackDaysNote { get; set; } = string.Empty;

    private void SetPackDays(string value, Action<StationProfile, int> set)
    {
        string typed = value.Trim();
        int days = 0;
        if (typed.Length > 0 && (!int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out days) || days > StationProfile.MaxPackDays))
        {
            PackDaysNote = $"\"{typed}\" is not a number of days from 0 to {StationProfile.MaxPackDays}.";
            OnStationPropertiesChanged();
            return;
        }

        PackDaysNote = string.Empty;
        EditStation(s => set(s, days));
    }

    /// <summary>
    /// The choices as the station has them. Made once, and set after: a chip made again
    /// under the finger that tapped it would lose the keyboard and a screen reader's place.
    /// </summary>
    private void ShowDateLaws()
    {
        if (DateLaws.Count == 0)
        {
            foreach (StateDateLabels law in DateLabelRules.UsStates.States)
            {
                DateLaws.Add(new DateLawChoice(law, OnDateLawEdited));
            }

            DateLaws.Add(new DateLawChoice(null, OnDateLawEdited));
        }

        List<string>? named = SelectedStation?.DateLabelLaws;
        foreach (DateLawChoice choice in DateLaws)
        {
            choice.Show(choice.Id is { } id ? named?.Contains(id, StringComparer.OrdinalIgnoreCase) == true : named is { Count: 0 });
        }
    }

    private void OnDateLawEdited(DateLawChoice edited)
    {
        // Every one put out again is a question not answered, which is not the answer "none".
        List<string> named = [.. DateLaws.Where(c => c.Chosen).Select(c => c.Id).OfType<string>()];
        bool none = edited.Id is null && edited.Chosen;
        EditStation(s => s.DateLabelLaws = none ? [] : named.Count > 0 ? named : null);
        ShowDateLaws();
    }

    private void EditStation(Action<StationProfile> edit)
    {
        if (SelectedStation is not { } s)
        {
            return;
        }

        edit(s);
        MarkDirty(s);
        OnStationPropertiesChanged();
        OnPropertyChanged(nameof(SaveScope));
    }

    /// <summary>
    /// A change to where or how the products are read: they are read again for the preview,
    /// away from the screen when they are on another computer, and a new list or encoding refills the panel, since its columns may differ. A database
    /// is not read on an edit, unless it was read with these settings before: it is read on
    /// Test, away from the screen, and the preview shows a stand-in product meanwhile.
    /// </summary>
    private void EditProducts(Action<ProductSourceSpec> edit, bool refill = true)
    {
        if (SelectedStation is not { } s)
        {
            return;
        }

        string before = StationStore.Serialize(s);
        EditStation(st => edit(st.Products));
        if (StationStore.Serialize(s) == before)
        {
            return;
        }

        ListTest = null;
        _products.Remove(s.Id);
        if (AsPrinted(s).Products is { Kind: ProductSourceKind.Odbc } database && !_lists.ContainsKey(ListKey(database)))
        {
            _products[s.Id] = [Placeholder()];
        }

        if (refill)
        {
            ShowProductsKept(s);
            ShowStation();
        }
        else
        {
            TakeFacts();
            ShowProductsKept(s);
            ShowListRead();
            ShowRulePreview();
        }
    }

    private void OnStationPropertiesChanged()
    {
        foreach (string p in new[] { nameof(StationName), nameof(StationIdNote), nameof(StationTemplate), nameof(PackDaysBack), nameof(PackDaysAhead), nameof(ProductsPath), nameof(ProductsIsFile), nameof(ProductsIsWorkbook), nameof(ProductsIsText), nameof(ProductsSheet), nameof(ProductsIsDatabase), nameof(ProductsSource), nameof(ProductsConnection), nameof(ProductsQuery), nameof(ConnectionProblem), nameof(QueryProblem), nameof(ProductsEncoding), nameof(ProductsDelimiter), nameof(CanUseSample), nameof(ItemsNote), nameof(ProductsPathNote), nameof(AsksDatabasePassword), nameof(HasSavedDatabasePassword), nameof(TypesDatabasePassword), nameof(CanLeaveDatabasePassword), nameof(DatabasePasswordHint), nameof(DatabasePasswordNote), nameof(StationSaveNote), nameof(DesignColumn) })
        {
            OnPropertyChanged(p);
        }

        OnAgesChanged();
        ShowSections();
    }

    // ---- commands: stations ----

    [RelayCommand]
    private void NewStation() => AddNewStation("New station");

    /// <summary>
    /// A new station named <paramref name="name"/>, saved on Save. Its id is made from the
    /// name now and never changes after (D14), so the guided setup asks for the name first.
    /// </summary>
    public void AddNewStation(string name)
    {
        if (Config is null || string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        name = name.Trim();
        var station = new StationProfile
        {
            Id = StationStore.IdFrom(name, TakenIds()),
            Name = name,
            Template = SelectedTemplate?.Id ?? Templates.FirstOrDefault()?.Id ?? string.Empty,
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec { Path = string.Empty },
        };
        AddStation(station);
    }

    [RelayCommand]
    private void CopyStation()
    {
        if (Config is null || SelectedStation is not { } source)
        {
            return;
        }

        StationProfile copy = DesignStore.Clone(source);
        copy.Name = source.Name + " (copy)";
        copy.Id = StationStore.IdFrom(copy.Name, TakenIds());
        copy.SourceFile = null;
        AddStation(copy);
    }

    /// <summary>
    /// The ids a new station cannot take: every station's; a deleted one's, since the
    /// computers that chose it were told they stop, not that they follow a new station; and
    /// every station file's name, whatever station the file holds.
    /// </summary>
    private IEnumerable<string> TakenIds() =>
        Stations.Concat(_deletedStations).Select(s => s.Id).Concat(StationStore.FileIds(Config!));

    private void AddStation(StationProfile station)
    {
        Config!.Stations.Add(station);
        Stations.Add(station);
        MarkDirty(station);
        SelectedStation = station;
        Status = $"\"{station.Name}\" is saved as {Path.Combine(StationStore.Folder, station.Id + ".json")}. Its id, \"{station.Id}\", never changes; its name can.";
    }

    [RelayCommand]
    private void DeleteStation()
    {
        if (Config is null || SelectedStation is not { } s)
        {
            return;
        }

        if (Stations.Count == 1)
        {
            Status = "Not deleted: a site needs a station.";
            return;
        }

        if (string.Equals(Config.DefaultStation, s.Id, StringComparison.OrdinalIgnoreCase))
        {
            Status = $"Not deleted: \"{s.Name}\" is the site's default station, \"defaultStation\" in {SiteFolder.ConfigFileName}. Make another the default there first.";
            return;
        }

        bool ours = ThisStation() is { } own && own.Id.Equals(s.Id, StringComparison.OrdinalIgnoreCase);
        if (!Confirm($"Delete the station \"{s.Name}\"? Every computer that chose it{(ours ? ", this one too," : string.Empty)} stops, saying there is no station \"{s.Id}\", until its Settings picks another. The station is removed when you save."))
        {
            return;
        }

        Config.Stations.Remove(s);
        Stations.Remove(s);
        _dirty.Remove(s);
        if (s.SourceFile is not null || _inConfigFile.Contains(s))
        {
            _deletedStations.Add(s);
        }

        UpdateDirty();
        SelectedStation = Stations.FirstOrDefault();
    }

    /// <summary>
    /// Takes out the stations deleted here, then writes those changed (D14). Deletions go
    /// first, so a station moved out of <c>gumption.jsonc</c> can take a file name a deleted
    /// station's file had.
    /// </summary>
    /// <returns>How many station files were written.</returns>
    private int SaveStations()
    {
        foreach (StationProfile s in _deletedStations.ToList())
        {
            StationStore.Remove(Config!, s);
            _inConfigFile.Remove(s);
            _deletedStations.Remove(s);
        }

        int files = 0;
        foreach (StationProfile s in Stations.Where(_dirty.Contains).ToList())
        {
            if (_inConfigFile.Contains(s))
            {
                StationStore.MoveOut(Config!, s);
                _inConfigFile.Remove(s);
            }
            else
            {
                StationStore.Save(Config!, s);
            }

            _saved[s] = Written(s);
            _dirty.Remove(s);
            files++;
        }

        return files;
    }
}
