using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Station.ViewModels;

/// <summary>A column of a station's products that a list can show with each, to choose: for the station (D75), or at one computer (D76).</summary>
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

    /// <summary>
    /// Fills <paramref name="columns"/> with the choices: those <paramref name="offered"/>, and
    /// after them any chosen that is not, so that it can be taken out. They are made again only
    /// when they differ: one made again under a finger, or the keyboard, loses it.
    /// </summary>
    /// <param name="full">Whether as many are chosen as are shown, so that one more must wait for one to be taken out.</param>
    internal static void Fill(ObservableCollection<ShownColumn> columns, IReadOnlyCollection<Product> products, string[] offered, string[] chosen, bool full, Action<ShownColumn> changed)
    {
        ShownColumn[] now =
        [
            .. offered.Concat(chosen.Where(c => !offered.Contains(c, StringComparer.OrdinalIgnoreCase)))
                .Select(f => new ShownColumn(f, ShownFields.Example(products, f), chosen.Contains(f, StringComparer.OrdinalIgnoreCase), changed)),
        ];
        if (!columns.Select(c => (c.Label, c.Chosen)).SequenceEqual(now.Select(c => (c.Label, c.Chosen))))
        {
            columns.Clear();
            foreach (ShownColumn column in now)
            {
                columns.Add(column);
            }
        }

        foreach (ShownColumn column in columns)
        {
            column.CanChoose = column.Chosen || !full;
        }
    }

    /// <summary>Said once as many are chosen as are shown.</summary>
    internal static string FullNote { get; } = $"{Counted.Of(ProductSourceSpec.MostAlsoShown, "column")} is the most: tap one chosen to take it out.";
}
