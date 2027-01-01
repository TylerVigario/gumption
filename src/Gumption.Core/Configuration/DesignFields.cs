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
    /// product needs none, <c>noIngredientList</c>, and a design that prints a statement offers
    /// <c>approval</c>, which asks nothing until it is mapped. <c>{packDate}</c>, <c>{ask:…}</c>, <c>{labelNumber}</c>, <c>{station.…}</c> and a
    /// facts column named directly, <c>{facts.…}</c>, are not the list's. Nor, at a station that
    /// reads Larder's file, is anything whose words are Larder's (D84).
    /// </remarks>
    public static IReadOnlyList<string> ProductFields(LabelConfig config, StationProfile station)
    {
        var fields = new List<string> { "itemNumber", "name", "price" };

        foreach (string name in Names(config))
        {
            if (name.StartsWith("station.", StringComparison.OrdinalIgnoreCase) || IsFact(name))
            {
                continue;
            }

            fields.AddRange(Reads(name));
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

        // And the sizes its Nutrition Facts panel's layout rests on (D85).
        if (config.Templates.Any(Nutrition.PanelPackage.IsRead))
        {
            fields.AddRange([PackageSurface.Field, PanelSpace.Field]);
        }

        bool larder = station.Products.Facts is { IsLarder: true };

        // Whether somebody approved a row is asked where a design prints what it says (D81); why not, once it is.
        if (!larder && (fields.Any(Data.ProductApprovals.Statements.Contains) || Names(config).Any(IsFact) || config.Templates.SelectMany(t => t.Zones).Any(z => z.Panel is { Length: > 0 })))
        {
            fields.Add(Data.ProductApprovals.Field);
            if (Data.ProductApprovals.AreAsked(station.Products))
            {
                fields.Add(Data.ProductApprovals.NoteField);
            }
        }

        if (larder)
        {
            string[] panels = [.. config.Templates.SelectMany(t => t.Zones).Where(z => z.Type == ZoneType.NutritionFacts).Select(z => z.Panel ?? string.Empty)];
            fields.RemoveAll(f => Fields.LarderLabel.Gives.Concat(panels).Contains(f, StringComparer.OrdinalIgnoreCase));
        }

        fields.AddRange(station.Products.Columns.Keys);
        return [.. fields.Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !f.Equals(TemplateField, StringComparison.OrdinalIgnoreCase))];
    }

    private static bool IsFact(string name) => name.StartsWith("facts.", StringComparison.OrdinalIgnoreCase);

    /// <summary>The product fields a placeholder of this name reads.</summary>
    private static string[] Reads(string name) => name.ToLowerInvariant() switch
    {
        "packdate" or "barcodedigits" or "gs1text" or "labelnumber" or "labelcount" or Fields.CounterQuestions.Field
            or Fields.StatementPlace.One or Fields.StatementPlace.Rest or Fields.LarderLabel.ClaimsField => [],
        "bestby" => ["shelfLifeDays"],
        "netquantity" or "fixedweightgrams" => ["fixedWeight"],
        "weight" => ["uom"],
        "totalprice" or "barcodeprice" => [Fields.WeighedPackage.Field, Fields.WeighedPackage.PricePerField],
        "packageweight" => [Fields.WeighedPackage.Field],
        Fields.AllergenStatement.IngredientsField => [name, Fields.IngredientList.NotNeededField],
        _ => [name],
    };

    /// <summary>The product fields an element of a design prints for a product, whether or not the product has them.</summary>
    internal static IEnumerable<string> ReadBy(ZoneSpec zone, TemplateSpec template, Data.Product product)
    {
        IEnumerable<string> read = ReadIn(Fields.NetQuantity.WithWeightFormat(zone.Text ?? string.Empty, template, product));
        return zone.Panel is { Length: > 0 } panel ? read.Append(panel) : read;
    }

    /// <summary>The product fields a text reads; a net quantity's count as well as its weight.</summary>
    internal static IEnumerable<string> ReadIn(string? text) =>
        In(text).SelectMany(name => name.Equals(Fields.NetQuantity.Field, StringComparison.OrdinalIgnoreCase) ? [.. Reads(name), Fields.NetQuantity.CountField] : Reads(name));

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
