using System.Text.RegularExpressions;
using Gumption.Configuration;
using Gumption.Fields;

namespace Gumption.Sharing;

/// <summary>Something a published site uses that a Gumption has to know to print it right (D33).</summary>
/// <param name="Feature">Its name, which a Gumption that knows it has in <see cref="SiteNeeds.All"/>.</param>
/// <param name="What">What it is, in the words of the screens, for a Gumption that does not know the name.</param>
/// <param name="After">The last release without it, such as <c>0.4.2</c>.</param>
public sealed record SiteNeed(string Feature, string What, string After);

/// <summary>
/// What a site uses that an earlier Gumption would pass over, and print another label
/// without: a text's bold tags as letters, words a state's law refuses, no lot code. The
/// pointer to a published site names them (<see cref="SitePointer.Needs"/>), and a Gumption
/// that does not know one keeps the setup it has (D33).
/// </summary>
/// <remarks>
/// Told by name and not by comparing versions: the next release's number is not known until
/// it is made, and a build from source may have none. <see cref="SiteNeed.After"/> is only
/// for people to read. A new setting, or a new thing a design's text may say, that changes
/// what prints belongs in <see cref="All"/>; a test holds every setting to that.
/// </remarks>
public static partial class SiteNeeds
{
    /// <param name="Need">What the site then needs.</param>
    /// <param name="UsedBy">Whether a site uses it, in any design or station: staff may choose any design.</param>
    /// <param name="Settings">The settings and kinds it covers, as <c>Type.Property</c> or <c>Enum=Value</c>.</param>
    public sealed record Known(SiteNeed Need, Func<LabelConfig, bool> UsedBy, params string[] Settings);

    public static IReadOnlyList<Known> All { get; } =
    [
        new(new("nutrition-facts", "Nutrition Facts", "0.4.2"),
            config => Elements(config).Any(z => z.Type == ZoneType.NutritionFacts),
            "ZoneType=NutritionFacts", "ZoneSpec.Panel", "ZoneSpec.PanelGraphics"),
        new(new("bold-runs", "bold words in a text", "0.4.2"),
            config => Texts(config).Any(BoldRuns.Uses),
            "ZoneSpec.BoldFace"),
        new(new("date-label-laws", "a state's law on date labels", "0.4.2"),
            config => config.Stations.Any(s => s.DateLabelLaws is { Count: > 0 }),
            "StationProfile.DateLabelLaws"),
        new(new("include-any", "the filter This or another", "0.4.2"),
            config => config.Stations.Any(s => s.Products.IncludeAny.Count > 0),
            "ProductSourceSpec.IncludeAny"),
        new(new("ask", "a question at the counter", "0.4.2"),
            config => Fields(config).Any(f => CounterQuestions.IsAsk(f.Name))),
        new(new("weighed", "packages weighed as they are packed", "0.4.2"),
            config => Fields(config).Any(f => Is(f.Name, WeighedPackage.TotalPrice) || (f.Format ?? string.Empty).Contains("man-wt", StringComparison.OrdinalIgnoreCase))
                || config.Stations.Any(s => s.Products.Columns.Any(c => Is(c.Key, WeighedPackage.Field) && !string.IsNullOrWhiteSpace(c.Value)))),
        new(new("barcode-price", "a price in a barcode", "0.4.2"),
            config => Fields(config).Any(f => Is(f.Name, BarcodePrice.Field) || Is(f.Name, BarcodePrice.DigitsField))),
        new(new("excel-list", "a product list in an Excel workbook", "0.4.2"),
            config => config.Stations.Any(s => s.Products.Kind == ProductSourceKind.Excel),
            "ProductSourceKind=Excel", "ProductSourceSpec.Sheet"),
    ];

    /// <summary>What <paramref name="config"/> uses that an earlier Gumption does not know.</summary>
    public static IReadOnlyList<SiteNeed> Of(LabelConfig config) => [.. All.Where(k => k.UsedBy(config)).Select(k => k.Need)];

    /// <summary>Those of <paramref name="needs"/> that this Gumption does not know.</summary>
    public static IReadOnlyList<SiteNeed> Unknown(IReadOnlyList<SiteNeed>? needs) =>
        [.. (needs ?? []).Where(n => !All.Any(k => string.Equals(k.Need.Feature, n.Feature, StringComparison.Ordinal)))];

    /// <summary>What they are, as a sentence says them: "a price in a barcode and Nutrition Facts".</summary>
    public static string Words(IReadOnlyList<SiteNeed> needs)
    {
        const int Most = 4;
        string[] what = [.. needs.Take(Most).Select(n => n.What), .. needs.Count > Most ? [$"{needs.Count - Most} more"] : Array.Empty<string>()];
        return what.Length < 2 ? string.Concat(what) : $"{string.Join(", ", what[..^1])} and {what[^1]}";
    }

    /// <summary>The last release without all of them: every Gumption up to it lacks one.</summary>
    public static string After(IReadOnlyList<SiteNeed> needs) =>
        needs.Select(n => n.After).MaxBy(a => Version.TryParse(a, out Version? v) ? v : new Version(0, 0))!;

    /// <summary>
    /// What is wrong with needs read from a shared location, or null. They are another
    /// computer's words, shown on this one's screens, so each is held to a line of text.
    /// </summary>
    internal static string? Problem(IReadOnlyList<SiteNeed?> needs) =>
        needs.Count is 0 or > 100 || needs.Any(n => n is null || n.Feature is null || n.What is null || n.After is null
            || !Feature().IsMatch(n.Feature) || !Release().IsMatch(n.After) || n.What.Length is 0 or > 80 || n.What.Any(char.IsControl))
            ? "does not say what the setup needs in a way Gumption would have written"
            : null;

    private static bool Is(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<ZoneSpec> Elements(LabelConfig config) => config.Templates.SelectMany(t => t.Zones);

    private static IEnumerable<string> Texts(LabelConfig config) =>
        Elements(config).SelectMany(z => new[] { z.Text, z.When }).Concat(config.Templates.SelectMany(t => t.WeightFormats.Values)).OfType<string>();

    private static IEnumerable<(string Name, string? Format)> Fields(LabelConfig config) => Texts(config).SelectMany(FieldFormatter.Placeholders);

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,39}$")]
    private static partial Regex Feature();

    [GeneratedRegex(@"^[0-9]{1,5}(\.[0-9]{1,5}){1,3}$")]
    private static partial Regex Release();
}
