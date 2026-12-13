using System.Windows.Media;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A wrong font, file or format in a configuration is refused with its reason, never
/// thrown: it costs its own element, never the screen or the rest of the label.
/// </summary>
public sealed class BadInputTests
{
    /// <summary>An icon font Windows ships, with no lowercase "o" to measure.</summary>
    private const string IconFont = "Segoe MDL2 Assets";

    private static (LabelConfig Config, StationProfile Station, TemplateSpec Template) Standard()
    {
        LabelConfig config = Fixture.Load();
        return (config, config.FindStation("north")!, config.FindTemplate("standard")!);
    }

    private static ZoneSpec Zone(TemplateSpec template, string id) => template.Zones.Single(z => z.Id == id);

    private static Product Almonds(params (string Field, string Value)[] extra)
    {
        var fields = new Dictionary<string, string>
        {
            ["name"] = "Roasted Almonds",
            ["price"] = "7.99",
            ["uom"] = "FW",
            ["fixedWeight"] = "7",
            ["ingredients"] = "Almonds, sea salt",
        };
        foreach ((string field, string value) in extra)
        {
            fields[field] = value;
        }

        return Product.FromFields("100001", fields);
    }

    private static bool Installed(string family) =>
        new Typeface(new FontFamily(family), System.Windows.FontStyles.Normal, System.Windows.FontWeights.Normal, System.Windows.FontStretches.Normal)
            .TryGetGlyphTypeface(out _);

    [Fact]
    public void AFontWithNoLowercaseOIsRefusedForRegulatedTextAndDrawsTheRest()
    {
        Assert.SkipUnless(Installed(IconFont), $"{IconFont} is not installed");
        var (config, station, template) = Standard();
        Zone(template, "ingredients").Face = new FaceConfig { Family = IconFont, ExpectFile = "segmdl2.ttf" };
        Zone(template, "datecode").Face = new FaceConfig { Family = IconFont };

        IReadOnlyList<ConfigIssue> issues = ConfigLoader.Validate(config);
        ConfigIssue refused = Assert.Single(issues, i => i.Where == "templates[standard].zones[ingredients].face");
        Assert.Equal(IssueSeverity.Error, refused.Severity);
        Assert.Contains("has no lowercase o", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(issues, i => i.Where.StartsWith("templates[standard].zones[datecode]", StringComparison.Ordinal));

        LabelRender render = new LabelRenderer(config).Render(station, template, Almonds(), DateTime.Today);
        ZoneOutcome ingredients = render.Zones.Single(z => z.ZoneId == "ingredients");
        Assert.Equal(ZoneStatus.Missing, ingredients.Status);
        Assert.Contains("has no lowercase o", ingredients.Detail, StringComparison.Ordinal);
        Assert.Equal(ZoneStatus.Drawn, render.Zones.Single(z => z.ZoneId == "datecode").Status);
        Assert.False(render.Printable);
    }

    [Fact]
    public void AnImageGumptionCannotReadIsNamedAndCostsOnlyItsElement()
    {
        using TempFolder temp = Fixture.Temp();
        string svg = temp.File("logo.svg");
        File.WriteAllText(svg, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"/>");
        string damaged = temp.File("art.png");
        File.WriteAllBytes(damaged, [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4]);

        var (config, station, template) = Standard();
        config.Branding = new BrandingSpec { Logo = svg, Accent = "#12345" };
        template.PreviewBackground = damaged;
        template.Zones.Add(new ZoneSpec
        {
            Id = "logo", Type = ZoneType.Image, Image = svg,
            X = Length.FromInches(2), Y = Length.FromInches(0.1), Width = Length.FromInches(0.5), Height = Length.FromInches(0.5),
        });
        template.Zones.Add(new ZoneSpec
        {
            Id = "badge", Type = ZoneType.Image, Image = damaged, ImageRequired = false,
            X = Length.FromInches(2), Y = Length.FromInches(0.7), Width = Length.FromInches(0.5), Height = Length.FromInches(0.5),
        });

        IReadOnlyList<ConfigIssue> issues = ConfigLoader.Validate(config);
        string Issue(string where, IssueSeverity severity)
        {
            ConfigIssue issue = Assert.Single(issues, i => i.Where == where);
            Assert.Equal(severity, issue.Severity);
            return issue.Message;
        }

        Assert.Contains("is not an image Gumption can read", Issue("branding.logo", IssueSeverity.Warning), StringComparison.Ordinal);
        Assert.Contains("is not a colour", Issue("branding.accent", IssueSeverity.Warning), StringComparison.Ordinal);
        Assert.Contains("is not an image Gumption can read", Issue("templates[standard].previewBackground", IssueSeverity.Warning), StringComparison.Ordinal);
        Assert.Contains("is not an image Gumption can read", Issue("templates[standard].zones[logo].image", IssueSeverity.Error), StringComparison.Ordinal);
        Assert.Contains("the zone will print blank", Issue("templates[standard].zones[badge].image", IssueSeverity.Warning), StringComparison.Ordinal);

        LabelRender render = new LabelRenderer(config).Render(station, template, Almonds(), DateTime.Today);
        ZoneOutcome logo = render.Zones.Single(z => z.ZoneId == "logo");
        Assert.Equal(ZoneStatus.Missing, logo.Status);
        Assert.Contains("logo.svg\" is not an image Gumption can read", logo.Detail, StringComparison.Ordinal);
        Assert.Equal(ZoneStatus.Hidden, render.Zones.Single(z => z.ZoneId == "badge").Status);
        Assert.Equal(ZoneStatus.Drawn, render.Zones.Single(z => z.ZoneId == "name").Status);
    }

    [Theory]
    [InlineData("#1F6FEB", true)]
    [InlineData("#801F6FEB", true)]
    [InlineData("Teal", true)]
    [InlineData("#12345", false)]
    [InlineData("blue-ish", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AnAccentIsAColourOrIsRefused(string? accent, bool colour) =>
        Assert.Equal(colour, BrandingSpec.TryParseAccent(accent, out _));

    [Fact]
    public void AFormatForWholeNumbersPadsAWholeNumberAndRefusesItsZoneForAPrice()
    {
        var (config, station, template) = Standard();
        Product almonds = Almonds();
        Assert.Equal("00100001", FieldFormatter.Expand("{itemNumber:D8}", new FieldContext(almonds, station, template, DateTime.Today)));

        Zone(template, "price").Text = "${price:D5}";
        LabelRender render = new LabelRenderer(config).Render(station, template, almonds, DateTime.Today);

        ZoneOutcome price = render.Zones.Single(z => z.ZoneId == "price");
        Assert.Equal(ZoneStatus.Refused, price.Status);
        Assert.Equal("{price:D5}: 7.99 is not a whole number, which \"D5\" writes only", price.Detail);
        Assert.Equal(ZoneStatus.Drawn, render.Zones.Single(z => z.ZoneId == "name").Status);
        Assert.Equal($"price: {price.Detail}", render.WhyNotPrintable);
    }

    [Fact]
    public void AFormatThatWritesNoNumberIsWarnedOfWhenTheDesignLoads()
    {
        var (config, station, template) = Standard();
        Zone(template, "price").Text = "${price:Q2}";

        IReadOnlyList<ConfigIssue> issues = ConfigLoader.Validate(config);
        ConfigIssue warning = Assert.Single(issues, i => i.Where == "templates[standard].zones[price].text");
        Assert.Equal(IssueSeverity.Warning, warning.Severity);
        Assert.Contains("\"Q2\" is not a .NET number format", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(issues, i => i.Where.Contains("zones[datecode]", StringComparison.Ordinal)); // {packDate:yyjjj} is a date

        ZoneOutcome price = new LabelRenderer(config).Render(station, template, Almonds(), DateTime.Today).Zones.Single(z => z.ZoneId == "price");
        Assert.Equal(ZoneStatus.Refused, price.Status);
        Assert.Contains("\"Q2\" is not a .NET number format", price.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AWeightFormatThatHoldsItselfIsAnErrorAndRefusesItsZone()
    {
        var (config, station, template) = Standard();
        template.WeightFormats["FW"] = "{weight} net";

        ConfigIssue error = Assert.Single(ConfigLoader.Validate(config), i => i.Where == "templates[standard].weightFormats[FW]");
        Assert.Equal(IssueSeverity.Error, error.Severity);
        Assert.Contains("cannot hold {weight}", error.Message, StringComparison.Ordinal);

        ZoneOutcome weight = new LabelRenderer(config).Render(station, template, Almonds(), DateTime.Today).Zones.Single(z => z.ZoneId == "weight");
        Assert.Equal(ZoneStatus.Refused, weight.Status);
        Assert.Contains("refers to {weight}", weight.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AShelfLifePastTheCalendarRefusesItsZone()
    {
        var (config, station, template) = Standard();
        Zone(template, "datecode").Text = "Best by {bestBy:yyyy-MM-dd}";

        ZoneOutcome datecode = new LabelRenderer(config)
            .Render(station, template, Almonds(("shelfLifeDays", "1e9")), DateTime.Today)
            .Zones.Single(z => z.ZoneId == "datecode");
        Assert.Equal(ZoneStatus.Refused, datecode.Status);
        Assert.Equal("shelfLifeDays 1e9 runs past the last date a calendar holds", datecode.Detail);
    }

    [Fact]
    public void WhatHoldsAProductIsWhyItsLabelDoesNotPrint()
    {
        var (config, station, template) = Standard();
        Product almonds = Almonds();
        var held = new Product(
            almonds.Code,
            new Dictionary<string, string>(almonds.Fields, StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            [],
            ["the facts are from a copy 8 days old"]);

        LabelRender render = new LabelRenderer(config).Render(station, template, held, DateTime.Today);
        Assert.Empty(render.Problems);
        Assert.False(render.Printable);
        Assert.Equal("the facts are from a copy 8 days old", render.WhyNotPrintable);
        Assert.Null(new LabelRenderer(config).Render(station, template, almonds, DateTime.Today).WhyNotPrintable);
    }
}
