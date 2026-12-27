using Gumption.Data;
using Gumption.Fields;

namespace Gumption.Configuration;

/// <summary>The steps of a computer's guided setup (D15), in order.</summary>
public enum SetupStep
{
    /// <summary>What this computer is for (D45): printing labels, or designing them, which decides the steps after.</summary>
    Use,

    /// <summary>Where this computer's setup comes from: its own, or a shared one another computer publishes (D8).</summary>
    Source,

    /// <summary>Which of the site's stations this computer is, or a new one, named.</summary>
    Station,

    /// <summary>The station's product list, how its file is saved, and which of its columns holds what.</summary>
    Products,

    /// <summary>What the station's labels say of the business: the values its designs name, such as the packer line.</summary>
    Values,

    /// <summary>This computer's printer, or none, writing pictures of the labels.</summary>
    Printer,

    /// <summary>A test label, and the alignment. It can be left for later.</summary>
    TestLabel,

    /// <summary>A settings PIN, or none. It can be left for later.</summary>
    Pin,
}

/// <summary>
/// Gumption's made-up sample products, in the starter's <c>sample</c> folder, which the
/// guided setup offers to try Gumption with (D15). Not chosen for the starter's station:
/// a station prints its own business's products once it is set up, so the setup asks for
/// them. Their columns are named for the fields the designs read, so they need no mapping.
/// </summary>
public static class SampleProducts
{
    /// <summary>The list, relative to the site's folder, as a station names its list.</summary>
    public const string ListPath = "sample/products.csv";

    /// <summary>Whether the site has the sample, as one copied from the starter does.</summary>
    public static bool In(LabelConfig config) => File.Exists(config.ResolvePath(ListPath));
}

/// <summary>Something that stops a station printing its own labels, and the step of the setup that answers it.</summary>
public sealed record SetupGap(SetupStep Step, string Message)
{
    /// <summary>What a list shows, and so what UI Automation, and a screen reader, names the gap.</summary>
    public override string ToString() => Message;
}

/// <summary>
/// Whether this computer's station is ready to print its own labels (D15). Read from the
/// files each time and never recorded, so a setup left half done keeps what was answered,
/// and a site set up by hand needs no setup at all.
/// </summary>
/// <remarks>
/// A station is ready when it has a product list and a column for the item number, when
/// every value a design it prints names in a regulated line is set, and when its computer
/// has a printer or chose to write pictures. Which station the computer is comes first:
/// the one its Settings chose, or the site's default; one that names a station the site
/// does not have is a load error, as something set that stopped working later is. A test
/// label is not a condition: a misaligned label shows itself at once, where a missing
/// statement does not.
/// </remarks>
public static class StationSetup
{
    /// <summary>What stops <paramref name="station"/>, as this computer runs it, printing its own labels; empty when nothing does.</summary>
    /// <param name="station">
    /// The station with this computer's settings applied (<see cref="LocalSettings.Apply"/>),
    /// or null when it has none: when the site has none, or has several and neither this
    /// computer nor the site chose one (<see cref="Chosen"/>).
    /// </param>
    public static IReadOnlyList<SetupGap> Gaps(LabelConfig config, StationProfile? station)
    {
        if (station is null)
        {
            return [new SetupGap(SetupStep.Station, config.Stations.Count == 0
                ? "The site has no stations yet."
                : $"This computer has not chosen which of the site's {config.Stations.Count} stations it is.")];
        }

        var gaps = new List<SetupGap>();
        if (!station.Products.HasList)
        {
            gaps.Add(new SetupGap(SetupStep.Products, $"\"{station.Name}\" has no product list."));
        }
        else if (!HasColumn(config, station.Products, "itemNumber"))
        {
            gaps.Add(new SetupGap(SetupStep.Products, $"\"{station.Name}\" has no column of its product list for the item number."));
        }

        foreach ((TemplateSpec template, ZoneSpec zone, string key) in EmptyRegulatedValues(config, station))
        {
            gaps.Add(new SetupGap(SetupStep.Values, $"\"{station.Name}\" has no {key}, which the design \"{template.Name}\" prints in its regulated line \"{zone.Id}\"."));
        }

        if (!HasPrinter(station.Printer))
        {
            gaps.Add(new SetupGap(SetupStep.Printer, "This computer has no printer, and has not chosen to write pictures of the labels instead."));
        }

        return gaps;
    }

    /// <summary>
    /// The station this computer runs, if it is chosen: named on the command line or in its
    /// Settings, the site's default, or the site's only station. With several and none of
    /// those, the first is not taken for it: the setup asks which.
    /// </summary>
    public static StationProfile? Chosen(LabelConfig config, StationProfile? applied, string? asked) =>
        asked is null && config.Stations.Count > 1 ? null : applied;

    /// <summary>
    /// Whether a printer is chosen: a print queue, a network printer's address, or pictures
    /// or files chosen as such. Automatic with no queue writes pictures too, but as a
    /// fallback nobody chose.
    /// </summary>
    public static bool HasPrinter(PrinterProfile printer) => printer.Output switch
    {
        PrinterOutput.Png or PrinterOutput.File => true,
        PrinterOutput.Tcp => !string.IsNullOrWhiteSpace(printer.Host),
        _ => !string.IsNullOrWhiteSpace(printer.Queue),
    };

    /// <summary>The designs a station prints: its own, and each its template codes name, those the site has.</summary>
    public static IEnumerable<TemplateSpec> PrintedDesigns(LabelConfig config, StationProfile station) =>
        station.TemplateCodes.Values.Prepend(station.Template)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(config.FindTemplate)
            .OfType<TemplateSpec>();

    /// <summary>The station values a design the station prints names in a regulated line, such as the packer line.</summary>
    public static IEnumerable<string> RegulatedValues(LabelConfig config, StationProfile station) =>
        PrintedDesigns(config, station)
            .SelectMany(t => t.Zones.Where(z => z.Regulated && z.Text is not null))
            .SelectMany(z => FieldFormatter.StationValues(z.Text!))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Each value the station leaves empty that a design it prints names in a regulated
    /// line. An empty line hides itself, so that line would print without its statement;
    /// one of spaces alone prints blank, which says no more.
    /// </summary>
    public static IEnumerable<(TemplateSpec Template, ZoneSpec Zone, string Key)> EmptyRegulatedValues(LabelConfig config, StationProfile station) =>
        from template in PrintedDesigns(config, station)
        from zone in template.Zones.Where(z => z.Regulated && z.Text is not null)
        from key in FieldFormatter.StationValues(zone.Text!)
        where string.IsNullOrWhiteSpace(station.Values.GetValueOrDefault(key))
        select (template, zone, key);

    /// <summary>
    /// Whether <paramref name="field"/> has a column: one is named for it, or the list has a
    /// column headed with the field's own name, which is used when none is named. A list
    /// that cannot be read is not a question for the setup; loading says why. Nor is a
    /// database, which is not queried for this: its load reports a column it lacks.
    /// </summary>
    public static bool HasColumn(LabelConfig config, ProductSourceSpec spec, string field)
    {
        if (spec.Columns.TryGetValue(field, out string? column) && !string.IsNullOrWhiteSpace(column) || spec.Kind == ProductSourceKind.Odbc)
        {
            return true;
        }

        try
        {
            ItemList list = ProductSources.Items(config, spec).Load();
            return list.Header.Count == 0 || list.HasColumn(field);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            return true;
        }
    }
}
