using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Gumption.Configuration;

/// <summary>How the size of a package's front is given.</summary>
public enum PackageFrontShape
{
    /// <summary>A bag or a box: the front's width and height.</summary>
    Flat,

    /// <summary>A can, a jar or a tub: the distance around it and its height, of which the law counts 40%.</summary>
    Round,

    /// <summary>Any other: the area someone worked out.</summary>
    Area,
}

/// <summary>
/// The front of the package a label goes on, which the law calls its principal display panel
/// and measures to set how tall the net quantity's letters are (21 CFR 101.1, 101.7(i); D79).
/// </summary>
/// <remarks>
/// <para>
/// Written the same way in a design and in a product's own <see cref="Field"/>:
/// <c>"6in x 9in"</c>, <c>"10in around x 4in"</c> or <c>"54 sq in"</c>. A unit given once,
/// at the end, is both lengths': <c>"6 x 9 in"</c>.
/// </para>
/// <para>
/// It is the package's, never the label's: "In no case may the size of the spot label be used
/// to determine the minimum type size" (NIST Handbook 130, 2027, IV-A11.29).
/// </para>
/// </remarks>
[JsonConverter(typeof(PackageFrontJsonConverter))]
public sealed partial record PackageFront
{
    /// <summary>The product field that gives a product's own, for one whose package is not the design's.</summary>
    public const string Field = "packageFront";

    /// <summary>What of a round package's height times the distance around it is its front (21 CFR 101.1(b)).</summary>
    private const double RoundShare = 0.4;

    private const double SquareCentimetresPerSquareInch = 2.54 * 2.54;

    private const string Written = "write it as \"6in x 9in\", \"10in around x 4in\" for a round package, or \"54 sq in\"";

    private readonly double _area;
    private readonly bool _metric;

    private PackageFront(PackageFrontShape shape, Length across, Length height, double area, bool metric)
    {
        Shape = shape;
        Across = across;
        Height = height;
        _area = area;
        _metric = metric;
    }

    public PackageFrontShape Shape { get; }

    /// <summary>A flat front's width, or the distance around a round package.</summary>
    public Length Across { get; }

    public Length Height { get; }

    /// <summary>The front's area. Rounded past what anyone measures, so that 127 mm square is 25 sq in and not a hair more.</summary>
    public double SquareInches => Math.Round(
        Shape switch
        {
            PackageFrontShape.Flat => Across.Inches * Height.Inches,
            PackageFrontShape.Round => Across.Inches * Height.Inches * RoundShare,
            _ => _metric ? _area / SquareCentimetresPerSquareInch : _area,
        },
        6);

    /// <summary>The area, as it is said to a person: <c>54 sq in</c>.</summary>
    public string AreaText => $"{SquareInches.ToString("0.##", CultureInfo.InvariantCulture)} sq in";

    /// <summary>The front and its area, as they are said to a person.</summary>
    public string Description => Shape == PackageFrontShape.Area && !_metric ? AreaText : $"{this} ({AreaText})";

    /// <summary>A front from what is typed of it: a width or a distance around, with a height; or an area alone.</summary>
    public static bool TryCreate(PackageFrontShape shape, string? first, string? height, out PackageFront? front, out string? error)
    {
        front = null;
        if (shape == PackageFrontShape.Area)
        {
            Match area = AreaPattern().Match(first ?? string.Empty);
            if (!area.Success)
            {
                error = $"\"{first?.Trim()}\" is not an area with its unit; write it as \"54 sq in\" or \"350 sq cm\"";
                return false;
            }

            double value = double.Parse(area.Groups["number"].Value, CultureInfo.InvariantCulture);
            if (value <= 0)
            {
                error = "the area of a package's front is more than 0";
                return false;
            }

            error = null;
            front = new PackageFront(shape, Length.Zero, Length.Zero, value, area.Groups["unit"].Value.Equals("cm", StringComparison.OrdinalIgnoreCase));
            return true;
        }

        if (!Length.TryParse(first, out Length across, out error) || !Length.TryParse(height, out Length tall, out error))
        {
            return false;
        }

        if (across <= Length.Zero || tall <= Length.Zero)
        {
            error = "each length of a package's front is more than 0";
            return false;
        }

        front = new PackageFront(shape, across, tall, 0, false);
        return true;
    }

    public static bool TryParse(string? text, out PackageFront? front, out string? error)
    {
        front = null;
        string[] parts = (text ?? string.Empty).Split(['x', 'X', '×'], StringSplitOptions.TrimEntries);
        if (parts.Length == 1)
        {
            if (TryCreate(PackageFrontShape.Area, parts[0], null, out front, out error))
            {
                return true;
            }

            error = $"\"{text?.Trim()}\" is not the size of a package's front; {Written}";
            return false;
        }

        if (parts.Length != 2)
        {
            error = $"\"{text?.Trim()}\" has more than two lengths; {Written}";
            return false;
        }

        // The distance around is the one that says so, whichever is written first.
        bool firstIsAround = TakeAround(ref parts[0]);
        bool secondIsAround = TakeAround(ref parts[1]);
        if (firstIsAround && secondIsAround)
        {
            error = $"\"{text!.Trim()}\" has no height; {Written}";
            return false;
        }

        // "6 x 9 in": the unit is both lengths'.
        if (Unit(parts[0]).Length == 0)
        {
            parts[0] += Unit(parts[1]);
        }

        (string across, string height) = secondIsAround ? (parts[1], parts[0]) : (parts[0], parts[1]);
        if (TryCreate(firstIsAround || secondIsAround ? PackageFrontShape.Round : PackageFrontShape.Flat, across, height, out front, out error))
        {
            return true;
        }

        error = $"\"{text!.Trim()}\" is not the size of a package's front: {error}";
        return false;
    }

    /// <summary>As it is written in a design: <c>6in x 9in</c>.</summary>
    public override string ToString() => Shape switch
    {
        PackageFrontShape.Flat => $"{Across} x {Height}",
        PackageFrontShape.Round => $"{Across} around x {Height}",
        _ => AreaAsWritten,
    };

    /// <summary>The area as it was given, in its own unit; empty for a front given by its lengths.</summary>
    public string AreaAsWritten => Shape == PackageFrontShape.Area
        ? $"{_area.ToString("0.####", CultureInfo.InvariantCulture)} sq {(_metric ? "cm" : "in")}"
        : string.Empty;

    private static bool TakeAround(ref string part)
    {
        const string around = "around";
        if (!part.EndsWith(around, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        part = part[..^around.Length].TrimEnd();
        return true;
    }

    private static string Unit(string length) => length[(length.TrimEnd([.. "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ"]).Length)..];

    [GeneratedRegex(@"^\s*(?<number>\d+(\.\d+)?|\.\d+)\s*sq\.?\s*(?<unit>in|cm)\.?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex AreaPattern();
}

internal sealed class PackageFrontJsonConverter : JsonConverter<PackageFront>
{
    public override PackageFront Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("the size of a package's front must be a string with its units, e.g. \"6in x 9in\"");
        }

        return PackageFront.TryParse(reader.GetString(), out PackageFront? front, out string? error)
            ? front!
            : throw new JsonException(error);
    }

    public override void Write(Utf8JsonWriter writer, PackageFront value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
