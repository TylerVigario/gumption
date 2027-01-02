using System.Text.Json.Nodes;
using Gumption.Configuration;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The package a Nutrition Facts panel goes on, given on the Design screen: what the boxes make
/// of it, and the layout a panel from Larder then prints in (D85).
/// </summary>
public sealed class PanelPackageScreenTests
{
    private static DesignerViewModel Open(TempFolder temp, string template = "nutrition-4x6")
    {
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == template);
        return design;
    }

    private static (string? Space, string? Surface) Written(DesignerViewModel design) =>
        (design.SelectedTemplate!.PanelSpace?.ToString(), design.SelectedTemplate.PackageSurface?.ToString());

    [Fact]
    public void AWidthAndAHeightMakeASpaceAndHalfOfOneDoesNot()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        Assert.Equal(("", "", "", null), (design.PanelSpaceWidth, design.PanelSpaceHeight, design.PanelSpaceResult, design.PanelSpaceError));

        design.PanelSpaceWidth = " 9in ";
        Assert.Equal(("9in", "Give both the width and the height.", null), (design.PanelSpaceWidth, design.PanelSpaceResult, design.PanelSpaceError));
        Assert.Equal((null, null), Written(design));
        Assert.False(design.IsDirty, "half a space is not one to save");
        design.TemplateNotes = "Another field, before the height";
        Assert.Equal("9in", design.PanelSpaceWidth);

        design.PanelSpaceHeight = "2.5in";
        Assert.Equal(("9in x 2.5in", null), Written(design));
        Assert.Equal("A panel that does not fit 9in x 2.5in upright may print on its side.", design.PanelSpaceResult);

        design.PanelSpaceHeight = "2.5";
        Assert.Contains("has no unit", design.PanelSpaceError, StringComparison.Ordinal);
        Assert.Equal(((null, null), "2.5", ""), (Written(design), design.PanelSpaceHeight, design.PanelSpaceResult));
        design.PanelSpaceHeight = "";
        Assert.Equal((null, "Give both the width and the height."), (design.PanelSpaceError, design.PanelSpaceResult));
        design.PanelSpaceWidth = "9";
        Assert.Contains("has no unit", design.PanelSpaceError, StringComparison.Ordinal);
        design.PanelSpaceWidth = "";
        Assert.Equal((null, ""), (design.PanelSpaceError, design.PanelSpaceResult));
    }

    [Theory]
    [InlineData("36 sq in", "36 sq in", "40 sq in or less: short forms may print, and the layouts for small packages where no other fits the package.")]
    [InlineData("40 sq in", "40 sq in", "40 sq in or less: short forms may print, and the layouts for small packages where no other fits the package.")]
    [InlineData("70 sq cm", "70 sq cm", "Less than 12 sq in: short forms may print, and the layouts for small packages.")]
    [InlineData("12 sq in", "12 sq in", "40 sq in or less: short forms may print, and the layouts for small packages where no other fits the package.")]
    [InlineData("54 sq in", "54 sq in", "More than 40 sq in: no short forms, and no layouts for small packages.")]
    public void ASurfaceSaysWhatItAllows(string typed, string written, string result)
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);

        design.PackageSurfaceText = typed;

        Assert.Equal(((null, written), result, null), (Written(design), design.PackageSurfaceResult, design.PackageSurfaceError));
        Assert.True(design.IsDirty);
    }

    [Fact]
    public void EachSizeIsItsOwnAndAWrongOneIsNotSaved()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        design.PackageSurfaceText = "36 sq in";
        design.PanelSpaceWidth = "9in";
        design.PanelSpaceHeight = "2.5in";
        Assert.Equal(("9in x 2.5in", "36 sq in"), Written(design));

        design.PackageSurfaceText = "36";
        Assert.Equal(("9in x 2.5in", null), Written(design));
        Assert.Contains("is not an area with its unit", design.PackageSurfaceError, StringComparison.Ordinal);
        Assert.Equal(("36", "", null), (design.PackageSurfaceText, design.PackageSurfaceResult, design.PanelSpaceError));

        design.PanelSpaceHeight = "3in"; // The other box's fault stays, and its text.
        Assert.Equal(("36", "9in x 3in"), (design.PackageSurfaceText, Written(design).Space));
        Assert.NotNull(design.PackageSurfaceError);

        design.PackageSurfaceText = "";
        Assert.Equal((null, ("9in x 3in", null)), (design.PackageSurfaceError, Written(design)));
    }

    [Fact]
    public async Task TheSizesAreSavedOpenedAgainAndUndone()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        design.PackageSurfaceText = "36 sq in";
        design.PanelSpaceWidth = "9in";
        design.PanelSpaceHeight = "2.5in";
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        string file = File.ReadAllText(design.SelectedTemplate!.SourceFile!);
        Assert.Contains("\"packageSurface\": \"36 sq in\"", file, StringComparison.Ordinal);
        Assert.Contains("\"panelSpace\": \"9in x 2.5in\"", file, StringComparison.Ordinal);

        TemplateSpec saved = design.SelectedTemplate;
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "product-4x6");
        Assert.Equal(("", "", ""), (design.PackageSurfaceText, design.PanelSpaceWidth, design.PanelSpaceHeight));
        design.SelectedTemplate = saved;
        Assert.Equal(("36 sq in", "9in", "2.5in"), (design.PackageSurfaceText, design.PanelSpaceWidth, design.PanelSpaceHeight));

        design.PanelSpaceHeight = "3in";
        design.PackageSurfaceText = "50 sq in";
        design.UndoCommand.Execute(null);
        Assert.Equal(("36 sq in", "3in"), (design.PackageSurfaceText, design.PanelSpaceHeight));
        design.UndoCommand.Execute(null);
        Assert.Equal("2.5in", design.PanelSpaceHeight);
        Assert.False(design.IsDirty);
    }

    /// <summary>What was typed for one design, and not taken, is not there on the next.</summary>
    [Fact]
    public void AnotherDesignStartsWithItsOwn()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        design.PanelSpaceWidth = "9";
        design.PackageSurfaceText = "small";
        Assert.NotNull(design.PanelSpaceError);
        Assert.NotNull(design.PackageSurfaceError);

        design.SelectedTemplate = design.Templates.Single(t => t.Id == "product-4x6");

        Assert.Equal(("", null), (design.PanelSpaceWidth, design.PanelSpaceError));
        Assert.Equal(("", null), (design.PackageSurfaceText, design.PackageSurfaceError));
    }

    /// <summary>The boxes are there for a design with a panel, which one gains and loses as its elements change.</summary>
    [Fact]
    public void OnlyADesignWithAPanelAsks() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        Assert.Equal((true, false), (design.HasPanel, design.HasPanelSpace)); // No station here has panels from Larder to lay out.
        design.PanelSpaceWidth = "9in";
        design.PanelSpaceHeight = "2in";
        Assert.True(design.HasPanelSpace, "one that is given can be taken out");
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "product-4x6");
        Assert.False(design.HasPanel);

        var raised = new List<string?>();
        design.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        design.AddElementCommand.Execute("NutritionFacts");
        Assert.True(design.HasPanel);
        await Waiting.Until(() => raised.Contains(nameof(DesignerViewModel.HasPanel)));
    });

    /// <summary>The Design screen of a station that reads Larder's file, whose almonds have a package this big, or one nobody has measured.</summary>
    private static DesignerViewModel OpenWithLarder(TempFolder temp, JsonObject? almonds)
    {
        string site = Sites.CopyStarter(temp.File("site"));
        File.WriteAllText(Path.Combine(site, "list.csv"), "itemNumber,name,price,uom,fixedWeight\n1001,ALMONDS RSTD,7.99,FW,8\n1010,COFFEE,12.99,FW,12\n");
        JsonNode larder = JsonNode.Parse(File.ReadAllText(Path.Combine(Repo.Root, "third_party", "larder-snapshot", "example.json")))!;
        JsonObject item = larder["items"]!.AsArray().First(i => (string?)i!["item"] == "1001")!.AsObject();
        item.Remove("package");
        if (almonds is not null)
        {
            item["package"] = almonds;
        }

        File.WriteAllText(Path.Combine(site, "north.json"), larder.ToJsonString());
        string file = Directory.GetFiles(Path.Combine(site, "stations")).Single();
        JsonNode station = JsonNode.Parse(File.ReadAllText(file))!;
        station["products"] = new JsonObject { ["path"] = "list.csv", ["facts"] = new JsonObject { ["table"] = "north.json", ["site"] = "north" } };
        File.WriteAllText(file, station.ToJsonString());
        TestStation running = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"));
        running.Clock.Now = new DateTime(2027, 1, 20, 12, 0, 0, DateTimeKind.Local);
        DesignerViewModel design = running.Design();
        design.Start(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "nutrition-4x6");
        design.SelectedProduct = design.Products.Single(p => p.Code == "1001");
        return design;
    }

    /// <summary>At a station that reads Larder's file the element says the layout it prints in, and a size given changes it.</summary>
    [Fact]
    public void AnElementSaysWhichLayoutLardersPanelPrintsIn() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = OpenWithLarder(temp, almonds: null);
        ZoneViewModel panel = design.Zones.Single(z => z.IsNutritionFacts);

        Assert.True(design.HasPanelSpace);
        await Waiting.Until(() => panel.PanelNote is { Length: > 0 });
        Assert.Contains(" For this product: Nutrition Facts, in the standard vertical display", panel.PanelNote, StringComparison.Ordinal);

        (panel.WidthText, panel.HeightText) = ("3.85in", "1.6in");
        await Waiting.Until(() => panel.Problem is not null);
        Assert.Contains("give the space it has for a panel, on the Design tab", panel.Problem, StringComparison.Ordinal);
        Assert.EndsWith("see the Design tab.", panel.PanelNote, StringComparison.Ordinal);

        design.PackageSurfaceText = "10 sq in";
        await Waiting.Until(() => panel.Problem is null);
        Assert.EndsWith(" For this product: Nutrition Facts, in the linear display: 10 nutrients, 4 vitamins and minerals.", panel.PanelNote, StringComparison.Ordinal);

        design.SelectedProduct = design.Products.Single(p => p.Code == "1010");
        await Waiting.Until(() => panel.PanelNote!.Contains("For this product, none prints: Larder's file says this package needs no panel", StringComparison.Ordinal));
        Assert.All(design.Zones.Where(z => !z.IsNutritionFacts), z => Assert.Equal("", z.PanelNote));
    });

    /// <summary>An item measured in Larder needs no size here, and one given here that is too small for it is said where it is typed for (D87).</summary>
    [Fact]
    public void AnItemMeasuredInLarderGoesByItsSizeThere() => OneThread.Run(async () =>
    {
        const string Counts = " Where Larder has an item's size, that one counts. If it is larger than this one, past a limit of the law, the label is refused.";
        using var temp = new TempFolder();
        DesignerViewModel design = OpenWithLarder(temp, new JsonObject { ["labelingSquareInches"] = "12.5", ["frontSquareInches"] = "48" });
        ZoneViewModel panel = design.Zones.Single(z => z.IsNutritionFacts);
        Assert.EndsWith(Counts, design.PackageSurfaceHelp, StringComparison.Ordinal);

        design.PackageSurfaceText = "11 sq in";
        await Waiting.Until(() => panel.Problem is not null);
        Assert.Equal("Larder's file has the surface of this package that can carry labeling as 12.5 sq in, and this design is for one of up to 11 sq in. The law treats the two differently (21 CFR 101.9(j)(13)): choose another design, or correct whichever is wrong", panel.Problem);
        design.PackageSurfaceText = "60 sq in";
        await Waiting.Until(() => panel.Problem is null);

        design.SelectedTemplate = design.Templates.Single(t => t.Id == "product-4x6");
        ZoneViewModel weight = design.Zones.Single(z => z.Id == "weight");
        await Waiting.Until(() => weight.LetterNote is { Length: > 0 });
        Assert.Equal("At least 3/16 in for this product: the front of its package is 48 sq in, as Larder has it (21 CFR 101.7(i)).", weight.LetterNote);
        Assert.Contains("Until its size is given here, in Larder or in a product's packageFront, ", design.FrontHelp, StringComparison.Ordinal);
        foreach (string shape in DesignerViewModel.FrontShapes.Skip(1))
        {
            design.FrontShape = shape;
            Assert.EndsWith(Counts, design.FrontHelp, StringComparison.Ordinal);
        }
    });

    /// <summary>Where no station reads Larder's file, nothing speaks of it.</summary>
    [Fact]
    public void NothingSpeaksOfLarderWhereNoStationReadsIt()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);

        Assert.DoesNotContain("Larder", design.PackageSurfaceHelp, StringComparison.Ordinal);
        foreach (string shape in DesignerViewModel.FrontShapes)
        {
            design.FrontShape = shape;
            Assert.DoesNotContain("Larder", design.FrontHelp, StringComparison.Ordinal);
        }
    }
}
