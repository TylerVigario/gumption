using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;
using static Gumption.Station.Tests.Waiting;

namespace Gumption.Station.Tests;

/// <summary>What the Design screen's Checks say of every product against a design, by reason (D58).</summary>
public sealed class DesignChecksTests
{
    private static DesignerViewModel Start(TempFolder temp)
    {
        DesignerViewModel design = TestStation.Starter(temp.File("station"), temp.File("site")).Design();
        design.Start(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "product-4x6");
        return design;
    }

    private static ZoneViewModel Zone(DesignerViewModel design, string id) => design.Zones.Single(z => z.Zone.Id == id);

    /// <summary>"1 to review" once listed nothing: only what cannot print was.</summary>
    [Fact]
    public void WhatToReviewIsListedAndShown() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Start(temp);
        await design.RunPreflightCommand.ExecuteAsync(null);

        Assert.Contains("0 cannot print", design.PreflightSummary, StringComparison.Ordinal);
        Assert.DoesNotContain(" 0 to review", design.PreflightSummary, StringComparison.Ordinal);
        ReasonRow reason = design.PreflightReasons.Single(r => r.Brief == "no net weight or count");
        Assert.Equal((PreflightStatus.Review, "1 product", Preflight.NoNetQuantity), (reason.Status, reason.Count, reason.InFull));
        Assert.Equal("To review: no net weight or count, 1 product", reason.ToString());
        Assert.Null(design.PreflightReasons.Single(r => r.Brief == "no allergens").InFull); // The brief is all of it.

        FoundProduct giftBox = Assert.Single(reason.Products);
        Assert.Equal("100004  Gift Box", giftBox.ToString());
        Assert.NotEqual("100004", design.SelectedProduct?.Code);
        reason.Shown = giftBox;
        Assert.Equal("100004", design.SelectedProduct?.Code);

        // Another shown by the preview's own list, this one can be chosen again.
        design.SelectedProduct = design.Products[0];
        Assert.Null(reason.Shown);
    });

    /// <summary>Figures of a product's own are beside it, and what is wrong is chosen on the label.</summary>
    [Fact]
    public void AProductThatCannotPrintIsShownAtWhatStopsIt() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Start(temp);
        Zone(design, "ingredients").HeightText = "0.03in";
        await design.RunPreflightCommand.ExecuteAsync(null);

        ReasonRow reason = design.PreflightReasons[0];
        Assert.Equal("Cannot print: ingredients: does not fit, 3 products", reason.ToString());
        Assert.Null(reason.InFull);
        Assert.All(reason.Products, p => Assert.Contains("characters need", p.Finding, StringComparison.Ordinal));

        design.SelectedZone = null;
        reason.Shown = reason.Products[1];
        Assert.Equal(("100002", "ingredients"), (design.SelectedProduct?.Code, design.SelectedZone?.Zone.Id));
    });

    [Fact]
    public void AChangeSinceTheCheckIsSaidUntilItIsUndoneOrCheckedAgain() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Start(temp);
        await design.RunPreflightCommand.ExecuteAsync(null);
        Assert.Empty(design.PreflightNote);

        string was = Zone(design, "ingredients").HeightText;
        Zone(design, "ingredients").HeightText = "0.03in";
        await Until(() => design.PreflightNote.Length > 0);
        Assert.NotEmpty(design.PreflightReasons);

        Zone(design, "ingredients").HeightText = was;
        await Until(() => design.PreflightNote.Length == 0);

        Zone(design, "ingredients").HeightText = "0.03in";
        await Until(() => design.PreflightNote.Length > 0);
        await design.RunPreflightCommand.ExecuteAsync(null);
        Assert.Empty(design.PreflightNote);

        // Changed while it runs, what it finds is already of the design before.
        Task checking = design.RunPreflightCommand.ExecuteAsync(null);
        Zone(design, "ingredients").HeightText = was;
        await checking;
        Assert.NotEmpty(design.PreflightNote);
    });

    /// <summary>What was found of one design is not left beside another.</summary>
    [Fact]
    public void AnotherDesignChosenLeavesNothingOfTheCheck() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Start(temp);
        await design.RunPreflightCommand.ExecuteAsync(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "shelf-2x1");
        Assert.Empty(design.PreflightReasons);
        Assert.Empty(design.PreflightSummary);

        // Nor when it is chosen while the check runs.
        Task checking = design.RunPreflightCommand.ExecuteAsync(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "product-4x6");
        await checking;
        Assert.Empty(design.PreflightReasons);
        Assert.Empty(design.PreflightSummary);
        Assert.False(design.IsPreflightRunning);
    });

    /// <summary>What an element would need to fit every product is said, and shown with the one that needs the most (D67).</summary>
    [Fact]
    public void TheRoomAnElementNeedsIsSaidAndShown() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Start(temp);
        Zone(design, "ingredients").HeightText = "0.03in";
        await design.RunPreflightCommand.ExecuteAsync(null);

        ElementRoom room = design.PreflightRooms.Single(r => r.ZoneId == "ingredients");
        Assert.Equal((0, 3), (room.Fit, room.Measured));
        design.SelectedProduct = design.Products[0];
        design.SelectedZone = null;
        design.ShownRoom = room;
        Assert.Equal((room.Neediest.Code, "ingredients"), (design.SelectedProduct?.Code, design.SelectedZone?.Zone.Id));

        // Another shown by the preview's own list, this one can be chosen again.
        design.SelectedProduct = design.Products.First(p => p.Code != room.Neediest.Code);
        Assert.Null(design.ShownRoom);

        Zone(design, "ingredients").HeightText = room.Most.ToString();
        await design.RunPreflightCommand.ExecuteAsync(null);
        Assert.Contains("0 cannot print", design.PreflightSummary, StringComparison.Ordinal);
        Assert.True(design.PreflightRooms.Single(r => r.ZoneId == "ingredients").FitsAll);

        design.SelectedTemplate = design.Templates.Single(t => t.Id == "shelf-2x1");
        Assert.Empty(design.PreflightRooms);
    });

    [Fact]
    public void ALongReasonListsAHundredAndSaysHowManyMore() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        File.WriteAllLines(Path.Combine(temp.File("site"), "sample", "products.csv"), ["itemNumber,name,fixedWeight,ingredients", .. Enumerable.Range(200001, 137).Select(i => $"{i},Nuts {i},8,Almonds.")]);
        DesignerViewModel design = station.Design();
        design.Start(null);
        await design.RunPreflightCommand.ExecuteAsync(null);

        ReasonRow row = design.PreflightReasons.Single(r => r.Brief == "no price");
        Assert.Equal(("137 products", 100, "and 37 more"), (row.Count, row.Products.Count, row.More));
    });
}
