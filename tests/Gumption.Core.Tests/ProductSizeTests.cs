using Gumption.Configuration;
using Gumption.Data;
using Gumption.Printing;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>What tells two sizes of one product apart on a screen (D74).</summary>
public sealed class ProductSizeTests
{
    private static Product Item(string name, string weight = "", string count = "", string weighed = "") =>
        Product.FromFields("100001", new Dictionary<string, string> { ["name"] = name, ["fixedWeight"] = weight, ["count"] = count, ["weighed"] = weighed });

    [Theory]
    [InlineData("8", "", "", "8 oz")]
    [InlineData("14.0", "", "", "14 oz")]
    [InlineData("1.5", "", "", "1.5 oz")]
    [InlineData("", "6", "", "6 count")]
    [InlineData("3", "6", "", "6 count, 3 oz")]
    [InlineData("", "", "yes", "by weight")]
    [InlineData("8", "", "yes", "by weight")] // Each package is weighed, whatever its fixed weight.
    [InlineData("", "", "", "")]
    [InlineData("0", "0", "", "")]
    [InlineData("eight", "six", "no", "")]
    public void ASizeIsItsCountAndItsWeight(string weight, string count, string weighed, string size) =>
        Assert.Equal(size, Item("Smoked Almonds", weight, count, weighed).Size);

    [Theory]
    [InlineData("Smoked Almonds", "14", "", "Smoked Almonds, 14 oz")]
    [InlineData("Smoked Almonds", "", "", "Smoked Almonds")]
    [InlineData("SMOKED ALMONDS 14OZ", "14", "", "SMOKED ALMONDS 14OZ")]
    [InlineData("Smoked Almonds 14 oz", "14", "", "Smoked Almonds 14 oz")]
    [InlineData("Smoked Almonds 14 ounces", "14.0", "", "Smoked Almonds 14 ounces")]
    [InlineData("Smoked Almonds 14oz", "4", "", "Smoked Almonds 14oz, 4 oz")]
    [InlineData("Smoked Almonds 1.4oz", "4", "", "Smoked Almonds 1.4oz, 4 oz")]
    [InlineData("Rock Candy 6ct", "", "6", "Rock Candy 6ct")]
    [InlineData("Rock Candy 6 Count", "3", "6", "Rock Candy 6 Count, 6 count, 3 oz")]
    public void ANameIsFollowedByTheSizeItDoesNotSay(string name, string weight, string count, string said)
    {
        Product product = Item(name, weight, count);
        Assert.Equal(said, product.NameInFull);
        Assert.Equal($"100001 {said}", product.ToString()); // As the lists to choose from show it.
    }

    private static IReadOnlyList<string> Problems(TempFolder dir, params string[] rows)
    {
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        north.Products.Facts = null;
        string path = dir.File("items.csv");
        File.WriteAllLines(path, ["code,name,price,uom,net_wt,template,ingredients", .. rows]);
        north.Products.ReadFile(path);
        return [.. ProductLoader.Load(config, north).Problems.Select(p => p.Replace($"{path}: ", string.Empty, StringComparison.Ordinal))];
    }

    [Fact]
    public void ProductsThatStillLookTheSameAreSaid()
    {
        using TempFolder dir = Fixture.Temp();
        Assert.Empty(Problems(dir, "1,Almonds,7.99,FW,14,A,", "2,Almonds,4.99,FW,7,A,", "3,Almonds,,FW,,A,", "4,Cashews,7.99,FW,14,A,"));

        Assert.Equal(
            ["2 products look the same in the list as another, so staff can tell them apart only by item number and price: \"Almonds, 14 oz\" (1, 2). Give each a name of its own, or its weight or count, or have the list show what tells them apart"],
            Problems(dir, "1,Almonds,7.99,FW,14,A,", "2,ALMONDS,8.99,FW,14.0,A,", "3,Almonds,,FW,7,A,"));

        // With many, the first few are named. Two with no name are not alike: they have nothing to be alike in.
        string said = Assert.Single(Problems(dir, [.. Enumerable.Range(1, 5).Select(i => $"{i},Almonds,,FW,,A,"), .. "BCDE".SelectMany(n => new[] { $"{n}1,{n},,FW,,A,", $"{n}2,{n},,FW,,A," }), "8,,,FW,,A,", "9,,,FW,,A,"]));
        Assert.StartsWith("13 products look the same in the list as another", said, StringComparison.Ordinal);
        Assert.Contains(": \"Almonds\" (1, 2, 3, 4 and 1 more); \"B\" (B1, B2); \"C\" (C1, C2); and 2 more names. Give", said, StringComparison.Ordinal);
    }

    /// <summary>A label printed before is called what it was then, whatever the list says of the product now.</summary>
    [Fact]
    public void ThePrintLogKeepsTheSize()
    {
        using TempFolder dir = Fixture.Temp();
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        string path = dir.File("prints.csv");
        File.WriteAllLines(path, ["time,station,code,name,template,quantity,ok,message,site,packed,entered,bestby,price", "2026-12-08T10:00:00,north,100001,Roasted Almonds,standard,1,true,ok,,2026-12-08,,,7.99"]);
        LabelRender label = new LabelRenderer(config).Render(north, config.FindTemplate("standard")!, Fixture.Products("north")[0], DateTime.Today, rasterize: false);
        var log = new PrintLog(path);
        log.Append(north, label, 1, new PrintOutcome(true, "printed"));

        IReadOnlyList<PrintedLabel> printed = log.Recent("north", 10);
        Assert.Equal(["Roasted Almonds, 7 oz", "Roasted Almonds"], printed.Select(p => p.NameInFull));
        Assert.Equal("Roasted Almonds", printed[0].Name);
    }
}
