using System.Globalization;
using Gumption.Data;
using Gumption.Typography.Rules;

namespace Gumption.Nutrition;

/// <summary>Which of the law's short forms a panel is written with.</summary>
[Flags]
internal enum ShortForms
{
    None = 0,

    /// <summary>"Vit. D" and "Potas.", which the side-by-side display of any package may have.</summary>
    SideBySide = 1,

    /// <summary>"Total Carb." and "Incl.", which the dual-column displays of any package may have.</summary>
    DualColumn = 2,

    /// <summary>Every one there is, for a small package.</summary>
    All = 4,
}

/// <summary>
/// Writes what Larder says a panel holds as the finished panel of one display (D85): its words
/// in full, or in the short forms the law lists for that display, with the headings FDA's own
/// sample of it has.
/// </summary>
/// <remarks>
/// No figure is worked out here and none is left out, but for what a display for small packages
/// may leave out: the footnote, and the column for the whole container or for one unit.
/// </remarks>
internal static class PanelWords
{
    private static readonly SmallPackageRules Small = RulePack.UsFda.NutritionFacts.SmallPackages;

    /// <summary>The panel as <paramref name="display"/> prints it. Of several columns, a display for small packages prints the first.</summary>
    public static NutritionPanel For(LarderNutritionFacts facts, string display, ShortForms forms = ShortForms.None)
    {
        bool small = display is PanelDisplays.TabularSmallPackages or PanelDisplays.LinearSmallPackages;
        bool linear = display == PanelDisplays.LinearSmallPackages;
        bool tabular = PanelDisplays.IsTabular(display);
        bool dual = PanelDisplays.IsDual(display);
        bool aggregate = display == PanelDisplays.Aggregate;
        bool brief = forms.HasFlag(ShortForms.All);
        return new NutritionPanel
        {
            Format = NutritionPanel.CurrentFormat,
            Display = display,
            Heading = facts.Headings.Title,
            Servings = linear && brief && facts.Servings is { } of ? $"Servings: {of.Number}"
                : facts.Servings?.Words ?? (aggregate && facts.Columns.Any(c => c.Servings is not null) ? "Servings per container" : null),
            ServingSize = new PanelPair { Label = linear ? $"{(brief ? Short("Serving size", facts.Headings.ServingSize) : facts.Headings.ServingSize)}:" : facts.Headings.ServingSize, Amount = facts.ServingSize?.Words },
            AmountPerServing = linear ? $"{facts.Headings.AmountPerServing ?? "Amount per serving"}:" : tabular ? "Amount/serving" : dual && !aggregate ? null : facts.Headings.AmountPerServing,
            Calories = new PanelCalories { Label = facts.Headings.Calories, Amount = dual ? null : facts.Columns[0].Calories.Words, Basis = tabular ? "per serving" : null },
            Columns = dual ? [.. facts.Columns.Select(Column)] : null,
            DailyValueHeading = linear ? null
                : small ? "% DV"
                : forms.HasFlag(ShortForms.DualColumn) ? facts.Headings.DailyValue.Replace("% Daily Value", "% DV", StringComparison.OrdinalIgnoreCase)
                : facts.Headings.DailyValue,
            Nutrients = [.. facts.Nutrients.Select(Row)],
            VitaminsAndMinerals = [.. facts.VitaminsAndMinerals.Select(Row)],
            NotSignificantSource = facts.NotSignificant?.Words,
            Footnote = small ? null : facts.Footnote,
            CaloriesPerGram = facts.CaloriesPerGram is { } gram ? $"{gram.Heading} {string.Join(", ", gram.Amounts.Select(a => $"{a.Name} {a.Amount}"))}" : null,
        };

        PanelColumn Column(LarderPanelColumn column) => new()
        {
            Heading = column.Heading,
            Calories = new PanelCalories
            {
                Amount = column.Calories.Words,
                Basis = display == PanelDisplays.TabularDualColumn && column.Heading is { Length: > 0 } heading ? char.ToLowerInvariant(heading[0]) + heading[1..] : null,
            },
            Servings = aggregate ? column.Servings?.Number : null,
            ServingSize = aggregate && column.ServingSize is { } size ? new PanelPair { Amount = size.Words } : null,
        };

        PanelRow Row(LarderNutrient line)
        {
            string name = Name(line.Name, forms);
            string? lead = line.Lead is null ? null : brief || forms.HasFlag(ShortForms.DualColumn) ? Short("Includes", line.Lead) : line.Lead;
            if (dual)
            {
                return new PanelRow
                {
                    Name = lead is null ? name : $"{lead} {name}",
                    Level = line.Level,
                    Values = [.. line.Values.Select(v => new PanelValue { Amount = v?.Words, DailyValue = Percent(v) })],
                };
            }

            LarderValue? value = line.Values[0];
            return new PanelRow
            {
                Name = lead is null ? name : value is null ? $"{lead} {name}" : $"{lead} {value.Words} {name}",
                Amount = lead is null ? value?.Words : null,
                DailyValue = Percent(value),
                Level = line.Level,
            };
        }

        string? Percent(LarderValue? value) =>
            value?.DailyValue is { } percent ? string.Create(CultureInfo.InvariantCulture, $"{percent}%{(linear ? " DV" : string.Empty)}") : null;
    }

    /// <summary>A nutrient's name in the short forms asked for. One with words of its own, such as the one sugar alcohol a food has, keeps them.</summary>
    private static string Name(string name, ShortForms forms)
    {
        foreach ((string full, string brief) in Small.ShortForms.Value)
        {
            ShortForms with = full switch
            {
                "Vitamin" or "Potassium" => ShortForms.SideBySide | ShortForms.All,
                "Total Carbohydrate" => ShortForms.DualColumn | ShortForms.All,
                _ => ShortForms.All,
            };
            if ((forms & with) == 0)
            {
                continue;
            }

            if (name.Equals(full, StringComparison.OrdinalIgnoreCase))
            {
                return brief;
            }

            if (full == "Vitamin" && name.StartsWith(full + " ", StringComparison.OrdinalIgnoreCase))
            {
                return brief + name[full.Length..];
            }
        }

        return name;
    }

    /// <summary>The short form of a word where it is the word the law shortens, else the word.</summary>
    private static string Short(string full, string word) => word.Equals(full, StringComparison.OrdinalIgnoreCase) ? Small.ShortForms.Value[full] : word;
}
