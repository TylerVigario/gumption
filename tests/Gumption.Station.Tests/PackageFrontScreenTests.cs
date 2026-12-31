using Gumption.Configuration;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The front of the package a design's label goes on, given on the Design screen: what the
/// boxes make of it, and what it comes to for the net weight (D79).
/// </summary>
public sealed class PackageFrontScreenTests
{
    private static DesignerViewModel Open(TempFolder temp, string template = "product-4x6")
    {
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == template);
        return design;
    }

    private static string? Written(DesignerViewModel design) => design.SelectedTemplate!.PackageFront?.ToString();

    [Fact]
    public void AWidthAndAHeightMakeAFrontAndHalfOfOneDoesNot()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        Assert.Equal(("Not given", false, string.Empty), (design.FrontShape, design.FrontIsGiven, design.FrontResult));

        design.FrontShape = "Flat";
        Assert.Equal((true, true, "Give both lengths."), (design.FrontIsGiven, design.FrontHasHeight, design.FrontResult));
        design.FrontAcross = "6in";
        Assert.Equal((null, null, "Give both lengths."), (Written(design), design.FrontError, design.FrontResult));
        Assert.False(design.IsDirty, "half a front is not one to save");

        design.TemplateNotes = "Another field, before the height";
        Assert.Equal(("Flat", "6in"), (design.FrontShape, design.FrontAcross));

        design.FrontHeight = " 9in ";
        Assert.Equal("6in x 9in", Written(design));
        Assert.Equal("A front of 54 sq in: the net weight's letters are at least 3/16 in tall (21 CFR 101.7(i)).", design.FrontResult);
        Assert.True(design.IsDirty);
    }

    [Fact]
    public void ALengthThatIsNoneSaysSoAndTheDesignHasNoFront()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        design.FrontShape = "Flat";
        design.FrontAcross = "6";
        Assert.Contains("has no unit", design.FrontError, StringComparison.Ordinal);
        design.FrontAcross = "6in";
        Assert.Null(design.FrontError);
        design.FrontHeight = "9in";

        design.FrontHeight = "9";
        Assert.Contains("has no unit", design.FrontError, StringComparison.Ordinal);
        Assert.Equal((null, "9", string.Empty), (Written(design), design.FrontHeight, design.FrontResult));
        design.FrontAcross = "6in"; // passed through on the way out, and left as it was
        Assert.Contains("has no unit", design.FrontError, StringComparison.Ordinal);

        design.FrontHeight = "9in";
        Assert.Equal((null, "6in x 9in"), (design.FrontError, Written(design)));

        design.FrontHeight = "";
        Assert.Equal((null, null), (design.FrontError, Written(design)));
    }

    /// <summary>A width is not the distance around a jar, so a change of shape asks for that again and keeps only the height.</summary>
    [Fact]
    public void AnotherShapeAsksForItsOwnLengths()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        design.FrontShape = "Flat";
        design.FrontAcross = "6in";
        design.FrontHeight = "4in";

        design.FrontShape = "Round";
        Assert.Equal((null, "", "4in"), (Written(design), design.FrontAcross, design.FrontHeight));
        Assert.Equal(("Distance around the package", "Package body height"), (design.FrontAcrossLabel, design.FrontHeightLabel));
        design.FrontAcross = "10in";
        Assert.Equal("10in around x 4in", Written(design));
        Assert.StartsWith("A front of 16 sq in: the net weight's letters are at least 1/8 in tall", design.FrontResult, StringComparison.Ordinal);

        design.FrontShape = "By area";
        Assert.Equal((null, "", "", false, "Give the area."), (Written(design), design.FrontAcross, design.FrontHeight, design.FrontHasHeight, design.FrontResult));
        design.FrontAcross = "350 sq cm";
        Assert.Equal("350 sq cm", Written(design));
        Assert.StartsWith("A front of 54.25 sq in", design.FrontResult, StringComparison.Ordinal);

        design.FrontShape = "Not given";
        Assert.Equal((null, false), (Written(design), design.FrontIsGiven));
        Assert.False(design.IsDirty, "back to as it was opened");
    }

    [Fact]
    public async Task AFrontIsSavedOpenedAgainAndUndone()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        design.FrontShape = "Round";
        design.FrontAcross = "10in";
        design.FrontHeight = "4in";
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        Assert.Contains("\"packageFront\": \"10in around x 4in\"", File.ReadAllText(design.SelectedTemplate!.SourceFile!), StringComparison.Ordinal);

        // Another design has its own, and coming back brings this one's.
        TemplateSpec saved = design.SelectedTemplate;
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "nutrition-4x6");
        Assert.Equal(("Not given", ""), (design.FrontShape, design.FrontAcross));
        design.SelectedTemplate = saved;
        Assert.Equal(("Round", "10in", "4in"), (design.FrontShape, design.FrontAcross, design.FrontHeight));

        // What was half typed for one design is not shown on another.
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "nutrition-4x6");
        design.FrontShape = "Flat";
        design.FrontAcross = "6in";
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "shelf-2x1");
        Assert.Equal(("Not given", ""), (design.FrontShape, design.FrontAcross));
        design.SelectedTemplate = saved;

        design.FrontHeight = "12in";
        design.UndoCommand.Execute(null);
        Assert.Equal(("10in", "4in", "10in around x 4in"), (design.FrontAcross, design.FrontHeight, Written(design)));
        design.RedoCommand.Execute(null);
        Assert.Equal(("12in", "10in around x 12in"), (design.FrontHeight, Written(design)));
        Assert.True(design.IsDirty);
    }

    /// <summary>A design whose weight nothing holds to a height, or that prints none, is told that its front does nothing.</summary>
    [Fact]
    public void AFrontThatDoesNothingSaysSo()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp, "shelf-2x1");
        design.FrontShape = "By area";
        design.FrontAcross = "54 sq in";
        Assert.Equal("No regulated element of this design prints a net weight or count, so this does nothing.", design.FrontResult);
    }

    [Fact]
    public void TheWeightsElementSaysWhatTheFrontAsksOfIt() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        ZoneViewModel weight = design.Zones.Single(z => z.Id == "weight");
        await Waiting.Until(() => weight.LetterNote is { Length: > 0 });
        Assert.EndsWith("which nothing gives yet: see the Design tab.", weight.LetterNote, StringComparison.Ordinal);
        Assert.Equal(string.Empty, design.Zones.Single(z => z.Id == "ingredients").LetterNote);

        design.FrontShape = "Flat";
        design.FrontAcross = "4in";
        design.FrontHeight = "6in";
        await Waiting.Until(() => weight.LetterNote!.StartsWith("At least", StringComparison.Ordinal));
        Assert.Equal("At least 1/8 in for this product: the front of its package is 24 sq in (21 CFR 101.7(i)).", weight.LetterNote);

        weight.MinLetterHeightText = "0.25in";
        await Waiting.Until(() => weight.LetterNote!.Length == 0);
    });

    /// <summary>The mark that has to be cleared by measuring a package is cleared by it, at the counter.</summary>
    [Fact]
    public void AFrontClearsTheStationsMark()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        LoadResult loaded = ConfigLoader.Load(Path.Combine(site, "gumption.jsonc"));
        TemplateSpec design = loaded.Config!.FindTemplate("product-4x6")!;
        Gumption.Data.Product bag = Gumption.Data.Product.FromFields("1", new Dictionary<string, string>
        {
            ["name"] = "Bag", ["price"] = "1.00", ["uom"] = "FW", ["fixedWeight"] = "7", ["ingredients"] = "Almonds.", ["allergens"] = "Contains: Tree Nuts (Almonds).",
        });
        StationProfile station = loaded.Config.Stations[0];
        station.Values["packagedAt"] = "Packed by Test, Anytown, CA 90000";

        Assert.Equal(PreflightStatus.Review, Preflight.Run(loaded.Config, station, [bag], design).Single().Status);
        design.PackageFront = PackageFront.TryParse("4in x 6in", out PackageFront? front, out _) ? front : null;
        PreflightRow row = Preflight.Run(loaded.Config, station, [bag], design).Single();
        Assert.True(row.Status == PreflightStatus.Ok, string.Join(" | ", row.Findings));
    }
}
