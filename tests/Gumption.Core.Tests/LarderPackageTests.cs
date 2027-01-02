using System.Text.Json.Nodes;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Nutrition;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// How big an item's package is, from Larder's file (D87): it sets how tall the net weight is and
/// which layouts a panel may have, in place of the design's, and a label whose sizes do not agree
/// is refused.
/// </summary>
public sealed class LarderPackageTests
{
    private const string Items = "code,name,price,uom,net_wt,count,front,surface\n" +
        "1001,ALMONDS 8OZ,7.99,FW,8,,{0},{1}\n1002,ALMONDS 2.5OZ,2.99,FW,2.5,,{0},{1}\n1003,ALMONDS,9.99,LB,,,,\n1007,MINTS,2.99,FW,2,24,{0},{1}\n1010,COFFEE,12.99,FW,12,,{0},{1}\n0012,GIFT CARD,25,EA,,,{0},{1}\n";

    private static LarderStore Store(Action<JsonNode>? change = null, string front = "", string surface = "")
    {
        var store = new LarderStore(change, string.Format(System.Globalization.CultureInfo.InvariantCulture, Items, front, surface), measured: true);
        foreach ((string field, string column) in new[] { ("count", "count"), ("packageFront", "front"), ("packageSurface", "surface") })
        {
            store.Station.Products.Columns[field] = column;
        }

        return store;
    }

    /// <summary>An item as if it had been measured to be this big; null for not at all.</summary>
    private static Action<JsonNode> Measured(string item, string? front = null, string? surface = null) => file =>
    {
        var package = new JsonObject();
        if (front is not null)
        {
            package["frontSquareInches"] = front;
        }

        if (surface is not null)
        {
            package["labelingSquareInches"] = surface;
        }

        file.Item(item)["package"] = package;
    };

    /// <summary>A label with the weight and a panel, both with room for the largest there is.</summary>
    private static TemplateSpec Design(LabelConfig config, string? front = null, string? surface = null, string? space = null, string panel = "4in x 6in")
    {
        config.Stocks.RemoveAll(s => s.Id == "whole");
        config.Stocks.Add(new StockSpec { Id = "whole", Name = "Whole", Width = Length.Parse("9in"), Height = Length.Parse("11in") });
        TemplateSpec standard = config.FindTemplate("standard")!;
        var design = new TemplateSpec { Id = "whole", Name = "Whole", StockId = "whole" };
        ZoneSpec weight = DesignStore.Clone(standard.Zones.Single(z => z.Id == "weight"));
        (weight.Text, weight.X, weight.Y, weight.Width, weight.Height) = ("{netQuantity:upper lb-oz grams}", Length.Zero, Length.Parse("9in"), Length.Parse("9in"), Length.Parse("1.5in"));
        design.Zones.Add(weight);
        ZoneSpec says = DesignStore.Clone(standard.Zones.Single(z => z.Id == "ingredients"));
        (says.Text, says.X, says.Y, says.Width, says.Height) = ("{statements}\n{ingredients}\n{allergens}\n{warnings}", Length.Zero, Length.Parse("7in"), Length.Parse("9in"), Length.Parse("1.5in"));
        design.Zones.Add(says);
        string[] size = panel.Split(" x ");
        design.Zones.Add(new ZoneSpec
        {
            Id = "panel", Type = ZoneType.NutritionFacts, Panel = "facts.panel", PanelGraphics = PanelGraphicsNames.AppendixB,
            X = Length.Zero, Y = Length.Zero, Width = Length.Parse(size[0]), Height = Length.Parse(size[1]),
            Face = new FaceConfig { Family = "Arial", ExpectFile = "arial.ttf" },
            BoldFace = new FaceConfig { Family = "Arial", Weight = "Bold", ExpectFile = "arialbd.ttf" },
        });
        Assert.True(front is null || PackageFront.TryParse(front, out PackageFront? _, out _));
        design.PackageFront = PackageFront.TryParse(front, out PackageFront? ofFront, out _) ? ofFront : null;
        design.PackageSurface = PackageSurface.TryParse(surface, out PackageSurface? ofSurface, out _) ? ofSurface : null;
        design.PanelSpace = PanelSpace.TryParse(space, out PanelSpace? ofSpace, out _) ? ofSpace : null;
        config.Templates.RemoveAll(t => t.Id == design.Id);
        config.Templates.Add(design);
        config.ResolveStocks();
        return design;
    }

    private static LabelRender Render(LarderStore store, string code, TemplateSpec design, DateTime? day = null) =>
        new LabelRenderer(store.Config).Render(store.Station, design, store.Product(code), day ?? LarderStore.Day, rasterize: false);

    private static ZoneOutcome Zone(LabelRender label, string id) => label.Zones.Single(z => z.ZoneId == id);

    private static LetterMinimum? Letters(LabelRender label, out string? problem) =>
        LetterMinimum.For(label.Template.Zones.Single(z => z.Id == "weight"), label.Template, label.Product, out problem);

    // ---- the file ----

    [Fact]
    public void TheFileSaysHowBigAPackageIsWhereSomebodyMeasuredIt()
    {
        LarderFile file = LarderFile.Read(File.ReadAllBytes(LarderStore.Example));

        Assert.Equal(new LarderPackage("96", "48"), file.Entries("1001").Single().Package);
        Assert.Equal(new LarderPackage(null, "40"), file.Entries("1010").Single().Package);
        Assert.Null(file.Entries("1003").Single().Package);
    }

    // ---- the net weight ----

    /// <summary>An item's own front counts, in the place of a design's larger one or of none.</summary>
    [Theory]
    [InlineData("1001", null, "3/16")] // 48 sq in
    [InlineData("1002", null, "1/8")] // 19.25
    [InlineData("1007", null, "1/16")] // 4.75
    [InlineData("1002", "6in x 9in", "1/8")]
    [InlineData("1007", "20in x 30in", "1/16")]
    [InlineData("1001", "6in x 9in", "3/16")]
    [InlineData("1001", "10in x 5in", "3/16")]
    public void TheWeightIsAsTallAsTheItemsOwnFrontNeeds(string code, string? design, string inches)
    {
        using LarderStore store = Store();

        TemplateSpec whole = Design(store.Config, front: design);
        whole.Zones.RemoveAll(z => z.Id == "panel"); // One of them is not approved yet.
        LabelRender label = Render(store, code, whole);

        Assert.Null(label.WhyNotPrintable);
        LetterMinimum minimum = Letters(label, out string? problem)!;
        Assert.Equal((null, true), (problem, minimum.IsSaid));
        Assert.Equal(inches, Fraction(minimum.Height.ToInches()));
        Assert.DoesNotContain(Preflight.Findings(label, ownDesign: false), f => f.Contains("front is not given", StringComparison.Ordinal));
    }

    private static string Fraction(double inches) => inches switch { 1.0 / 16 => "1/16", 1.0 / 8 => "1/8", 3.0 / 16 => "3/16", 1.0 / 4 => "1/4", 1.0 / 2 => "1/2", _ => $"{inches}" };

    /// <summary>One nobody has measured goes by the product's own field, and then by the design, as before.</summary>
    [Theory]
    [InlineData("", null, null)]
    [InlineData("", "6in x 9in", "3/16")]
    [InlineData("2in x 2in", "6in x 9in", "1/16")]
    public void AnItemNobodyMeasuredGoesByTheSizesGivenHere(string product, string? design, string? inches)
    {
        using LarderStore store = Store(f => f.Item("1001").AsObject().Remove("package"), front: product);

        LabelRender label = Render(store, "1001", Design(store.Config, front: design));

        LetterMinimum minimum = Letters(label, out _)!;
        Assert.Equal(inches is not null, minimum.IsSaid);
        Assert.Equal(inches ?? "1/16", Fraction(minimum.Height.ToInches()));
        string? unsaid = Preflight.Findings(label, ownDesign: false).FirstOrDefault(f => f.Contains("front is not given", StringComparison.Ordinal));
        Assert.Equal(inches is null, unsaid is not null);
        if (unsaid is not null)
        {
            Assert.EndsWith("; give it in Larder, or give the design its package's front, or the product its packageFront, such as \"6in x 9in\"", unsaid, StringComparison.Ordinal);
        }
    }

    /// <summary>The law's limits on the front, at each: two sizes of one package may differ between them, and not across one.</summary>
    [Theory]
    [InlineData("5", "5.01 sq in", false)]
    [InlineData("5", "4 sq in", true)]
    [InlineData("25", "24 sq in", true)]
    [InlineData("25.01", "25 sq in", false)]
    [InlineData("25", "26 sq in", false)]
    [InlineData("53.9", "6in x 9in", true)]
    [InlineData("99", "100 sq in", true)]
    [InlineData("101", "100 sq in", false)]
    [InlineData("99", "101 sq in", false)]
    [InlineData("400", "101 sq in", true)]
    [InlineData("400.01", "400 sq in", false)]
    [InlineData("399", "401 sq in", false)]
    [InlineData("25", "161.2 sq cm", true)] // 24.99 sq in
    public void TheProductsOwnFrontHasToAgreeWithLardersEitherWayRound(string larder, string product, bool agree)
    {
        using LarderStore store = Store(Measured("1001", front: larder), front: product);

        LabelRender label = Render(store, "1001", Design(store.Config, front: "1in x 1in")); // The design's is not this product's, which has its own.

        Assert.Equal(agree, label.WhyNotPrintable is null);
        if (!agree)
        {
            Assert.Equal(ZoneStatus.Refused, Zone(label, "weight").Status);
            Assert.StartsWith($"Larder's file has the front of this package as {larder} sq in, and the product's packageFront is ", Zone(label, "weight").Detail, StringComparison.Ordinal);
            Assert.EndsWith(". The law treats the two differently (21 CFR 101.7(i)): correct whichever is wrong", Zone(label, "weight").Detail, StringComparison.Ordinal);
        }
    }

    /// <summary>A design's front is the largest it goes on, so only a larger item is no package of it.</summary>
    [Theory]
    [InlineData("48", "6in x 9in", true)]
    [InlineData("4", "6in x 9in", true)]
    [InlineData("99.99", "6in x 9in", true)]
    [InlineData("101", "6in x 9in", false)]
    [InlineData("25.5", "5in x 5in", false)]
    public void ADesignIsForPackagesUpToTheOneItNames(string larder, string design, bool prints)
    {
        using LarderStore store = Store(Measured("1001", front: larder));

        LabelRender label = Render(store, "1001", Design(store.Config, front: design));

        Assert.Equal(prints, label.WhyNotPrintable is null);
        if (!prints)
        {
            Assert.Equal(
                $"Larder's file has the front of this package as {larder} sq in, and this design is for one of up to {design} ({(design == "5in x 5in" ? 25 : 54)} sq in). The law treats the two differently (21 CFR 101.7(i)): choose another design, or correct whichever is wrong",
                Zone(label, "weight").Detail);
        }
    }

    /// <summary>A label that prints no net quantity has no letters for the front to set.</summary>
    [Fact]
    public void ALabelWithNoWeightAsksNothingOfTheFront()
    {
        using LarderStore store = Store(Measured("1001", front: "101"), front: "4 sq in");
        TemplateSpec design = Design(store.Config, front: "1in x 1in");
        design.Zones.RemoveAll(z => z.Id == "weight");

        Assert.Null(Render(store, "1001", design).WhyNotPrintable);
    }

    // ---- the panel ----

    /// <summary>Less than 12 sq in may have the small displays wherever they fit, and 40 or less the short forms, by the item's own surface.</summary>
    [Theory]
    [InlineData("11.99", null, null, "the linear display")]
    [InlineData("11.99", "36 sq in", null, "the linear display")] // The design's largest.
    [InlineData("12", null, null, null)]
    [InlineData("12", "11 sq in", null, null)]
    [InlineData("38", null, "3.5in x 2.5in", "the linear display")]
    [InlineData("40", "60 sq in", "3.5in x 2.5in", "the linear display")]
    [InlineData("40.01", null, "3.5in x 2.5in", null)]
    public void APanelsLayoutGoesByTheItemsOwnSurface(string larder, string? design, string? space, string? display)
    {
        using LarderStore store = Store(Measured("1001", surface: larder));

        ZoneOutcome panel = Zone(Render(store, "1001", Design(store.Config, surface: design, space: space, panel: "4in x 1.6in")), "panel");

        Assert.Equal(display is null ? ZoneStatus.Refused : ZoneStatus.Drawn, panel.Status);
        if (display is not null)
        {
            Assert.StartsWith($"Nutrition Facts, in {display}:", panel.Text, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("11.5", "11.9 sq in", null, true)]
    [InlineData("11.5", "12 sq in", null, false)]
    [InlineData("12", "11.9 sq in", null, false)]
    [InlineData("39", "41 sq in", null, false)]
    [InlineData("41", "39 sq in", null, false)]
    [InlineData("12", "40 sq in", null, true)]
    [InlineData("41", "300 sq in", null, true)]
    [InlineData("11.5", "", "36 sq in", true)]
    [InlineData("39", "", "60 sq in", true)]
    [InlineData("41", "", "40 sq in", false)]
    [InlineData("12", "", "11.9 sq in", false)]
    public void ASurfaceHasToAgreeAsAFrontDoes(string larder, string product, string? design, bool agree)
    {
        using LarderStore store = Store(Measured("1001", surface: larder), surface: product);

        LabelRender label = Render(store, "1001", Design(store.Config, surface: design));

        Assert.Equal(agree, label.WhyNotPrintable is null);
        if (!agree)
        {
            string other = product.Length > 0 ? $"the product's packageSurface is {product}" : $"this design is for one of up to {design}";
            Assert.Equal(
                $"Larder's file has the surface of this package that can carry labeling as {larder} sq in, and {other}. The law treats the two differently (21 CFR 101.9(j)(13)): {(product.Length > 0 ? "correct" : "choose another design, or correct")} whichever is wrong",
                Zone(label, "panel").Detail);
        }
    }

    /// <summary>Of two sizes that agree, Larder's is the one the label goes by and a person is told.</summary>
    [Fact]
    public void OfTwoThatAgreeLardersIsTaken()
    {
        using LarderStore store = Store(Measured("1001", front: "53.9", surface: "50"), front: "6in x 9in", surface: "60 sq in");
        LabelRender label = Render(store, "1001", Design(store.Config, front: "7in x 9in", surface: "70 sq in"));

        Assert.Equal("53.9 sq in", PackageSizes.Front(label.Template, label.Product, out _)?.ToString());
        Assert.Equal("50 sq in", PackageSizes.Surface(label.Template, label.Product, out _)?.ToString());
    }

    /// <summary>One size says nothing of the other: a front is not the surface, and the space a panel has is Gumption's alone to know.</summary>
    [Fact]
    public void EachSizeIsItsOwn()
    {
        using LarderStore store = Store(Measured("1001", front: "4"));
        LabelRender label = Render(store, "1001", Design(store.Config, surface: "36 sq in", space: "9in x 2.5in"));
        PanelPackage package = PanelPackage.Of(label.Template, label.Product, out _)!;

        Assert.Equal(("36 sq in", "9in x 2.5in"), (package.Surface?.ToString(), package.Space?.ToString()));
        Assert.Equal("4 sq in", PackageSizes.Front(label.Template, label.Product, out _)?.ToString());
    }

    // ---- a package with no panel ----

    private static void SmallPackage(JsonNode file)
    {
        JsonNode exempt = file.Version("coffee-beans")["panels"]![0]!.DeepClone();
        exempt["contents"] = file.Version("roasted-almonds")["panels"]![0]!["contents"]!.DeepClone();
        (exempt["because"], exempt["says"], exempt["contact"]) = ("small_package", "Its package has less than 12 sq in for labeling.", "For nutrition information, call 555-0100.");
        file.Version("roasted-almonds")["panels"]![0] = exempt;
    }

    /// <summary>Said of the product, so that a design that hides the element of one with no panel cannot hide it.</summary>
    [Theory]
    [InlineData("11.5", "", null, null)]
    [InlineData("11.5", "", "60 sq in", null)] // The design's largest.
    [InlineData("11.5", "60 sq in", null, "and the product's packageSurface is 60 sq in. The law treats the two differently (21 CFR 101.9(j)(13)): correct whichever is wrong")]
    [InlineData("12", "", null, "and this package has 12 sq in: correct whichever is wrong")]
    [InlineData(null, "", null, "and nothing says how much this package has: give it in Larder")]
    [InlineData(null, "", "11 sq in", null)]
    [InlineData(null, "11 sq in", "60 sq in", null)]
    public void APanelLeftOffGoesByTheItemsOwnSurface(string? larder, string product, string? design, string? why)
    {
        using LarderStore store = Store(f => { SmallPackage(f); Measured("1001", surface: larder)(f); }, surface: product);

        foreach (string? when in new[] { null, "{facts.panel}" })
        {
            TemplateSpec whole = Design(store.Config, surface: design);
            whole.Zones.Single(z => z.Id == "panel").When = when;
            LabelRender label = Render(store, "1001", whole);

            Assert.Equal(why is null, label.WhyNotPrintable is null);
            if (why is not null)
            {
                Assert.EndsWith(why, Assert.Single(label.Holds), StringComparison.Ordinal);
            }
        }
    }

    // ---- which entry, and what is no size ----

    /// <summary>An item number may be another package from a day on.</summary>
    [Theory]
    [InlineData("2027-01-20", "3/16")]
    [InlineData("2027-02-01", "1/4")]
    public void TheSizeIsTheOneOfTheDay(string day, string inches)
    {
        using LarderStore store = Store(f =>
        {
            JsonNode later = f.Item("1001").DeepClone();
            later["from"] = "2027-02-01";
            later["package"] = new JsonObject { ["frontSquareInches"] = "120" };
            f["items"]!.AsArray().Add(later);
        });

        LabelRender label = Render(store, "1001", Design(store.Config), DateTime.Parse(day, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(inches, Fraction(Letters(label, out _)!.Height.ToInches()));
    }

    /// <summary>A figure that is none stops the labels that go by it, and is never taken for one nobody gave.</summary>
    [Theory]
    [InlineData("0")]
    [InlineData("-4")]
    [InlineData("48 sq in")]
    [InlineData("6in x 9in")]
    [InlineData("large")]
    [InlineData("")]
    public void WhatIsNoSizeStopsTheLabel(string text)
    {
        using LarderStore store = Store(Measured("1001", front: text, surface: text));

        LabelRender label = Render(store, "1001", Design(store.Config, front: "6in x 9in", surface: "36 sq in"));

        Assert.Equal($"Larder's file has the front of this package as \"{text}\", which is no area in square inches: correct it in Larder", Zone(label, "weight").Detail);
        Assert.Equal($"Larder's file has the surface of this package that can carry labeling as \"{text}\", which is no area in square inches: correct it in Larder", Zone(label, "panel").Detail);
        Assert.Null(Render(store, "1002", Design(store.Config, front: "6in x 9in", surface: "60 sq in")).WhyNotPrintable);
    }

    [Fact]
    public void AProductsFieldThatCannotBeReadIsStillAFault()
    {
        using LarderStore store = Store(front: "big", surface: "big");

        LabelRender label = Render(store, "1001", Design(store.Config));

        Assert.StartsWith("product field \"packageFront\": \"big\" is not the size of a package's front", Zone(label, "weight").Detail, StringComparison.Ordinal);
        Assert.StartsWith("product field \"packageSurface\": \"big\" is not an area with its unit", Zone(label, "panel").Detail, StringComparison.Ordinal);
    }

    /// <summary>An item that is no food may come in a package too, whose weight or count is as tall as any other's.</summary>
    [Fact]
    public void AnItemThatIsNoFoodHasItsSizeToo()
    {
        using LarderStore store = Store(Measured("0012", front: "30"));
        TemplateSpec design = Design(store.Config);
        design.Zones.RemoveAll(z => z.Id != "weight");

        LabelRender label = Render(store, "0012", design);

        Assert.Empty(label.Holds);
        Assert.Equal("30 sq in", PackageSizes.Front(design, label.Product, out _)?.ToString());
    }

    /// <summary>A new size in the next file is a change, and the products are read again for it.</summary>
    [Fact]
    public void ANewSizeIsAChange()
    {
        using LarderStore store = Store();
        string before = Hash(), again = Hash();
        store.Write(Measured("1001", front: "49"));

        Assert.Equal(before, again);
        Assert.NotEqual(before, Hash());

        string Hash() => store.Load().Facts!.Copy!.ContentHash();
    }
}
