using System.Globalization;
using System.Text;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;

namespace Gumption.Rendering;

public enum PreflightStatus
{
    /// <summary>Prints, and nothing in its data is flagged.</summary>
    Ok,

    /// <summary>Prints, but something in its data needs a look -- a missing statement, an inherited mapping.</summary>
    Review,

    /// <summary>Will not print with this template.</summary>
    Blocked,
}

public sealed record PreflightRow(
    Product Product,
    TemplateSpec Template,
    PreflightStatus Status,
    IReadOnlyList<string> Findings)
{
    /// <summary>What stops the label, which come first among the findings. None for one that prints.</summary>
    public IReadOnlyList<string> Stops { get; init; } = [];

    /// <summary>The room each text element and panel that prints would need for this product (D67).</summary>
    public IReadOnlyList<ElementNeed> Needs { get; init; } = [];
}

/// <summary>One reason that labels need a look or cannot print, and each product it is said of, in the list's order.</summary>
/// <param name="Brief">What is wrong, as every one of its products has it.</param>
/// <param name="Products">Each product once, with the finding in full, which may have figures of the product's own.</param>
public sealed record PreflightReason(
    PreflightStatus Status,
    string Brief,
    IReadOnlyList<(Product Product, string Finding)> Products);

/// <summary>
/// Every product against its template, before anyone is at the counter.
/// </summary>
/// <remarks>
/// A label that will refuse should be found at import, not first at the counter -- and
/// a new design or label size is judged by running every product against it. This is
/// that report. It uses the same renderer as printing, in fit-only mode, so the two
/// cannot disagree.
/// </remarks>
public static class Preflight
{
    /// <summary>Fields whose absence is worth flagging even when the label still fits.</summary>
    public static readonly IReadOnlyList<string> ExpectedFields = ["name", "price", "ingredients", "allergens"];

    /// <summary>The finding for a product with neither a weight nor a count to declare.</summary>
    public const string NoNetQuantity =
        "no net weight or count, so no net quantity statement prints; the principal display panel must declare one (21 CFR 101.7(a))";

    /// <summary>The finding for a product with a weight or a count on a design that prints none of it.</summary>
    public const string DesignPrintsNoNetQuantity =
        "this design prints no net quantity for a product with a weight or a count; the principal display panel must declare one (21 CFR 101.7(a))";

    /// <summary>
    /// The finding for a regulated element that nothing gives the minimum letter height it
    /// may need: a net quantity whose package's front nobody has given (D79), or an element
    /// whose minimum comes from a product field this product leaves empty. Its letters were
    /// held only to the general 1/16" floor, which is a net quantity's only on a principal
    /// display panel of 5 square inches or less (21 CFR 101.7(i)). Null when something gives
    /// the minimum, or the element did not print.
    /// </summary>
    public static string? UnsetMinimum(ZoneSpec zone, Product product, LabelRender render)
    {
        if (!zone.Regulated
            || render.Zones.FirstOrDefault(z => z.ZoneId == zone.Id) is not { Status: ZoneStatus.Drawn }
            || LetterMinimum.For(zone, render.Template, product, out _) is not { IsSaid: false })
        {
            return null;
        }

        if (NetQuantity.PrintsNetQuantity(zone, render.Template, product))
        {
            return $"{zone.Id}: the size of the package's front is not given, so the letters of the net quantity are held only to the 1/16\" floor, " +
                   "which is enough only on a front of 5 sq in or less (21 CFR 101.7(i)); " +
                   $"{(product.Larder is null ? "give" : "give it in Larder, or give")} the design its package's front, or the product its {PackageFront.Field}, such as \"6in x 9in\"";
        }

        return zone.MinLetterHeightField is { Length: > 0 } field
            ? $"{zone.Id}: no minimum letter height for this product ({field} is empty), so its letters are held only to the 1/16\" floor; " +
              $"give the product its {field}, or the element a minLetterHeight"
            : null;
    }

    /// <summary>
    /// The finding for a regulated element that names a value of the station, such as
    /// <c>{station.packedBy}</c>, and did not print because the station leaves that value
    /// empty. An empty line hides itself, so without this a label would print without the
    /// statement and nothing would say so. Null when the element printed, or every station
    /// value it names is set.
    /// </summary>
    public static string? EmptyStationValue(ZoneSpec zone, StationProfile station, LabelRender render)
    {
        if (!zone.Regulated || zone.Text is null
            || render.Zones.FirstOrDefault(z => z.ZoneId == zone.Id) is not { Status: ZoneStatus.Hidden, Detail: LabelRenderer.EmptyText })
        {
            return null;
        }

        string[] empty = [.. FieldFormatter.StationValues(zone.Text).Where(key => station.Values.GetValueOrDefault(key) is not { Length: > 0 })];
        return empty.Length == 0
            ? null
            : $"{zone.Id}: this station has no {string.Join(" or ", empty)}, so this regulated line does not print; " +
              "set it in the station's setup, Set up this station in its menu, or on Stations";
    }

    /// <summary>
    /// The finding for an element that prints <c>{bestBy}</c> for a product with no
    /// <c>shelfLifeDays</c>: its line is left out, which may be meant, and 0 says so. Null
    /// when the product has one, or the element's own condition left it out.
    /// </summary>
    public static string? NoShelfLife(ZoneSpec zone, Product product, LabelRender render) =>
        zone.Type == ZoneType.Text && DateLabelWords.PrintsBestBy(zone.Text)
        && string.IsNullOrWhiteSpace(product.Get("shelfLifeDays"))
        && render.Zones.FirstOrDefault(z => z.ZoneId == zone.Id) is { Status: ZoneStatus.Drawn } or { Status: ZoneStatus.Hidden, Detail: LabelRenderer.EmptyText }
            ? $"{zone.Id}: no shelfLifeDays for this product, so its {{bestBy}} date does not print; give the product its shelfLifeDays, or 0 if it takes no date"
            : null;

    /// <summary>
    /// What is worth changing in a design whatever the product, by element: said once to
    /// whoever makes the design, not against every product at the counter, where nobody can
    /// change it.
    /// </summary>
    public static IEnumerable<(string ZoneId, string Advice)> OfDesign(TemplateSpec template, int dpi) =>
        from zone in template.Zones
        let advice = AdviceFor(template, zone, dpi)
        where advice is not null
        select (zone.Id, advice);

    /// <summary>What is worth changing in one barcode of a design: its size for a register (D34), or what GS1 asks of one for a case (D35).</summary>
    public static string? AdviceFor(TemplateSpec template, ZoneSpec zone, int dpi) =>
        RegisterBarcode.Advice(zone, dpi) ?? CaseBarcode.Advice(template, zone, dpi);

    /// <summary>
    /// What is worth a look in a label that may still print, such as a statement it does not
    /// have. Not what stops it: that is the render's and the product's own holds to say.
    /// </summary>
    /// <param name="ownDesign">Whether the design is the product's own, not one chosen for it.</param>
    public static IReadOnlyList<string> Findings(LabelRender render, bool ownDesign)
    {
        (StationProfile station, TemplateSpec template, Product product, DateTime date) = (render.Station, render.Template, render.Product, render.PackDate);
        var findings = new List<string>();
        foreach (string field in ExpectedFields)
        {
            // Ingredients said not to be needed are not a gap, and missing ones the label was
            // refused for are said already. Larder's file says which a food has none of.
            bool settled = field is AllergenStatement.IngredientsField or AllergenStatement.Field && product.OfLarder is not null
                || field == AllergenStatement.IngredientsField
                && (IngredientList.IsNotNeeded(product) || IngredientList.Refusal(template, station, product) is not null);
            if (product.Get(field).Length == 0 && !settled)
            {
                findings.Add($"no {field}");
            }
        }

        // A weight line hides itself when there is no weight, so the gap is said here. A
        // count prints only through {netQuantity}, so a design without one is said too.
        if (!NetQuantity.TryOunces(product, out _) && !NetQuantity.HasCount(product) && !WeighedPackage.Is(product))
        {
            findings.Add(NoNetQuantity);
        }
        else if (!NetQuantity.DesignPrintsNetQuantity(new FieldContext(product, station, template, date)))
        {
            findings.Add(DesignPrintsNoNetQuantity);
        }

        if (WeighedPackage.MissingPrices(template, product) is { } unpriced)
        {
            findings.Add(unpriced);
        }

        // A package's front that nobody has given leaves only the general floor: said, not
        // assumed small. And a regulated line the station leaves empty hides itself, so the
        // gap is said too.
        foreach (ZoneSpec zone in template.Zones)
        {
            if (UnsetMinimum(zone, product, render) is { } unset)
            {
                findings.Add(unset);
            }

            if (EmptyStationValue(zone, station, render) is { } empty)
            {
                findings.Add(empty);
            }

            if (NoShelfLife(zone, product, render) is { } undated)
            {
                findings.Add(undated);
            }

            // A law signed and not started yet: the label prints, and the change is said in time.
            if (render.Zones.Any(z => z.ZoneId == zone.Id && z.Status == ZoneStatus.Drawn)
                && DateLabelWords.Coming(zone, new FieldContext(product, station, template, date)) is { } coming)
            {
                findings.Add($"{zone.Id}: {coming}");
            }
        }

        // Which elements print is the render's to say: one hidden by its condition says nothing.
        findings.AddRange(AllergenStatement.Findings(
            [.. template.Zones.Where(z => render.Zones.Any(o => o.ZoneId == z.Id && o.Status != ZoneStatus.Hidden))], product));

        findings.AddRange(Prop65Warning.Findings(template, render, new FieldContext(product, station, template, date)));
        if (Prop65Warning.LeftOff(template, product) is { } unwarned)
        {
            findings.Add(unwarned);
        }

        findings.AddRange(StatementPlace.Findings(template, render, new FieldContext(product, station, template, date) { Answers = render.Answers }));
        findings.AddRange(render.Zones.Where(z => z is { Status: ZoneStatus.Drawn, Advice: not null }).Select(z => $"{z.ZoneId}: {z.Advice}"));
        findings.AddRange(LarderLabel.PanelFindings(template, product, date));

        // Only where a facts table is configured is the item list the second-best source;
        // for a site without one, the item list is where statements belong.
        foreach (string field in station.Products.Facts is null || product.OfLarder is not null ? [] : new[] { "ingredients", "allergens" })
        {
            if (product.Sources.TryGetValue(field, out string? source) && !source.StartsWith("facts.", StringComparison.OrdinalIgnoreCase))
            {
                findings.Add($"{field} came from the item list ({source}), not the facts table");
            }
        }

        if (ownDesign && product.TemplateCode.Length > 0 && !station.TemplateCodes.ContainsKey(product.TemplateCode))
        {
            findings.Add($"template code {product.TemplateCode} has no template configured at this station; using {template.Id}");
        }

        findings.AddRange(product.Notes);
        return findings;
    }

    /// <summary>A finding's first clause: what is wrong, without the reason, the rule or what to do, which the finding itself has.</summary>
    public static string Brief(string finding)
    {
        bool quoted = false;
        for (int i = 0; i < finding.Length; i++)
        {
            quoted ^= finding[i] == '"';
            if (!quoted && i > 0 && Ends.Any(end => string.CompareOrdinal(finding, i, end, 0, end.Length) == 0))
            {
                return finding[..i];
            }
        }

        return finding;
    }

    private static readonly string[] Ends = ["; ", ", so ", " ("];

    public static IReadOnlyList<PreflightRow> Run(
        LabelConfig config,
        StationProfile station,
        IEnumerable<Product> products,
        TemplateSpec? onlyTemplate = null,
        DateTime? packDate = null)
    {
        var renderer = new LabelRenderer(config);
        DateTime date = packDate ?? DateTime.Today;
        var rows = new List<PreflightRow>();

        foreach (Product product in products)
        {
            TemplateSpec template = onlyTemplate ?? TemplateSelection.For(config, station, product);
            (string Recipe, PreflightRow Row)[] each = [.. RecipeQuestion.Each(product, template, date).Select(e => (e.Recipe, Row(e.Product, template)))];
            rows.Add(each.Length == 1 ? each[0].Row : OfEach(product, template, each));
        }

        return rows;

        PreflightRow Row(Product product, TemplateSpec template)
        {
            LabelRender render = renderer.Render(station, template, product, date, rasterize: false);

            string[] stops = [.. render.Holds, .. render.Problems.Select(problem => $"{problem.ZoneId}: {problem.Detail}")];
            var findings = new List<string>(stops);
            findings.AddRange(Findings(render, ownDesign: onlyTemplate is null));

            PreflightStatus status = !render.Printable
                ? PreflightStatus.Blocked
                : findings.Count > 0 ? PreflightStatus.Review : PreflightStatus.Ok;

            return new PreflightRow(product, template, status, findings)
            {
                Stops = stops,
                Needs =
                [
                    .. render.Zones
                        .Where(z => z.Type is ZoneType.Text or ZoneType.NutritionFacts && z.Status != ZoneStatus.Hidden)
                        .Select(z => new ElementNeed(z.ZoneId, z.NeedsHeight, z.NeedsWidth)),
                ],
            };
        }
    }

    /// <summary>
    /// A product whose stock on hand may be of more than one recipe (D84), from a row for each:
    /// stopped only where every recipe is, since staff choose, and what is said of some of them
    /// names which.
    /// </summary>
    private static PreflightRow OfEach(Product product, TemplateSpec template, (string Recipe, PreflightRow Row)[] each)
    {
        bool blocked = each.All(e => e.Row.Status == PreflightStatus.Blocked);
        string[] stops = blocked ? Said(row => row.Stops) : [];
        string[] findings = [.. stops, .. Said(row => row.Findings).Except(stops)];
        return new PreflightRow(product, template, blocked ? PreflightStatus.Blocked : findings.Length > 0 ? PreflightStatus.Review : PreflightStatus.Ok, findings)
        {
            Stops = stops,
            Needs = [.. each.SelectMany(e => e.Row.Needs).GroupBy(n => n.ZoneId)
                .Select(g => new ElementNeed(g.Key, g.Select(n => n.Height).MaxBy(h => h?.Value), g.Select(n => n.Width).MaxBy(w => w?.Value)))],
        };

        string[] Said(Func<PreflightRow, IReadOnlyList<string>> of) =>
        [
            .. each.SelectMany(e => of(e.Row).Select(said => each.All(other => of(other.Row).Contains(said)) ? said : $"recipe {e.Recipe}: {said}"))
                .Distinct(),
        ];
    }

    /// <summary>
    /// The findings by reason (D58): what stops labels first, then what is worth a look in
    /// one that prints, each with the most products first. A label that cannot print is
    /// under what stops it and nothing else, as it is at the station (D53).
    /// </summary>
    public static IReadOnlyList<PreflightReason> ByReason(IEnumerable<PreflightRow> rows) =>
    [
        .. rows
            .Where(row => row.Status != PreflightStatus.Ok)
            .SelectMany(row => (row.Status == PreflightStatus.Blocked ? row.Stops : row.Findings)
                .Select(finding => (row.Status, Brief: Brief(finding), row.Product, Finding: finding))
                .DistinctBy(said => said.Brief))
            .GroupBy(said => (said.Status, said.Brief))
            .Select(group => new PreflightReason(group.Key.Status, group.Key.Brief, [.. group.Select(said => (said.Product, said.Finding))]))
            .OrderByDescending(reason => reason.Status == PreflightStatus.Blocked)
            .ThenByDescending(reason => reason.Products.Count),
    ];

    public static string ToCsv(IEnumerable<PreflightRow> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("code,name,template,status,findings");
        foreach (PreflightRow r in rows)
        {
            sb.AppendLine(string.Join(',',
                Csv(r.Product.Code),
                Csv(r.Product.Name),
                Csv(r.Template.Id),
                r.Status.ToString(),
                Csv(string.Join(" | ", r.Findings))));
        }

        return sb.ToString();
    }

    public static string Summary(IReadOnlyList<PreflightRow> rows, StationProfile station)
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Preflight: {station.Name} ({station.Id}), {rows.Count} products");
        foreach (var group in rows.GroupBy(r => r.Template.Id))
        {
            int ok = group.Count(r => r.Status == PreflightStatus.Ok);
            int review = group.Count(r => r.Status == PreflightStatus.Review);
            int blocked = group.Count(r => r.Status == PreflightStatus.Blocked);
            sb.AppendLine(CultureInfo.InvariantCulture, $"  {group.Key}: {ok} ok, {review} to review, {blocked} blocked");
            foreach ((string zone, string advice) in OfDesign(group.First().Template, station.Printer.Dpi))
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"    ! {zone}: {advice}");
            }

            foreach (ElementRoom room in ElementRoom.Of(group.First().Template, [.. group]))
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"    room: {room}");
            }
        }

        return sb.ToString();
    }

    private static string Csv(string s) => Gumption.Data.CsvTable.Quote(s);
}
