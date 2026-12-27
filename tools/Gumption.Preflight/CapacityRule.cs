using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using Gumption.Configuration;
using Gumption.Typography;

namespace Gumption.Preflight;

/// <summary>
/// The fit rule as data, for counting against files that cannot come to this machine.
/// </summary>
/// <remarks>
/// <para>
/// For data that cannot come to a Windows machine -- confidential product files, say --
/// the rule can go to the data instead: for every regulated zone, its box, its face,
/// the floor size for mixed case and for all caps at the station's resolution, the line
/// height at that size, and the face's advance widths. A small script can then wrap text
/// with those numbers the way WPF does, where the data lives.
/// </para>
/// <para>
/// The export also carries <b>checks</b>: strings of many lengths with the line count
/// WPF actually produced, so whatever reads the rule can measure how often it agrees with
/// WPF wherever it runs, rather than be trusted.
/// </para>
/// </remarks>
internal static class CapacityRule
{
    private const double PixelsPerDip = 1.0;

    public static void Export(LabelConfig config, string path)
    {
        var faces = new Dictionary<string, object>();
        var zones = new List<object>();
        var checks = new List<object>();
        var checkedWidths = new HashSet<(string, string, double)>();

        int dpi = config.Stations.Select(s => s.Printer.Dpi).Distinct().Single();

        foreach (TemplateSpec template in config.Templates)
        {
            foreach (ZoneSpec zone in template.Zones.Where(z => z.Type == ZoneType.Text && z.Regulated))
            {
                ResolvedFace face = FaceResolver.Resolve(zone.Face!, config.SiteFonts, out _)!;
                FaceMetrics metrics = face.Metrics!;
                string file = metrics.FontFile;

                if (!faces.ContainsKey(file))
                {
                    faces[file] = Advances(face.Spec.Typeface);
                }

                Points minHeight = ComplianceRule.LetterHeightAtResolution(
                    zone.MinLetterHeight?.ToPoints() ?? ComplianceRule.MinimumLetterHeight, dpi);

                var cases = new Dictionary<string, object>();
                foreach ((string name, LetterCase letterCase) in new[] { ("mixed", LetterCase.Mixed), ("caps", LetterCase.AllCaps) })
                {
                    // As the renderer fits it: raised where hinting draws the letter a row short.
                    Points floor = ComplianceRule.MinimumPointSize(metrics, letterCase, ComplianceRule.LetterHeightAsDrawn(metrics, letterCase, minHeight, dpi));
                    (double first, double line) = LineHeights(face.Spec.Typeface, floor);
                    cases[name] = new
                    {
                        sizePt = Math.Round(floor.Value, 6),
                        emDiu = Math.Round(floor.ToDiu().Value, 6),
                        firstLineDiu = Math.Round(first, 6),
                        lineDiu = Math.Round(line, 6),
                    };

                    double width = zone.Width.ToDiu().Value;
                    if (checkedWidths.Add((file, name, width)))
                    {
                        checks.AddRange(Checks(face.Spec.Typeface, file, name, floor, width, first, line));
                    }
                }

                zones.Add(new
                {
                    template = template.Id,
                    zone = zone.Id,
                    text = zone.Text,
                    widthDiu = Math.Round(zone.Width.ToDiu().Value, 6),
                    heightDiu = Math.Round(zone.Height.ToDiu().Value, 6),
                    widthIn = Math.Round(zone.Width.Inches, 4),
                    heightIn = Math.Round(zone.Height.Inches, 4),
                    face = file,
                    minLetterHeightIn = Math.Round(minHeight.ToInches(), 6),
                    cases,
                });
            }
        }

        var rule = new
        {
            generated = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
            description =
                "Gumption fit rule: regulated text zones at their legal floor, rounded up to whole printer dots. " +
                "Lengths in DIU (1/96 in). Text is wrapped greedily -- at spaces, after hyphens, slashes and dashes, " +
                "before an em dash -- using the advance widths below (em units); a zone fits " +
                "if firstLineDiu + (lines - 1) * lineDiu <= heightDiu.",
            dpi,
            letterCaseRule = "mixed if the text contains any lowercase letter, otherwise caps",
            stations = config.Stations.Select(s => new
            {
                id = s.Id,
                defaultTemplate = s.Template,
                templateCodes = s.TemplateCodes,
                values = s.Values,
            }),
            faces,
            zones,
            checks,
        };

        File.WriteAllText(path, JsonSerializer.Serialize(rule, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Advance widths in em units for the characters supplier statements use.</summary>
    private static object Advances(Typeface typeface)
    {
        typeface.TryGetGlyphTypeface(out GlyphTypeface glyphs);
        var advances = new SortedDictionary<string, double>(StringComparer.Ordinal);
        IEnumerable<int> codes = Enumerable.Range(0x20, 0x7F - 0x20)
            .Concat(Enumerable.Range(0xA0, 0x100 - 0xA0))
            .Concat([0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2026, 0x2122]);

        foreach (int code in codes)
        {
            if (glyphs.CharacterToGlyphMap.TryGetValue(code, out ushort glyph))
            {
                advances[char.ConvertFromUtf32(code)] = Math.Round(glyphs.AdvanceWidths[glyph], 6);
            }
        }

        return new
        {
            unknownAdvance = Math.Round(advances.Values.Max(), 6),
            advances,
        };
    }

    private static FormattedText Format(string text, Typeface typeface, Points size, double? width)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface,
            size.ToDiu().Value, Brushes.Black, PixelsPerDip);
        if (width is { } w)
        {
            ft.MaxTextWidth = w;
        }

        return ft;
    }

    private static (double First, double Line) LineHeights(Typeface typeface, Points size)
    {
        double one = Format("Ho", typeface, size, null).Height;
        double two = Format("Ho\nHo", typeface, size, null).Height;
        return (one, two - one);
    }

    private static IEnumerable<object> Checks(Typeface typeface, string file, string letterCase, Points size, double width, double first, double line)
    {
        // The two measurement corpora, plus one built from what supplier statements do to a
        // line breaker: slashes, hyphens before digits and letters, percentages, colons,
        // brackets, registered marks and accents.
        const string punctuation =
            "Contains 2% or less of: salt, mono- and diglycerides, soybean and/or canola oil, " +
            "vitamin B-12, FD&C Red #40, Yellow 5 Lake, Blue-1, citric acid (to preserve freshness); " +
            "milk chocolate [sugar, cocoa butter, whole milk powder, chocolate liquor, soy lecithin (an emulsifier), " +
            "vanilla]. M&M's® candies, crème fraîche, jalapeño, 100% pure cane sugar, 70%-cacao dark chocolate, " +
            "half-and-half, non-GMO, gluten-free oats. MAY CONTAIN: PEANUTS/TREE NUTS/MILK/EGG/WHEAT/SOY. " +
            "Manufactured on shared equipment—also processes sesame. Best by: see bottom. 12-oz. bag.";
        var corpora = SampleText.All.Select(c => c.Text).Append(punctuation).ToList();
        if (letterCase == "caps")
        {
            corpora = corpora.Select(c => c.ToUpperInvariant()).ToList();
        }

        foreach (string corpus in corpora)
        {
            string text = SampleText.Extend(corpus, 1600);
            for (int n = 12; n <= 1600; n += 23)
            {
                string sample = SampleText.TruncateOnWord(text, n);
                double height = Format(sample, typeface, size, width).Height;
                int lines = (int)Math.Round(((height - first) / line) + 1);
                yield return new { face = file, @case = letterCase, widthDiu = Math.Round(width, 6), text = sample, lines };
            }
        }
    }
}
