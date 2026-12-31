using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Printing;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>What else a station's list shows of each product, as its setup chooses (D75).</summary>
public sealed class AlsoShownTests
{
    private const string Shirts = """
        code,name,price,uom,net_wt,template,ingredients,Color,Fit,Maker
        1,Logo Shirt,20.00,EA,,A,,Dark Red,Large,Acme
        2,Logo Shirt,20.00,EA,,A,,Blue,Large,Acme
        3,Red Logo Shirt,20.00,EA,,A,,Red,,Acme
        4,Almonds,7.99,FW,14,A,,,,Acme
        """;

    private static ProductLoadResult Load(TempFolder dir, params string[] alsoShow)
    {
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        north.Products.Facts = null;
        north.Products.AlsoShow = [.. alsoShow];
        string path = dir.File("shirts.csv");
        File.WriteAllText(path, Shirts);
        north.Products.ReadFile(path);
        return ProductLoader.Load(config, north);
    }

    [Fact]
    public void AProductIsNamedWithWhatTheListShows()
    {
        using TempFolder dir = Fixture.Temp();
        Assert.Equal(["Logo Shirt", "Logo Shirt", "Red Logo Shirt", "Almonds, 14 oz"], Load(dir).Products.Select(p => p.NameInFull));

        // In the order chosen, and nothing for a product with nothing there; Red is in the third's name already.
        IReadOnlyList<Product> shown = Load(dir, "fit", "Color").Products;
        Assert.Equal(["Logo Shirt, Large, Dark Red", "Logo Shirt, Large, Blue", "Red Logo Shirt", "Almonds, 14 oz"], shown.Select(p => p.NameInFull));
        Assert.Equal(["Large, Dark Red", "Large, Blue", "Red", ""], shown.Select(p => p.Also));

        Assert.Equal("Almonds, 14 oz, Acme", Load(dir, "Maker").Products[3].NameInFull);
        Assert.Equal("Dark Red, Large, Acme", Load(dir, "Color", "color", " ", "Fit", "Maker", "price").Products[0].Also); // Three at the most, each once.
    }

    [Fact]
    public void WhatIsShownTellsProductsApart()
    {
        using TempFolder dir = Fixture.Temp();
        Assert.StartsWith("2 products look the same", Assert.Single(Load(dir).Problems)[(dir.File("shirts.csv").Length + 2)..], StringComparison.Ordinal);
        Assert.Contains("Logo Shirt, Large\" (1, 2)", Assert.Single(Load(dir, "Fit").Problems), StringComparison.Ordinal);
        Assert.Empty(Load(dir, "Color").Problems);
    }

    [Fact]
    public void AColumnThatIsNotThereIsSaidAndStopsNothing()
    {
        using TempFolder dir = Fixture.Temp();
        ProductLoadResult read = Load(dir, "Colour", "Color");
        Assert.Equal([$"{dir.File("shirts.csv")}: there is no column \"Colour\", which the station's list is to show with each product"], read.Problems);
        Assert.Equal("Dark Red", read.Products[0].Also);

        LabelConfig config = Fixture.Load();
        config.Stations[0].Products.AlsoShow = ["a", "b", "c", "d"];
        ConfigIssue issue = Assert.Single(ConfigLoader.Validate(config), i => i.Where.EndsWith("alsoShow", StringComparison.Ordinal));
        Assert.Equal((IssueSeverity.Warning, "names 4 columns, and the list shows the first 3"), (issue.Severity, issue.Message));
    }

    [Theory]
    [InlineData("Red Shirt", "Red", "Red Shirt")]
    [InlineData("SHREDDED WHEAT", "Red", "SHREDDED WHEAT, Red")]
    [InlineData("Shirt, Red", "Red", "Shirt, Red")]
    [InlineData("SMOKED ALMONDS 14OZ", "14 oz, Acme", "SMOKED ALMONDS 14OZ, 14 oz, Acme")]
    [InlineData("ACME ALMONDS 14OZ", "14 oz, Acme", "ACME ALMONDS 14OZ")]
    [InlineData("Milk Chocolate", "Milk, Soy", "Milk Chocolate, Milk, Soy")]
    [InlineData("Shirt 44", "4", "Shirt 44, 4")]
    [InlineData("Shirt 4XL", "4", "Shirt 4XL, 4")]
    [InlineData("Shirt 4", "4", "Shirt 4")]
    [InlineData("Almonds", "oz", "Almonds, oz")]
    public void WhatTheNameSaysIsNotSaidTwice(string name, string detail, string said) => Assert.Equal(said, ProductSize.After(name, detail));

    [Theory]
    [InlineData("14 oz, Dark Red", "red", true)]
    [InlineData("14 oz, Dark Red", "dark", true)]
    [InlineData("14 oz, Dark Red", "14ounces", true)]
    [InlineData("14 oz, Dark Red", "ark", false)]
    [InlineData("oz", "oz", true)]
    [InlineData("count", "ct", true)]
    [InlineData("count", "red", false)]
    [InlineData("Half-Zip (Blue)", "zip", true)]
    [InlineData("Half-Zip (Blue)", "blue", true)]
    [InlineData("14 oz, Dark Red", "4oz", false)]
    [InlineData("", "red", false)]
    public void ASearchedWordBeginsAWordOfIt(string detail, string word, bool found) => Assert.Equal(found, ProductSize.Has(detail, word));

    [Fact]
    public void ThePrintLogKeepsWhatWasShown()
    {
        using TempFolder dir = Fixture.Temp();
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        LabelRender label = new LabelRenderer(config).Render(north, config.FindTemplate("standard")!, Load(dir, "Color", "Maker").Products[0], DateTime.Today, rasterize: false);
        var log = new PrintLog(dir.File("prints.csv"));
        log.Append(north, label, 1, new PrintOutcome(true, "printed"));
        Assert.Equal("Logo Shirt, Dark Red, Acme", Assert.Single(log.Recent("north", 10)).NameInFull);
    }
}
