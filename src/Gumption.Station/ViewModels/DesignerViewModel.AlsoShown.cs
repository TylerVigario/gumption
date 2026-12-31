using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Station.ViewModels;

/// <summary>What else a station's list shows of each product, chosen on Stations (D75).</summary>
public sealed partial class DesignerViewModel
{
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
        string[] offered = SelectedStation is null ? [] : ShownFields.Offered(_listRead, SelectedStation.Products, ListColumns);
        bool full = chosen.Length >= ProductSourceSpec.MostAlsoShown;
        ShownColumn.Fill(ShownColumns, _listRead, offered, chosen, full, OnShownChosen);

        ShownNote = _listRead.Count == 0
            ? "The columns are offered here once the product list is read."
            : ShownColumns.Count == 0
                ? "The list has no other column short enough to show."
                : full ? ShownColumn.FullNote : string.Empty;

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
        ShownFields.Always(s.Products) is { Length: > 0 } shown
            ? $"{string.Join(", ", shown)}."
            : "Nothing else.";
}
