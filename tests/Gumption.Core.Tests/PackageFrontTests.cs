using System.Text.Json;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Gumption.Typography;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// The size of a package's front, and the least height it gives a net quantity's letters:
/// 21 CFR 101.1 measures it and 101.7(i) sets the height from it (D79).
/// </summary>
public sealed class PackageFrontTests
{
    [Theory]
    [InlineData("6in x 9in", PackageFrontShape.Flat, 54, "6in x 9in")]
    [InlineData("6 x 9 in", PackageFrontShape.Flat, 54, "6in x 9in")]
    [InlineData("6inx9in", PackageFrontShape.Flat, 54, "6in x 9in")]
    [InlineData(" 127mm X 5in ", PackageFrontShape.Flat, 25, "127mm x 5in")]
    [InlineData("152.4 × 228.6 mm", PackageFrontShape.Flat, 54, "152.4mm x 228.6mm")]
    [InlineData("10in around x 4in", PackageFrontShape.Round, 16, "10in around x 4in")]
    [InlineData("4in x 10in Around", PackageFrontShape.Round, 16, "10in around x 4in")]
    [InlineData("10 around x 4 in", PackageFrontShape.Round, 16, "10in around x 4in")]
    [InlineData("54 sq in", PackageFrontShape.Area, 54, "54 sq in")]
    [InlineData("54.5 SQ. IN.", PackageFrontShape.Area, 54.5, "54.5 sq in")]
    [InlineData("645.16sq cm", PackageFrontShape.Area, 100, "645.16 sq cm")]
    public void AFrontIsReadAndWrittenBack(string text, PackageFrontShape shape, double squareInches, string written)
    {
        Assert.True(PackageFront.TryParse(text, out PackageFront? front, out string? error), error);

        Assert.Equal(shape, front!.Shape);
        Assert.Equal(squareInches, front.SquareInches);
        Assert.Equal(written, front.ToString());
        Assert.True(PackageFront.TryParse(written, out PackageFront? again, out _));
        Assert.Equal(front, again);
    }

    [Theory]
    [InlineData("", "is not the size of a package's front")]
    [InlineData("large", "is not the size of a package's front")]
    [InlineData("54", "is not the size of a package's front")]
    [InlineData("54in", "is not the size of a package's front")]
    [InlineData("0 sq in", "is not the size of a package's front")]
    [InlineData("6 x 9", "has no unit")]
    [InlineData("6in x 9", "has no unit")]
    [InlineData("6ft x 9in", "unknown unit")]
    [InlineData("0in x 9in", "more than 0")]
    [InlineData("6in x -9in", "more than 0")]
    [InlineData("6in x 9in x 2in", "more than two lengths")]
    [InlineData("10in around x 4in around", "has no height")]
    public void WhatIsNoFrontIsRefusedAndSaysWhy(string text, string says)
    {
        Assert.False(PackageFront.TryParse(text, out PackageFront? front, out string? error));
        Assert.Null(front);
        Assert.Contains(says, error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2in x 2.5in", "1/16")] // 5
    [InlineData("2in x 2.51in", "1/8")]
    [InlineData("127mm x 127mm", "1/8")] // 25, and not a hair over from converting
    [InlineData("5in x 5.01in", "3/16")]
    [InlineData("8in x 12in", "3/16")] // NIST SP 1020's cat litter, 96 sq in
    [InlineData("10in x 10.01in", "1/4")]
    [InlineData("20in x 20in", "1/4")]
    [InlineData("20in x 20.1in", "1/2")]
    [InlineData("10in around x 2in", "1/8")] // Handbook 130's can, 8 sq in, not the 20 of its side
    public void TheLeastHeightIsThe101Point7iOneForTheFrontsArea(string front, string height)
    {
        Assert.Equal(height, LetterMinimum.FractionOn(Front(front)));
    }

    /// <summary>
    /// The front raises the weight line and nothing else, by its own or the product's; what
    /// is said of a letter height beside it may only raise it more.
    /// </summary>
    [Theory]
    [InlineData(null, null, null, null, 1.0 / 16, false)]
    [InlineData("6in x 9in", null, null, null, 3.0 / 16, true)]
    [InlineData(null, "6in x 9in", null, null, 3.0 / 16, true)]
    [InlineData("6in x 9in", "4in x 6in", null, null, 1.0 / 8, true)] // the product's own package, smaller
    [InlineData("4in x 6in", "10in x 12in", null, null, 1.0 / 4, true)] // or larger
    [InlineData("6in x 9in", null, "0.125in", null, 3.0 / 16, true)]
    [InlineData("6in x 9in", null, "0.25in", null, 1.0 / 4, true)]
    [InlineData("6in x 9in", null, null, "0.125in", 3.0 / 16, true)]
    [InlineData("6in x 9in", null, "0.25in", "0.1875in", 3.0 / 16, true)]
    [InlineData(null, null, "0.125in", null, 1.0 / 8, true)]
    [InlineData("2in x 2in", null, null, null, 1.0 / 16, true)] // small, and known to be
    public void TheHighestOfWhatIsSaidIsTheMinimum(string? design, string? product, string? element, string? productHeight, double inches, bool said)
    {
        TemplateSpec template = Fixture.Load().FindTemplate("standard")!;
        template.PackageFront = design is null ? null : Front(design);
        ZoneSpec weight = Weight(template);
        weight.MinLetterHeight = element is null ? null : Length.Parse(element);
        weight.MinLetterHeightField = "minHeight";

        LetterMinimum? minimum = LetterMinimum.For(weight, template, Bag(product, productHeight), out string? problem);

        Assert.Null(problem);
        Assert.Equal(inches, minimum!.Height.ToInches(), 9);
        Assert.Equal(said, minimum.IsSaid);

        LetterMinimum ingredients = LetterMinimum.For(template.Zones.Single(z => z.Id == "ingredients"), template, Bag(product, productHeight), out _)!;
        Assert.Equal((ComplianceRule.MinimumLetterHeight, false, null), (ingredients.Height, ingredients.IsSaid, ingredients.Front));
    }

    /// <summary>A line printing the weight in the design's own words is held to the front for a product that has a weight, and is no net quantity for one that has none.</summary>
    [Theory]
    [InlineData("8", 3.0 / 16)]
    [InlineData("assorted", 1.0 / 16)]
    public void AWeightInTheDesignsOwnWordsIsHeldToTheFront(string fixedWeight, double inches)
    {
        TemplateSpec template = Fixture.Load().FindTemplate("standard")!;
        template.PackageFront = Front("6in x 9in");
        ZoneSpec weight = Weight(template);
        weight.Text = "Net Wt {fixedWeight} oz";
        Product product = Product.FromFields("1", new Dictionary<string, string> { ["fixedWeight"] = fixedWeight });

        Assert.Equal(inches, LetterMinimum.For(weight, template, product, out _)!.Height.ToInches(), 9);
    }

    /// <summary>What the preflight's table of what fits is worked out from, before there is a product.</summary>
    [Fact]
    public void ADesignsOwnMinimumTakesInItsFront()
    {
        TemplateSpec template = Fixture.Load().FindTemplate("standard")!;
        template.PackageFront = Front("6in x 9in");

        Assert.Equal(3.0 / 16, LetterMinimum.OfDesign(Weight(template), template).Height.ToInches(), 9);
        Assert.Equal(ComplianceRule.MinimumLetterHeight, LetterMinimum.OfDesign(template.Zones.Single(z => z.Id == "ingredients"), template).Height);
    }

    [Fact]
    public void TheWeightPrintsAsTallAsItsPackagesFrontNeedsOrIsRefusedAndSaysWhy()
    {
        (LabelConfig config, StationProfile station, TemplateSpec design) = Standard();
        ZoneSpec weight = Weight(design);
        weight.Height = Length.Parse("1in"); // two lines of it, at 3/16"
        design.PackageFront = Front("6in x 9in");

        ZoneOutcome drawn = Render(config, station, design).Zones.Single(z => z.ZoneId == "weight");
        Assert.Equal(ZoneStatus.Drawn, drawn.Status);
        Points small = Floor(config, station, design, "2in x 2in");
        Assert.InRange(drawn.Floor!.Value.Value / small.Value, 2.9, 3.1); // 3/16" to 1/16", in whole dots

        weight.Height = Length.Parse("0.2in");
        LabelRender refused = Render(config, station, design);
        Assert.False(refused.Printable);
        ZoneOutcome outcome = refused.Zones.Single(z => z.ZoneId == "weight");
        Assert.Equal(ZoneStatus.Refused, outcome.Status);
        Assert.EndsWith("The package's front, 6in x 9in (54 sq in), needs letters at least 3/16\" tall (21 CFR 101.7(i)).", outcome.Detail, StringComparison.Ordinal);

        // The same box is tall enough on a small package, and what refuses it there says no more than before.
        design.PackageFront = Front("2in x 2in");
        Assert.True(Render(config, station, design).Printable);
        weight.Height = Length.Parse("0.05in");
        Assert.DoesNotContain("package", Render(config, station, design).Zones.Single(z => z.ZoneId == "weight").Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AFrontNobodyHasGivenIsListedWhateverTheDesign()
    {
        (LabelConfig config, StationProfile station, TemplateSpec design) = Standard();

        PreflightRow unsaid = Preflight.Run(config, station, [Bag(null, null)], design).Single();
        string finding = Assert.Single(unsaid.Findings);
        Assert.Equal(PreflightStatus.Review, unsaid.Status);
        Assert.StartsWith("weight: the size of the package's front is not given, so ", finding, StringComparison.Ordinal);
        Assert.EndsWith("(21 CFR 101.7(i)); give the design its package's front, or the product its packageFront, such as \"6in x 9in\"", finding, StringComparison.Ordinal);
        Assert.Equal("weight: the size of the package's front is not given", Preflight.Brief(finding));

        Assert.Empty(Preflight.Run(config, station, [Bag("2in x 2in", null)], design).Single().Findings);
        design.PackageFront = Front("2in x 2in");
        Assert.Empty(Preflight.Run(config, station, [Bag(null, null)], design).Single().Findings);
    }

    [Fact]
    public void AProductsFrontThatCannotBeReadRefusesItsLabel()
    {
        (LabelConfig config, StationProfile station, TemplateSpec design) = Standard();
        design.PackageFront = Front("2in x 2in");

        PreflightRow row = Preflight.Run(config, station, [Bag("6 x 9", null)], design).Single();

        Assert.Equal(PreflightStatus.Blocked, row.Status);
        Assert.Contains(row.Findings, f => f.StartsWith("weight: product field \"packageFront\": \"6 x 9\" is not the size of a package's front: ", StringComparison.Ordinal));
    }

    /// <summary>A front sets the net quantity's letters alone, so on a design where no regulated element prints one it is said to do nothing.</summary>
    [Fact]
    public void AFrontThatNothingReadsIsWarnedOf()
    {
        const string told = "so it does nothing";
        Assert.DoesNotContain(Issues(d => d.PackageFront = Front("6in x 9in")), i => i.Message.Contains(told, StringComparison.Ordinal));
        ConfigIssue issue = Assert.Single(Issues(d =>
        {
            d.PackageFront = Front("6in x 9in");
            ZoneSpec weight = Weight(d);
            weight.Regulated = false;
            weight.MinSize = Length.Parse("6pt");
        }), i => i.Message.Contains(told, StringComparison.Ordinal));
        Assert.Equal((IssueSeverity.Warning, true), (issue.Severity, issue.Where.EndsWith("packageFront", StringComparison.Ordinal)));
    }

    [Fact]
    public void ADesignsFrontIsKeptInItsFileAndABadOneIsNotLoaded()
    {
        TemplateSpec design = Fixture.Load().FindTemplate("standard")!;
        Assert.DoesNotContain("packageFront", DesignStore.Serialize(design), StringComparison.Ordinal);
        design.PackageFront = Front("10 around x 4 in");
        Assert.Contains("\"packageFront\": \"10in around x 4in\"", DesignStore.Serialize(design), StringComparison.Ordinal);
        Assert.Equal(design.PackageFront, DesignStore.Clone(design).PackageFront);

        foreach (string bad in new[] { "\"6 x 9\"", "54", "{}" })
        {
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PackageFront>(bad, ConfigLoader.JsonOptions));
        }
    }

    [Fact]
    public void AStationIsAskedForAProductsFrontOnlyWhereADesignReadsIt()
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        Assert.Contains(PackageFront.Field, DesignFields.ProductFields(config, station));

        config.Templates.RemoveAll(t => t.Id == "standard");
        Assert.DoesNotContain(PackageFront.Field, DesignFields.ProductFields(config, station));
    }

    private static PackageFront Front(string text) =>
        PackageFront.TryParse(text, out PackageFront? front, out string? error) ? front! : throw new FormatException(error);

    private static ZoneSpec Weight(TemplateSpec template) => template.Zones.Single(z => z.Id == "weight");

    private static (LabelConfig, StationProfile, TemplateSpec) Standard()
    {
        LabelConfig config = Fixture.Load();
        return (config, config.FindStation("north")!, config.FindTemplate("standard")!);
    }

    /// <summary>What the loader says of the fixture with its standard design changed.</summary>
    private static IReadOnlyList<ConfigIssue> Issues(Action<TemplateSpec> change)
    {
        LabelConfig config = Fixture.Load();
        change(config.FindTemplate("standard")!);
        return ConfigLoader.Validate(config);
    }

    private static LabelRender Render(LabelConfig config, StationProfile station, TemplateSpec design) =>
        new LabelRenderer(config).Render(station, design, Bag(null, null), new DateTime(2026, 12, 31), rasterize: false);

    private static Points Floor(LabelConfig config, StationProfile station, TemplateSpec design, string front)
    {
        PackageFront? was = design.PackageFront;
        design.PackageFront = Front(front);
        Points floor = Render(config, station, design).Zones.Single(z => z.ZoneId == "weight").Floor!.Value;
        design.PackageFront = was;
        return floor;
    }

    private static Product Bag(string? front, string? minHeight)
    {
        var fields = new Dictionary<string, string>
        {
            ["name"] = "Test Bag",
            ["price"] = "9.99",
            ["uom"] = "FW",
            ["fixedWeight"] = "7",
            ["ingredients"] = "Almonds.",
            ["allergens"] = "Contains: Tree Nuts (Almonds).",
        };
        if (front is not null)
        {
            fields[PackageFront.Field] = front;
        }

        if (minHeight is not null)
        {
            fields["minHeight"] = minHeight;
        }

        return Product.FromFields("900001", fields);
    }
}
