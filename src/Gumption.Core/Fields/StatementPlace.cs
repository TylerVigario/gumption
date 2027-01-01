using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;

namespace Gumption.Fields;

/// <summary>
/// Where a design prints each statement Larder's file has for a label (D84), and whether that is
/// where and how the law has it. Every statement has one place, so none prints twice, and one
/// with no place refuses the label: nothing a label has to say is left off without a word.
/// </summary>
/// <param name="Field">The field that prints it.</param>
/// <param name="Kind">With <c>{statement:…}</c>, which one; null with any other.</param>
public sealed record StatementPlace(string Field, string? Kind)
{
    /// <summary><c>{statements}</c>: every statement the design gives no other place.</summary>
    public const string Rest = "statements";

    /// <summary><c>{statement:storage}</c>: one statement, by its kind.</summary>
    public const string One = "statement";

    private const double Slack = 0.001;

    /// <summary>The field that prints a statement in a design, whether or not the design has it.</summary>
    public static StatementPlace Of(LarderStatement statement, TemplateSpec template) => statement.Kind switch
    {
        LarderStatement.Ingredients => new(AllergenStatement.IngredientsField, null),
        LarderStatement.Contains or LarderStatement.Advisory => new(AllergenStatement.Field, null),
        _ when Names(template, One, statement.Kind) => new(One, statement.Kind),
        _ when statement.Statement.Boxed && Names(template, Prop65Warning.Field, null) => new(Prop65Warning.Field, null),
        _ => new(Rest, null),
    };

    /// <summary>What is wrong with a <c>{statement:…}</c> in a design; null for nothing.</summary>
    public static string? Problem(string? format) => format?.Trim().ToLowerInvariant() switch
    {
        null or "" => "{statement} does not say which: name its kind, such as {statement:storage}, or use {statements} for every one without a place",
        LarderStatement.Ingredients => "use {ingredients}",
        LarderStatement.Contains or LarderStatement.Advisory => "use {allergens}, which has both the \"Contains\" statement and the advisory one",
        _ => null,
    };

    public bool IsGivenBy(string name, string? format) =>
        Plain(name).Equals(Field, StringComparison.OrdinalIgnoreCase) && (Kind is null || Kind.Equals(format?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>A field's name without the <c>facts.</c> that says which table it is read from.</summary>
    internal static string Plain(string name) => name.StartsWith("facts.", StringComparison.OrdinalIgnoreCase) ? name["facts.".Length..] : name;

    /// <summary>Whether a text has a field whose words may come from Larder with some of them bold.</summary>
    public static bool MayBeBold(string? text) =>
        FieldFormatter.Placeholders(text ?? string.Empty).Any(p => Plain(p.Name) is var name && (name.Equals(One, StringComparison.OrdinalIgnoreCase) || LarderLabel.Gives.Contains(name, StringComparer.OrdinalIgnoreCase)));

    private static bool Names(TemplateSpec template, string field, string? kind) =>
        template.Zones.Any(z => Prints(z, new(field, kind)));

    private static bool Prints(ZoneSpec zone, StatementPlace place) =>
        zone.Type == ZoneType.Text && FieldFormatter.Placeholders(zone.Text ?? string.Empty).Any(p => place.IsGivenBy(p.Name, p.Format));

    /// <summary>What refuses a label for a statement it would leave out, or print where it may not.</summary>
    public static IEnumerable<string> Refusals(TemplateSpec template, Product product, IReadOnlyList<ZoneOutcome> zones)
    {
        foreach (LarderStatement statement in product.OfLarder?.Statements ?? [])
        {
            StatementPlace place = Of(statement, template);
            ZoneSpec[] printing = [.. template.Zones.Where(z => Prints(z, place))];
            if (printing.Length == 0)
            {
                string field = place.Field == Rest && statement.Statement.Boxed ? Prop65Warning.Field : place.Field;
                yield return $"this design has no {{{field}}}, so the label would leave out \"{statement.Statement.Words}\"";
            }
            else if (printing.All(z => zones.Any(o => o.ZoneId == z.Id && o.Status == ZoneStatus.Hidden)))
            {
                yield return $"{printing[0].Id}: its condition leaves it off, so the label would leave out \"{statement.Statement.Words}\"";
            }

            if (statement.Statement.Boxed && printing.FirstOrDefault(z => !IsAlone(z, template, product)) is { } shared)
            {
                string own = place.Field == Rest ? Prop65Warning.Field : $"{One}:{statement.Kind}";
                yield return $"{shared.Id}: a statement that must be in a box by itself shares this element, so give it one of its own, with {{{own}}} (\"{statement.Statement.Words}\")";
            }
        }
    }

    /// <summary>What is worth a look in how a label prints Larder's statements: what Gumption cannot be sure of, such as which side of the package a label goes on.</summary>
    public static IEnumerable<string> Findings(TemplateSpec template, LabelRender render, FieldContext context)
    {
        if (context.Product.OfLarder is not { Statements: { Count: > 0 } statements, Recipe: { } recipe })
        {
            yield break;
        }

        foreach (string rules in recipe.Statements.Unanswered)
        {
            yield return $"nobody has said in Larder whether {rules} asks for a statement on this label";
        }

        ZoneSpec[] drawn = [.. template.Zones.Where(z => render.Zones.Any(o => o.ZoneId == z.Id && o.Status == ZoneStatus.Drawn))];
        foreach (LarderStatement statement in statements)
        {
            StatementPlace place = Of(statement, template);
            foreach (ZoneSpec zone in drawn.Where(z => Prints(z, place)))
            {
                // A Proposition 65 warning's box is asked about with the rest of its form (D37).
                if (statement.Statement.Boxed && !Prop65Warning.IsWarning(statement.Statement.Words) && !Prop65Warning.IsBoxed(zone, template, render))
                {
                    yield return $"{zone.Id}: this statement is to be in a box with nothing else in it: draw a box element, with an outline, around this one";
                }

                if (Misplaced(statement.Statement.Place, zone, drawn, context) is { } misplaced)
                {
                    yield return $"{zone.Id}: {misplaced}";
                }
            }
        }
    }

    private static string? Misplaced(string? place, ZoneSpec zone, ZoneSpec[] drawn, FieldContext context) => place switch
    {
        null => null,
        LarderPrinted.BesideIngredients =>
            drawn.Any(z => AllergenStatement.Prints(z, AllergenStatement.IngredientsField, context.Product))
            && !drawn.Any(z => AllergenStatement.Prints(z, AllergenStatement.IngredientsField, context.Product) && AreBeside(z, zone, drawn))
                ? "this statement is to come right after the ingredients or beside them, with nothing between"
                : null,
        LarderPrinted.Front => IsOnFront(context) ? null : $"this statement is to be on the front of the package{NotKnown}",
        LarderPrinted.FrontOrBesideCompany => IsOnFront(context) || drawn.Any(z => FieldFormatter.StationValues(z.Text ?? string.Empty).Any() && AreBeside(z, zone, drawn))
            ? null
            : $"this statement is to be on the front of the package, or right beside the company's name and address{NotKnown}",
        _ => $"Larder says this statement is to be \"{place}\", which this version of Gumption does not know: check where it prints",
    };

    private const string NotKnown = ", and this design prints no net quantity, as the front of a package does (21 CFR 101.7(e)), so check where the label goes";

    /// <summary>Whether the label goes on the front of the package: one that prints the net quantity does, or that would be in the wrong place.</summary>
    private static bool IsOnFront(FieldContext context) => NetQuantity.DesignPrintsNetQuantity(context);

    /// <summary>Whether two elements are one, or next to each other with no other words or pictures between. An empty box or a line is neither.</summary>
    internal static bool AreBeside(ZoneSpec a, ZoneSpec b, IEnumerable<ZoneSpec> drawn)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        (double L, double T, double R, double B) one = Edges(a), two = Edges(b);
        double left = Math.Max(one.L, two.L), right = Math.Min(one.R, two.R), top = Math.Max(one.T, two.T), bottom = Math.Min(one.B, two.B);
        if (right - left <= Slack && bottom - top <= Slack)
        {
            return false; // Corner to corner.
        }

        // What is shared one way, and the gap the other; where they overlap there is no gap.
        (double L, double T, double R, double B) between = right - left > Slack ? (left, bottom, right, top) : (right, top, left, bottom);
        return !drawn.Any(z => !ReferenceEquals(z, a) && !ReferenceEquals(z, b) && z.Type != ZoneType.Box && Edges(z) is var other
            && other.L < between.R - Slack && other.R > between.L + Slack && other.T < between.B - Slack && other.B > between.T + Slack);
    }

    private static (double L, double T, double R, double B) Edges(ZoneSpec zone) =>
        (zone.X.Inches, zone.Y.Inches, zone.X.Inches + zone.Width.Inches, zone.Y.Inches + zone.Height.Inches);

    /// <summary>Whether an element prints one statement and nothing more, its own words or another field's.</summary>
    private static bool IsAlone(ZoneSpec zone, TemplateSpec template, Product product)
    {
        string text = BoldRuns.Plain(zone.Text ?? string.Empty).Trim();
        (string Name, string? Format)[] fields = [.. FieldFormatter.Placeholders(text)];
        return fields.Length == 1 && text.StartsWith('{') && text.EndsWith('}') && product.OfLarder!.In(fields[0].Name, fields[0].Format, template).Count <= 1;
    }
}
