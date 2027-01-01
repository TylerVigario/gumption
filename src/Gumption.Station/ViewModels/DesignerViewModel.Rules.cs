using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;

namespace Gumption.Station.ViewModels;

/// <summary>What a filter on Stations is for.</summary>
public enum FilterUse
{
    /// <summary>Every row kept must match it: <c>include</c>.</summary>
    Keep,

    /// <summary>A row kept must match it or another of the same: <c>includeAny</c>.</summary>
    KeepAny,

    /// <summary>The list's rows to leave out: <c>exclude</c>.</summary>
    LeaveOut,

    /// <summary>The products a rule is for: its <c>where</c>.</summary>
    RuleWhere,
}

/// <summary>A value of a list's column, to choose, with how many of the list's rows have it.</summary>
public sealed partial class FilterValue(string value, int rows, bool chosen, Action changed) : ObservableObject
{
    public string Value { get; } = value;

    public int Rows { get; } = rows;

    /// <summary>What the choice shows: the value, and how many rows have it.</summary>
    public string Label => $"{(Value.Length == 0 ? "(empty)" : Value)}  {Rows}";

    [ObservableProperty]
    public partial bool Chosen { get; set; } = chosen;

    partial void OnChosenChanged(bool value) => changed();

    /// <summary>What UI Automation, and a screen reader, names the choice.</summary>
    public override string ToString() => $"{(Value.Length == 0 ? "(empty)" : Value)}, {Rows} rows";
}

/// <summary>
/// A filter: a column of the list, and which of its values a row must have, or must not, or
/// a rule's product must have. Chosen from the list's own values where it has few enough,
/// and written as a pattern that matches exactly them; otherwise the pattern is typed.
/// </summary>
public sealed partial class RowFilter : ObservableObject
{
    /// <summary>What a filter on the list's rows does, to choose: the segmented choice's words.</summary>
    public static IReadOnlyList<string> UseNames { get; } = ["Must match", "This or another", "Leave out"];

    /// <summary>What each of <see cref="UseNames"/> stands for.</summary>
    private static readonly FilterUse[] UseOf = [FilterUse.Keep, FilterUse.KeepAny, FilterUse.LeaveOut];

    private readonly Action<RowFilter>? _columnChanged;
    private readonly Action<RowFilter>? _useChanged;
    private readonly Action<RowFilter> _changed;
    private readonly Action<RowFilter, string> _typed;

    public RowFilter(FilterUse use, string column, Action<RowFilter> columnChanged, Action<RowFilter> useChanged, Action<RowFilter> changed, Action<RowFilter, string> typed)
    {
        Use = use;
        Column = column;
        _columnChanged = columnChanged;
        _useChanged = useChanged;
        _changed = changed;
        _typed = typed;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UseName))]
    public partial FilterUse Use { get; set; }

    partial void OnUseChanged(FilterUse value) => _useChanged?.Invoke(this);

    /// <summary>The filter's use as the segmented choice shows it, one of <see cref="UseNames"/>; empty for a rule's.</summary>
    public string UseName
    {
        get => Array.IndexOf(UseOf, Use) is >= 0 and var i ? UseNames[i] : string.Empty;
        set
        {
            for (int i = 0; i < UseOf.Length && Use != FilterUse.RuleWhere; i++)
            {
                if (UseNames[i] == value)
                {
                    Use = UseOf[i];
                    return;
                }
            }
        }
    }

    /// <summary>The choices of <see cref="UseName"/>, for binding.</summary>
    public IReadOnlyList<string> Uses => UseNames;

    [ObservableProperty]
    public partial string Column { get; set; }

    partial void OnColumnChanged(string oldValue, string newValue)
    {
        if (!string.Equals(oldValue, newValue, StringComparison.OrdinalIgnoreCase))
        {
            _columnChanged?.Invoke(this);
        }
    }

    /// <summary>The column's values to choose from; empty when the pattern is typed.</summary>
    public ObservableCollection<FilterValue> Values { get; } = [];

    /// <summary>The pattern, as written: by the choices, or typed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PatternText))]
    public partial string Pattern { get; set; } = string.Empty;

    /// <summary>The pattern as typed: written when a station can run it, and the note says why not otherwise.</summary>
    public string PatternText
    {
        get => Pattern;
        set
        {
            _typed(this, value ?? string.Empty);
            OnPropertyChanged();
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Typed))]
    public partial bool Picks { get; set; }

    /// <summary>The pattern is typed: the column has too many values, or none read, or it was written by hand.</summary>
    public bool Typed => !Picks;

    [ObservableProperty]
    public partial string Note { get; set; } = string.Empty;

    /// <summary>
    /// Another filter before it, of the same use, is on the same column. The station's file
    /// keeps one pattern for each, so this one is not written.
    /// </summary>
    internal bool Repeats { get; set; }

    /// <summary>Whether it is on the list's rows, and so has the segmented choice, rather than a rule's.</summary>
    public bool IsRowFilter => Use != FilterUse.RuleWhere;

    /// <summary>The rule whose <c>where</c> it is; null for the weight rule's, and for a filter on the list's rows.</summary>
    public ItemRule? Rule { get; init; }

    internal void ValuesChosen() => _changed(this);

    /// <summary>What UI Automation, and a screen reader, names the filter.</summary>
    public override string ToString() => $"{Use}: {Column} {Pattern}";
}

/// <summary>A weight unit a name may end in, to choose for the weight rule.</summary>
public sealed partial class UnitChoice(string unit, bool chosen, Action changed) : ObservableObject
{
    public string Unit { get; } = unit;

    [ObservableProperty]
    public partial bool Chosen { get; set; } = chosen;

    partial void OnChosenChanged(bool value) => changed();

    public override string ToString() => Unit;
}

/// <summary>One product as the rules read it: its name before and after, its weight, whether it may print, and whether it is an example.</summary>
public sealed record RuleRow(string Code, string Name, string Before, string Weight, string Status, string Reason, bool Kept = false)
{
    public bool HasBefore => Before.Length > 0;

    /// <summary>It may be kept as an example of what the rules give it: it is not one already.</summary>
    public bool CanKeep => !Kept;

    /// <summary>What the button that keeps it as an example is named by, since every row has one.</summary>
    public string KeepName => $"Keep {Code} as an example";

    public bool HasReason => Reason.Length > 0;

    /// <summary>
    /// A row is itself and no other, though the rows made again as the products are read are
    /// equal in every value. UI Automation keeps a list item's peer by its item: one equal to
    /// a row it had seen was given the old peer, which found no row on screen, and so a
    /// screen reader found nothing in it, not even the button that opens it.
    /// </summary>
    public bool Equals(RuleRow? other) => ReferenceEquals(this, other);

    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    public override string ToString() => $"{Code} {Name}: {Status}";
}

/// <summary>Which of the products the list under the rules shows, and how many there are.</summary>
public sealed record RuleView(string Name, int Count)
{
    public override string ToString() => $"{Name} ({Count})";
}

/// <summary>Stations: which rows of the list it reads, and the rules that work out its products' values (D17).</summary>
public sealed partial class DesignerViewModel
{
    /// <summary>More values than this in a column, and they are not offered as choices: the pattern is typed.</summary>
    private const int MostFilterValues = 40;

    /// <summary>The most products the list under the rules shows at once: the counts are of them all.</summary>
    internal const int MostRuleRows = 200;

    private const string WeightTag = "weight-from-name";

    /// <summary>Every product the station's own list gave, as <see cref="ShowListRead"/> last read it.</summary>
    private IReadOnlyList<Product> _listRead = [];

    /// <summary>The filters on the list's rows: what it keeps, and what it leaves out.</summary>
    public ObservableCollection<RowFilter> Filters { get; } = [];

    /// <summary>Which products the weight rule is for: none, or one filter.</summary>
    public ObservableCollection<RowFilter> WeightWhere { get; } = [];

    /// <summary>The units the weight rule reads, to choose.</summary>
    public ObservableCollection<UnitChoice> WeightUnits { get; } = [];

    /// <summary>The fields a rule can read: the name, each the columns map, and each column of the list.</summary>
    public ObservableCollection<string> RuleFields { get; } = [];

    /// <summary>The station's rules, in the order they run, each a card: the weight rule, and the rest, set here.</summary>
    public ObservableCollection<RuleCard> RuleCards { get; } = [];

    /// <summary>The rule shown open, by its place, kept as the cards are made again.</summary>
    private int? _openRule;

    /// <summary>The products as the rules read them, as <see cref="SelectedRuleView"/> picks.</summary>
    public ObservableCollection<RuleRow> RuleRows { get; } = [];

    public ObservableCollection<RuleView> RuleViews { get; } = [];

    [ObservableProperty]
    public partial RuleView? SelectedRuleView { get; set; }

    partial void OnSelectedRuleViewChanged(RuleView? value)
    {
        // None chosen is never a person's choice: it is the view list's ListBox, emptied as
        // the products are read again, writing null back. Taken as a choice, it forgot the
        // view chosen, so keeping a product as an example from All went back to Held.
        if (!_showingRuleViews && value is not null)
        {
            _ruleViewChosen = value.Name;
        }

        ShowRuleRows();
    }

    /// <summary>The view the person chose, kept as the products are read again; until then, the held, or what is to check, or all.</summary>
    private string? _ruleViewChosen;

    private bool _showingRuleViews;

    [ObservableProperty]
    public partial string RulesSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RuleRowsNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ItemValuesNote { get; set; } = string.Empty;

    /// <summary>What <see cref="ItemValuesNote"/> asks for.</summary>
    [ObservableProperty]
    public partial NoticeKind ItemValuesKind { get; set; }

    /// <summary>The item values as last read, to say again what they lack once the station's list is read.</summary>
    private ItemValueTable? _itemValues;

    /// <summary>Whether the station has rules or item values, so its products are shown as they read them.</summary>
    public bool HasRules => SelectedStation is { } s && (s.Products.Rules.Count > 0 || !string.IsNullOrWhiteSpace(s.Products.ItemValues));

    private ItemRule? WeightRule => SelectedStation?.Products.Rules.FirstOrDefault(r => r.Step == RuleStep.Quantity);

    /// <summary>
    /// The list gives each product's weight at the end of a field, such as its name: a
    /// quantity rule, which this turns on and off. It starts reading no unit, since a site
    /// says which its names use.
    /// </summary>
    public bool HasWeightRule
    {
        get => WeightRule is not null;
        set
        {
            if (value == HasWeightRule)
            {
                return;
            }

            EditRules(p =>
            {
                if (value)
                {
                    p.Rules.Insert(0, new ItemRule { Step = RuleStep.Quantity, Tag = WeightTag, From = "name", Rest = "name" });
                }
                else
                {
                    p.Rules.Remove(p.Rules.First(r => r.Step == RuleStep.Quantity));
                }
            });
            ShowRuleEditors();
        }
    }

    /// <summary>The field the weight is read from.</summary>
    public string WeightFrom
    {
        get => WeightRule?.From ?? string.Empty;
        set
        {
            string from = value.Trim();
            if (from.Length == 0 || WeightRule is null)
            {
                OnPropertyChanged(nameof(WeightFrom));
                return;
            }

            EditRules(_ =>
            {
                ItemRule rule = WeightRule!;
                bool takesOff = !string.IsNullOrWhiteSpace(rule.Rest);
                rule.From = from;
                rule.Rest = takesOff ? from : null;
            });
        }
    }

    /// <summary>The weight is taken off the field it was read from, so the name does not print it again.</summary>
    public bool WeightTakesOff
    {
        get => !string.IsNullOrWhiteSpace(WeightRule?.Rest);
        set => EditRules(_ =>
        {
            if (WeightRule is { } rule)
            {
                rule.Rest = value ? rule.From : null;
            }
        });
    }

    /// <summary>The most characters the list keeps in the field, as typed; empty for no limit.</summary>
    public string WeightCutAt
    {
        get => WeightRule?.CutAt?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        set
        {
            string typed = value.Trim();
            if (typed.Length > 0 && (!int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out int limit) || limit < 1))
            {
                WeightNote = $"\"{typed}\" is not a number of characters.";
                OnPropertyChanged(nameof(WeightCutAt));
                return;
            }

            EditRules(_ =>
            {
                if (WeightRule is { } rule)
                {
                    rule.CutAt = typed.Length == 0 ? null : int.Parse(typed, CultureInfo.InvariantCulture);
                }
            });
        }
    }

    [ObservableProperty]
    public partial string WeightNote { get; set; } = string.Empty;

    /// <summary>The station's item values file, relative to the site where it is inside it.</summary>
    public string ItemValuesPath
    {
        get => SelectedStation?.Products.ItemValues ?? string.Empty;
        set
        {
            string path = value.Trim();
            if (path == ItemValuesPath)
            {
                return;
            }

            EditRules(p =>
            {
                p.ItemValues = path.Length == 0 ? null : path;
                p.ItemValuesSheet = null; // the other file's
                FitItemValuesColumns(p);
            });
            ShowItemValues();
            OpenColumnsToChoose();
        }
    }

    /// <summary>The sheets of the item values' workbook with anything on them, and the one named even when that is not among them; none for a file of text.</summary>
    public ObservableCollection<string> ItemValuesSheets { get; } = [];

    public bool ItemValuesIsWorkbook => ExcelWorkbook.IsNamed(ItemValuesPath);

    /// <summary>The sheet the item values are on, as <see cref="ProductsSheet"/> is the products'.</summary>
    public string? ItemValuesSheet
    {
        get => SelectedStation?.Products.ItemValuesSheet is { Length: > 0 } named
            ? ItemValuesSheets.FirstOrDefault(s => SameSheet(s, named)) ?? named
            : ItemValuesSheets.Count == 1 ? ItemValuesSheets[0] : null;
        set
        {
            if (!string.IsNullOrEmpty(value) && value != ItemValuesSheet)
            {
                EditRules(p =>
                {
                    p.ItemValuesSheet = value;
                    FitItemValuesColumns(p);
                });
                ShowItemValues();
                OpenColumnsToChoose();
            }
        }
    }

    public const string EveryColumn = "Every column, by its own name";

    public const string ChosenColumns = "Only the columns chosen";

    /// <summary>What of the item values' file is read: every column as the field of its own name, or those chosen for each field.</summary>
    public static IReadOnlyList<string> ItemValuesReadings { get; } = [EveryColumn, ChosenColumns];

    public string ItemValuesReading
    {
        get => ChoosesItemValuesColumns ? ChosenColumns : EveryColumn;
        set
        {
            if (string.IsNullOrEmpty(value) || value == ItemValuesReading)
            {
                return;
            }

            EditRules(p =>
            {
                p.ItemValuesColumns.Clear();
                if (value == ChosenColumns)
                {
                    p.ItemValuesColumns[ItemValueTable.ItemNumber] = HasItemNumber(ItemValuesHeader) ? ItemValueTable.ItemNumber : string.Empty;
                }
            });
            ShowItemValues();
            OpenColumnsToChoose();
        }
    }

    /// <summary>Whether only the columns chosen are read; the item number's is among them from the start, empty until it is chosen.</summary>
    public bool ChoosesItemValuesColumns => SelectedStation?.Products.ItemValuesColumns.Count > 0;

    public bool HasItemValues => ItemValuesPath.Length > 0;

    /// <summary>The columns of the item values' file, to choose from.</summary>
    public ObservableCollection<string> ItemValuesHeader { get; } = [];

    /// <summary>Each field the designs read, and the item values' column chosen for it; none where every column is read.</summary>
    public ObservableCollection<StationColumn> ItemValuesColumns { get; } = [];

    private static bool HasItemNumber(IEnumerable<string> header) => header.Contains(ItemValueTable.ItemNumber, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The columns for a file just chosen. Those chosen before are kept where it has the item
    /// number's, as a newer export of the same list does. One with no <c>itemNumber</c> is a list
    /// kept for something else, so which column holds the number is asked.
    /// </summary>
    private void FitItemValuesColumns(ProductSourceSpec p)
    {
        IReadOnlyList<string> header = ProductSources.ItemValues(Config!, p)?.Header ?? [];
        if (p.ItemValuesColumns.TryGetValue(ItemValueTable.ItemNumber, out string? number)
            && Columns(number).Any(c => header.Contains(c, StringComparer.OrdinalIgnoreCase)))
        {
            return;
        }

        p.ItemValuesColumns.Clear();
        if (header.Count > 0 && !HasItemNumber(header))
        {
            p.ItemValuesColumns[ItemValueTable.ItemNumber] = string.Empty;
        }
    }

    /// <summary>Opens the columns, which are the next thing to do once only those chosen are read.</summary>
    private void OpenColumnsToChoose()
    {
        if (ChoosesItemValuesColumns)
        {
            Entry(StationPart.Columns).IsOpen = true;
        }
    }

    /// <summary>Each field the designs read, with the list's column and the item values' side by side (D72).</summary>
    public ObservableCollection<FieldRow> FieldRows { get; } = [];

    private void ShowFieldRows()
    {
        FieldRow[] rows =
        [
            .. StationColumns.Select(c => new FieldRow(c.Field, c, ItemValuesColumns.FirstOrDefault(v => v.Field.Equals(c.Field, StringComparison.OrdinalIgnoreCase)))),
            .. ItemValuesColumns.Where(v => !StationColumns.Any(c => c.Field.Equals(v.Field, StringComparison.OrdinalIgnoreCase))).Select(v => new FieldRow(v.Field, null, v)),
        ];
        if (!FieldRows.SequenceEqual(rows))
        {
            FieldRows.Clear();
            foreach (FieldRow row in rows)
            {
                FieldRows.Add(row);
            }
        }
    }

    private void OnItemValuesColumnEdited(StationColumn row)
    {
        string column = row.Column.Trim();
        bool number = row.Field == ItemValueTable.ItemNumber;
        EditRules(p =>
        {
            if (column.Length == 0 && !number)
            {
                p.ItemValuesColumns.Remove(row.Field);
            }
            else
            {
                p.ItemValuesColumns[row.Field] = column;
            }
        });
        ShowItemValues();
    }

    /// <summary>A file chosen for the item values, kept relative to the site when it is inside it.</summary>
    public void ChooseItemValues(string path) => ItemValuesPath = RelativeToConfig(path);

    [RelayCommand]
    private void AddFilter() => AddFilter(FilterUse.Keep, Filters);

    [RelayCommand]
    private void AddWeightWhere()
    {
        if (WeightWhere.Count == 0)
        {
            AddFilter(FilterUse.RuleWhere, WeightWhere);
        }
    }

    [RelayCommand]
    private void RemoveFilter(RowFilter? filter)
    {
        if (filter is null)
        {
            return;
        }

        if (Beside(filter) is { } beside)
        {
            beside.Remove(filter);
            WriteFilters(filter, beside);
        }

        OnPropertyChanged(nameof(HasWeightWhere));
        OnPropertyChanged(nameof(WeightScope));
    }

    /// <summary>Whether the weight rule is for some products only.</summary>
    public bool HasWeightWhere => WeightWhere.Count > 0;

    /// <summary>Where each product's weight or count comes from, to choose: the words of the segmented choice.</summary>
    public static IReadOnlyList<string> WeightSources { get; } = ["A weight column", "The end of a field"];

    /// <summary>Where each product's weight or count comes from: the weight rule, on or off.</summary>
    public string WeightSource
    {
        get => HasWeightRule ? WeightSources[1] : WeightSources[0];
        set
        {
            if (value is not null)
            {
                HasWeightRule = value == WeightSources[1];
            }
        }
    }

    /// <summary>Which products the weight rule is for, to choose.</summary>
    public static IReadOnlyList<string> WeightScopes { get; } = ["Every product", "Some products"];

    /// <summary>Which products the weight rule is for: every product, or those a filter matches.</summary>
    public string WeightScope
    {
        get => HasWeightWhere ? WeightScopes[1] : WeightScopes[0];
        set
        {
            if (value == WeightScopes[1])
            {
                AddWeightWhere();
            }
            else if (value is not null)
            {
                foreach (RowFilter filter in WeightWhere.ToList())
                {
                    RemoveFilter(filter);
                }
            }

            OnPropertyChanged();
        }
    }

    /// <summary>A filter made to do another thing with the rows it matches: its pattern moves with it.</summary>
    private void OnFilterUseChanged(RowFilter filter)
    {
        WriteFilters(filter);
        filter.Note = NoteFor(filter);
    }

    private void AddFilter(FilterUse use, ObservableCollection<RowFilter> into)
    {
        var filter = new RowFilter(use, string.Empty, OnFilterColumnChanged, OnFilterUseChanged, OnFilterValuesChosen, TypedPattern);
        filter.Note = "Choose the column first.";
        into.Add(filter);
        OnPropertyChanged(nameof(HasWeightWhere));
        OnPropertyChanged(nameof(WeightScope));
    }

    /// <summary>Fills the filters, the weight rule and the item values for the station shown.</summary>
    private void ShowRuleEditors()
    {
        Filters.Clear();
        WeightWhere.Clear();
        WeightUnits.Clear();
        RuleCards.Clear();
        RuleFields.Clear();
        WeightNote = string.Empty;
        if (Config is null || SelectedStation is not { } s)
        {
            ShowExampleEditors();
            OnRulePropertiesChanged();
            return;
        }

        foreach ((string column, string pattern) in s.Products.Include)
        {
            Filters.Add(Filter(FilterUse.Keep, column, pattern));
        }

        foreach ((string column, string pattern) in s.Products.IncludeAny)
        {
            Filters.Add(Filter(FilterUse.KeepAny, column, pattern));
        }

        foreach ((string column, string pattern) in s.Products.Exclude)
        {
            Filters.Add(Filter(FilterUse.LeaveOut, column, pattern));
        }

        foreach (string field in new[] { "name" }.Concat(StationColumns.Select(c => c.Field)).Concat(ListColumns).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            RuleFields.Add(field);
        }

        if (WeightRule is { } weight)
        {
            foreach (string unit in ItemRule.AllUnits)
            {
                WeightUnits.Add(new UnitChoice(unit, weight.Units.Contains(unit, StringComparer.OrdinalIgnoreCase), OnWeightUnitsChosen));
            }

            foreach ((string column, string pattern) in weight.Where)
            {
                WeightWhere.Add(Filter(FilterUse.RuleWhere, column, pattern));
            }

            WeightNote = weight.Units.Count == 0 ? "Choose the units the names end in: until then the rule reads none, and holds every product." : string.Empty;
        }

        List<ItemRule> rules = s.Products.Rules;
        for (int i = 0; i < rules.Count; i++)
        {
            var card = new RuleCard(this, rules[i], i, rules.Count, ReferenceEquals(rules[i], WeightRule)) { IsOpen = i == _openRule };
            foreach ((string column, string pattern) in rules[i].Where)
            {
                if (!card.IsWeightRule)
                {
                    card.Where.Add(Filter(FilterUse.RuleWhere, column, pattern, rules[i]));
                }
            }

            RuleCards.Add(card);
        }

        ShowRuleCards();
        ShowExampleEditors();
        ShowItemValues();
        OnRulePropertiesChanged();
    }

    /// <summary>Each rule's line, its problems and what it did to the list as read, said again.</summary>
    private void ShowRuleCards()
    {
        if (SelectedStation is null)
        {
            return;
        }

        foreach (RuleCard card in RuleCards)
        {
            string at = $"rules[{card.Index}]";
            StationProblem[] found = [.. Problems
                .Where(p => p.Section == StationSection.Rules && (p.Text.StartsWith(at + ".", StringComparison.Ordinal) || p.Text.StartsWith(at + ":", StringComparison.Ordinal)))];
            card.Show(
                Describe(card.Rule, card.Index),
                string.Join(Environment.NewLine, found.Select(p => p.Text[at.Length..].TrimStart('.', ':', ' '))),
                found.Any(p => p.Blocks) ? NoticeKind.Problem : NoticeKind.Caution,
                RulePreview(card.Name));
        }

        OnPropertyChanged(nameof(HasRuleCards));
    }

    /// <summary>Whether the station has rules to show in their order.</summary>
    public bool HasRuleCards => RuleCards.Count > 0;

    /// <summary>
    /// What a rule did to the list as read, as it ran: how many products it changed a value
    /// of, such as which, and how many it held or kept as they were. A value it wrote that the
    /// field had already is no change; one a later rule changes again still is.
    /// </summary>
    private string RulePreview(string name)
    {
        if (_listRead.Count == 0)
        {
            return string.Empty;
        }

        string said = name + ": ";
        Product[] changed = [.. _listRead.Where(p => p.Changes.Any(c => c.Rule == name))];
        int held = _listRead.Count(p => p.Holds.Any(h => h.StartsWith(said, StringComparison.Ordinal)));
        int kept = _listRead.Count(p => p.Holds.Count == 0 && p.Notes.Any(n => n.StartsWith(said, StringComparison.Ordinal)));
        string such = string.Empty;
        if (changed.FirstOrDefault() is { } first)
        {
            RuleChange change = first.Changes.First(c => c.Rule == name);
            such = change.Was.Length == 0
                ? $", such as {first.Code}'s {change.Field}, given as \"{change.Now}\""
                : $", such as {first.Code}'s {change.Field}, \"{change.Was}\" made \"{change.Now}\"";
        }

        string keptToo = kept > 0 ? $", and keeps {kept} as they were, to check" : string.Empty;
        return $"On the list as read, it changes {changed.Length} of {_listRead.Count} products{such}; it holds {held}{keptToo}.";
    }

    /// <summary>A rule's fields changed on its card: the products are read again under it.</summary>
    internal void EditRule(RuleCard card, Action<ItemRule> change) => EditRules(_ => change(card.Rule));

    /// <summary>A rule opened to set, the one open before closed; or closed.</summary>
    internal void OpenRule(RuleCard card, bool open)
    {
        _openRule = open ? card.Index : null;
        foreach (RuleCard other in RuleCards)
        {
            other.IsOpen = open && ReferenceEquals(other, card);
        }
    }

    /// <summary>A rule moved one place earlier or later: what it reads may be what another writes, so the order is the station's to set.</summary>
    internal void MoveRule(RuleCard card, int by)
    {
        int to = card.Index + by;
        if (SelectedStation is not { } s || to < 0 || to >= s.Products.Rules.Count)
        {
            return;
        }

        bool open = card.IsOpen;
        EditRules(p =>
        {
            p.Rules.RemoveAt(card.Index);
            p.Rules.Insert(to, card.Rule);
        });
        _openRule = open ? to : _openRule == to ? card.Index : _openRule;
        ShowRuleEditors();
    }

    internal void RemoveRule(RuleCard card)
    {
        EditRules(p => p.Rules.Remove(card.Rule));
        _openRule = null;
        ShowRuleEditors();
    }

    /// <summary>A rule added at the end, after every rule it might read the work of, and opened to set. It reads the name until another field is chosen.</summary>
    [RelayCommand]
    private void AddRule(RuleStep step)
    {
        if (SelectedStation is not { } s)
        {
            return;
        }

        EditRules(p => p.Rules.Add(new ItemRule { Step = step, From = "name" }));
        _openRule = s.Products.Rules.Count - 1;
        ShowRuleEditors();
    }

    /// <summary>A rule made for some products only: a filter for it, to set.</summary>
    internal void AddRuleWhere(RuleCard card)
    {
        var filter = new RowFilter(FilterUse.RuleWhere, string.Empty, OnFilterColumnChanged, OnFilterUseChanged, OnFilterValuesChosen, TypedPattern) { Rule = card.Rule };
        filter.Note = "Choose the column first.";
        card.Where.Add(filter);
    }

    private void OnRulePropertiesChanged()
    {
        foreach (string p in new[] { nameof(HasWeightRule), nameof(WeightSource), nameof(WeightFrom), nameof(WeightTakesOff), nameof(WeightCutAt), nameof(ItemValuesPath), nameof(HasRules), nameof(HasWeightWhere), nameof(WeightScope) })
        {
            OnPropertyChanged(p);
        }
    }

    /// <summary>What a rule written in the station's file does, in a line.</summary>
    private static string Describe(ItemRule rule, int index)
    {
        string what = rule.Step switch
        {
            RuleStep.Quantity => $"reads a weight in {string.Join(" or ", rule.Units)} off the end of {rule.From}, into {rule.Target}",
            RuleStep.Extract => $"takes {string.Join(", ", ItemRuleSet.NewFields(rule))} out of {rule.From}, by \"{rule.Pattern}\"",
            RuleStep.Replace => $"replaces \"{rule.Pattern}\" in {rule.From} with \"{rule.With}\"",
            RuleStep.Trim => $"takes the spaces off the ends of {rule.From}",
            RuleStep.Lookup => $"gives {rule.Target} from {rule.From}, by a table of {rule.Table.Count}",
            _ => rule.Step.ToString(),
        };
        string where = rule.Where.Count == 0 ? string.Empty : $", for products whose {string.Join(" and ", rule.Where.Keys)} match";
        return $"{rule.NameAt(index)}: {what}{where}.";
    }

    /// <summary>A filter as the station has it, with the column's values to choose where the pattern is one the choices write.</summary>
    private RowFilter Filter(FilterUse use, string column, string pattern, ItemRule? rule = null)
    {
        var filter = new RowFilter(use, column, OnFilterColumnChanged, OnFilterUseChanged, OnFilterValuesChosen, TypedPattern) { Pattern = pattern, Rule = rule };
        FillValues(filter);
        return filter;
    }

    /// <summary>The column's values, counted over the list as read, before any filter; chosen as the pattern names them.</summary>
    private void FillValues(RowFilter filter)
    {
        filter.Values.Clear();
        HashSet<string>? chosen = filter.Pattern.Length == 0 ? [] : Chosen(filter.Pattern);
        Dictionary<string, int> counts = ColumnValues(filter.Column);
        if (filter.Column.Length > 0 && counts.Count is > 0 and <= MostFilterValues && chosen is not null)
        {
            foreach ((string value, int rows) in counts.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
            {
                filter.Values.Add(new FilterValue(value, rows, chosen.Contains(value), filter.ValuesChosen));
            }
        }

        filter.Picks = filter.Values.Count > 0;
        filter.Note = NoteFor(filter, counts.Count);
    }

    private string NoteFor(RowFilter filter, int? values = null)
    {
        int count = values ?? ColumnValues(filter.Column).Count;
        if (filter.Column.Length == 0)
        {
            return "Choose the column first.";
        }

        if (filter.Repeats)
        {
            return $"Another filter here already reads {filter.Column}: choose the values there, and remove this one.";
        }

        if (!filter.Picks)
        {
            return count > MostFilterValues
                ? $"{filter.Column} has {count} different values, too many to choose from: type a pattern the values must match."
                : count == 0
                    ? "The list has not been read, or has no such column: type a pattern the values must match."
                    : "Written as a pattern, by hand.";
        }

        bool any = filter.Values.Any(v => v.Chosen);
        return (filter.Use, any) switch
        {
            (FilterUse.Keep or FilterUse.KeepAny, false) => "Choose the values whose rows it keeps.",
            (FilterUse.LeaveOut, false) => "Choose the values whose rows it leaves out.",
            (FilterUse.RuleWhere, false) => "Choose the values of the products it is for.",
            _ => string.Empty,
        };
    }

    /// <summary>Each value of <paramref name="column"/> in the station's list as read, and how many rows have it.</summary>
    private Dictionary<string, int> ColumnValues(string column)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (column.Length > 0 && WholeList() is { } list && list.HasColumn(column))
        {
            foreach (string[] row in list.Rows)
            {
                string value = list.Get(row, column).Trim();
                counts[value] = counts.GetValueOrDefault(value) + 1;
            }
        }

        return counts;
    }

    /// <summary>The station's list as read, before any filter; null when it has none, or none read here.</summary>
    private ItemList? WholeList()
    {
        if (Config is null || SelectedStation is not { Products: { HasList: true } spec } ||
            IsUnread(spec))
        {
            return null;
        }

        try
        {
            return ReadList(spec);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Which rows the station reads, as a sentence, and how many of the list's they are. What
    /// several filters read together is easily misjudged from the filters one at a time.
    /// </summary>
    public string RowsRead
    {
        get
        {
            if (SelectedStation?.Products is not { } spec)
            {
                return string.Empty;
            }

            string every = string.Join(", and ", spec.Include.Select(InWords));
            string any = string.Join(", or ", spec.IncludeAny.Select(InWords));
            string not = string.Join(", or ", spec.Exclude.Select(InWords));
            string either = every.Length > 0 && spec.IncludeAny.Count > 1 ? "either " : string.Empty;
            string kept = string.Join(", and ", new[] { every, either + any }.Where(p => p.Length > 0));
            string sentence = (kept.Length > 0, not.Length > 0) switch
            {
                (false, false) => "Every row of the list is read",
                (false, true) => $"Reads every row but those where {not}",
                (true, false) => $"Reads the rows where {kept}",
                (true, true) => $"Reads the rows where {kept}; and of those, not the rows where {not}",
            };
            string alone = spec.IncludeAny.Count == 1
                ? $" Only one filter is marked {RowFilter.UseNames[1]}, so every row must match it: mark each filter it is an alternative to the same."
                : string.Empty;
            return $"{sentence}{RowCount(spec)}.{alone}";
        }
    }

    /// <summary>How many of the list's rows the filters read, for <see cref="RowsRead"/>; empty when the list is not read here.</summary>
    private string RowCount(ProductSourceSpec spec)
    {
        if (WholeList() is not { } list)
        {
            return string.Empty;
        }

        try
        {
            var selection = new RowSelection(spec);
            int read = list.Rows.Count(row => selection.Of(list, row) == RowReading.Read);
            return read == list.Rows.Count ? $": {Counted.Of(read, "row")}" : $": {read} of {Counted.Of(list.Rows.Count, "row")}";
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or InvalidDataException)
        {
            return string.Empty; // a pattern written by hand that cannot run: among the problems
        }
    }

    /// <summary>A filter in words: the values it was given to choose, or its pattern.</summary>
    private static string InWords(KeyValuePair<string, string> filter)
    {
        const int MostNamed = 4;
        if (Chosen(filter.Value) is not { Count: > 0 } values)
        {
            return $"{filter.Key} matches \"{filter.Value}\"";
        }

        return values.Count > MostNamed
            ? $"{filter.Key} is one of {values.Count} values"
            : $"{filter.Key} is {string.Join(" or ", values.Order(StringComparer.OrdinalIgnoreCase).Select(v => v.Length == 0 ? "empty" : v))}";
    }

    private void OnFilterColumnChanged(RowFilter filter)
    {
        filter.Pattern = string.Empty;
        WriteFilters(filter);
        FillValues(filter);
    }

    private void OnFilterValuesChosen(RowFilter filter)
    {
        string[] chosen = [.. filter.Values.Where(v => v.Chosen).Select(v => v.Value)];
        filter.Pattern = chosen.Length == 0 ? string.Empty : Pattern(chosen);
        WriteFilters(filter);
        filter.Note = NoteFor(filter);
    }

    /// <summary>A pattern typed for a filter: written when it is one a station can run, and why not otherwise.</summary>
    private void TypedPattern(RowFilter filter, string typed)
    {
        string pattern = typed.Trim();
        if (pattern.Length > 0 && SitePattern.Problem(pattern) is { } problem)
        {
            filter.Note = problem;
            return;
        }

        filter.Pattern = pattern;
        WriteFilters(filter);
        filter.Note = NoteFor(filter);
    }

    /// <summary>
    /// The filters <paramref name="filter"/> is among: the list's, the weight rule's, or
    /// another rule's. Null for one the screen no longer shows, which writes nothing.
    /// </summary>
    private ObservableCollection<RowFilter>? Beside(RowFilter filter) =>
        RuleCards.Select(c => c.Where).Append(WeightWhere).Append(Filters).FirstOrDefault(among => among.Contains(filter));

    /// <summary>
    /// Writes the filters as the screen has them to where <paramref name="filter"/> belongs:
    /// the station's filters, or the rule's <c>where</c>. One with no column or no pattern yet
    /// is not written, nor one that repeats another's column, which it says.
    /// </summary>
    private void WriteFilters(RowFilter filter, ObservableCollection<RowFilter>? beside = null)
    {
        beside ??= Beside(filter);
        if (beside is null)
        {
            return;
        }

        var seen = new HashSet<(FilterUse, string)>();
        foreach (RowFilter f in beside)
        {
            bool repeats = f.Column.Length > 0 && !seen.Add((f.Use, f.Column.ToUpperInvariant()));
            if (f.Repeats != repeats)
            {
                f.Repeats = repeats;
                f.Note = NoteFor(f);
            }
        }

        EditRules(p =>
        {
            if (filter.IsRowFilter)
            {
                Fill(p.Include, FilterUse.Keep);
                Fill(p.IncludeAny, FilterUse.KeepAny);
                Fill(p.Exclude, FilterUse.LeaveOut);
            }
            else if ((filter.Rule ?? p.Rules.FirstOrDefault(r => r.Step == RuleStep.Quantity)) is { } rule)
            {
                Fill(rule.Where, FilterUse.RuleWhere);
            }
        });

        void Fill(Dictionary<string, string> map, FilterUse use)
        {
            map.Clear();
            foreach (RowFilter f in beside.Where(f => f.Use == use && !f.Repeats && f.Column.Length > 0 && f.Pattern.Length > 0))
            {
                map[f.Column] = f.Pattern;
            }
        }
    }

    private void OnWeightUnitsChosen()
    {
        EditRules(_ =>
        {
            if (WeightRule is { } rule)
            {
                rule.Units = [.. WeightUnits.Where(u => u.Chosen).Select(u => u.Unit)];
            }
        });
        WeightNote = WeightRule is { Units.Count: 0 } ? "Choose the units the names end in: until then the rule reads none, and holds every product." : string.Empty;
    }

    /// <summary>A change to the rules, filters or item values: the products are read again under them, and the list under the rules shows them.</summary>
    private void EditRules(Action<ProductSourceSpec> edit) => EditProducts(edit, refill: false);

    /// <summary>A pattern matching exactly <paramref name="values"/>, each as written.</summary>
    internal static string Pattern(IEnumerable<string> values) => $"^(?:{string.Join("|", values.Select(Regex.Escape))})$";

    /// <summary>The values a pattern <see cref="Pattern"/> wrote matches, or null for one written otherwise.</summary>
    internal static HashSet<string>? Chosen(string pattern)
    {
        if (!pattern.StartsWith("^(?:", StringComparison.Ordinal) || !pattern.EndsWith(")$", StringComparison.Ordinal))
        {
            return null;
        }

        return SitePattern.Words(pattern[4..^2]) is { } values && Pattern(values) == pattern ? new HashSet<string>(values, StringComparer.Ordinal) : null;
    }

    private void ShowItemValuesSheets()
    {
        string[] sheets = Config is not null && ItemValuesIsWorkbook ? SheetsOf(Config.ResolvePath(ItemValuesPath)) : [];
        if (SelectedStation?.Products.ItemValuesSheet is { Length: > 0 } named && ItemValuesIsWorkbook && !sheets.Any(s => SameSheet(s, named)))
        {
            sheets = [.. sheets, named];
        }

        // Made again only when they differ, as the list's sheets are.
        if (!ItemValuesSheets.SequenceEqual(sheets))
        {
            ItemValuesSheets.Clear();
            foreach (string sheet in sheets)
            {
                ItemValuesSheets.Add(sheet);
            }
        }

        OnPropertyChanged(nameof(ItemValuesIsWorkbook));
        OnPropertyChanged(nameof(ItemValuesSheet));
    }

    private void ShowItemValues()
    {
        ShowItemValuesSheets();
        _itemValues = Config is not null && SelectedStation is { } s ? ProductSources.ItemValues(Config, s.Products) : null;
        ShowItemValuesColumns(_itemValues);
        SayItemValues();
        if (Config is not null && SelectedStation is { } shown)
        {
            ShowParts(shown);
            ShowSectionNotes(shown);
        }
    }

    /// <summary>How many of the products the station reads the item values lack, where they are a list that should have them all.</summary>
    private int _missing;

    /// <summary>What the item values give, or what keeps them from it, and the columns that look to hold the item number.</summary>
    private void SayItemValues()
    {
        (ItemValuesNote, ItemValuesKind) = SelectedStation is { } s && _itemValues is { } table ? ItemValuesSaid(s.Products, table) : (string.Empty, NoticeKind.None);
        ShowItemNumberColumns();
    }

    /// <summary>
    /// The columns of the item values that hold the station's item numbers, to choose with one
    /// press (D71), while none is chosen or the one chosen does not hold them. Empty until the
    /// station's list is read, since there is nothing to go by.
    /// </summary>
    public ObservableCollection<ItemNumberColumn> ItemNumberColumns { get; } = [];

    /// <summary>What <see cref="ItemNumberColumns"/> were found by, or how to have them found.</summary>
    [ObservableProperty]
    public partial string ItemNumberFound { get; set; } = string.Empty;

    /// <summary>The most columns offered: a third is already more than a list has.</summary>
    private const int MostOffered = 3;

    private void ShowItemNumberColumns()
    {
        string[] codes = [.. _listRead.Select(p => p.Code).Distinct(StringComparer.OrdinalIgnoreCase)];
        ItemNumberColumn[] offered = [];
        string found = string.Empty;
        if (ChoosesItemValuesColumns && _itemValues is { Header.Count: > 0 } table)
        {
            string[] chosen = Columns(SelectedStation!.Products.ItemValuesColumns.GetValueOrDefault(ItemValueTable.ItemNumber));
            IReadOnlyList<(string Column, int Held)> holding = table.ColumnsHolding(codes);
            if (chosen.Length == 0 && codes.Length == 0)
            {
                found = "Once the station's product list is read, the column that holds its item numbers is suggested here.";
            }
            else if (!holding.Any(h => chosen.Contains(h.Column, StringComparer.OrdinalIgnoreCase)))
            {
                offered = [.. holding.Take(MostOffered).Select(h => new ItemNumberColumn(h.Column, h.Held, codes.Length))];
                found = offered.Length == 0
                    ? codes.Length > 0 && chosen.Length == 0 ? "No column of the file looks like the station's item numbers." : string.Empty
                    : $"Found by the numbers in the file: {string.Join("; ", offered.Select(o => o.Says))}.";
            }
        }

        if (!ItemNumberColumns.SequenceEqual(offered))
        {
            ItemNumberColumns.Clear();
            foreach (ItemNumberColumn column in offered)
            {
                ItemNumberColumns.Add(column);
            }
        }

        ItemNumberFound = found;
    }

    private static string[] Columns(string? chain) => (chain ?? string.Empty).Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Reads the item number from the column pressed.</summary>
    [RelayCommand]
    private void UseItemNumberColumn(ItemNumberColumn column)
    {
        if (ItemValuesColumns.FirstOrDefault(c => c.Field == ItemValueTable.ItemNumber) is { } row)
        {
            row.Column = column.Column;
        }
    }

    private (string Note, NoticeKind Kind) ItemValuesSaid(ProductSourceSpec list, ItemValueTable table)
    {
        _missing = 0;
        if (table.Hold is { } hold)
        {
            return ItemValuesSheets.Count > 1 && ItemValuesSheet is null
                ? ("Choose the sheet with the item values. Until then every product is held.", NoticeKind.Waiting)
                : ChoosesItemValuesColumns && string.IsNullOrWhiteSpace(list.ItemValuesColumns.GetValueOrDefault(ItemValueTable.ItemNumber))
                    ? ("Choose the column with the item number, under Which column gives what. Until then every product is held.", NoticeKind.Waiting)
                    : ($"Every product is held: {hold}.", NoticeKind.Problem);
        }

        bool look = table.Problems.Count > 0;
        string given = table.Count == 1 ? "It gives values for 1 item." : $"It gives values for {table.Count} items.";
        if (ChoosesItemValuesColumns)
        {
            // A list of its own is meant to have every product; a file of corrections is not.
            string[] missing = [.. _listRead.Select(p => p.Code).Where(c => table.For(c) is null)];
            if (missing.Length > 0)
            {
                look = true;
                _missing = missing.Length;
                given += $" {Counted.Of(missing.Length, "product")} the station reads {(missing.Length == 1 ? "is" : "are")} not in it: {string.Join(", ", missing.Take(MostMissing))}{(missing.Length > MostMissing ? " and more" : string.Empty)}.";
            }
        }

        return (table.Problems.Count == 0 ? given : $"{given} {table.Problems[0]}", look ? NoticeKind.Caution : NoticeKind.None);
    }

    /// <summary>The most item numbers said to be missing from the item values.</summary>
    private const int MostMissing = 5;

    /// <summary>The item values' columns to choose from, and a row for each field; each made again only when it differs, so a choice being made stays.</summary>
    private void ShowItemValuesColumns(ItemValueTable? table)
    {
        string[] header = [.. (table?.Header ?? []).Where(h => h.Length > 0)];
        if (!ItemValuesHeader.SequenceEqual(header))
        {
            ItemValuesColumns.Clear();
            ItemValuesHeader.Clear();
            foreach (string column in header)
            {
                ItemValuesHeader.Add(column);
            }
        }

        Dictionary<string, string> chosen = SelectedStation?.Products.ItemValuesColumns ?? [];
        string[] fields = Config is not null && SelectedStation is { } s && chosen.Count > 0
            ? [.. DesignFields.ProductFields(Config, s).Concat(chosen.Keys).Distinct(StringComparer.OrdinalIgnoreCase)]
            : [];
        (string Field, string Column)[] rows = [.. fields.Select(f => (f, chosen.GetValueOrDefault(f) ?? string.Empty))];
        if (!ItemValuesColumns.Select(c => (c.Field, c.Column.Trim())).SequenceEqual(rows))
        {
            ItemValuesColumns.Clear();
            foreach ((string field, string column) in rows)
            {
                ItemValuesColumns.Add(new StationColumn(field, column, OnItemValuesColumnEdited));
            }
        }

        ShowFieldRows();
        foreach (string p in new[] { nameof(HasItemValues), nameof(ChoosesItemValuesColumns), nameof(ItemValuesReading) })
        {
            OnPropertyChanged(p);
        }
    }

    /// <summary>
    /// The products as the rules read them, the held first: how many each source gave a
    /// weight, how many are held and how many are to check, and the rows of the view chosen.
    /// </summary>
    private void ShowRulePreview()
    {
        ShowColumnNotes();
        SayItemValues();
        ShowFacts();
        OnPropertyChanged(nameof(RowsRead));
        RuleViews.Clear();
        RuleRows.Clear();
        RulesSummary = string.Empty;
        OnPropertyChanged(nameof(HasRules));
        if (Config is null || SelectedStation is not { } s)
        {
            ShowSections();
            return;
        }

        string[] names = [.. s.Products.Rules.Select((r, i) => r.NameAt(i) + ": ")];
        IReadOnlyList<Product> products = _listRead;
        (int held, int check) = Reviewed(s, names);
        int fromRules = products.Count(p => p.Sources.TryGetValue("fixedWeight", out string? src) && src.StartsWith("rule ", StringComparison.Ordinal));
        int fromValues = products.Count(p => p.Sources.TryGetValue("fixedWeight", out string? src) && src.StartsWith("item values", StringComparison.Ordinal));
        int countsFromRules = products.Count(p => p.Sources.TryGetValue(NetQuantity.CountField, out string? src) && src.StartsWith("rule ", StringComparison.Ordinal));
        int countsFromValues = products.Count(p => p.Sources.TryGetValue(NetQuantity.CountField, out string? src) && src.StartsWith("item values", StringComparison.Ordinal));
        string counts = countsFromRules + countsFromValues > 0 || s.Products.Rules.Any(r => r.ReadsCounts)
            ? $"; a count read by the rules for {countsFromRules}, given by the item values for {countsFromValues}"
            : string.Empty;

        RulesSummary = (products.Count, HasRules) switch
        {
            (0, _) => "No products have been read from the list: once they are, they are shown here as the rules read them.",
            (_, false) => $"{products.Count} products, each read as the list gives it: the station has no rules or item values.",
            _ => $"{products.Count} products: a weight read by the rules for {fromRules}, given by the item values for {fromValues}{counts}; {held} held, {check} to check.",
        };

        var views = new[] { new RuleView("Held", held), new RuleView("To check", check), new RuleView("All", products.Count) };
        foreach (RuleView view in views)
        {
            RuleViews.Add(view);
        }

        // Keep the view chosen; start on the held, or what is to check, or all.
        string keep = _ruleViewChosen ?? (held > 0 ? "Held" : check > 0 ? "To check" : "All");
        _showingRuleViews = true;
        try
        {
            SelectedRuleView = RuleViews.First(v => v.Name == keep);
        }
        finally
        {
            _showingRuleViews = false;
        }

        ShowRuleRows();
        ShowSections();
        ShowRuleCards();
        ShowExampleStatus();
    }

    private void ShowRuleRows()
    {
        RuleRows.Clear();
        RuleRowsNote = string.Empty;
        if (SelectedStation is not { } s || SelectedRuleView is not { } view)
        {
            return;
        }

        string[] names = [.. s.Products.Rules.Select((r, i) => r.NameAt(i) + ": ")];
        IEnumerable<(Product Product, RuleRow Row)> rows = _listRead
            .Select(p => (p, Row(p, HeldBy(s, p), ToCheck(p, names))))
            .Where(r => view.Name == "All" || r.Item2.Status == view.Name)
            .OrderBy(r => r.Item2.Status switch { "Held" => 0, "To check" => 1, _ => 2 });
        foreach ((Product product, RuleRow row) in rows.Take(MostRuleRows))
        {
            RuleRows.Add(row with { Kept = IsExample(product, s) });
        }

        RuleRowsNote = view.Count > MostRuleRows ? $"The first {MostRuleRows} of {view.Count} are shown." : string.Empty;
    }

    /// <summary>A product as the list under the rules shows it: held, to check, or read.</summary>
    private static RuleRow Row(Product p, string? held, string? check)
    {
        string status = held is not null ? "Held" : check is not null ? "To check" : "Read";
        string weight = (p.Get("fixedWeight"), p.Get(NetQuantity.CountField)) switch
        {
            ({ Length: > 0 } w, { Length: > 0 } c) => $"{w} oz, {Pieces(c)}",
            ({ Length: > 0 } w, _) => $"{w} oz",
            (_, { Length: > 0 } c) => $"{Pieces(c)}, no weight",
            _ => "no weight",
        };
        string before = p.Before.TryGetValue("name", out string? was) && was != p.Name ? was : string.Empty;
        return new RuleRow(p.Code, p.Name, before, weight, status, held ?? check ?? string.Empty);
    }

    /// <summary>
    /// What keeps a product's label from printing, as far as its values say: what holds it, or
    /// that its own design prints what nobody has approved (D80), or ingredients and it has
    /// none (D66), or something Larder's file stops or the design has no place for (D84).
    /// Whether it fits is the design's to say.
    /// </summary>
    private string? HeldBy(StationProfile s, Product p)
    {
        if (TemplateSelection.Find(Config!, s, p) is not { } design)
        {
            return p.Holds.FirstOrDefault();
        }

        // Of several recipes it may be, one that prints is enough.
        string?[] each = [.. RecipeQuestion.Each(p, design, DateTime.Today).Select(e => Stops(LarderLabel.For(e.Product, design, DateTime.Today, null)))];
        return each.Contains(null) ? null : each[^1];

        string? Stops(Product label) =>
            label.Holds.FirstOrDefault()
            ?? StatementPlace.Refusals(design, label, []).FirstOrDefault()
            ?? Approval.Refusal(new FieldContext(label, s, design, DateTime.Today))
            ?? IngredientList.Refusal(design, s, label);
    }

    /// <summary>How many of the products read are held, and how many of the rest are to check.</summary>
    private (int Held, int Check) Reviewed(StationProfile s, string[] names)
    {
        Product[] free = [.. _listRead.Where(p => HeldBy(s, p) is null)];
        return (_listRead.Count - free.Length, free.Count(p => ToCheck(p, names) is not null));
    }

    private static string Pieces(string count) => count == "1" ? "1 piece" : $"{count} pieces";

    /// <summary>Each field a rule gives says so beside its column: for every product, or for those its where matches.</summary>
    private void ShowColumnNotes()
    {
        ShowApproved();
        List<ItemRule> rules = SelectedStation?.Products.Rules ?? [];
        foreach (StationColumn column in StationColumns)
        {
            int at = rules.FindIndex(r => ItemRuleSet.NewFields(r).Contains(column.Field, StringComparer.OrdinalIgnoreCase));
            if (at < 0)
            {
                column.Note = column.Field.Equals(ProductApprovals.Field, StringComparison.OrdinalIgnoreCase) ? ApprovalNote(SelectedStation!.Products) : string.Empty;
                continue;
            }

            ItemRule rule = rules[at];
            string given = $"Given by rule {rule.NameAt(at)}, from {rule.From}";
            column.Note = (rule.Where.Count > 0, rule.OnFailure) switch
            {
                (true, _) => $"{given}, for the products its filter matches; this column, for the rest.",
                (false, RuleFailure.Keep) => $"{given}; this column where the rule finds none.",
                _ => $"{given}: the column is not used.",
            };
        }
    }

    /// <summary>What mapping the approval does, said where it is mapped: it is the one column that stops labels (D81).</summary>
    private static string ApprovalNote(ProductSourceSpec spec) =>
        $"{(ProductApprovals.AreAsked(spec) ? "A" : "Optional. Once a column is chosen, a")} label that prints ingredients or another statement is refused " +
        "unless the row they come from is approved.";

    public const string TheWordApproved = "The word \"approved\"";

    public const string AnythingWritten = "Anything written";

    public const string OtherWords = "Other words";

    /// <summary>Offered only where the station's file has one, so that it is seen, and kept until another is chosen.</summary>
    public const string APattern = "A pattern";

    private static readonly string Approved = new ProductSourceSpec().Approved;

    private const string Anything = ".+";

    /// <summary>The station whose own words are being typed, which may as yet be only "approved".</summary>
    private string? _typesApproved;

    /// <summary>Whether the station asks for approval, and so what counts as approved is asked; or its file says so to no effect.</summary>
    public bool AsksApproval => SelectedStation is { Products: { } p } && (ProductApprovals.AreAsked(p) || p.Approved != Approved);

    public IReadOnlyList<string> ApprovedChoices =>
        ApprovedChoice == APattern ? [TheWordApproved, AnythingWritten, OtherWords, APattern] : [TheWordApproved, AnythingWritten, OtherWords];

    /// <summary>What a row's approval says when somebody has approved it (D81): what the station's <c>approved</c> is, in words.</summary>
    public string ApprovedChoice
    {
        get => SelectedStation is not { } s ? TheWordApproved
            : s.Products.Approved == Anything ? AnythingWritten
            : ApprovedList(s.Products) is not { } words ? APattern
            : _typesApproved == s.Id || words is not [var one] || !one.Equals(Approved, StringComparison.OrdinalIgnoreCase) ? OtherWords
            : TheWordApproved;
        set
        {
            if (SelectedStation is not { } s || string.IsNullOrEmpty(value) || value == ApprovedChoice)
            {
                return;
            }

            // Words of its own start from those that count now, or from the one that does when nothing is said.
            _typesApproved = value == OtherWords ? s.Id : null;
            SetApproved(value == AnythingWritten ? Anything : Approved);
        }
    }

    /// <summary>Whether the words that count are typed, and so asked for.</summary>
    public bool TypesApproved => ApprovedChoice == OtherWords;

    /// <summary>The words that count, with commas between them. None at all would be a mistake, so that is the word "approved".</summary>
    public string ApprovedWords
    {
        get => string.Join(", ", SelectedStation is { } s ? ApprovedList(s.Products) ?? [] : []);
        set
        {
            if (SelectedStation is null || value is null || value == ApprovedWords)
            {
                return;
            }

            string[] words = [.. value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase)];
            SetApproved(words.Length == 0 ? Approved : SitePattern.AnyOf(words));
        }
    }

    /// <summary>What the choice takes, where that is more than it says.</summary>
    public string ApprovedNote => ApprovedChoice switch
    {
        AnythingWritten => "\"No\" and \"rejected\" count too, so this is only for a column that is filled in when somebody approves the row, such as with a name or a date.",
        APattern => $"The station's file has a regular expression: {SelectedStation?.Products.Approved}. Another choice takes its place.",
        _ => string.Empty,
    };

    /// <summary>The words an <c>approved</c> lists, or null for a pattern, or words that a list with commas cannot show.</summary>
    private static IReadOnlyList<string>? ApprovedList(ProductSourceSpec spec) =>
        SitePattern.Words(spec.Approved) is { } words && words.All(w => w.Length > 0 && w == w.Trim() && !w.Contains(',')) ? words : null;

    private void SetApproved(string approved)
    {
        EditRules(p => p.Approved = approved);
        ShowApproved();
    }

    private void ShowApproved()
    {
        foreach (string p in new[] { nameof(AsksApproval), nameof(ApprovedChoices), nameof(ApprovedChoice), nameof(TypesApproved), nameof(ApprovedWords), nameof(ApprovedNote) })
        {
            OnPropertyChanged(p);
        }
    }

    /// <summary>The first note a rule made on the product, or null.</summary>
    private static string? ToCheck(Product p, string[] names) =>
        p.Notes.FirstOrDefault(n => names.Any(name => n.StartsWith(name, StringComparison.Ordinal)));
}
