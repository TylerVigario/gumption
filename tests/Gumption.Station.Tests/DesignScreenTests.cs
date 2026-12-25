using System.Reflection;
using Gumption.Configuration;
using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The Design screen: what counts as unsaved; the station its preview is for; and on a
/// computer that follows a shared site, Save publishes, and a conflict asks.
/// </summary>
public sealed class DesignScreenTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Opened alone, as at a desk, the screen starts on the design this machine's station
    /// prints, not on whichever design comes first; the starter's first by name is its back
    /// label, which no station prints.
    /// </summary>
    [Fact]
    public void OpenedAloneItStartsOnTheStationsDesign()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);

        Assert.Equal("nutrition-4x6", design.Templates[0].Id);
        Assert.Equal(("station", "product-4x6"), (design.SelectedStation?.Id, design.SelectedTemplate?.Id));

        design.SelectedTemplate = design.Templates.Single(t => t.Id == "shelf-2x1");
        design.Start(null); // a reload comes back to the design on screen
        Assert.Equal("shelf-2x1", design.SelectedTemplate?.Id);
    }

    /// <summary>
    /// Only what saving would write differently is unsaved. A tap on an element is a drag
    /// that never moved; leaving a field, or closing the keyboard on it, hands back the
    /// text it showed; and a change undone by hand leaves nothing to save.
    /// </summary>
    [Fact]
    public async Task OnlyAChangeIsUnsaved()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "shelf-2x1");
        Assert.False(design.IsDirty, "opened, and nothing changed");

        // Written in inches and between whole DIU, with a fallback face of its own weight,
        // as a person may write a design by hand.
        ZoneViewModel name = design.Zones.Single(z => z.Id == "name");
        name.XText = "0.0625in";
        name.YText = "4.4diu";
        name.WidthText = "1.875in";
        name.Zone.Face!.Fallback = new FaceConfig { Family = "Arial", Weight = "Bold" };
        Assert.True(design.IsDirty);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);

        // A tap on it on the label: picked up and put down where it was.
        design.SelectedZone = name;
        name.Snap();
        Assert.Equal(("0.0625in", "4.4diu"), (name.XText, name.YText));
        Assert.False(design.IsDirty, "a tap on an element is not a change");

        // Every field handed back what it shows: not even the preview is drawn again.
        int changes = 0;
        foreach (ZoneViewModel zone in design.Zones)
        {
            zone.Changed += (_, _) => changes++;
            HandBack(zone, typeof(ZoneViewModel).GetProperties().Select(p => p.Name));
        }

        Assert.Equal(0, changes);

        HandBack(design, [
            nameof(design.TemplateName), nameof(design.TemplateId), nameof(design.TemplateStockId), nameof(design.TemplateBackground),
            nameof(design.WeightFormatsText), nameof(design.TemplateNotes), nameof(design.StockName), nameof(design.StockId),
            nameof(design.StockWidth), nameof(design.StockHeight), nameof(design.StockBackground), nameof(design.StockNotes),
        ]);
        Assert.False(design.IsDirty, "a field left as it was is not a change");
        Assert.Equal("Bold", name.Zone.Face.Fallback?.Weight);

        // A change is one, until it is undone.
        name.Text = "{name} and more";
        Assert.True(design.IsDirty);
        name.Text = "{name}";
        Assert.False(design.IsDirty, "a change undone by hand leaves nothing to save");

        // A drag that moved snaps to whole DIU when it ends; the size it did not change
        // stays as it was written.
        name.MoveBy(3.3, 0);
        name.Snap();
        Assert.Equal(("9diu", "4diu", "1.875in"), (name.XText, name.YText, name.WidthText));
        Assert.True(design.IsDirty);
    }

    /// <summary>
    /// The window is called what the guides and the station call it, the Design screen,
    /// with the file it edits, and a star while something is unsaved.
    /// </summary>
    [Fact]
    public void TheWindowIsTitledTheDesignScreen()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "shelf-2x1");
        Assert.Equal("Gumption: Design screen (gumption.jsonc)", design.Title);

        var changed = new List<string?>();
        design.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        design.Zones.Single(z => z.Id == "name").Text = "{name} and more";
        Assert.Equal("Gumption: Design screen (gumption.jsonc) *", design.Title);
        Assert.Contains(nameof(design.Title), changed);
    }

    /// <summary>Set each of <paramref name="names"/> that the view lets a person edit to the value it shows, as a field left as it was does.</summary>
    private static void HandBack(object view, IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            PropertyInfo property = view.GetType().GetProperty(name)!;
            if (property.SetMethod is { IsPublic: true } && property.GetIndexParameters().Length == 0)
            {
                property.SetValue(view, property.GetValue(view));
            }
        }
    }

    /// <summary>
    /// The preview is for the station chosen, as it prints. This machine's station takes
    /// its own settings, here a printer at another dpi and an items file of its own, as at
    /// the counter; another station's settings are on that computer, so it is as the
    /// configuration has it. Test print is this machine's station whichever the preview is
    /// for, and the screen says so while they differ.
    /// </summary>
    [Fact]
    public void ThePreviewIsForTheStationAsItPrints()
    {
        using var temp = new TempFolder();
        string items = temp.File("own-items.csv");
        File.WriteAllText(items, "code,name,price,uom,net_wt,template\n200001,Trail Mix,6.49,FW,9,A\n");
        var own = new LocalSettings { Station = "north", Printer = new PrinterProfile { Output = PrinterOutput.Png, Dpi = 203 }, ItemsPath = items };
        string config = Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores", "gumption.jsonc");
        DesignerViewModel design = TestStation.Own(temp.File("station"), config, own).Design();
        design.Start(null);

        Assert.Equal("north", design.SelectedStation?.Id);
        Assert.Equal(["200001"], design.Products.Select(p => p.Code));
        Assert.Contains("at 203 dpi", design.RenderSummary, StringComparison.Ordinal);
        Assert.EndsWith("at 203 dpi", design.StockDots, StringComparison.Ordinal);
        Assert.Null(design.TestPrintNote);

        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        design.Start(null); // drawn now, rather than on the screen's timer; a reload keeps the station
        Assert.Equal("south", design.SelectedStation?.Id);
        Assert.DoesNotContain(design.Products, p => p.Code == "200001");
        Assert.Contains("at 305 dpi", design.RenderSummary, StringComparison.Ordinal);
        Assert.EndsWith("at 305 dpi", design.StockDots, StringComparison.Ordinal);
        Assert.Equal("Test print uses North Store, this machine's station.", design.TestPrintNote);
    }

    [Fact]
    public async Task SaveNeverLosesADesignToAnothersName()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        string folder = Path.Combine(site, "designs", "templates");
        string shelf = File.ReadAllText(Path.Combine(folder, "shelf-2x1.json"));

        // Renamed to a name another design has: refused, and neither file touched. Saved,
        // the other design's file was written over and this one's deleted.
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "product-4x6");
        design.TemplateId = "shelf-2x1";
        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Not saved: two designs are called \"shelf-2x1\"; give one of them another name", design.Status);
        Assert.True(design.IsDirty);
        Assert.Equal(shelf, File.ReadAllText(Path.Combine(folder, "shelf-2x1.json")));
        Assert.True(File.Exists(Path.Combine(folder, "product-4x6.json")));
        design.TemplateId = "product-4x6";

        // Deleted, and its name given to a new design, in one save: the new one is kept.
        // Saved, its file was written, then deleted as the deleted design's.
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "shelf-2x1");
        design.DeleteTemplateCommand.Execute(null);
        design.NewTemplateCommand.Execute(null);
        design.TemplateId = "shelf-2x1";
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        Assert.Contains("\"New design\"", File.ReadAllText(Path.Combine(folder, "shelf-2x1.json")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeepTheirsOpensTheirs()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(site.Share));
        Assert.Equal(FollowOutcome.Installed, (await new SiteFollower(station.Machine, Sites.Folder(site.Share)).RefreshAsync(Ct)).Outcome);

        string work = await ChangedAfterSomeoneElsePublished(station, site);
        DesignerViewModel design = station.Design();
        design.Start(null);
        string? asked = null;
        design.Choose = (question, _, _) =>
        {
            asked = question;
            return false; // Keep theirs
        };

        await design.SaveCommand.ExecuteAsync(null);
        Assert.Contains("someone else published", asked, StringComparison.Ordinal);
        Assert.StartsWith("Kept theirs", design.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("changed here", File.ReadAllText(work), StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeepTheirsKeepsTheChangesWhenTheirsCannotBeOpenedHere()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);

        // This computer reads the site through a copy that has not caught up, as a CDN in
        // front of it can be, and publishes to the share behind it.
        string cache = temp.File("cache");
        Copy(site.Share, cache);
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(cache), publish: Sites.Folder(site.Share));
        Assert.Equal(FollowOutcome.Installed, (await new SiteFollower(station.Machine, Sites.Folder(cache)).RefreshAsync(Ct)).Outcome);

        string work = await ChangedAfterSomeoneElsePublished(station, site);
        DesignerViewModel design = station.Design();
        design.Start(null);
        design.Choose = (_, _, _) => false; // Keep theirs

        await design.SaveCommand.ExecuteAsync(null);
        Assert.Contains("Theirs could not be opened here", design.Status, StringComparison.Ordinal);
        Assert.Contains("changed here", File.ReadAllText(work), StringComparison.Ordinal);
    }

    /// <summary>
    /// A setup that starts to use what an earlier Gumption does not know is published once
    /// whoever saves agrees that computers not updated are left behind (D33). Until then the
    /// change stays here.
    /// </summary>
    [Fact]
    public async Task LeavingComputersNotUpdatedBehindIsAskedFirst()
    {
        using var temp = new TempFolder();
        string site = temp.File("site"), share = Directory.CreateDirectory(temp.File("share")).FullName;
        Copy(Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores"), site);
        PublishResult first = await Sites.Publish(share, site, null);
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(share));
        Assert.Equal(FollowOutcome.Installed, (await new SiteFollower(station.Machine, Sites.Folder(share)).RefreshAsync(Ct)).Outcome);
        DesignerViewModel design = station.Design();
        design.Start(null);
        var asked = new List<string>();
        bool answer = false;
        design.Choose = (question, yes, no) =>
        {
            asked.Add($"{question} [{yes}] [{no}]");
            return answer;
        };

        design.SelectedStation = design.Stations.First();
        design.SelectedStation.DateLabelLaws = ["US-CA"];
        design.StationName = "North Shop";
        await design.SaveCommand.ExecuteAsync(null);
        Assert.Contains("which Gumption 0.4.2 and earlier do not know", Assert.Single(asked), StringComparison.Ordinal);
        Assert.EndsWith("Publish it now? [Publish now] [Not yet]", asked[0], StringComparison.Ordinal);
        Assert.StartsWith("Not published yet: your changes are saved on this computer.", design.Status, StringComparison.Ordinal);
        Assert.Contains("changes not yet published", design.SiteNote, StringComparison.Ordinal);
        Assert.Equal(first.Pointer!.Snapshot, Published().Snapshot);

        answer = true;
        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal(2, asked.Count);
        Assert.StartsWith("Published to", design.Status, StringComparison.Ordinal);
        Assert.Equal(["date-label-laws"], Published().Needs!.Select(n => n.Feature));

        SitePointer Published() => SitePointer.FromJson(File.ReadAllBytes(Path.Combine(share, SitePointer.FileName)));
    }

    /// <summary>Replacing what is published from the Sharing screen asks the same, after asking whether to replace it at all.</summary>
    [Fact]
    public async Task ReplacingASharedSetupAsksBeforeLeavingComputersBehind()
    {
        using var temp = new TempFolder();
        string fixture = Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores");
        string there = temp.File("there"), machine = temp.File("machine"), share = Directory.CreateDirectory(temp.File("share")).FullName;
        Copy(fixture, there);
        PublishResult first = await Sites.Publish(share, there, null);
        Copy(fixture, machine);
        Sites.Edit(Path.Combine(machine, "gumption.jsonc"), "\"name\": \"North Store\",", "\"name\": \"North Store\", \"dateLabelLaws\": [\"US-CA\"],");
        var sharing = new SharedSiteViewModel(TestStation.Own(machine, Path.Combine(machine, "gumption.jsonc"), new LocalSettings()).Session);
        sharing.Read.Location = share;
        var asked = new List<string>();
        int yes = 1;
        sharing.Choose = (question, _, _) =>
        {
            asked.Add(question);
            return asked.Count <= yes;
        };

        await sharing.PublishOwnCommand.ExecuteAsync(null);
        Assert.Equal(2, asked.Count);
        Assert.Contains("Replace it", asked[0], StringComparison.Ordinal);
        Assert.Contains("Gumption 0.4.2 and earlier do not know", asked[1], StringComparison.Ordinal);
        Assert.Equal("Kept what is there; nothing was published.", sharing.Status);
        Assert.Equal(first.Pointer!.Snapshot, SitePointer.FromJson(File.ReadAllBytes(Path.Combine(share, SitePointer.FileName))).Snapshot);

        asked.Clear();
        yes = 2;
        await sharing.PublishOwnCommand.ExecuteAsync(null);
        Assert.StartsWith("Published to", sharing.Status, StringComparison.Ordinal);

        // What a computer without something the setup needs is told by Try it.
        SitePointer newer = SitePointer.FromJson(File.ReadAllBytes(Path.Combine(share, SitePointer.FileName))) with { Needs = [new SiteNeed("holograms", "holograms", "0.9.0")] };
        File.WriteAllBytes(Path.Combine(share, SitePointer.FileName), newer.ToJson());
        await sharing.TryCommand.ExecuteAsync(null);
        Assert.Contains("but it uses holograms, which Gumption", sharing.Status, StringComparison.Ordinal);
        Assert.Contains("so update Gumption here first; this computer may publish there.", sharing.Status, StringComparison.Ordinal);
    }

    /// <summary>
    /// Open the Design screen on <paramref name="station"/>, let someone else publish, then
    /// change this computer's working copy, as an edit not yet saved would. The working
    /// copy's configuration file.
    /// </summary>
    private static async Task<string> ChangedAfterSomeoneElsePublished(TestStation station, PublishedSite site)
    {
        station.Design().Start(null); // makes the working copy from the copy installed
        await site.PublishChange("someone else", site.First.Pointer!.Snapshot);
        string work = new SiteWork(Path.Combine(station.Machine, "shared")).ConfigPath;
        Assert.True(File.Exists(work), "the Design screen made no working copy");
        File.AppendAllText(work, "\n// changed here\n");
        return work;
    }

    private static void Copy(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}
