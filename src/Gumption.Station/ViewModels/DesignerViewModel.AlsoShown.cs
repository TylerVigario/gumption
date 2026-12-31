using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Station.ViewModels;

/// <summary>A column of a station's products that its list can show with each, to choose (D75).</summary>
/// <param name="example">A value a product has in it; empty when none has.</param>
public sealed partial class ShownColumn(string field, string example, bool chosen, Action<ShownColumn> changed) : ObservableObject
{
    public string Field { get; } = field;

    /// <summary>What the choice shows: the column, and a value of it, since a heading alone often says little.</summary>
    public string Label { get; } = example.Length == 0 ? field : $"{field}, such as {example}";

    [ObservableProperty]
    public partial bool Chosen { get; set; } = chosen;

    /// <summary>Whether a tap can change it: not when as many as are shown are chosen, and it is not one of them.</summary>
    [ObservableProperty]
    public partial bool CanChoose { get; set; } = true;

    partial void OnChosenChanged(bool value) => changed(this);

    /// <summary>What UI Automation, and a screen reader, names the choice.</summary>
    public override string ToString() => Label;
}

/// <summary>What else a station's list shows of each product, chosen on Stations (D75).</summary>
public sealed partial class DesignerViewModel
{
    /// <summary>Longer than this, a value is a statement or a note, and not what tells two products apart at a glance.</summary>
    private const int LongestShown = 40;

    /// <summary>What a list shows of every product already, or a sum of it.</summary>
    private static readonly HashSet<string> ShownAlready = new(StringComparer.OrdinalIgnoreCase)
    {
        "itemNumber", "name", "price", "fixedWeight", "fixedWeightGrams", "count", "weighed",
    };

    /// <summary>The columns to choose from, in the list's own order, and any chosen that no product has.</summary>
    public ObservableCollection<ShownColumn> ShownColumns { get; } = [];

    /// <summary>A few of the products, as the station's list will name them.</summary>
    public ObservableCollection<string> ShownExamples { get; } = [];

    /// <summary>What can be done with the columns: how many more may be chosen, or why none are offered.</summary>
    [ObservableProperty]
    public partial string ShownNote { get; set; } = string.Empty;

    /// <summary>How many products look the same in the list as another, and which column would tell them apart; empty when none do.</summary>
    [ObservableProperty]
    public partial string AlikeNote { get; set; } = string.Empty;

    /// <summary>Fills the choice for the station shown, from its products as last read.</summary>
    private void ShowAlsoShown()
    {
        string[] chosen = SelectedStation is { } s ? [.. s.Products.AlsoShow.Where(f => !string.IsNullOrWhiteSpace(f))] : [];
        string[] offered = SelectedStation is null ? [] : Offered(SelectedStation.Products);
        ShownColumn[] columns =
        [
            .. offered.Concat(chosen.Where(c => !offered.Contains(c, StringComparer.OrdinalIgnoreCase)))
                .Select(f => new ShownColumn(f, Example(f), chosen.Contains(f, StringComparer.OrdinalIgnoreCase), OnShownChosen)),
        ];

        // Made again only when they differ: one made again under a finger, or the keyboard, loses it.
        if (!ShownColumns.Select(c => (c.Label, c.Chosen)).SequenceEqual(columns.Select(c => (c.Label, c.Chosen))))
        {
            ShownColumns.Clear();
            foreach (ShownColumn column in columns)
            {
                ShownColumns.Add(column);
            }
        }

        bool full = chosen.Length >= ProductSourceSpec.MostAlsoShown;
        foreach (ShownColumn column in ShownColumns)
        {
            column.CanChoose = column.Chosen || !full;
        }

        ShownNote = _listRead.Count == 0
            ? "The columns are offered here once the product list is read."
            : ShownColumns.Count == 0
                ? "The list has no other column short enough to show."
                : full ? $"{Counted.Of(ProductSourceSpec.MostAlsoShown, "column")} is the most: tap one chosen to take it out." : string.Empty;

        IReadOnlyList<Product[]> alike = ProductLoader.Alike(_listRead);
        AlikeNote = SayAlike(alike, offered);
        bool any = _listRead.Any(p => p.Also.Length > 0);
        string[] examples = [.. (alike.Count > 0 ? alike[0] : _listRead.Where(p => !any || p.Also.Length > 0)).Take(3).Select(p => p.NameInFull)];
        if (!ShownExamples.SequenceEqual(examples))
        {
            ShownExamples.Clear();
            foreach (string example in examples)
            {
                ShownExamples.Add(example);
            }
        }
    }

    private void OnShownChosen(ShownColumn column)
    {
        EditProducts(
            p =>
            {
                p.AlsoShow.RemoveAll(f => string.IsNullOrWhiteSpace(f) || f.Trim().Equals(column.Field, StringComparison.OrdinalIgnoreCase));
                if (column.Chosen)
                {
                    p.AlsoShow.Add(column.Field); // After those already chosen: shown in the order they were.
                }
            },
            refill: false);
    }

    /// <summary>
    /// The columns worth showing: any a product has a short value in, but for what each row has
    /// already, by whatever name the list has it.
    /// </summary>
    private string[] Offered(ProductSourceSpec spec)
    {
        var already = new HashSet<string>(ShownAlready, StringComparer.OrdinalIgnoreCase);
        already.UnionWith(spec.Columns.Where(c => ShownAlready.Contains(c.Key)).SelectMany(c => Columns(c.Value)));
        bool Worth(string field)
        {
            string[] values = [.. _listRead.Select(p => p.Get(field)).Where(v => v.Length > 0)];
            return values.Length > 0 && values.Count(v => v.Length <= LongestShown) * 2 > values.Length
                && _listRead.Any(p => p.Get(field) is { Length: > 0 } v && v != p.Name && v != p.Code && v != p.Price);
        }

        return [.. ListColumns.Concat(_listRead.SelectMany(p => p.Fields.Keys)).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !already.Contains(f) && Worth(f))];
    }

    private string Example(string field)
    {
        string value = _listRead.Select(p => p.Get(field)).FirstOrDefault(v => v.Length > 0) ?? string.Empty;
        return value.Length <= LongestShown ? value : $"{value[..(LongestShown - 3)].TrimEnd()}...";
    }

    /// <summary>What looks the same, and the first column in which each product differs from those it looks like.</summary>
    private static string SayAlike(IReadOnlyList<Product[]> alike, string[] offered)
    {
        if (alike.Count == 0)
        {
            return string.Empty;
        }

        string? tells = offered.FirstOrDefault(f => alike.All(set => set.Select(p => p.Get(f)).Distinct(StringComparer.OrdinalIgnoreCase).Count() == set.Length));
        return $"{alike.Sum(set => set.Length)} products look the same in the list as another. " +
            (tells is null ? "No one column tells them all apart." : $"Showing \"{tells}\" would tell them all apart.");
    }

    private static string AlsoShownLine(StationProfile s) =>
        s.Products.AlsoShow.Where(f => !string.IsNullOrWhiteSpace(f)).Take(ProductSourceSpec.MostAlsoShown).ToArray() is { Length: > 0 } shown
            ? $"{string.Join(", ", shown)}."
            : "Nothing else.";
}
