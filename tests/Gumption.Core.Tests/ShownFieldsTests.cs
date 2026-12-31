using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>Which of a list's columns can be shown with each product (D75, D76), and where one computer's choice of them is kept.</summary>
public sealed class ShownFieldsTests
{
    private static Product Made(string code, params (string Field, string Value)[] fields) =>
        Product.FromFields(code, fields.ToDictionary(f => f.Field, f => f.Value));

    [Fact]
    public void AColumnIsOfferedThatSaysSomethingShortTheRowDoesNot()
    {
        string note = new('n', ShownFields.LongestShown + 1);
        Product[] products =
        [
            Made("1", ("name", "Shirt"), ("price", "20.00"), ("Color", "Red"), ("Title", "SHIRT RED"), ("Title2", "Shirt"), ("Notes", note), ("Mostly", note), ("Empty", ""), ("facts.sodium_mg", "10")),
            Made("2", ("name", "Shirt"), ("price", "20.00"), ("Color", ""), ("Title", "SHIRT BLUE"), ("Title2", "Shirt"), ("Notes", note), ("Mostly", "short"), ("Shelf", "A1")),
            Made("3", ("name", "Mug"), ("price", "9.00"), ("Mostly", "short")),
        ];
        var spec = new ProductSourceSpec { Columns = { ["name"] = "Label name | Title", ["brand"] = "Maker" } };

        // Title is where the names come from, Title2 only repeats them, Notes are long, and what is in the facts table is for labels.
        Assert.Equal(["Color", "Mostly", "Shelf"], ShownFields.Offered(products, spec));
        Assert.Equal(["Shelf", "Color", "Mostly"], ShownFields.Offered(products, spec, ["Shelf", "Color", "Gone"]));
        Assert.Empty(ShownFields.Offered([], spec, ["Shelf"]));

        Assert.Equal("Red", ShownFields.Example(products, "Color"));
        Assert.Equal(new string('n', ShownFields.LongestShown - 3) + "...", ShownFields.Example(products, "Mostly"));
        Assert.Empty(ShownFields.Example(products, "Gone"));
    }

    [Fact]
    public void AChoiceIsKeptAsItWasMade()
    {
        using TempFolder dir = Fixture.Temp();
        var store = new ChosenColumnsStore(dir.File("columns-shown/north.json"));
        Assert.Empty(store.Load());

        store.Save(["Maker", "Color"]);
        Assert.Equal(["Maker", "Color"], new ChosenColumnsStore(dir.File("columns-shown/north.json")).Load());
        store.Save([]);
        Assert.Empty(store.Load());
    }

    [Theory]
    [InlineData("{ \"format\": \"gumption.columns-shown/1\", \"columns\": [\" Color \", null, \"\", \"color\", \"Maker\"] }", "Color,Maker")]
    [InlineData("{ \"format\": \"gumption.columns-shown/2\", \"columns\": [\"Color\"] }", null)]
    [InlineData("{ \"format\": \"gumption.columns-shown/1\", \"columns\": null }", null)]
    [InlineData("{ \"format\": \"gumption.columns-shown/1\" }", null)]
    [InlineData("null", null)]
    [InlineData("", null)]
    public void AFileThatIsNotOneOfTheseIsRefused(string text, string? columns)
    {
        using TempFolder dir = Fixture.Temp();
        string path = dir.File("north.json");
        File.WriteAllText(path, text);
        var store = new ChosenColumnsStore(path);
        if (columns is null)
        {
            Assert.Contains(path, Assert.Throws<InvalidDataException>(store.Load).Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(columns.Split(','), store.Load());
        }
    }
}
