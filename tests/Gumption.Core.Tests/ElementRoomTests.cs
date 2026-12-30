using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>How much room an element needs for a station's products, measured as they would print (D67).</summary>
public sealed class ElementRoomTests
{
    /// <summary>Twenty products, each with a longer list of ingredients than the one before.</summary>
    private static readonly Product[] Twenty =
        [.. Enumerable.Range(1, 20).Select(i => Food(i, string.Join(", ", Enumerable.Repeat("roasted almonds", i * 4)) + "."))];

    private static Product Food(int number, string ingredients, string? none = null) =>
        Product.FromFields($"{200000 + number}", new Dictionary<string, string>
        {
            ["name"] = $"Nuts {number}",
            ["price"] = "4.99",
            ["fixedWeight"] = "8",
            ["ingredients"] = ingredients,
            ["noIngredientList"] = none ?? string.Empty,
            ["allergens"] = "Contains: Tree Nuts (Almonds).",
        });

    private static (IReadOnlyList<ElementRoom> Rooms, IReadOnlyList<PreflightRow> Rows) Check(IReadOnlyList<Product> products, Action<TemplateSpec>? change = null)
    {
        LabelConfig config = Fixture.Load();
        TemplateSpec template = config.FindTemplate("standard")!;
        change?.Invoke(template);
        IReadOnlyList<PreflightRow> rows = Preflight.Run(config, config.FindStation("north")!, products, template);
        return (ElementRoom.Of(template, rows), rows);
    }

    private static ZoneSpec Zone(TemplateSpec template, string id) => template.Zones.Single(z => z.Id == id);

    /// <summary>How many products an element printed for, asked of the labels and not of the figures.</summary>
    private static int Printed(IReadOnlyList<PreflightRow> rows, string zone) =>
        rows.Count(r => !r.Stops.Any(s => s.StartsWith($"{zone}: ", StringComparison.Ordinal)));

    /// <summary>A size said to fit a share of the products does, once typed into the design as it is written, and a step less does not.</summary>
    [Theory]
    [InlineData("60diu", "1diu", true, 0)]
    [InlineData("0.6in", "0.01in", true, 0)]
    [InlineData("15mm", "0.1mm", true, 0)]
    [InlineData("45pt", "1pt", true, 0)]
    [InlineData("60diu", "1diu", false, 0)]
    [InlineData("60diu", "1diu", false, 90)]
    public void TheSizeSaidIsTheLeastThatFits(string now, string step, bool regulated, int turned)
    {
        void Sized(TemplateSpec template, Length size)
        {
            ZoneSpec zone = Zone(template, "ingredients");
            zone.Regulated = regulated;
            zone.Rotate = turned;
            zone.MinSize = regulated ? null : Length.Parse("6pt");
            if (turned == 0)
            {
                zone.Height = size;
            }
            else
            {
                (zone.Width, zone.Height) = (size, Length.Parse("264diu")); // Its lines stack across the label.
            }
        }

        (IReadOnlyList<ElementRoom> rooms, IReadOnlyList<PreflightRow> before) = Check(Twenty, t => Sized(t, Length.Parse(now)));
        ElementRoom room = rooms.Single(r => r.ZoneId == "ingredients");

        Assert.Equal((turned == 0 ? RoomSide.Tall : RoomSide.Wide, 20, 0), (room.Side, room.Measured, room.Unmeasured));
        Assert.Equal(Printed(before, "ingredients"), room.Fit);
        Assert.InRange(room.Fit, 1, 17);
        Assert.Equal([90, 95, 100], room.Levels.Select(l => l.Percent));
        Assert.Equal(room.Most, room.Levels[^1].Size);
        Assert.Equal("200020", room.Neediest.Code);
        foreach (RoomLevel level in room.Levels)
        {
            int share = level.Percent * 20 / 100;
            Assert.Equal(share, Printed(Check(Twenty, t => Sized(t, Length.Parse(level.Size.ToString()))).Rows, "ingredients"));
            Assert.True(Printed(Check(Twenty, t => Sized(t, level.Size - Length.Parse(step))).Rows, "ingredients") < share);
        }
    }

    /// <summary>The one with the most characters is not the one that needs the most room, so none is told from a count.</summary>
    [Fact]
    public void TheNeediestIsMeasuredAndNotCounted()
    {
        Product narrow = Food(1, string.Concat(Enumerable.Repeat("filli lilli ", 40)));
        Product wide = Food(2, string.Concat(Enumerable.Repeat("MOMMA WOMMA ", 34)));
        Assert.True(narrow.Get("ingredients").Length > wide.Get("ingredients").Length);

        ElementRoom room = Check([narrow, wide]).Rooms.Single(r => r.ZoneId == "ingredients");

        Assert.Equal(wide.Code, room.Neediest.Code);
    }

    [Fact]
    public void WhatFitsSaysTheMostThatAnyNeeds()
    {
        ElementRoom room = Check(Twenty, t => Zone(t, "ingredients").Height = Length.Parse("5in")).Rooms.Single(r => r.ZoneId == "ingredients");

        Assert.True(room.FitsAll);
        Assert.Empty(room.Levels);
        Assert.Equal($"ingredients, 5in tall: all 20 products fit. The most any of them needs is {room.Most}.", room.ToString());
        Assert.Equal(20, Printed(Check(Twenty, t => Zone(t, "ingredients").Height = room.Most).Rows, "ingredients"));
    }

    /// <summary>What is the same on every label and fits has nothing to say, nor has a line that fits; one that does not fit has.</summary>
    [Fact]
    public void OnlyWhatVariesOrIsShortIsSaid()
    {
        Assert.Equal(["ingredients"], Check(Twenty).Rooms.Select(r => r.ZoneId));

        ElementRoom price = Check(Twenty, t => Zone(t, "price").Width = Length.Parse("20diu")).Rooms.Single(r => r.ZoneId == "price");
        Assert.Equal((RoomSide.Wide, 0), (price.Side, price.Fit));
        Assert.StartsWith("price, 20diu wide: 0 of 20 products fit. To fit all: ", price.ToString(), StringComparison.Ordinal);

        ElementRoom packer = Check(Twenty, t => Zone(t, "packer").Height = Length.Parse("8diu")).Rooms.Single(r => r.ZoneId == "packer");
        Assert.Equal((RoomSide.Tall, 0), (packer.Side, packer.Fit));
    }

    /// <summary>One with no ingredients recorded cannot be measured and is said; one that needs none is not of the element at all.</summary>
    [Fact]
    public void ProductsThatCouldNotBeMeasuredAreCountedApart()
    {
        Product[] products = [.. Twenty, Food(21, string.Empty), Food(22, string.Empty)];

        ElementRoom room = Check(products, t => Zone(t, "ingredients").Height = Length.Parse("60diu")).Rooms.Single(r => r.ZoneId == "ingredients");

        Assert.Equal((20, 2), (room.Measured, room.Unmeasured));
        Assert.EndsWith(" of 20 products fit; 2 more could not be measured", room.AsItIs, StringComparison.Ordinal);

        void Hidden(TemplateSpec template) => Zone(template, "ingredients").When = "{ingredients}";
        Assert.Equal(0, Check([.. Twenty, Food(23, string.Empty, none: "yes")], Hidden).Rooms.Single(r => r.ZoneId == "ingredients").Unmeasured);
        Assert.Empty(Check([Food(21, string.Empty)]).Rooms);
    }

    /// <summary>Where a few products share a need, a size is said once, for the largest share it fits.</summary>
    [Fact]
    public void OneSizeIsSaidOnce()
    {
        ElementRoom room = Check(Twenty[..4], t => Zone(t, "ingredients").Height = Length.Parse("12diu")).Rooms.Single(r => r.ZoneId == "ingredients");

        Assert.Equal([100], room.Levels.Select(l => l.Percent));
        Assert.Equal($"To fit all: {room.Most}.", room.ForMore);
    }

    /// <summary>A Nutrition Facts panel says the least it needs whether or not it fits, though it takes more for its heading where it may.</summary>
    [Fact]
    public void APanelIsMeasuredToo()
    {
        (LabelConfig config, StationProfile station) = Repo.LoadStarter();
        IReadOnlyList<Product> products = ProductLoader.Load(config, station).Products;
        TemplateSpec design = config.Templates.First(t => t.Zones.Any(z => z.Type == ZoneType.NutritionFacts));
        ZoneSpec panel = design.Zones.First(z => z.Type == ZoneType.NutritionFacts);
        Length was = panel.Height;

        double[] fits = Needs();
        panel.Height = Length.Parse("1in");
        ElementRoom room = ElementRoom.Of(design, Preflight.Run(config, station, products, design)).Single(r => r.ZoneId == panel.Id);

        Assert.NotEmpty(fits);
        Assert.Equal(fits, Needs());
        Assert.Equal((0, fits.Length), (room.Fit, room.Measured));
        Assert.True(room.Most <= was);

        double[] Needs() =>
            [.. Preflight.Run(config, station, products, design).SelectMany(r => r.Needs).Where(n => n.ZoneId == panel.Id && n.Height is not null).Select(n => n.Height!.Value.Value)];
    }

    [Fact]
    public void TheReportSaysIt()
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec template = config.FindTemplate("standard")!;
        Zone(template, "ingredients").Height = Length.Parse("60diu");

        IReadOnlyList<PreflightRow> rows = Preflight.Run(config, station, Twenty, template);

        ElementRoom room = Assert.Single(ElementRoom.Of(template, rows));
        Assert.Contains($"    room: {room}", Preflight.Summary(rows, station), StringComparison.Ordinal);
    }
}
