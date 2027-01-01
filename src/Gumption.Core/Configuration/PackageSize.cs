using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Gumption.Configuration;

/// <summary>
/// How much of a package can carry labeling, every side counted, which the law measures to say
/// which layouts a Nutrition Facts panel may have (21 CFR 101.9(j)(13); D85): <c>"36 sq in"</c>
/// or <c>"230 sq cm"</c>.
/// </summary>
/// <remarks>
/// What counts is FDA's "common sense interpretation": "If it is technologically feasible and
/// practicable to apply a label to the surface area, and it is an area likely to be seen by the
/// consumer under normal handling conditions" (58 FR 44075, comment 42). Seals, folds, lids and
/// the bottoms of cans and jars do not.
/// </remarks>
[JsonConverter(typeof(PackageSurfaceJsonConverter))]
public sealed partial record PackageSurface
{
    /// <summary>The product field that gives a product's own, for one whose package is not the design's.</summary>
    public const string Field = "packageSurface";

    private const double SquareCentimetresPerSquareInch = 2.54 * 2.54;

    private readonly double _area;
    private readonly bool _metric;

    private PackageSurface(double area, bool metric)
    {
        _area = area;
        _metric = metric;
    }

    /// <summary>The area, rounded past what anyone measures, so that an area in centimetres is not a hair past the one it was.</summary>
    public double SquareInches => Math.Round(_metric ? _area / SquareCentimetresPerSquareInch : _area, 6);

    /// <summary>The area, as it is said to a person: <c>36 sq in</c>.</summary>
    public string Description => _metric ? $"{this} ({SquareInches.ToString("0.#", CultureInfo.InvariantCulture)} sq in)" : ToString();

    public static bool TryParse(string? text, out PackageSurface? surface, out string? error)
    {
        surface = null;
        Match area = AreaPattern().Match(text ?? string.Empty);
        if (!area.Success)
        {
            error = $"\"{text?.Trim()}\" is not an area with its unit; write it as \"36 sq in\" or \"230 sq cm\"";
            return false;
        }

        double value = double.Parse(area.Groups["number"].Value, CultureInfo.InvariantCulture);
        if (value <= 0)
        {
            error = "what of a package can carry labeling is more than 0";
            return false;
        }

        error = null;
        surface = new PackageSurface(value, area.Groups["unit"].Value.Equals("cm", StringComparison.OrdinalIgnoreCase));
        return true;
    }

    /// <summary>As it is written in a design: <c>36 sq in</c>.</summary>
    public override string ToString() => $"{_area.ToString("0.####", CultureInfo.InvariantCulture)} sq {(_metric ? "cm" : "in")}";

    [GeneratedRegex(@"^\s*(?<number>\d+(\.\d+)?|\.\d+)\s*sq\.?\s*(?<unit>in|cm)\.?\s*$", RegexOptions.IgnoreCase)]
    internal static partial Regex AreaPattern();
}

/// <summary>
/// The largest unbroken space a package has for a Nutrition Facts panel, as it stands: its width
/// and its height, <c>"5in x 2.5in"</c>. A panel may lie on its side only where no upright one
/// fits it (21 CFR 101.9(d)(11)(iii), (j)(13)(ii)(A); D85).
/// </summary>
/// <remarks>It is the package's, never the label's: a smaller label does not make a package shorter.</remarks>
[JsonConverter(typeof(PanelSpaceJsonConverter))]
public sealed record PanelSpace(Length Width, Length Height)
{
    /// <summary>The product field that gives a product's own, for one whose package is not the design's.</summary>
    public const string Field = "panelSpace";

    /// <summary>A space from what is typed of it.</summary>
    public static bool TryCreate(string? width, string? height, out PanelSpace? space, out string? error)
    {
        space = null;
        if (!Length.TryParse(width, out Length across, out error) || !Length.TryParse(height, out Length tall, out error))
        {
            return false;
        }

        if (across <= Length.Zero || tall <= Length.Zero)
        {
            error = "the width and the height of a package's space for a panel are more than 0";
            return false;
        }

        space = new PanelSpace(across, tall);
        return true;
    }

    public static bool TryParse(string? text, out PanelSpace? space, out string? error)
    {
        space = null;
        string[] parts = (text ?? string.Empty).Split(['x', 'X', '×'], StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
        {
            error = $"\"{text?.Trim()}\" is not a width and a height; write it as \"5in x 2.5in\", the width first";
            return false;
        }

        // "5 x 2.5 in": the unit is both lengths'.
        if (PackageFront.Unit(parts[0]).Length == 0)
        {
            parts[0] += PackageFront.Unit(parts[1]);
        }

        if (TryCreate(parts[0], parts[1], out space, out error))
        {
            return true;
        }

        error = $"\"{text!.Trim()}\" is not a package's space for a panel: {error}";
        return false;
    }

    /// <summary>As it is written in a design: <c>5in x 2.5in</c>.</summary>
    public override string ToString() => $"{Width} x {Height}";
}

internal sealed class PackageSurfaceJsonConverter : JsonConverter<PackageSurface>
{
    public override PackageSurface Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("what of a package can carry labeling must be a string with its unit, e.g. \"36 sq in\"");
        }

        return PackageSurface.TryParse(reader.GetString(), out PackageSurface? surface, out string? error) ? surface! : throw new JsonException(error);
    }

    public override void Write(Utf8JsonWriter writer, PackageSurface value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}

internal sealed class PanelSpaceJsonConverter : JsonConverter<PanelSpace>
{
    public override PanelSpace Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("a package's space for a panel must be a string with its units, e.g. \"5in x 2.5in\"");
        }

        return PanelSpace.TryParse(reader.GetString(), out PanelSpace? space, out string? error) ? space! : throw new JsonException(error);
    }

    public override void Write(Utf8JsonWriter writer, PanelSpace value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}
