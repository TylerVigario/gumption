using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Undo and Redo on the Design screen (D43).</summary>
public sealed class DesignUndoTests
{
    private const string Shelf = "shelf-2x1";

    private static (TestStation Station, DesignerViewModel Design, string Site) Open(TempFolder temp)
    {
        string site = Sites.CopyStarter(temp.File("site"));
        TestStation station = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"));
        DesignerViewModel design = station.Design();
        design.Start(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == Shelf);
        return (station, design, site);
    }

    /// <summary>Every design and stock, in order, as Save would write them.</summary>
    private static string All(DesignerViewModel design) =>
        string.Concat(design.Stocks.Select(DesignStore.Serialize).Concat(design.Templates.Select(DesignStore.Serialize)));

    private static Dictionary<string, string> Files(string site) =>
        Directory.EnumerateFiles(Path.Combine(site, "designs"), "*.json", SearchOption.AllDirectories)
            .Where(f => !f.Contains(SavedDesigns.FolderName, StringComparison.Ordinal)).ToDictionary(f => f, File.ReadAllText);

    /// <summary>
    /// Every way this screen changes a design or a stock, each one step: undone one at a time
    /// they end where they began, with nothing to save, and redone where they had got to.
    /// </summary>
    [Fact]
    public void EveryChangeIsOneStepAndComesBack()
    {
        using var temp = new TempFolder();
        (TestStation station, DesignerViewModel design, _) = Open(temp);
        ZoneViewModel Zone(string id) => design.Zones.Single(z => z.Id == id);
        string first = design.Zones[0].Id;

        (string Said, Action Do)[] changes =
        [
            ($"change \"{first}\" in ", () => Zone(first).Text = "{name} and more"),
            ($"change \"{first}\" in ", () => Zone(first).Id = "title"),
            ("move \"title\" in ", () =>
            {
                // A drag is many moves, and one step.
                Zone("title").MoveBy(1.3, 0);
                Zone("title").MoveBy(1.3, 0);
                Zone("title").Snap();
            }),
            ("resize \"title\" in ", () =>
            {
                Zone("title").ResizeBy(-5, 0);
                Zone("title").Snap();
            }),
            ("add \"box\" in ", () => design.AddElementCommand.Execute("Box")),
            ("add \"box-2\" in ", () => design.DuplicateZoneCommand.Execute(null)),
            ("reorder the elements of ", () => design.SendBackwardCommand.Execute(null)),
            ("delete \"box-2\" in ", () => design.DeleteZoneCommand.Execute(null)),
            ("change the design ", () => design.TemplateName = "Another name"),
            ("change the design Another name", () => design.WeightFormatsText = "FW={netQuantity}"),
            ("change the stock ", () => design.StockId = "renamed"),
            ("change the stock ", () => design.StockWidth = "2.5in"),
            ("add the stock New stock", () => design.NewStockCommand.Execute(null)),
            ("delete the stock New stock", () => design.DeleteStockCommand.Execute(null)),
            ("add the design Another name (copy)", () => design.DuplicateTemplateCommand.Execute(null)),
            ("delete the design Another name (copy)", () => design.DeleteTemplateCommand.Execute(null)),
            ("add the design New design", () => design.NewTemplateCommand.Execute(null)),
        ];

        var states = new List<string> { All(design) };
        foreach ((string said, Action change) in changes)
        {
            station.Clock.Now += TimeSpan.FromSeconds(5);
            change();
            Assert.StartsWith($"Undo: {said}", design.UndoHint);
            Assert.NotEqual(states[^1], All(design));
            states.Add(All(design));

            // What Delete deletes is what was just added.
            if (said.StartsWith("reorder", StringComparison.Ordinal))
            {
                Assert.Equal("box-2", design.SelectedZone?.Id);
            }
        }

        for (int i = changes.Length - 1; i >= 0; i--)
        {
            Assert.StartsWith($"Undo: {changes[i].Said}", design.UndoHint);
            design.UndoCommand.Execute(null);
            Assert.StartsWith($"Undid: {changes[i].Said}", design.Status);
            Assert.Equal(states[i], All(design));
            Assert.Equal(design.Templates, design.Config!.Templates);
            Assert.Equal(design.Stocks, design.Config.Stocks);
            Assert.Equal(design.SelectedTemplate!.Zones, design.Zones.Select(z => z.Zone));
        }

        Assert.False(design.IsDirty, "everything undone leaves nothing to save");
        Assert.False(design.CanUndo);
        design.UndoCommand.Execute(null);
        Assert.StartsWith("Nothing to undo", design.Status);

        for (int i = 0; i < changes.Length; i++)
        {
            design.RedoCommand.Execute(null);
            Assert.StartsWith($"Redid: {changes[i].Said}", design.Status);
            Assert.Equal(states[i + 1], All(design));
        }

        Assert.False(design.CanRedo);
        design.RedoCommand.Execute(null);
        Assert.StartsWith("Nothing to redo", design.Status);
    }

    /// <summary>A held arrow is one move, a pause starts another, and a change after an undo leaves nothing to redo.</summary>
    [Fact]
    public void NudgesInQuickSuccessionAreOneMove()
    {
        using var temp = new TempFolder();
        (TestStation station, DesignerViewModel design, _) = Open(temp);
        design.SelectedZone = design.Zones[0];
        double x = design.SelectedZone.X;

        for (int i = 0; i < 20; i++)
        {
            design.Nudge(1, 0);
            station.Clock.Now += TimeSpan.FromMilliseconds(80);
        }

        station.Clock.Now += TimeSpan.FromSeconds(2);
        design.Nudge(1, 0);
        Assert.Equal(x + 21, design.SelectedZone.X, 1);

        design.UndoCommand.Execute(null);
        Assert.Equal(x + 20, design.SelectedZone!.X, 1);
        design.UndoCommand.Execute(null);
        Assert.Equal(x, design.SelectedZone!.X, 1);
        Assert.False(design.CanUndo);

        Assert.True(design.CanRedo);
        design.Nudge(0, 1);
        Assert.False(design.CanRedo);
    }

    /// <summary>What an undo changes is brought into view, though another design is on screen.</summary>
    [Fact]
    public void WhatIsUndoneIsShown()
    {
        using var temp = new TempFolder();
        (_, DesignerViewModel design, _) = Open(temp);
        string zone = design.Zones[1].Id;
        design.Zones[1].Text = "changed";
        design.SelectedTemplate = design.Templates.First(t => t.Id != Shelf);

        design.UndoCommand.Execute(null);
        Assert.Equal((Shelf, zone), (design.SelectedTemplate?.Id, design.SelectedZone?.Id));
        Assert.NotEqual("changed", design.SelectedZone!.Text);

        // A copy undone goes back to the design it was made from.
        design.DuplicateTemplateCommand.Execute(null);
        Assert.Equal(Shelf + "-copy", design.SelectedTemplate?.Id);
        design.UndoCommand.Execute(null);
        Assert.Equal(Shelf, design.SelectedTemplate?.Id);
    }

    /// <summary>
    /// Changes to the design a copy was made from, in place of the copy, and saved: undone
    /// after the save, and saved again, every file is as it was.
    /// </summary>
    [Fact]
    public async Task WhatWasSavedIsUndoneAndSavedAgain()
    {
        using var temp = new TempFolder();
        (_, DesignerViewModel design, string site) = Open(temp);

        // As this screen writes them, which is not how a person may have.
        foreach (TemplateSpec t in design.Templates)
        {
            DesignStore.Save(design.Config!, t);
        }

        Dictionary<string, string> before = Files(site);
        design.DuplicateTemplateCommand.Execute(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == Shelf);
        design.SelectedZone = design.Zones[0];
        design.DeleteZoneCommand.Execute(null);
        design.TemplateId = "shelf-renamed";
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        Assert.NotEqual(before.Keys.Order(), Files(site).Keys.Order());

        design.UndoCommand.Execute(null);
        Assert.Contains("already saved", design.Status);
        Assert.True(design.IsDirty);
        design.UndoCommand.Execute(null);
        Assert.DoesNotContain("already saved", design.Status);
        design.UndoCommand.Execute(null);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Saved", design.Status);
        Assert.Equal(before.OrderBy(f => f.Key), Files(site).OrderBy(f => f.Key));
    }

    /// <summary>A deleted design comes back whether or not the delete was saved, and its file with it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADeletedDesignComesBack(bool saved)
    {
        using var temp = new TempFolder();
        (_, DesignerViewModel design, string site) = Open(temp);
        design.DuplicateTemplateCommand.Execute(null);
        await design.SaveCommand.ExecuteAsync(null);
        string file = Path.Combine(site, "designs", "templates", Shelf + "-copy.json");
        string text = File.ReadAllText(file);

        design.DeleteTemplateCommand.Execute(null);
        Assert.True(design.IsDirty);
        if (saved)
        {
            await design.SaveCommand.ExecuteAsync(null);
            Assert.False(File.Exists(file));
        }

        design.UndoCommand.Execute(null);
        Assert.Equal(Shelf + "-copy", design.SelectedTemplate?.Id);
        Assert.Equal(saved, design.IsDirty);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal(text, File.ReadAllText(file));

        // And deleted again by Redo.
        design.RedoCommand.Execute(null);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(File.Exists(file));
    }

    /// <summary>A design a station has been given since is not undone from under it, as Delete refuses too.</summary>
    [Fact]
    public void ADesignAStationPrintsIsNotUndone()
    {
        using var temp = new TempFolder();
        (_, DesignerViewModel design, _) = Open(temp);
        design.DuplicateTemplateCommand.Execute(null);
        design.SelectedStation!.Template = Shelf + "-copy";

        design.UndoCommand.Execute(null);
        Assert.StartsWith("Not undone:", design.Status);
        Assert.Contains(design.SelectedStation.Name, design.Status);
        Assert.Contains(design.Templates, t => t.Id == Shelf + "-copy");
    }

    /// <summary>Reading the designs again is a new beginning; a setting a newer Gumption wrote comes back with its element.</summary>
    [Fact]
    public void ReloadStartsAgainAndUnknownSettingsComeBack()
    {
        using var temp = new TempFolder();
        (_, DesignerViewModel design, string site) = Open(temp);
        string file = Path.Combine(site, "designs", "templates", Shelf + ".json");
        string text = File.ReadAllText(file);
        int zones = text.IndexOf("\"zones\"", StringComparison.Ordinal);
        int element = text.IndexOf('{', zones);
        File.WriteAllText(file, text[..(element + 1)] + "\"fromTheFuture\": 7," + text[(element + 1)..]);

        design.Zones[0].Text = "changed";
        design.ReloadCommand.ExecuteAndWait();
        Assert.False(design.CanUndo);

        design.SelectedZone = design.Zones[0];
        design.DeleteZoneCommand.Execute(null);
        Assert.DoesNotContain("fromTheFuture", DesignStore.Serialize(design.SelectedTemplate!));
        design.UndoCommand.Execute(null);
        Assert.Contains("fromTheFuture", DesignStore.Serialize(design.SelectedTemplate!));
        Assert.False(design.IsDirty);
    }
}
