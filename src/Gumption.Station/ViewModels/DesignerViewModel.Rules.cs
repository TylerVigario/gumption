using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;

namespace Gumption.Station.ViewModels;

/// <summary>What a filter on Stations is for.</summary>
public enum FilterUse
{
    /// <summary>The list's rows to keep: <c>include</c>.</summary>
    Keep,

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
    public static IReadOnlyList<string> UseNames { get; } = ["Keep", "Leave out"];

    private readonly Action<RowFilter, string?>? _columnChanged;
    private readonly Action<RowFilter, FilterUse>? _useChanged;
    private readonly Action<RowFilter> _changed;
    private readonly Action<RowFilter, string> _typed;

    public RowFilter(FilterUse use, string column, Action<RowFilter, string?> columnChanged, Action<RowFilter, FilterUse> useChanged, Action<RowFilter> changed, Action<RowFilter, string> typed)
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

    partial void OnUseChanged(FilterUse oldValue, FilterUse newValue) => _useChanged?.Invoke(this, oldValue);

    /// <summary>The filter's use as the segmented choice shows it: "Keep" or "Leave out".</summary>
    public string UseName
    {
        get => Use == FilterUse.LeaveOut ? UseNames[1] : UseNames[0];
        set
        {
            if (Use != FilterUse.RuleWhere && value is not null)
            {
                Use = value == UseNames[1] ? FilterUse.LeaveOut : FilterUse.Keep;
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
            _columnChanged?.Invoke(this, oldValue);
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

    /// <summary>Whether it keeps rows (true) or leaves them out: the segmented choice, for a filter on the list's rows.</summary>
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
            EditRules(p => p.ItemValues = path.Length == 0 ? null : path);
            ShowItemValues();
        }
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

        Write(filter, filter.Column, null);
        Filters.Remove(filter);
        WeightWhere.Remove(filter);
        foreach (RuleCard card in RuleCards)
        {
            card.Where.Remove(filter);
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

    /// <summary>A filter moved between keeping rows and leaving them out: its pattern moves with it.</summary>
    private void OnFilterUseChanged(RowFilter filter, FilterUse old)
    {
        Write(old, filter.Column, null);
        Write(filter.Use, filter.Column, filter.Pattern.Length == 0 ? null : filter.Pattern);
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
            string[] problems = [.. Problems
                .Where(p => p.Section == StationSection.Rules && (p.Text.StartsWith(at + ".", StringComparison.Ordinal) || p.Text.StartsWith(at + ":", StringComparison.Ordinal)))
                .Select(p => p.Text[at.Length..].TrimStart('.', ':', ' '))];
            card.Show(Describe(card.Rule, card.Index), string.Join(Environment.NewLine, problems), RulePreview(card.Name));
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
            (FilterUse.Keep, false) => "Choose the values whose rows it keeps.",
            (FilterUse.LeaveOut, false) => "Choose the values whose rows it leaves out.",
            (FilterUse.RuleWhere, false) => "Choose the values of the products it is for.",
            _ => string.Empty,
        };
    }

    /// <summary>Each value of <paramref name="column"/> in the station's list as read, and how many rows have it.</summary>
    private Dictionary<string, int> ColumnValues(string column)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (Config is null || SelectedStation is not { } s || column.Length == 0)
        {
            return counts;
        }

        try
        {
            ProductSourceSpec spec = s.Products;
            if (!spec.HasList || spec.Kind == ProductSourceKind.Odbc && !_lists.ContainsKey(ListKey(spec)))
            {
                return counts;
            }

            ItemList list = ReadList(spec);
            if (!list.HasColumn(column))
            {
                return counts;
            }

            foreach (string[] row in list.Rows)
            {
                string value = list.Get(row, column).Trim();
                counts[value] = counts.GetValueOrDefault(value) + 1;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            return [];
        }

        return counts;
    }

    private void OnFilterColumnChanged(RowFilter filter, string? old)
    {
        if (old is { Length: > 0 })
        {
            Write(filter, old, null);
        }

        filter.Pattern = string.Empty;
        FillValues(filter);
    }

    private void OnFilterValuesChosen(RowFilter filter)
    {
        string[] chosen = [.. filter.Values.Where(v => v.Chosen).Select(v => v.Value)];
        filter.Pattern = chosen.Length == 0 ? string.Empty : Pattern(chosen);
        Write(filter, filter.Column, chosen.Length == 0 ? null : filter.Pattern);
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
        Write(filter, filter.Column, pattern.Length == 0 ? null : pattern);
        filter.Note = NoteFor(filter);
    }

    /// <summary>Write a filter's pattern under <paramref name="column"/> where it belongs, or take it out for null.</summary>
    private void Write(RowFilter filter, string column, string? pattern) => Write(filter.Use, column, pattern, filter.Rule);

    private void Write(FilterUse use, string column, string? pattern, ItemRule? rule = null)
    {
        if (column.Length == 0)
        {
            return;
        }

        EditRules(p =>
        {
            Dictionary<string, string>? map = use switch
            {
                FilterUse.Keep => p.Include,
                FilterUse.LeaveOut => p.Exclude,
                _ => (rule ?? p.Rules.FirstOrDefault(r => r.Step == RuleStep.Quantity))?.Where,
            };
            if (map is null)
            {
                return;
            }

            if (pattern is null)
            {
                map.Remove(column);
            }
            else
            {
                map[column] = pattern;
            }
        });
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

        var values = new List<string>();
        var part = new StringBuilder();
        string inner = pattern[4..^2];
        for (int i = 0; i < inner.Length; i++)
        {
            if (inner[i] == '\\' && i + 1 < inner.Length)
            {
                part.Append(inner, i, 2);
                i++;
            }
            else if (inner[i] == '|')
            {
                values.Add(part.ToString());
                part.Clear();
            }
            else
            {
                part.Append(inner[i]);
            }
        }

        values.Add(part.ToString());
        try
        {
            string[] unescaped = [.. values.Select(Regex.Unescape)];
            return Pattern(unescaped) == pattern ? new HashSet<string>(unescaped, StringComparer.Ordinal) : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private void ShowItemValues()
    {
        ItemValuesNote = string.Empty;
        if (Config is null || SelectedStation is not { } s || ProductSources.ItemValues(Config, s.Products) is not { } table)
        {
            return;
        }

        string given = table.Count == 1 ? "It gives values for 1 item." : $"It gives values for {table.Count} items.";
        ItemValuesNote = table.Problems.Count == 0 ? given : $"{given} {table.Problems[0]}";
    }

    /// <summary>
    /// The products as the rules read them, the held first: how many each source gave a
    /// weight, how many are held and how many are to check, and the rows of the view chosen.
    /// </summary>
    private void ShowRulePreview()
    {
        ShowColumnNotes();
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
        int held = products.Count(p => p.Holds.Count > 0);
        int check = products.Count(p => p.Holds.Count == 0 && ToCheck(p, names) is not null);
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
            .Select(p => (p, Row(p, ToCheck(p, names))))
            .Where(r => view.Name == "All" || r.Item2.Status == view.Name)
            .OrderBy(r => r.Item2.Status switch { "Held" => 0, "To check" => 1, _ => 2 });
        foreach ((Product product, RuleRow row) in rows.Take(MostRuleRows))
        {
            RuleRows.Add(row with { Kept = IsExample(product, s) });
        }

        RuleRowsNote = view.Count > MostRuleRows ? $"The first {MostRuleRows} of {view.Count} are shown." : string.Empty;
    }

    /// <summary>A product as the list under the rules shows it: held, to check, or read.</summary>
    private static RuleRow Row(Product p, string? check)
    {
        string status = p.Holds.Count > 0 ? "Held" : check is not null ? "To check" : "Read";
        string weight = (p.Get("fixedWeight"), p.Get(NetQuantity.CountField)) switch
        {
            ({ Length: > 0 } w, { Length: > 0 } c) => $"{w} oz, {Pieces(c)}",
            ({ Length: > 0 } w, _) => $"{w} oz",
            (_, { Length: > 0 } c) => $"{Pieces(c)}, no weight",
            _ => "no weight",
        };
        string before = p.Before.TryGetValue("name", out string? was) && was != p.Name ? was : string.Empty;
        return new RuleRow(p.Code, p.Name, before, weight, status, p.Holds.FirstOrDefault() ?? check ?? string.Empty);
    }

    private static string Pieces(string count) => count == "1" ? "1 piece" : $"{count} pieces";

    /// <summary>Each field a rule gives says so beside its column: for every product, or for those its where matches.</summary>
    private void ShowColumnNotes()
    {
        List<ItemRule> rules = SelectedStation?.Products.Rules ?? [];
        foreach (StationColumn column in StationColumns)
        {
            int at = rules.FindIndex(r => ItemRuleSet.NewFields(r).Contains(column.Field, StringComparer.OrdinalIgnoreCase));
            if (at < 0)
            {
                column.Note = string.Empty;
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

    /// <summary>The first note a rule made on the product, or null.</summary>
    private static string? ToCheck(Product p, string[] names) =>
        p.Notes.FirstOrDefault(n => names.Any(name => n.StartsWith(name, StringComparison.Ordinal)));
}
