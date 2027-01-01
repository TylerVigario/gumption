using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;

namespace Gumption.Station.ViewModels;

/// <summary>Two columns that hold the same products, offered to link the facts to the product list by (D82).</summary>
public sealed record FactsMatchOffer(FactsPair Pair)
{
    public string Use => Same ? $"Match by {Pair.Facts}" : $"Match {Pair.Facts} to {Pair.List}";

    public string Says =>
        $"\"{Pair.Facts}\" in the facts and \"{Pair.List}\" in the product list match for {Pair.Matched} of {Counted.Of(Pair.Of, "product")}";

    /// <summary>What the button is read as, alone, by a screen reader.</summary>
    public string Spoken => $"{Use}: {Says}";

    private bool Same => Pair.Facts.Equals(Pair.List, StringComparison.OrdinalIgnoreCase);

    public override string ToString() => Spoken;
}

/// <summary>
/// A station's facts table, set up on Stations (D82): the file, which of its rows are in use,
/// and how the station's products find theirs. All of it was the station's file's alone, where
/// whoever set a station up had to write it.
/// </summary>
public sealed partial class DesignerViewModel
{
    public const string ByListColumn = "A column of the product list";

    public const string ByLinkingFile = "A linking file";

    /// <summary>How a product finds its row of the facts.</summary>
    public static IReadOnlyList<string> FactsLinks { get; } = [ByListColumn, ByLinkingFile];

    private const string ReadingFacts = "Reading the facts...";

    /// <summary>What was set of a station's facts before its file was taken out, to come back to, by station.</summary>
    private readonly Dictionary<string, FactsSpec> _factsAside = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The stations whose products are to find their facts by a linking file that is not chosen yet.</summary>
    private readonly HashSet<string> _linking = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The linking file a station had before its products went by a column of the list, to come back to, by station.</summary>
    private readonly Dictionary<string, (string File, string? Sheet)> _keysAside = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The stations whose facts file was just chosen, to see which of the settings it has no column for.</summary>
    private readonly HashSet<string> _factsToFit = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The files read from another computer, by what names them, kept until Reload; null while they are being read.</summary>
    private readonly Dictionary<string, FactsTables?> _factsTables = new(StringComparer.Ordinal);

    /// <summary>The files of the station on screen as last read; null where it names none, or they are being read.</summary>
    private FactsTables? _factsNow;

    private FactsSpec? Facts => SelectedStation?.Products.Facts;

    /// <summary>The read under way of facts files on another computer; a finished one when there is none.</summary>
    public Task FactsBeingRead { get; private set; } = Task.CompletedTask;

    /// <summary>The station's file of facts, relative to the site where it is inside it. Empty where the product list has them all.</summary>
    public string FactsPath
    {
        get => Facts?.Table ?? string.Empty;
        set
        {
            string path = value.Trim();
            if (path == FactsPath || SelectedStation is not { } s)
            {
                return;
            }

            bool larder = HasLarder;
            EditRules(p =>
            {
                if (p.Facts is { IsLarder: true } && !LarderFile.IsNamed(path))
                {
                    LeaveLarder(s.Id, p);
                }

                if (path.Length == 0)
                {
                    if (p.Facts is { } taken)
                    {
                        _factsAside[s.Id] = taken;
                    }

                    p.Facts = null;
                    return;
                }

                if (LarderFile.IsNamed(path))
                {
                    TakeLarder(s.Id, p, path);
                    return;
                }

                p.Facts ??= _factsAside.Remove(s.Id, out FactsSpec? before) ? before : new FactsSpec { Table = path };
                if (p.Facts.Table != path)
                {
                    p.Facts.Table = path;
                    p.Facts.Sheet = null; // the other file's
                }

                _factsToFit.Add(s.Id);
            });
            if (HasLarder != larder)
            {
                ShowStation(); // Larder's file gives what some of the columns did.
            }
        }
    }

    public bool HasFacts => Facts is not null;

    /// <summary>Whether the facts are in a table, whose columns are then to choose.</summary>
    public bool HasFactsTable => Facts is { IsLarder: false };

    // ---- Larder's file (D84) ----

    /// <summary>What a station read a facts table by before Larder's file took its place, to come back to, by station.</summary>
    private readonly Dictionary<string, (FactsSpec? Facts, Dictionary<string, string> Columns, Dictionary<string, string> ItemValuesColumns)> _tableAside = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the facts are in the file Larder makes for a store.</summary>
    public bool HasLarder => Facts is { IsLarder: true };

    /// <summary>Which store the station is at, for Larder's file, which is for one.</summary>
    public string LarderStore =>
        Facts?.Site is not { Length: > 0 } site ? "Not chosen yet"
        : _factsNow?.Larder is { } file && file.Site.Id == site ? $"{file.Site.Name} ({site})"
        : site;

    /// <summary>The store the file is for, to say that this station is at it; empty where that is said already, or the file is not read.</summary>
    public string LarderStoreOffer =>
        HasLarder && _factsNow?.Larder is { } file && file.Site.Id != Facts!.Site ? $"This station is at {file.Site.Name}" : string.Empty;

    public bool OffersLarderStore => LarderStoreOffer.Length > 0;

    [RelayCommand]
    private void UseLarderStore() => EditFacts(OffersLarderStore, f => f.Site = _factsNow!.Larder!.Site.Id);

    /// <summary>
    /// Larder's file in place of a table, or of none. What named the table's columns goes, and so
    /// does asking whether a row is approved: the file has the words themselves, and only approved
    /// ones. Which store the station is at is asked again, since a linking file's name for it need
    /// not be Larder's.
    /// </summary>
    private void TakeLarder(string station, ProductSourceSpec p, string path)
    {
        if (p.Facts is { IsLarder: true } larder)
        {
            larder.Table = path;
            return;
        }

        _tableAside[station] = (p.Facts, new(p.Columns, StringComparer.OrdinalIgnoreCase), new(p.ItemValuesColumns, StringComparer.OrdinalIgnoreCase));
        p.Facts = new FactsSpec { Table = path };
        foreach ((string field, string from) in p.Columns.ToArray())
        {
            string[] own = [.. from.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(c => !c.StartsWith("facts.", StringComparison.OrdinalIgnoreCase))];
            if (own.Length == 0 || LarderLabel.Gives.Contains(field, StringComparer.OrdinalIgnoreCase) || IsOfApproval(field))
            {
                p.Columns.Remove(field);
            }
            else if (from.Contains("facts.", StringComparison.OrdinalIgnoreCase))
            {
                p.Columns[field] = string.Join('|', own);
            }
        }

        foreach (string field in p.ItemValuesColumns.Keys.Where(IsOfApproval).ToArray())
        {
            p.ItemValuesColumns.Remove(field);
        }
    }

    private static bool IsOfApproval(string field) =>
        field.Equals(ProductApprovals.Field, StringComparison.OrdinalIgnoreCase) || field.Equals(ProductApprovals.NoteField, StringComparison.OrdinalIgnoreCase);

    /// <summary>Puts back what <see cref="TakeLarder"/> took out, for a station that goes back to a table or to its list alone.</summary>
    private void LeaveLarder(string station, ProductSourceSpec p)
    {
        p.Facts = null;
        if (!_tableAside.Remove(station, out (FactsSpec? Facts, Dictionary<string, string> Columns, Dictionary<string, string> ItemValuesColumns) before))
        {
            return;
        }

        if (before.Facts is { } facts)
        {
            _factsAside[station] = facts;
        }

        Restore(p.Columns, before.Columns);
        Restore(p.ItemValuesColumns, before.ItemValuesColumns);

        // In the order they were, so a station's file reads as it did; what was added since comes after.
        static void Restore(Dictionary<string, string> now, Dictionary<string, string> before)
        {
            KeyValuePair<string, string>[] since = [.. now.Where(c => !before.ContainsKey(c.Key))];
            now.Clear();
            foreach ((string field, string from) in before.Concat(since))
            {
                now[field] = from;
            }
        }
    }

    public bool FactsIsWorkbook => ExcelWorkbook.IsNamed(FactsPath);

    /// <summary>Whether either file is text, which is saved in some encoding.</summary>
    public bool FactsIsText => Facts is { IsLarder: false } f && (!ExcelWorkbook.IsNamed(f.Table) || (f.Keys is { } keys && !ExcelWorkbook.IsNamed(keys)));

    /// <summary>The sheets of the facts' workbook with anything on them.</summary>
    public ObservableCollection<string> FactsSheets { get; } = [];

    public string? FactsSheet
    {
        get => SheetOf(Facts?.Sheet, FactsSheets);
        set => EditFacts(!string.IsNullOrEmpty(value) && value != FactsSheet, f =>
        {
            f.Sheet = value;
            _factsToFit.Add(SelectedStation!.Id);
        });
    }

    public string FactsEncoding
    {
        get => Facts?.Encoding ?? TextEncodings.Default;
        set => EditFacts(!string.IsNullOrEmpty(value) && value != FactsEncoding, f => f.Encoding = value);
    }

    /// <summary>The encodings to choose from: the usual ones, and the facts' own.</summary>
    public ObservableCollection<string> FactsEncodings { get; } = [];

    /// <summary>The columns of the facts table, to choose from.</summary>
    public ObservableCollection<string> FactsHeader { get; } = [];

    /// <summary>The facts table's column that names each row's product.</summary>
    public string FactsProductColumn
    {
        get => Facts?.KeyColumn ?? string.Empty;
        set => EditFacts(!string.IsNullOrWhiteSpace(value) && value.Trim() != FactsProductColumn, f => f.KeyColumn = value.Trim());
    }

    /// <summary>The column that says which rows are in use; empty where every row is.</summary>
    public string FactsStatusColumn
    {
        get => Facts?.StatusColumn ?? string.Empty;
        set => EditFacts(value is not null && value.Trim() != FactsStatusColumn, f => f.StatusColumn = value!.Trim() is { Length: > 0 } column ? column : null);
    }

    public bool HasFactsStatus => FactsStatusColumn.Length > 0;

    /// <summary>What that column says in a row in use.</summary>
    public string FactsInUse
    {
        get => Facts?.CurrentStatus ?? string.Empty;
        set => EditFacts(!string.IsNullOrWhiteSpace(value) && value.Trim() != FactsInUse, f => f.CurrentStatus = value.Trim());
    }

    /// <summary>What the status column says in the file, to choose the word for a row in use from.</summary>
    public ObservableCollection<string> FactsStatuses { get; } = [];

    /// <summary>
    /// How the station's products find their facts. A list with the product column in it goes by
    /// that whatever the linking file says, as the station does, so that is what is shown.
    /// </summary>
    public string FactsLink
    {
        get => Facts is not { } f ? ByListColumn
            : f.Keys is null ? _linking.Contains(SelectedStation!.Id) ? ByLinkingFile : ByListColumn
            : f.ProductColumn is { } column && ListHas(column) == true ? ByListColumn : ByLinkingFile;
        set
        {
            if (string.IsNullOrEmpty(value) || value == FactsLink || SelectedStation is not { } s)
            {
                return;
            }

            bool linking = value == ByLinkingFile;
            _ = linking ? _linking.Add(s.Id) : _linking.Remove(s.Id);
            EditFacts(true, f =>
            {
                if (linking)
                {
                    // The list's own column would go before the file.
                    f.ProductColumn = f.ProductColumn is { } column && ListHas(column) == true ? null : f.ProductColumn;
                    if (f.Keys is null && _keysAside.Remove(s.Id, out (string File, string? Sheet) before))
                    {
                        (f.Keys, f.KeysSheet) = before;
                    }
                }
                else
                {
                    if (f.Keys is { } file)
                    {
                        _keysAside[s.Id] = (file, f.KeysSheet);
                    }

                    f.Keys = f.KeysSheet = null;
                    f.ProductColumn ??= new FactsSpec { Table = string.Empty }.ProductColumn;
                }
            });

            // Nothing in the station's file may have changed: no linking file is chosen yet.
            ShowFacts();
            ShowSections();
        }
    }

    public bool LinksByFile => HasFactsTable && FactsLink == ByLinkingFile;

    public bool LinksByColumn => HasFactsTable && !LinksByFile;

    /// <summary>The product list's columns as the list heads them, without the facts'.</summary>
    public ObservableCollection<string> OwnColumns { get; } = [];

    /// <summary>The product list's column with what the facts' product column has.</summary>
    public string FactsListColumn
    {
        get => Facts?.ProductColumn ?? string.Empty;
        set => EditFacts(!string.IsNullOrWhiteSpace(value) && value.Trim() != FactsListColumn, f => f.ProductColumn = value.Trim());
    }

    /// <summary>The pairs of columns that hold the same products, while the two chosen match none.</summary>
    public ObservableCollection<FactsMatchOffer> FactsOffers { get; } = [];

    /// <summary>What <see cref="FactsOffers"/> were found by; empty when there are none.</summary>
    [ObservableProperty]
    public partial string FactsOffered { get; set; } = string.Empty;

    private const int MostPairs = 3;

    [RelayCommand]
    private void UseFactsMatch(FactsMatchOffer? offer) => EditFacts(offer is not null, f => (f.KeyColumn, f.ProductColumn) = (offer!.Pair.Facts, offer.Pair.List));

    public string KeysPath
    {
        get => Facts?.Keys ?? string.Empty;
        set => EditFacts(value is not null && value.Trim() != KeysPath, f =>
        {
            string path = value!.Trim();
            _linking.Add(SelectedStation!.Id); // still by a linking file, if none is chosen now
            f.Keys = path.Length == 0 ? null : path;
            f.KeysSheet = null;
        });
    }

    public bool KeysIsWorkbook => ExcelWorkbook.IsNamed(KeysPath);

    public ObservableCollection<string> KeysSheets { get; } = [];

    public string? KeysSheet
    {
        get => SheetOf(Facts?.KeysSheet, KeysSheets);
        set => EditFacts(!string.IsNullOrEmpty(value) && value != KeysSheet, f => f.KeysSheet = value);
    }

    /// <summary>The linking file's columns, to choose from.</summary>
    public ObservableCollection<string> KeysHeader { get; } = [];

    public string KeysStoreColumn
    {
        get => Facts?.KeysColumn("site") ?? string.Empty;
        set => SetKeysColumn("site", value);
    }

    public string KeysItemColumn
    {
        get => Facts?.KeysColumn("code") ?? string.Empty;
        set => SetKeysColumn("code", value);
    }

    public string KeysProductColumn
    {
        get => Facts?.KeysColumn("product") ?? string.Empty;
        set => SetKeysColumn("product", value);
    }

    private void SetKeysColumn(string field, string? value)
    {
        string column = value?.Trim() ?? string.Empty;
        EditFacts(Facts is { } now && column.Length > 0 && column != now.KeysColumn(field), f =>
        {
            f.KeysColumns.Remove(field);
            if (!column.Equals(field, StringComparison.OrdinalIgnoreCase))
            {
                f.KeysColumns[field] = column;
            }
        });
    }

    /// <summary>The stores the linking file has rows for, to choose from.</summary>
    public ObservableCollection<string> Stores { get; } = [];

    /// <summary>This station's store, as the linking file names it.</summary>
    public string FactsStore
    {
        get => Facts?.Site ?? string.Empty;
        set => EditFacts(value is not null && value.Trim() != FactsStore, f => f.Site = value!.Trim() is { Length: > 0 } store ? store : null);
    }

    /// <summary>What is left to choose, or how many of the station's products have facts.</summary>
    public string FactsNote => FactsFileNote.Length > 0 ? FactsFileNote : FactsLinkNote;

    /// <summary>What there is to say of the facts' own file, beside it.</summary>
    [ObservableProperty]
    public partial string FactsFileNote { get; set; } = string.Empty;

    /// <summary>What there is to say of the products and their facts, beside how they are linked, once the file is as it should be.</summary>
    [ObservableProperty]
    public partial string FactsLinkNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial NoticeKind FactsKind { get; set; }

    /// <summary>What the station's file says of its facts that no screen sets; empty for nothing.</summary>
    public string FactsAlso
    {
        get
        {
            string[] said =
            [
                .. (Facts?.Include ?? []).Select(f => $"only rows whose {f.Key} matches {f.Value} are used"),
                .. (Facts?.Expect ?? []).Select(f => $"a product whose {f.Key} does not match {f.Value} is marked to check"),
            ];
            return said.Length == 0 ? string.Empty : $"Set in the station's file: {string.Join("; ", said)}.";
        }
    }

    /// <summary>The fields the designs read that nothing gives, and the facts have a column named for; empty for none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFactsFields))]
    public partial string FactsFields { get; set; } = string.Empty;

    public bool HasFactsFields => FactsFields.Length > 0;

    /// <summary>Reads each of them from the facts, and shows the columns as they then are. Whether a row is approved is not among them, since that stops labels: it is chosen with the columns.</summary>
    [RelayCommand]
    private void ReadFactsFields()
    {
        string[] fields = [.. FieldsInFacts()];
        if (fields.Length == 0)
        {
            return;
        }

        EditRules(p =>
        {
            foreach (string field in fields)
            {
                p.Columns[field] = $"facts.{_factsNow!.Facts.Header.First(h => h.Equals(field, StringComparison.OrdinalIgnoreCase))}";
            }
        });
        ShowStation();
        OpenSection(StationPart.Columns);
    }

    private IEnumerable<string> FieldsInFacts() =>
        _factsNow is not { } read || _listRead.Count == 0
            ? []
            : StationColumns.Select(c => c.Field).Where(f =>
                string.IsNullOrWhiteSpace(SelectedStation!.Products.Columns.GetValueOrDefault(f))
                && f is not (ProductApprovals.Field or ProductApprovals.NoteField or ItemValueTable.ItemNumber)
                && read.Facts.Header.Contains(f, StringComparer.OrdinalIgnoreCase)
                && !_listRead.Any(p => p.Fields.GetValueOrDefault(f) is { Length: > 0 }));

    /// <summary>A file chosen for the facts, kept relative to the site when it is inside it.</summary>
    public void ChooseFacts(string path) => FactsPath = RelativeToConfig(path);

    /// <summary>A file chosen to link item numbers to the facts, kept as <see cref="ChooseFacts"/> keeps its.</summary>
    public void ChooseKeys(string path) => KeysPath = RelativeToConfig(path);

    private static string? SheetOf(string? named, IReadOnlyList<string> sheets) =>
        named is { Length: > 0 } ? sheets.FirstOrDefault(s => SameSheet(s, named)) ?? named : sheets.Count == 1 ? sheets[0] : null;

    /// <summary>Whether the product list has a column headed just so, as the station looks for it; null where the list is not read.</summary>
    private bool? ListHas(string column) => OwnColumns.Count == 0 ? null : OwnColumns.Contains(column, StringComparer.Ordinal);

    private void EditFacts(bool changed, Action<FactsSpec> edit)
    {
        if (changed && Facts is not null)
        {
            EditRules(p => edit(p.Facts!));
        }
    }

    /// <summary>Reads the station's facts files as it names them now, before its products are shown by them.</summary>
    private void TakeFacts()
    {
        _factsNow = ReadFactsFiles();
        if (StatusIsNotThere())
        {
            EditStation(s => s.Products.Facts!.StatusColumn = null);
        }
    }

    /// <summary>
    /// Whether a file just chosen has no column of the status it is set to go by, as one with
    /// a row for each product has none: every row is then in use. Asked once of each file, so
    /// a column that later goes missing is said, and not passed over.
    /// </summary>
    private bool StatusIsNotThere() =>
        _factsNow is { Facts.Table: not null } read && SelectedStation is { } s && _factsToFit.Remove(s.Id)
        && Facts?.StatusColumn is { } status && read.Facts.Lacks(status);

    /// <summary>The station's facts files as they are now: read at once on this computer, and away from the screen from another.</summary>
    private FactsTables? ReadFactsFiles()
    {
        if (Config is not { } config || SelectedStation is not { Products: { Facts: { } facts } spec })
        {
            return null;
        }

        if (!ProductSources.FactsAreElsewhere(config, spec))
        {
            return FactsTables.Read(config, facts);
        }

        string key = FilesKey(facts);
        if (!_factsTables.TryGetValue(key, out FactsTables? read))
        {
            _factsTables[key] = null;
            FactsBeingRead = ReadFactsFilesAsync(config, key, DesignStore.Clone(facts));
        }

        return read;
    }

    private async Task ReadFactsFilesAsync(LabelConfig config, string key, FactsSpec facts)
    {
        int opened = _opened;
        FactsTables read = await Task.Run(() => FactsTables.Read(config, facts));
        if (opened != _opened)
        {
            return;
        }

        _factsTables[key] = read;
        if (Facts is not { } now || FilesKey(now) != key)
        {
            return;
        }

        _factsNow = read;
        if (StatusIsNotThere())
        {
            EditFacts(true, f => f.StatusColumn = null);
            return;
        }

        ShowFacts();
        ShowSections();
    }

    /// <summary>What decides what is read of the files.</summary>
    private static string FilesKey(FactsSpec f) => string.Join('\n', f.Table, f.Sheet, f.Keys, f.KeysSheet, f.Encoding);

    /// <summary>The facts' part: what its files, as last read, have to choose from, and how the choices stand.</summary>
    private void ShowFacts()
    {
        ShowListColumns();
        FactsFile? facts = _factsNow?.Facts, keys = _factsNow?.Keys;
        Refill(FactsSheets, WithNamed(facts?.Sheets ?? [], FactsIsWorkbook ? Facts?.Sheet : null));
        Refill(KeysSheets, WithNamed(keys?.Sheets ?? [], KeysIsWorkbook ? Facts?.KeysSheet : null));
        Refill(FactsEncodings, [.. CommonEncodings.Append(FactsEncoding).Distinct(StringComparer.OrdinalIgnoreCase)]);
        Refill(FactsHeader, facts?.Header ?? []);
        Refill(FactsStatuses, facts?.Values(FactsStatusColumn) ?? []);
        Refill(KeysHeader, keys?.Header ?? []);
        Refill(Stores, keys?.Values(KeysStoreColumn) ?? []);
        foreach (string p in new[]
        {
            nameof(FactsPath), nameof(HasFacts), nameof(HasFactsTable), nameof(HasLarder), nameof(LarderStore), nameof(LarderStoreOffer), nameof(OffersLarderStore), nameof(Fields), nameof(FactsIsWorkbook), nameof(FactsIsText), nameof(FactsSheet), nameof(FactsEncoding), nameof(FactsProductColumn),
            nameof(FactsStatusColumn), nameof(HasFactsStatus), nameof(FactsInUse), nameof(FactsLink), nameof(LinksByFile), nameof(LinksByColumn), nameof(FactsListColumn),
            nameof(KeysPath), nameof(KeysIsWorkbook), nameof(KeysSheet), nameof(KeysStoreColumn), nameof(KeysItemColumn), nameof(KeysProductColumn), nameof(FactsStore), nameof(FactsAlso),
        })
        {
            OnPropertyChanged(p);
        }

        SayFacts();
    }

    /// <summary>A workbook's sheets, and the one named even when that is not among them.</summary>
    private static IReadOnlyList<string> WithNamed(IReadOnlyList<string> sheets, string? named) =>
        named is { Length: > 0 } && !sheets.Any(s => SameSheet(s, named)) ? [.. sheets, named] : sheets;

    /// <summary>How the facts stand with the products as last read, which columns match, and which fields are not read from them yet.</summary>
    private void SayFacts()
    {
        (string Note, NoticeKind Kind)? ofFile = FactsFileSaid();
        (string Note, NoticeKind Kind) ofLink = Facts is { } facts && ofFile is null ? FactsLinkSaid(facts) : (string.Empty, NoticeKind.None);
        FactsKind = ofFile?.Kind ?? ofLink.Kind;
        (FactsFileNote, FactsLinkNote) = (ofFile?.Note ?? string.Empty, ofLink.Note);
        ShowFactsOffers();
        string[] fields = [.. FieldsInFacts()];
        FactsFields = fields.Length == 0 ? string.Empty
            : $"The designs read {Listed(fields)}, which nothing gives yet, and the facts have {(fields.Length == 1 ? "a column of that name" : "columns of those names")}.";
    }

    /// <summary>What keeps the facts' file from being read as set; null when nothing does, or there is none.</summary>
    private (string, NoticeKind)? FactsFileSaid()
    {
        if (Facts is not { } facts)
        {
            return null;
        }

        if (_factsNow?.Facts is not { } table)
        {
            return (ReadingFacts, NoticeKind.None); // nothing for a person to do
        }

        // A file this computer cannot read may be one the station's own can, as its list may.
        if (table.Failed is { } failed)
        {
            return ($"{(facts.IsLarder ? "Larder's file" : "The facts")} cannot be read here: {failed}", NoticeKind.Caution);
        }

        if (facts.IsLarder)
        {
            LarderSite site = _factsNow.Larder!.Site;
            return string.IsNullOrWhiteSpace(facts.Site)
                ? ($"Say whether this station is at {site.Name}, the store the file is for: one item number can be a different product at each store.", NoticeKind.Waiting)
                : facts.Site == site.Id ? null
                : ($"The file is for {site.Name}, and this station is set to {facts.Site}. Choose that store's file, or say that the station is at {site.Name}.", NoticeKind.Waiting);
        }

        if (table.Sheets.Count > 1 && table.Table is null)
        {
            return ("Choose the sheet with the facts.", NoticeKind.Waiting);
        }

        if (table.Lacks(facts.KeyColumn))
        {
            return ($"Choose the column that names the product: the facts have none called \"{facts.KeyColumn}\".", NoticeKind.Waiting);
        }

        if (facts.StatusColumn is { } status && table.Lacks(status))
        {
            return ($"Choose the column that says a row is in use, or leave it empty: the facts have none called \"{status}\".", NoticeKind.Waiting);
        }

        return null;
    }

    private (string, NoticeKind) FactsLinkSaid(FactsSpec facts) =>
        facts.IsLarder ? LarderFound(_factsNow!.Larder!) :
        (LinksByFile ? LinkingToFinish(facts, _factsNow!.Keys) : ColumnToFinish(facts)) ?? AnyInUseTwice(facts, FactsFound());

    /// <summary>Products with two rows in use are said with the count: which of them is the recipe now is a person's to say, and a label reads the first.</summary>
    private (string, NoticeKind) AnyInUseTwice(FactsSpec facts, (string Note, NoticeKind Kind) found)
    {
        IReadOnlyList<string> twice = _listRead.Count == 0 ? [] : _factsNow!.InUseTwice(facts);
        if (twice.Count == 0)
        {
            return found;
        }

        string which = twice.Count > MostMissing ? $"{string.Join(", ", twice.Take(MostMissing))} and {twice.Count - MostMissing} more" : Listed(twice);
        return ($"{found.Note} {which} {(twice.Count == 1 ? "has" : "have")} more than one row in use in the facts, and the first is read.", NoticeKind.Caution);
    }

    private (string, NoticeKind)? ColumnToFinish(FactsSpec facts) =>
        facts.ProductColumn is { } column && ListHas(column) == false
            ? ($"Choose the column of the product list that matches: it has none called \"{column}\".", NoticeKind.Waiting)
            : null;

    private (string, NoticeKind)? LinkingToFinish(FactsSpec facts, FactsFile? keys)
    {
        if (keys is null)
        {
            return ("Choose the linking file.", NoticeKind.Waiting);
        }

        if (keys.Failed is { } failed)
        {
            return ($"The linking file cannot be read here: {failed}", NoticeKind.Caution);
        }

        if (keys.Sheets.Count > 1 && keys.Table is null)
        {
            return ("Choose the sheet with the links.", NoticeKind.Waiting);
        }

        string[] lacking = [.. new[] { "site", "code", "product" }.Select(facts.KeysColumn).Where(keys.Lacks)];
        return lacking.Length > 0 ? ($"Choose the linking file's columns: it has none called {Listed([.. lacking.Select(c => $"\"{c}\"")])}.", NoticeKind.Waiting)
            : string.IsNullOrWhiteSpace(facts.Site) ? ("Choose which store this is.", NoticeKind.Waiting)
            : null;
    }

    /// <summary>When Larder made the file, how many of the station's products it lists, and some of those it does not.</summary>
    private (string, NoticeKind) LarderFound(LarderFile file)
    {
        // How old it is matters as much as what is in it (D86): one nobody makes any more reads as well as ever.
        IReadOnlyList<string> age = OfflineFactsSource.Notes(SelectedStation!.Products.Offline, file.MadeAt, _clock.GetUtcNow());
        string made = string.Join(" ", age.Prepend($"Made {file.MadeAt.LocalDateTime.ToString("MMM d, yyyy, h:mm tt", CultureInfo.InvariantCulture)}."));
        if (_listRead.Count == 0)
        {
            return ($"{made} Once the station's product list is read, how many of its products the file lists is said here.", age.Count == 0 ? NoticeKind.None : NoticeKind.Caution);
        }

        string[] without = [.. _listRead.Where(p => p.Larder is not { IsListed: true }).Select(p => p.Code)];
        string listed = without.Length == 0
            ? $"It lists {(_listRead.Count == 1 ? "the station's one product" : $"all {_listRead.Count} products of the station")}."
            : $"It lists {_listRead.Count - without.Length} of the station's {Counted.Of(_listRead.Count, "product")}. Without: {(without.Length > MostMissing ? $"{string.Join(", ", without.Take(MostMissing))} and {without.Length - MostMissing} more" : Listed(without))}.";
        string wrong = file.Problems.Count == 0 ? string.Empty
            : $" {Counted.Of(file.Problems.Count, "product")} in it cannot be read, the first: {file.Problems[0]}.";
        return ($"{made} {listed}{wrong}", without.Length + file.Problems.Count + age.Count == 0 ? NoticeKind.Good : NoticeKind.Caution);
    }

    /// <summary>How many of the station's products have facts, as Power Query says how many rows a merge matches, and some of those that have none.</summary>
    private (string, NoticeKind) FactsFound()
    {
        if (_listRead.Count == 0)
        {
            return ("Once the station's product list is read, how many of its products have facts is said here.", NoticeKind.None);
        }

        Product[] without = [.. _listRead.Where(p => p.NoFacts is not null)];
        if (without.Length == 0)
        {
            return ($"{(_listRead.Count == 1 ? "The product" : $"All {_listRead.Count} products")} of the station {(_listRead.Count == 1 ? "has" : "have")} facts.", NoticeKind.Good);
        }

        // Many lack them for one reason, which is said once.
        string some = string.Join("; ", without.Take(MostMissing).GroupBy(p => p.NoFacts).Select(g => $"{Listed([.. g.Select(p => p.Code)])} ({g.Key})"));
        int more = without.Length - MostMissing;
        return ($"{_listRead.Count - without.Length} of {Counted.Of(_listRead.Count, "product")} have facts. Without: {some}{(more > 0 ? $"; and {more} more" : string.Empty)}.", NoticeKind.Caution);
    }

    /// <summary>What the part says in the line it is folded to.</summary>
    private string FactsLine()
    {
        if (Facts is not { } facts)
        {
            return "None.";
        }

        int given = _listRead.Count(p => p.Larder?.IsListed ?? p.NoFacts is null);
        string stands = FactsNote == ReadingFacts ? ": being read"
            : _factsNow?.Facts.Failed is not null ? ": not read here"
            : FactsKind == NoticeKind.Waiting ? ": not all chosen yet"
            : _listRead.Count == 0 ? string.Empty
            : $": for {given} of {Counted.Of(_listRead.Count, "product")}";
        return $"{facts.Table}{stands}.";
    }

    private void ShowFactsOffers()
    {
        FactsMatchOffer[] offers = [];
        if (LinksByColumn && _factsNow is { Facts.Table: not null } read && SelectedStation is { } s && ItemsRead(s.Products) is { } items
            && _listRead.Count > 0 && _listRead.All(p => p.NoFacts is not null))
        {
            offers = [.. read.Pairs(s.Products, items).Take(MostPairs).Select(p => new FactsMatchOffer(p))];
        }

        if (!FactsOffers.SequenceEqual(offers))
        {
            FactsOffers.Clear();
            foreach (FactsMatchOffer offer in offers)
            {
                FactsOffers.Add(offer);
            }
        }

        FactsOffered = offers.Length == 0 ? string.Empty : $"Found by what is in them: {string.Join("; ", offers.Select(o => o.Says))}.";
    }

    /// <summary>The station's list as the screen has it; null where it is not read, or cannot be.</summary>
    private ItemList? ItemsRead(ProductSourceSpec spec)
    {
        try
        {
            return spec.HasList && !IsUnread(spec) ? ReadList(spec) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            return null; // the product list's own part says why
        }
    }

    /// <summary>
    /// Makes a list to choose from say what it is to, changing only what differs: one made again
    /// takes the choice out of a box that shows it.
    /// </summary>
    private static void Refill(ObservableCollection<string> shown, IReadOnlyList<string> now)
    {
        for (int i = shown.Count - 1; i >= 0; i--)
        {
            if (!now.Contains(shown[i], StringComparer.Ordinal))
            {
                shown.RemoveAt(i);
            }
        }

        for (int i = 0; i < now.Count; i++)
        {
            int at = shown.IndexOf(now[i]);
            if (at < 0)
            {
                shown.Insert(i, now[i]);
            }
            else if (at != i)
            {
                shown.Move(at, i);
            }
        }
    }
}
