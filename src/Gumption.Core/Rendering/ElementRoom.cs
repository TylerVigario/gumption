using System.Globalization;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Typography;

namespace Gumption.Rendering;

public enum RoomSide
{
    /// <summary>How tall the element is: what wrapped text and a Nutrition Facts panel run out of.</summary>
    Tall,

    /// <summary>How wide it is: what text on one line runs out of.</summary>
    Wide,
}

/// <summary>
/// The least room one element could print one product in, at the smallest type it may use, as
/// the renderer measured it. Neither side is known for an element refused before it was
/// measured, such as one with no ingredients to print.
/// </summary>
public sealed record ElementNeed(string ZoneId, Diu? Height, Diu? Width);

/// <summary>The size an element would need to have room for a share of its products.</summary>
public sealed record RoomLevel(int Percent, Length Size);

/// <summary>
/// How much room an element needs for a station's products (D67): how many fit as it is, and
/// the size that would fit 90%, 95% and all of them. Measured on each product's own text,
/// not on the one with the most characters, which is not always the one that needs the most.
/// </summary>
/// <param name="Now">The element's size as the design has it, in the unit it was written in.</param>
/// <param name="Measured">The products whose text was measured.</param>
/// <param name="Unmeasured">Those the element would print and could not be measured for.</param>
/// <param name="Levels">For each share the element is too small for, the size it takes, the smallest first.</param>
/// <param name="Most">What the product that needs the most room needs.</param>
public sealed record ElementRoom(
    string ZoneId, RoomSide Side, Length Now, int Fit, int Measured, int Unmeasured, IReadOnlyList<RoomLevel> Levels, Length Most, Product Neediest)
{
    private static readonly int[] Shares = [90, 95, 100];

    /// <summary>Whether it has room for every product that was measured.</summary>
    public bool FitsAll => Fit == Measured;

    /// <summary>What it has room for as it is, such as <c>1.02in tall: 231 of 328 products fit</c>.</summary>
    public string AsItIs =>
        $"{Now} {(Side == RoomSide.Tall ? "tall" : "wide")}: " +
        (Measured == 1 ? $"the one product {(FitsAll ? "fits" : "does not fit")}" : FitsAll ? $"all {Measured} products fit" : $"{Fit} of {Measured} products fit") +
        (Unmeasured > 0 ? $"; {Unmeasured} more could not be measured" : string.Empty);

    /// <summary>What it would take to have room for more, or, where all fit, the most that any needs.</summary>
    public string ForMore => FitsAll
        ? $"The most any of them needs is {Most}."
        : $"To fit {string.Join(", ", Levels.Select(l => $"{(l.Percent == 100 ? "all" : $"{l.Percent}%")}: {l.Size}"))}.";

    public override string ToString() => $"{ZoneId}, {AsItIs}. {ForMore}";

    /// <summary>
    /// The room each element of <paramref name="template"/> needs, from its products as checked:
    /// for the text and panels that need more for one product than another, and for any that do
    /// not fit. One whose text is always the same, and fits, has nothing to say.
    /// </summary>
    public static IReadOnlyList<ElementRoom> Of(TemplateSpec template, IReadOnlyCollection<PreflightRow> rows)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(rows);
        var rooms = new List<ElementRoom>();
        ILookup<string, (Product Product, ElementNeed Need)> needs = rows
            .SelectMany(row => row.Needs.Select(need => (row.Product, Need: need)))
            .ToLookup(n => n.Need.ZoneId, StringComparer.Ordinal);
        foreach (ZoneSpec zone in template.Zones)
        {
            (Product Product, ElementNeed Need)[] printed = [.. needs[zone.Id]];
            foreach (RoomSide side in new[] { RoomSide.Tall, RoomSide.Wide })
            {
                (Product Product, double Need)[] measured =
                [
                    .. printed
                        .Select(p => (p.Product, Need: (side == RoomSide.Tall ? p.Need.Height : p.Need.Width)?.Value))
                        .Where(p => p.Need is not null)
                        .Select(p => (p.Product, p.Need!.Value))
                        .OrderBy(p => p.Value),
                ];
                if (Of(zone, side, measured, printed.Count(p => p.Need is { Height: null, Width: null })) is { } room)
                {
                    rooms.Add(room);
                }
            }
        }

        return rooms;
    }

    private static ElementRoom? Of(ZoneSpec zone, RoomSide side, (Product Product, double Need)[] measured, int unmeasured)
    {
        if (measured.Length == 0)
        {
            return null;
        }

        // Text on one line that fits is left out: it is given its width for how large it should
        // print, and the least it could be squeezed into would say little of that.
        Length now = side == RoomSide.Tall ? zone.Height : zone.Width;
        double has = now.ToDiu().Value + LabelRenderer.Slack(zone);
        int fit = measured.Count(m => m.Need <= has);
        bool varies = measured[^1].Need - measured[0].Need > 0.01;
        bool oneLine = zone.Type == ZoneType.Text && !zone.Wrap;
        if (fit == measured.Length && (!varies || oneLine))
        {
            return null;
        }

        var levels = new List<RoomLevel>();
        foreach (int percent in Shares)
        {
            // The nearest rank: the need of an actual product, that this share needs no more than.
            int rank = ((measured.Length * percent) + 99) / 100;
            if (rank <= fit)
            {
                continue;
            }

            Length size = AtLeast(measured[rank - 1].Need, now.Unit);
            if (levels.Count > 0 && levels[^1].Size == size)
            {
                levels.RemoveAt(levels.Count - 1); // One size is said once, for the most it does.
            }

            levels.Add(new RoomLevel(percent, size));
        }

        return new ElementRoom(zone.Id, side, now, fit, measured.Length, unmeasured, levels, AtLeast(measured[^1].Need, now.Unit), measured[^1].Product);
    }

    /// <summary>The need in the design's own unit, rounded up, so that typed in as it reads it is enough.</summary>
    private static Length AtLeast(double diu, LengthUnit unit)
    {
        double step = unit switch
        {
            LengthUnit.In => 0.01,
            LengthUnit.Mm => 0.1,
            _ => 1,
        };
        double steps = Math.Ceiling((Length.FromDiu(diu).In(unit).Value / step) - 1e-6);
        Length size = Written(steps * step, unit);
        return size.ToDiu().Value < diu ? Written((steps + 1) * step, unit) : size;
    }

    private static Length Written(double value, LengthUnit unit) =>
        Length.Parse(value.ToString("0.##", CultureInfo.InvariantCulture) + unit.ToString().ToLowerInvariant());
}
