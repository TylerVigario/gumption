using System.Collections.ObjectModel;
using System.Windows.Data;
using Gumption.Configuration;
using Gumption.Data;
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

    /// <summary>What the list shows, and so what UI Automation, and a screen reader, names the row.</summary>
    public override string ToString() => Column.Length == 0 ? Field : $"{Field}: {Column}";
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

/// <summary>The Design screen's Station tab (D14): the station the preview is for, as a file Gumption writes.</summary>
public sealed partial class DesignerViewModel
{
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

    /// <summary>The columns of the station's product list, to choose from.</summary>
    public ObservableCollection<string> ListColumns { get; } = [];

    /// <summary>The encodings to choose from: the common ones, and the station's own if it is another.</summary>
    public ObservableCollection<string> Encodings { get; } = [];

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
            p.Path = value.Trim();
            if (p.Path.Length > 0)
            {
                p.Kind = ProductSourceKind.Csv;
            }
        });
    }

    /// <summary>Whether the station reads its list from a file, whose encoding is asked; a database's driver knows its own.</summary>
    public bool ProductsIsFile => SelectedStation?.Products.Kind != ProductSourceKind.Odbc;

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
    /// Said while the station is this computer's and its Settings name a product file of its
    /// own: the preview reads that, and the path here is for every other computer. Said too
    /// of a station that reads a database, which this screen does not set up.
    /// </summary>
    public string? ItemsNote =>
        SelectedStation is not { } s ? null
        : ThisStation() is { } own && own.Id.Equals(s.Id, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(_local.ItemsPath)
            ? $"This computer reads its products from {_local.ItemsPath}, set in its Settings; the preview shows those. Other computers at this station read the file here."
        : s.Products.Kind == ProductSourceKind.Odbc
            ? $"This station reads its products from a database, {s.Products.Odbc?.Connection}, with the query in its file. A file named here is read instead."
            : null;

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
                ? $"Written in {SiteFolder.ConfigFileName}. Save moves it to {file}, and takes it and its comments out of {SiteFolder.ConfigFileName}."
                : $"Saved as {file}.";
            return _shared is { } shared
                ? $"{where} Save publishes it to every station that follows {shared.Follower.Location}."
                : where;
        }
    }

    /// <summary>Fills the tab for the station the preview is for.</summary>
    private void ShowStation()
    {
        StationError = null;
        StationColumns.Clear();
        StationValues.Clear();

        // The columns to choose from first: a row's choice is never left without its list.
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

        OnStationPropertiesChanged();
    }

    /// <summary>The columns the station's list has, and the facts columns its products were given.</summary>
    private void ShowListColumns()
    {
        ListColumns.Clear();
        if (Config is null || SelectedStation is not { } s)
        {
            return;
        }

        IEnumerable<string> header = [];
        try
        {
            header = ProductSources.Items(Config, AsPrinted(s).Products).Load().Header;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            _logger.LogDebug(ex, "The columns of {Station}'s list could not be read", s.Id);
        }

        IEnumerable<string> facts = Products.SelectMany(p => p.Fields.Keys).Where(k => k.StartsWith("facts.", StringComparison.OrdinalIgnoreCase));
        foreach (string column in header.Concat(facts).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            ListColumns.Add(column);
        }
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
    /// and a new list or encoding refills the tab, since its columns may differ.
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

        _products.Remove(s.Id);
        string? keep = SelectedProduct?.Code;
        ShowProducts(s);
        SelectedProduct = Products.FirstOrDefault(p => p.Code.Equals(keep, StringComparison.OrdinalIgnoreCase)) ?? Products.FirstOrDefault();
        if (refill)
        {
            ShowStation();
        }
    }

    private void OnStationPropertiesChanged()
    {
        foreach (string p in new[] { nameof(StationName), nameof(StationIdNote), nameof(StationTemplate), nameof(ProductsPath), nameof(ProductsIsFile), nameof(ProductsEncoding), nameof(ItemsNote), nameof(StationSaveNote) })
        {
            OnPropertyChanged(p);
        }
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
