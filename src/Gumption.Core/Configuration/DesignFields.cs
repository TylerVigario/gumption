using System.Text.RegularExpressions;

namespace Gumption.Configuration;

/// <summary>
/// What a site's designs read from a station (D14): the product fields its list has to
/// supply, and the station values they name. Stations offers these, so a station
/// is set up for the designs it prints, whatever they are.
/// </summary>
public static partial class DesignFields
{
        /// <summary>
    /// The product field whose value chooses a design, through a station's <c>templateCodes</c>.
    /// Stations sets its column beside the design each of its values gets.
    /// </summary>
    public const string TemplateField = "template";

    /// <summary>
    /// The product fields a station maps to its list's columns: the item number, name and
    /// price every station shows; each field the designs name; and any the station maps
    /// already. Never <see cref="TemplateField"/>, which chooses a design rather than printing.
    /// </summary>
    /// <remarks>
    /// A design's <c>{bestBy}</c> reads <c>shelfLifeDays</c>, <c>{netQuantity}</c> and
    /// <c>{fixedWeightGrams}</c> read <c>fixedWeight</c>, a <c>{netQuantity}</c> naming a
    /// word for a count reads <c>count</c> too, and <c>{weight}</c> reads
    /// <c>uom</c> and what its formats name. A <c>{totalPrice}</c> or a
    /// <c>{barcodePrice}</c> reads <c>weighed</c> and <c>pricePer</c>, and a
    /// <c>{packageWeight}</c> reads <c>weighed</c>. <c>{ingredients}</c> reads whether a
    /// product needs none, <c>noIngredientList</c>. <c>{packDate}</c>, <c>{ask:…}</c>, <c>{labelNumber}</c>, <c>{station.…}</c> and a
    /// facts column named directly, <c>{facts.…}</c>, are not the list's.
    /// </remarks>
    public static IReadOnlyList<string> ProductFields(LabelConfig config, StationProfile station)
    {
        var fields = new List<string> { "itemNumber", "name", "price" };

        foreach (string name in Names(config))
        {
            if (name.StartsWith("station.", StringComparison.OrdinalIgnoreCase) || name.StartsWith("facts.", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            switch (name.ToLowerInvariant())
            {
                case "packdate" or "barcodedigits" or "gs1text" or "labelnumber" or "labelcount" or Fields.CounterQuestions.Field:
                    break;
                case "bestby":
                    fields.Add("shelfLifeDays");
                    break;
                case "netquantity" or "fixedweightgrams":
                    fields.Add("fixedWeight");
                    break;
                case "weight":
                    fields.Add("uom");
                    break;
                case "totalprice" or "barcodeprice":
                    fields.Add(Fields.WeighedPackage.Field);
                    fields.Add(Fields.WeighedPackage.PricePerField);
                    break;
                case "packageweight":
                    fields.Add(Fields.WeighedPackage.Field);
                    break;
                case Fields.AllergenStatement.IngredientsField:
                    fields.Add(name);
                    fields.Add(Fields.IngredientList.NotNeededField);
                    break;
                default:
                    fields.Add(name);
                    break;
            }
        }

        // A count is the list's when a design prints one; it is never a design's field by name.
        if (Fields.NetQuantity.AnyDesignPrintsCounts(config))
        {
            fields.Add(Fields.NetQuantity.CountField);
        }

        // So is a product's own package's front, which sets how tall its net quantity is (D79).
        if (config.Templates.Any(Fields.LetterMinimum.ReadsFront))
        {
            fields.Add(PackageFront.Field);
        }

        fields.AddRange(station.Products.Columns.Keys);
        return [.. fields.Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !f.Equals(TemplateField, StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>The station values the designs name as <c>{station.&lt;key&gt;}</c>, and any the station has already.</summary>
    public static IReadOnlyList<string> StationValues(LabelConfig config, StationProfile station) =>
    [
        .. Names(config)
            .Where(n => n.StartsWith("station.", StringComparison.OrdinalIgnoreCase))
            .Select(n => n["station.".Length..])
            .Concat(station.Values.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>Every name in a placeholder of every design, in the order the designs give them.</summary>
    private static IEnumerable<string> Names(LabelConfig config)
    {
        foreach (TemplateSpec template in config.Templates)
        {
            foreach (ZoneSpec zone in template.Zones)
            {
                foreach (string name in In(zone.Text).Concat(In(zone.When)))
                {
                    yield return name;
                }

                if (zone.MinLetterHeightField is { Length: > 0 } field)
                {
                    yield return field;
                }
            }

            foreach (string format in template.WeightFormats.Values)
            {
                foreach (string name in In(format))
                {
                    yield return name;
                }
            }
        }
    }

    private static IEnumerable<string> In(string? text) =>
        text is null ? [] : Placeholder().Matches(text).Select(m => m.Groups[1].Value.Trim());

    [GeneratedRegex(@"\{([^{}:]+)(?::[^{}]*)?\}")]
    private static partial Regex Placeholder();
}
