using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Fields;

/// <summary>
/// Whether a label may print what a facts table says of a product, at a station that asks for
/// facts somebody has approved (<see cref="FactsSpec.ApprovalColumn"/>, D80). Facts nobody has
/// looked at and facts somebody turned down stop it alike.
/// </summary>
/// <remarks>
/// It is the label that is refused, not the product: a shelf tag that prints only what the
/// register gives says nothing that was to be approved.
/// </remarks>
public static class FactsApproval
{
    private const string Fact = "facts.";

    /// <summary>
    /// What refuses the label, or null: the product's facts are not approved, and the label
    /// prints something the station takes from them, or that turns on them. A fact that is
    /// blank counts, since that there is nothing to say is as much for approving.
    /// </summary>
    public static string? Refusal(FieldContext context)
    {
        if (context.Product.FactsNotApproved is not { } why)
        {
            return null;
        }

        HashSet<string> given = GivenByFacts(context.Station.Products);
        return context.Template.Zones.Any(zone => Prints(zone, context, given)) ? why : null;
    }

    /// <summary>Why these facts are not approved, or null where they are, or where the station does not ask.</summary>
    internal static string? NotApproved(FactsSpec? spec, FactsMatch? facts)
    {
        if (spec?.ApprovalColumn is not { } column)
        {
            return null;
        }

        if (facts?.Product is not { } product)
        {
            return $"it has no facts to approve{(facts?.Notes is [.., var gap] ? $" ({gap})" : string.Empty)}";
        }

        if (!facts.Columns.TryGetValue(column, out string? said))
        {
            return $"its facts are not approved: they have no column \"{column}\" ({product})";
        }

        said = said.Trim();
        if (said.Equals(spec.ApprovedValue.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string note = spec.ApprovalNoteColumn is { } notes && facts.Columns.TryGetValue(notes, out string? text) ? text.Trim() : string.Empty;
        string verdict = said.Length == 0 ? "is blank" : said.Contains(TextEncodings.Unreadable) ? "cannot be read" : $"is \"{said}\"";
        return $"its facts are not approved: {column} {verdict} ({product}{(note.Length > 0 ? $": {note}" : string.Empty)})";
    }

    /// <summary>
    /// The fields the station takes from the facts, whatever another column or the item values
    /// may give in their place: each mapped to a facts column, and each a rule works out from
    /// one or gives only where one says so.
    /// </summary>
    private static HashSet<string> GivenByFacts(ProductSourceSpec spec)
    {
        var given = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string field, string chain) in spec.Columns)
        {
            if (chain.Split('|', StringSplitOptions.TrimEntries).Any(column => IsFact(column, given)))
            {
                given.Add(field);
            }
        }

        foreach (ItemRule rule in spec.Rules.Where(r => r.Where.Keys.Append(r.From).Any(field => IsFact(field, given))))
        {
            given.UnionWith(ItemRuleSet.Writes(rule));
        }

        return given;
    }

    private static bool IsFact(string field, HashSet<string> given) =>
        field.StartsWith(Fact, StringComparison.OrdinalIgnoreCase) || given.Contains(field);

    private static bool Prints(ZoneSpec zone, FieldContext context, HashSet<string> given)
    {
        if (DesignFields.ReadIn(zone.When).Any(field => IsFact(field, given)))
        {
            return true; // whether it prints is itself for the facts to say
        }

        if (!DesignFields.ReadBy(zone, context.Template, context.Product).Any(field => IsFact(field, given)))
        {
            return false;
        }

        try
        {
            return FieldFormatter.IsTruthy(zone.When, context);
        }
        catch (FieldFormatException)
        {
            return true; // the label is refused for its condition as well
        }
    }
}
