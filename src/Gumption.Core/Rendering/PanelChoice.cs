using System.Windows;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Nutrition;
using Gumption.Typography;
using Gumption.Typography.Rules;

namespace Gumption.Rendering;

/// <summary>
/// Chooses the layout a Nutrition Facts panel from Larder prints in (D85): the first, in the
/// law's own order, that the package may have and the element has room for.
/// </summary>
/// <remarks>
/// <para>
/// The law measures the package, and never the label (21 CFR 101.9(d)(11)(iii), (j)(13)(ii)):
/// an upright panel goes on any; a tabular one only where the package has no unbroken space tall
/// enough for an upright one; and the small displays only on a package with less than 12 sq in
/// to carry labeling, or with 40 or less where neither of the others fits it. "Has room" is not
/// a rule of thumb: the panel is laid out in the package's space, in the design's own faces.
/// </para>
/// <para>
/// Within a layout Larder's words come in full first, and in the short forms the law lists for
/// that display only where the full words do not fit. What nobody has measured allows nothing.
/// </para>
/// </remarks>
internal sealed class PanelChoice(FaceMetrics regular, FaceMetrics bold, int dpi, PanelGraphicsRules graphics)
{
    private static readonly SmallPackageRules Small = RulePack.UsFda.NutritionFacts.SmallPackages;

    /// <param name="Panel">The finished panel chosen; the first there was where none fits.</param>
    /// <param name="Height">The least height a panel the package may have needs at the element's width; null where none fits its width.</param>
    /// <param name="Advice">What is worth a look although it prints; null for nothing.</param>
    public sealed record Chosen(NutritionPanel? Panel, PanelDrawer.Layout? Layout, string? Refusal, double? Height, string? Advice = null);

    /// <param name="label">The whole label's size, for whether a display that did not fit the element would have fitted a larger one.</param>
    public Chosen For(LarderNutritionFacts facts, PanelPackage package, Rect box, Size label)
    {
        if (Unknown(facts) is { } unknown)
        {
            return new Chosen(null, null, unknown, null);
        }

        NutritionPanel[] upright = [.. Upright(facts, package.IsSmall)];
        if (upright[0].Problem() is { } problem)
        {
            return new Chosen(upright[0], null, $"Larder's panel cannot be drawn: {problem}", null);
        }

        NutritionPanel[] sideways = [.. Sideways(facts, package.IsSmall)];
        NutritionPanel[] tabular = [], linear = [];
        bool noneStands = package.Space is { } space && !upright.Any(p => Fits(WithoutWhatFollows(p), space.Width, space.Height));
        bool noneLies = noneStands && !sideways.Any(p => Fits(p, package.Space!.Width, package.Space.Height));
        if ((package.IsSmallest || (package.IsSmall && noneLies)) && OneColumn(facts) is { } one)
        {
            tabular = [PanelWords.For(one, PanelDisplays.TabularSmallPackages), PanelWords.For(one, PanelDisplays.TabularSmallPackages, ShortForms.All)];
            linear = [PanelWords.For(one, PanelDisplays.LinearSmallPackages), PanelWords.For(one, PanelDisplays.LinearSmallPackages, ShortForms.All)];
        }

        var refused = new List<string>();
        double? height = null;
        foreach (NutritionPanel[] kind in new[] { upright, noneStands ? sideways : [], tabular, linear }.Where(k => k.Length > 0))
        {
            (string Refusal, double? Height)? nearest = null;
            foreach (NutritionPanel panel in kind)
            {
                (PanelDrawer.Layout? layout, string? refusal) = PanelDrawer.Lay(panel, regular, bold, box, dpi, graphics, out double? needs);
                if (layout is not null)
                {
                    return new Chosen(panel, layout, null, needs, LinearWhere(panel, tabular, label));
                }

                // The one that needs the least is the one to make room for: the last, of those too wide, which has the shortest words.
                if (nearest is null || (needs ?? double.MaxValue) <= (nearest.Value.Height ?? double.MaxValue))
                {
                    nearest = (refused.Count == 0 ? refusal! : $"In {PanelDisplays.NameOf(panel.Display!)}, {refusal}", needs);
                }
            }

            refused.Add(nearest!.Value.Refusal);
            height = nearest.Value.Height is { } least ? Math.Min(least, height ?? double.MaxValue) : height;
        }

        string? why = Why(facts, package, sideways.Length > 0, noneStands, noneLies);
        return new Chosen(upright[0], null, string.Join(". ", why is null ? refused : refused.Append(why)), height);
    }

    /// <summary>The upright displays, which any package may have.</summary>
    internal static IEnumerable<NutritionPanel> Upright(LarderNutritionFacts facts, bool small)
    {
        if (facts.Columns.Length > 1)
        {
            if (facts.Columns.Any(c => c.Per == LarderPanelColumn.Food))
            {
                yield return PanelWords.For(facts, PanelDisplays.Aggregate);
                yield break;
            }

            string columns = facts.Columns.All(c => c.Per is LarderPanelColumn.Serving or LarderPanelColumn.Container or LarderPanelColumn.Unit) ? PanelDisplays.DualColumn : PanelDisplays.DualColumnTwoForms;
            yield return PanelWords.For(facts, columns);
            yield return PanelWords.For(facts, columns, ShortForms.DualColumn);
            if (small)
            {
                yield return PanelWords.For(facts, columns, ShortForms.DualColumn | ShortForms.All);
            }

            yield break;
        }

        string one = facts.Form == LarderNutritionFacts.Simplified ? PanelDisplays.Simplified : PanelDisplays.Standard;
        yield return PanelWords.For(facts, one);
        if (facts.VitaminsAndMinerals.Length > 1 && one == PanelDisplays.Standard)
        {
            yield return PanelWords.For(facts, PanelDisplays.SideBySide);
            yield return PanelWords.For(facts, PanelDisplays.SideBySide, ShortForms.SideBySide);
        }

        if (small)
        {
            yield return PanelWords.For(facts, one, ShortForms.All);
            if (facts.VitaminsAndMinerals.Length > 1 && one == PanelDisplays.Standard)
            {
                yield return PanelWords.For(facts, PanelDisplays.SideBySide, ShortForms.All);
            }
        }
    }

    /// <summary>The tabular displays, for a package with no space for an upright one. None, for several foods or for one column that is not a serving's: no sample has those.</summary>
    internal static IEnumerable<NutritionPanel> Sideways(LarderNutritionFacts facts, bool small)
    {
        if (facts.Columns.Length > 1)
        {
            if (facts.Columns.Any(c => c.Per == LarderPanelColumn.Food))
            {
                yield break;
            }

            yield return PanelWords.For(facts, PanelDisplays.TabularDualColumn);
            yield return PanelWords.For(facts, PanelDisplays.TabularDualColumn, ShortForms.DualColumn);
            if (small)
            {
                yield return PanelWords.For(facts, PanelDisplays.TabularDualColumn, ShortForms.DualColumn | ShortForms.All);
            }
        }
        else if (facts.Columns[0].Per == LarderPanelColumn.Serving)
        {
            yield return PanelWords.For(facts, PanelDisplays.Tabular);
            if (small)
            {
                yield return PanelWords.For(facts, PanelDisplays.Tabular, ShortForms.All);
            }
        }
    }

    /// <summary>
    /// The panel with the one column the small displays have, a serving's. A package that may
    /// have one of those needs no column for the whole container or for one unit (21 CFR
    /// 101.9(b)(12)(i)(A), (b)(2)(i)(D)); any other column stays, and then it may not.
    /// </summary>
    internal static LarderNutritionFacts? OneColumn(LarderNutritionFacts facts)
    {
        int[] kept = [.. Enumerable.Range(0, facts.Columns.Length).Where(i => facts.Columns[i].Per is not (LarderPanelColumn.Container or LarderPanelColumn.Unit))];
        if (kept.Length != 1 || facts.Columns[kept[0]].Per != LarderPanelColumn.Serving)
        {
            return null;
        }

        return facts with { Columns = [facts.Columns[kept[0]]], Nutrients = [.. facts.Nutrients.Select(Only)], VitaminsAndMinerals = [.. facts.VitaminsAndMinerals.Select(Only)] };

        LarderNutrient Only(LarderNutrient line) => line with { Values = [line.Values[kept[0]]] };
    }

    /// <summary>A panel "up to and including the mandatory declaration of potassium", which is what the package has to have the height for (21 CFR 101.9(d)(11)(iii)).</summary>
    private static NutritionPanel WithoutWhatFollows(NutritionPanel panel) => new()
    {
        Format = panel.Format,
        Display = panel.Display,
        Heading = panel.Heading,
        Servings = panel.Servings,
        ServingSize = panel.ServingSize,
        AmountPerServing = panel.AmountPerServing,
        Calories = panel.Calories,
        Columns = panel.Columns,
        DailyValueHeading = panel.DailyValueHeading,
        Nutrients = panel.Nutrients,
        VitaminsAndMinerals = panel.VitaminsAndMinerals,
    };

    private bool Fits(NutritionPanel panel, Length width, Length height) =>
        Fits(panel, new Size(width.ToDiu().Value, height.ToDiu().Value));

    private bool Fits(NutritionPanel panel, Size size) =>
        PanelDrawer.Lay(panel, regular, bold, new Rect(size), dpi, graphics).Layout is not null;

    /// <summary>"Nutrition information may be given in a linear fashion only if the label will not accommodate a tabular display" (21 CFR 101.9(j)(13)(ii)(A)(2)): the label, which may have more room than the element.</summary>
    private string? LinearWhere(NutritionPanel panel, NutritionPanel[] tabular, Size label) =>
        panel.Display == PanelDisplays.LinearSmallPackages && tabular.Any(t => Fits(t, label))
            ? "the panel is in the linear display, which is only for a label with no room for a tabular one (21 CFR 101.9(j)(13)(ii)(A)(2)), and this label is large enough for one; make the element larger if the rest of the label leaves room"
            : null;

    /// <summary>What other layouts would ask, after what does not fit: what nobody has given yet, or why this package may not have them. Null where there is nothing to say.</summary>
    private static string? Why(LarderNutritionFacts facts, PanelPackage package, bool lies, bool noneStands, bool noneLies)
    {
        if (package.IsSmallest)
        {
            return null;
        }

        if (noneStands)
        {
            return noneLies && package.Surface is null && OneColumn(facts) is not null
                ? $"A package with {Small.UpToSquareInches.Value:0} sq in or less to carry labeling may have a smaller layout: if this is one, give how much of it can, in Larder, on the Design tab or as the product's {PackageSurface.Field}"
                : null;
        }

        if (!lies && OneColumn(facts) is null)
        {
            return null; // No sample has another layout of it, whatever the package.
        }

        string other = lies ? "The tabular display, which lies on its side," : "Any other";
        return package.Space is { } space
            ? $"{other} is only for a package with no room for an upright panel, and this one has a space of {space}"
            : $"{other} is only for a package with no room for an upright panel: if this is one, give the space it has for a panel, on the Design tab or as the product's {PanelSpace.Field}";
    }

    private static string? Unknown(LarderNutritionFacts facts) =>
        facts.Form is not (LarderNutritionFacts.Standard or LarderNutritionFacts.Simplified)
            ? $"Larder has the panel in the form \"{facts.Form}\", which this version of Gumption does not know"
            : null;
}
