using Gumption.Configuration;
using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>A design put back as it was published or saved before (D44).</summary>
public sealed class EarlierVersionTests
{
    private const string Shelf = "shelf-2x1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<EarlierVersionsViewModel> Open(DesignerViewModel design, string id = Shelf)
    {
        design.SelectedTemplate = design.Templates.FirstOrDefault(t => t.Id == id) ?? design.Templates[0];
        EarlierVersionsViewModel earlier = design.Earlier()!;
        await earlier.ReadMoreCommand.ExecuteAsync(null);
        return earlier;
    }

    /// <summary>
    /// Published by mistake from another computer, with a second design changed too: the one
    /// chosen comes back as it was, the other stays as it is, and stations have it once it
    /// is published.
    /// </summary>
    [Fact]
    public void ASharedDesignComesBackAsItWasPublished() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        string[] files = [.. new[] { Shelf, "product-4x6" }.Select(id => Path.Combine(site.Desk, "designs", "templates", id + ".json"))];
        TemplateSpec before = DesignStore.ReadTemplate(File.ReadAllText(files[0]))!;
        foreach (string file in files)
        {
            TemplateSpec changed = DesignStore.ReadTemplate(File.ReadAllText(file))!;
            changed.Zones.RemoveAt(0);
            changed.Name = "By mistake";
            File.WriteAllText(file, DesignStore.Serialize(changed));
        }

        PublishResult mistake = await site.PublishChange("another desk", site.First.Pointer!.Snapshot);
        await site.PublishChange("a third desk", mistake.Pointer!.Snapshot); // the designs as they were

        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(site.Share));
        await new SiteFollower(station.Machine, Sites.Folder(site.Share)).RefreshAsync(Ct);
        DesignerViewModel design = station.Design();
        design.Start(null);
        EarlierVersionsViewModel earlier = await Open(design);

        Assert.False(earlier.HasMore);
        Assert.Collection(
            earlier.Versions,
            now =>
            {
                Assert.True(now.IsOpen);
                Assert.Contains("another desk", now.Details); // when it became so, not who published it again
            },
            first =>
            {
                Assert.False(first.IsOpen);
                Assert.Contains("Published by the desk", first.Details);
                Assert.Contains($"Called \"{before.Name}\"", first.Details);
            });
        Assert.Same(earlier.Versions[1], earlier.SelectedVersion);
        Assert.NotNull(earlier.Picture);

        bool closed = false;
        earlier.Restored += (_, _) => closed = true;
        earlier.RestoreCommand.Execute(null);
        Assert.True(closed);
        Assert.Equal(DesignStore.Serialize(before), DesignStore.Serialize(design.SelectedTemplate!));
        Assert.Equal(before.Zones.Count, design.Zones.Count);
        Assert.Equal("By mistake", design.Templates.Single(t => t.Id == "product-4x6").Name);
        Assert.StartsWith($"Undo: restore {before.Name} as of ", design.UndoHint);

        design.UndoCommand.Execute(null);
        Assert.False(design.IsDirty);
        design.RedoCommand.Execute(null);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Published", design.Status);

        TestStation other = TestStation.Following(temp.File("other"), Sites.Folder(site.Share));
        var follower = new SiteFollower(other.Machine, Sites.Folder(site.Share));
        await follower.RefreshAsync(Ct);
        LabelConfig theirs = ConfigLoader.Load(follower.InstalledConfig!).Config!;
        Assert.Equal(DesignStore.Serialize(before), DesignStore.Serialize(theirs.Templates.Single(t => t.Id == Shelf)));
        Assert.Equal("By mistake", theirs.Templates.Single(t => t.Id == "product-4x6").Name);

        // A working copy keeps no copies of its own: every publish is kept whole.
        Assert.False(Directory.Exists(Path.Combine(station.Machine, "shared", "work", "designs", SavedDesigns.FolderName)));
    });

    /// <summary>On a site of its own, what each save replaced is kept, and a design deleted is still there to restore.</summary>
    [Fact]
    public void ASavedDesignComesBackAndSoDoesADeletedOne() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);

        EarlierVersionsViewModel none = await Open(design);
        Assert.Empty(none.Versions);
        Assert.StartsWith("No earlier version", none.Note);
        Assert.False(none.RestoreCommand.CanExecute(null));

        string first = DesignStore.Serialize(design.SelectedTemplate!);
        design.DuplicateTemplateCommand.Execute(null);
        string copy = design.SelectedTemplate!.Id;
        design.SelectedTemplate = design.Templates.Single(t => t.Id == Shelf);
        design.TemplateName = "Second";
        await design.SaveCommand.ExecuteAsync(null);
        design.TemplateName = "Third";
        await design.SaveCommand.ExecuteAsync(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == copy);
        design.DeleteTemplateCommand.Execute(null);
        await design.SaveCommand.ExecuteAsync(null);

        // Closed, and opened again another day.
        design.Start(null);
        Assert.False(design.CanUndo);
        EarlierVersionsViewModel earlier = await Open(design);
        Assert.Equal(["Second", DesignStore.ReadTemplate(first)!.Name], earlier.Versions.Select(v => v.Version.Name));
        earlier.SelectedVersion = earlier.Versions[^1];
        earlier.RestoreCommand.Execute(null);
        Assert.Equal(first, DesignStore.Serialize(design.SelectedTemplate!));

        earlier = await Open(design);
        earlier.SelectedDesign = earlier.Designs.Single(d => d.Deleted);
        Assert.EndsWith("(deleted)", earlier.SelectedDesign.ToString());
        earlier.RestoreCommand.Execute(null);
        Assert.Equal(copy, design.SelectedTemplate?.Id);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(site, "designs", "templates", copy + ".json")), design.Status);

        // Hidden from a publish of the site.
        Assert.DoesNotContain(SiteSnapshot.Scan(site, design.Config), f => f.Path.Contains(SavedDesigns.FolderName, StringComparison.Ordinal));
    });

    /// <summary>What was edited here and not saved is replaced by a restore, and Undo has it back.</summary>
    [Fact]
    public void UnsavedChangesComeBackWithUndo() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == Shelf);
        design.TemplateName = "Saved";
        await design.SaveCommand.ExecuteAsync(null);
        design.TemplateName = "Not saved";

        EarlierVersionsViewModel earlier = await Open(design);
        earlier.RestoreCommand.Execute(null);
        Assert.NotEqual("Not saved", design.TemplateName);
        design.UndoCommand.Execute(null);
        Assert.Equal("Not saved", design.TemplateName);
    });
}
