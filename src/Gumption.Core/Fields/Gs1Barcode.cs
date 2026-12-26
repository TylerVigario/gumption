using System.Text;
using Gumption.Configuration;

namespace Gumption.Fields;

/// <summary>One field of a GS1 barcode: what it is, and its characters as the barcode holds them.</summary>
public sealed record Gs1Element(Gs1Identifier Identifier, string Value)
{
    /// <summary>As GS1 writes one for a person: <c>(10)ABC123</c>. The parentheses are not in the barcode.</summary>
    public override string ToString() => $"({Identifier.Code}){Value}";
}

/// <summary>
/// What a GS1-128 or a GS1 DataMatrix holds (D35): <c>(01){gtin}(15){bestBy:yyMMdd}(10){ask:Lot code}</c>
/// is an item number, its best-by date and its lot, each after the number GS1 gives its kind.
/// </summary>
/// <remarks>
/// The numbers in parentheses are read from the design alone, so a lot of "A(10)B" is a lot
/// and not another field. A field on a line of its own is left out for a product with nothing
/// to put in it, as a line of text is; the item number never is, since the rest is about it.
/// </remarks>
public static class Gs1Barcode
{
    /// <summary>The barcodes' fields, to print as text beside them: <c>{gs1Text}</c>, or some of them: <c>{gs1Text:01 15}</c>.</summary>
    public const string Field = "gs1Text";

    /// <summary>Marks the end of a field whose length a scanner cannot know, where another follows.</summary>
    public const char Separator = '\u001D';

    // Stops a line breaking where it stands, and prints nothing.
    private const char WordJoiner = '\u2060';

    public static bool Is(ZoneSpec zone) => zone is { Type: ZoneType.Barcode, Symbology: BarcodeSymbology.Gs1Code128 or BarcodeSymbology.Gs1DataMatrix };

    /// <summary>Why <paramref name="text"/> is not a GS1 barcode's data whatever the product, or null.</summary>
    public static string? Problem(string? text)
    {
        IReadOnlyList<Piece> pieces = Pieces(text);
        if (pieces.Count == 0 || pieces.Any(p => p.Code.Length == 0))
        {
            return "a GS1 barcode's data starts with the number GS1 gives its kind, in parentheses, such as (01){gtin} for an item number of 14 digits, " +
                "then others if it has them: (13){packDate:yyMMdd} the day it was packed, (15){bestBy:yyMMdd} its best-by date, (10){ask:Lot code} its lot";
        }

        if (pieces.FirstOrDefault(p => Gs1Identifier.Find(p.Code) is null) is { } unknown)
        {
            return $"({unknown.Code}) is not one of GS1's application identifiers";
        }

        if (pieces.FirstOrDefault(p => p.Text.Length == 0) is { } empty)
        {
            return $"{Gs1Identifier.Find(empty.Code)} has nothing after it";
        }

        return pieces.GroupBy(p => p.Code).FirstOrDefault(g => g.Count() > 1) is { } twice
            ? $"{Gs1Identifier.Find(twice.Key)} is there more than once"
            : null;
    }

    /// <summary>Why <paramref name="format"/> names no fields a barcode could have, or null.</summary>
    public static string? FormatProblem(string? format) => Chosen(format).FirstOrDefault(code => Gs1Identifier.Find(code) is null) is { } unknown
        ? $"{{{Field}:{format}}}: {unknown} is not one of GS1's application identifiers; write {{{Field}}} for every field, or the ones to print, such as {{{Field}:01 15}}"
        : null;

    /// <summary>The identifiers <paramref name="zone"/>'s data names.</summary>
    public static IReadOnlyList<string> Codes(ZoneSpec zone) => [.. Pieces(zone.Text).Select(p => p.Code)];

    /// <summary>Whether <paramref name="text"/> prints the field <paramref name="code"/> of a barcode as text.</summary>
    public static bool Prints(string? text, string code) =>
        FieldFormatter.Placeholders(text ?? string.Empty).Any(p => p.Name.Equals(Field, StringComparison.OrdinalIgnoreCase)
            && (Chosen(p.Format) is { Length: 0 } || Chosen(p.Format).Contains(code)));

    /// <summary>What a barcode holds for a product, in the design's order.</summary>
    /// <exception cref="FieldFormatException">A field cannot hold what it is given, or has nothing and may not be left out.</exception>
    public static IReadOnlyList<Gs1Element> Elements(ZoneSpec zone, FieldContext context)
    {
        if (Problem(zone.Text) is { } problem)
        {
            throw new FieldFormatException(problem);
        }

        FieldContext within = context with { AsLabelText = false, WritingGs1 = true };
        var elements = new List<Gs1Element>();
        foreach (Piece piece in Pieces(zone.Text))
        {
            Gs1Identifier identifier = Gs1Identifier.Find(piece.Code)!;
            string value = FieldFormatter.Expand(piece.Text, within);
            if (value.Length > 0)
            {
                elements.Add(new Gs1Element(identifier, StoodIn(piece.Text, context) ? identifier.StandIn(value) : identifier.Write(value)));
            }
            else if (!piece.Alone || piece.Code is "00" or "01" or "02")
            {
                throw new FieldFormatException(piece.Code is "00" or "01" or "02"
                    ? $"{identifier}: this product has nothing for {piece.Text}"
                    : $"{identifier}: this product has nothing for {piece.Text}. Put it on a line of its own in the design to leave it out for such a product");
            }
        }

        return elements;
    }

    /// <summary>The fields as a barcode holds them, with <see cref="Separator"/> after each that needs one.</summary>
    public static string Message(IReadOnlyList<Gs1Element> elements)
    {
        var message = new StringBuilder();
        for (int i = 0; i < elements.Count; i++)
        {
            message.Append(elements[i].Identifier.Code).Append(elements[i].Value);
            if (i < elements.Count - 1 && !elements[i].Identifier.Predefined)
            {
                message.Append(Separator);
            }
        }

        return message.ToString();
    }

    /// <summary>
    /// The fields of the label's GS1 barcodes, each once, in their order; empty under a barcode
    /// that is refused, which says why itself. As words on the label no field breaks across
    /// lines: GS1 General Specifications 26.0, 4.14.
    /// </summary>
    internal static string Text(string? format, FieldContext context)
    {
        if (context.WritingGs1)
        {
            throw new FieldFormatException($"a GS1 barcode cannot hold {{{Field}}}: it is what the barcode says");
        }

        if (FormatProblem(format) is { } problem)
        {
            throw new FieldFormatException(problem);
        }

        ZoneSpec[] zones = [.. context.Template.Zones.Where(Is)];
        string[] chosen = Chosen(format);
        if (zones.Length == 0 || chosen.FirstOrDefault(code => !zones.Any(z => Codes(z).Contains(code))) is not null)
        {
            throw new FieldFormatException(zones.Length == 0
                ? $"{{{Field}}} is what a GS1 barcode says, and this design has none"
                : $"{{{Field}:{format}}}: no GS1 barcode of this design has ({chosen.First(code => !zones.Any(z => Codes(z).Contains(code)))})");
        }

        try
        {
            FieldContext within = context with { AsLabelText = false, WritingGs1 = true };
            IEnumerable<Gs1Element> elements = zones
                .Where(z => FieldFormatter.IsTruthy(z.When, within) && (context.Answers is not null || !CounterQuestions.In(z.Text).Any()))
                .SelectMany(z => Elements(z, context))
                .Where(e => chosen.Length == 0 || chosen.Contains(e.Identifier.Code))
                .DistinctBy(e => e.ToString());
            return context.AsLabelText ? string.Join(' ', elements.Select(Printed)) : string.Concat(elements);
        }
        catch (FieldFormatException) when (context.AsLabelText)
        {
            return string.Empty;
        }
    }

    private static string Printed(Gs1Element element) =>
        $"({element.Identifier.Code}){NetQuantity.NoBreakSpace}" +
        string.Concat(element.Value.Select(c => char.IsAsciiLetterOrDigit(c) ? c.ToString() : $"{WordJoiner}{c}{WordJoiner}"));

    /// <summary>
    /// Whether a question in <paramref name="text"/> stands in for its own answer, as on the
    /// Design screen (<see cref="CounterQuestions.StandIns"/>): "Lot code" has a space, and is no lot.
    /// </summary>
    private static bool StoodIn(string text, FieldContext context) =>
        context.Answers is { } answers && CounterQuestions.In(text).Any(q => q.Label.Equals(answers.GetValueOrDefault(q.Label), StringComparison.OrdinalIgnoreCase));

    private static string[] Chosen(string? format) =>
        (format ?? string.Empty).Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// The design's data in its fields, line by line. What is between braces is a placeholder,
    /// so a question may have parentheses of its own. Text before a line's first field has no code.
    /// </summary>
    private static IReadOnlyList<Piece> Pieces(string? text)
    {
        var pieces = new List<Piece>();
        foreach (string line in (text ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var starts = new List<(int At, int Length)>();
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '{' && line.IndexOf('}', i) is > 0 and int close)
                {
                    i = close;
                }
                else if (line[i] == '(' && line.IndexOf(')', i) is var end && end - i is >= 3 and <= 5 && line[(i + 1)..end].All(char.IsAsciiDigit))
                {
                    starts.Add((i, end - i + 1));
                    i = end;
                }
            }

            if (starts.Count == 0 || starts[0].At > 0)
            {
                pieces.Add(new Piece(string.Empty, line, false));
            }

            for (int s = 0; s < starts.Count; s++)
            {
                (int at, int length) = starts[s];
                int next = s + 1 < starts.Count ? starts[s + 1].At : line.Length;
                pieces.Add(new Piece(line.Substring(at + 1, length - 2), line[(at + length)..next].Trim(), starts.Count == 1));
            }
        }

        return pieces;
    }

    /// <summary>A field as the design writes it: its identifier, what goes in it, and whether it has a line of its own.</summary>
    private sealed record Piece(string Code, string Text, bool Alone);
}
