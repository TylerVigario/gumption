using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gumption.Typography;

namespace Gumption.Configuration;

public enum LengthUnit
{
    In,
    Diu,
    Pt,
    Mm,
}

/// <summary>
/// A physical length that always carries its unit, in configuration as in code.
/// </summary>
/// <remarks>
/// <para>
/// Configuration writes lengths as strings with a unit suffix -- <c>"0.885in"</c>,
/// <c>"85diu"</c>, <c>"8.8pt"</c>, <c>"2mm"</c>. <b>A bare number is refused.</b>
/// </para>
/// <para>
/// That is the configuration-file form of the reason <see cref="Points"/> and
/// <see cref="Diu"/> are separate types. A template that records a font size as "8"
/// leaves it unknowable whether that meant 8 pt or 8 DIU -- a 1.333x difference on a
/// number that decides legal compliance. A settings file that accepts "8" would have
/// exactly that gap, so it does not.
/// </para>
/// <para>
/// The value keeps the unit it was written in, so a design saved by the designer
/// says <c>"85diu"</c> where its author wrote 85 DIU, not <c>"0.8854in"</c>. Equality
/// and comparison are on the physical length.
/// </para>
/// <para>
/// Printer dots are deliberately not a unit here: a dot is only a length once a
/// resolution is chosen, and the resolution is itself configuration.
/// </para>
/// </remarks>
[JsonConverter(typeof(LengthJsonConverter))]
public readonly struct Length : IEquatable<Length>, IComparable<Length>
{
    private Length(double value, LengthUnit unit)
    {
        Value = value;
        Unit = unit;
    }

    /// <summary>The number as written, in <see cref="Unit"/>.</summary>
    public double Value { get; }

    public LengthUnit Unit { get; }

    /// <summary>The canonical value. Everything converts through inches.</summary>
    public double Inches => Unit switch
    {
        LengthUnit.In => Value,
        LengthUnit.Diu => Value / 96.0,
        LengthUnit.Pt => Value / 72.0,
        LengthUnit.Mm => Value / 25.4,
        _ => throw new InvalidOperationException($"unknown unit {Unit}"),
    };

    public static Length Zero { get; } = new(0, LengthUnit.In);

    public static Length FromInches(double inches) => new(inches, LengthUnit.In);

    public static Length FromDiu(double diu) => new(diu, LengthUnit.Diu);

    public static Length FromPoints(double points) => new(points, LengthUnit.Pt);

    public static Length FromMillimetres(double mm) => new(mm, LengthUnit.Mm);

    public static Length From(Diu diu) => FromDiu(diu.Value);

    public static Length From(Points points) => FromPoints(points.Value);

    public Diu ToDiu() => new(Inches * 96.0);

    public Points ToPoints() => new(Inches * 72.0);

    /// <summary>
    /// The nearest whole number of printer dots at <paramref name="dpi"/>. Rounding is
    /// to nearest, so a configured length is off by at most half a dot.
    /// </summary>
    public int ToDots(int dpi) => (int)Math.Round(Inches * dpi, MidpointRounding.AwayFromZero);

    /// <summary>This length expressed in <paramref name="unit"/>.</summary>
    public Length In(LengthUnit unit) => unit switch
    {
        LengthUnit.In => FromInches(Inches),
        LengthUnit.Diu => FromDiu(Inches * 96.0),
        LengthUnit.Pt => FromPoints(Inches * 72.0),
        LengthUnit.Mm => FromMillimetres(Inches * 25.4),
        _ => throw new ArgumentOutOfRangeException(nameof(unit)),
    };

    public static Length operator +(Length a, Length b) => FromInches(a.Inches + b.Inches).In(a.Unit);

    public static Length operator -(Length a, Length b) => FromInches(a.Inches - b.Inches).In(a.Unit);

    public static bool operator ==(Length a, Length b) => a.Equals(b);

    public static bool operator !=(Length a, Length b) => !a.Equals(b);

    public static bool operator <(Length a, Length b) => a.Inches < b.Inches;

    public static bool operator >(Length a, Length b) => a.Inches > b.Inches;

    public static bool operator <=(Length a, Length b) => a.Inches <= b.Inches;

    public static bool operator >=(Length a, Length b) => a.Inches >= b.Inches;

    public bool Equals(Length other) => Math.Abs(Inches - other.Inches) < 1e-9;

    public override bool Equals(object? obj) => obj is Length other && Equals(other);

    public override int GetHashCode() => Math.Round(Inches, 9).GetHashCode();

    public int CompareTo(Length other) => Inches.CompareTo(other.Inches);

    /// <summary>
    /// Parse <c>"&lt;number&gt;&lt;unit&gt;"</c>, unit one of <c>in</c>, <c>diu</c>,
    /// <c>pt</c>, <c>mm</c>. Whitespace between number and unit is allowed; a missing
    /// unit is an error, never a default.
    /// </summary>
    public static Length Parse(string text)
    {
        if (TryParse(text, out Length value, out string? error))
        {
            return value;
        }

        throw new FormatException(error);
    }

    public static bool TryParse(string? text, out Length value, out string? error)
    {
        value = Zero;
        error = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = "a length is required, written with its unit, e.g. \"0.885in\" or \"85diu\"";
            return false;
        }

        string s = text.Trim();
        int split = s.Length;
        while (split > 0 && char.IsLetter(s[split - 1]))
        {
            split--;
        }

        string number = s[..split].Trim();
        string unit = s[split..].ToLowerInvariant();

        if (unit.Length == 0)
        {
            error =
                $"\"{text}\" has no unit. Write it as \"{s}in\", \"{s}diu\", \"{s}pt\" or \"{s}mm\" -- " +
                "a bare number is refused because 8 pt and 8 DIU differ by a third.";
            return false;
        }

        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ||
            double.IsNaN(n) || double.IsInfinity(n))
        {
            error = $"\"{text}\" is not a number followed by a unit";
            return false;
        }

        switch (unit)
        {
            case "in":
                value = FromInches(n);
                return true;
            case "diu":
                value = FromDiu(n);
                return true;
            case "pt":
                value = FromPoints(n);
                return true;
            case "mm":
                value = FromMillimetres(n);
                return true;
            default:
                error = $"\"{text}\": unknown unit \"{unit}\" (use in, diu, pt or mm)";
                return false;
        }
    }

    /// <summary>The value and unit as written, e.g. <c>85diu</c>.</summary>
    public override string ToString() =>
        Value.ToString("0.####", CultureInfo.InvariantCulture) + Unit switch
        {
            LengthUnit.In => "in",
            LengthUnit.Diu => "diu",
            LengthUnit.Pt => "pt",
            LengthUnit.Mm => "mm",
            _ => "?",
        };
}

internal sealed class LengthJsonConverter : JsonConverter<Length>
{
    public override Length Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException(
                "a length must be a string with a unit, e.g. \"85diu\" -- a bare JSON number is refused " +
                "because 8 pt and 8 DIU differ by a third");
        }

        string? text = reader.GetString();
        return Length.TryParse(text, out Length value, out string? error)
            ? value
            : throw new JsonException(error);
    }

    public override void Write(Utf8JsonWriter writer, Length value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
