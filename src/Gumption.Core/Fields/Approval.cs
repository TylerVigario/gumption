using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Fields;

/// <summary>
/// Whether a label may print what it says of a product, at a station that asks for somebody's
/// approval (D80, D81). What nobody has looked at and what somebody turned down stop it alike.
/// </summary>
/// <remarks>
/// It is the label that is refused, not the product: a shelf tag that prints only what the
/// register gives says nothing that was to be approved.
/// </remarks>
public static class Approval
{
    /// <summary>
    /// What refuses the label, or null: it prints a statement, or something the station takes
    /// from its facts table, from a row nobody has approved, or an element of it turns on one.
    /// One that is blank counts, since that there is nothing to say is as much for approving.
    /// </summary>
    public static string? Refusal(FieldContext context)
    {
        if (context.Product.Approvals is not { } approvals)
        {
            return null;
        }

        string[] why = [.. context.Template.Zones.SelectMany(zone => Of(zone, context, approvals)).Distinct(StringComparer.Ordinal)];
        return why.Length == 0 ? null : string.Join("; ", why);
    }

    private static string[] Of(ZoneSpec zone, FieldContext context, ProductApprovals approvals)
    {
        // Whether it prints is itself for somebody to have approved.
        string[] condition = [.. DesignFields.ReadIn(zone.When).Select(field => approvals.Why(field)).OfType<string>()];
        if (condition.Length > 0)
        {
            return condition;
        }

        string[] printed = [.. DesignFields.ReadBy(zone, context.Template, context.Product)
            .Select(field => approvals.Why(field, statement: field.Equals(zone.Panel, StringComparison.OrdinalIgnoreCase))).OfType<string>()];
        try
        {
            return printed.Length == 0 || FieldFormatter.IsTruthy(zone.When, context) ? printed : [];
        }
        catch (FieldFormatException)
        {
            return printed; // the label is refused for its condition as well
        }
    }
}
