using System.Xml.Linq;
using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>How often a station reads its list and its facts again, and how old either may be, set on Stations (D86).</summary>
public sealed class StationAgesTests
{
    private static DesignerViewModel Open(TempFolder temp, string? site = null)
    {
        site ??= Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("desk"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        return design;
    }

    private static (double, double?, double?) Times(DesignerViewModel design) =>
        design.SelectedStation!.Products.Offline is var o ? (o.CheckMinutes, o.WarnAfterHours, o.RefuseAfterDays) : default;

    private static PartEntry Part(DesignerViewModel design) => design.Part[nameof(StationPart.Ages)];

    [Fact]
    public async Task TheTimesAreTypedSavedAndOpenedAgain()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = Open(temp, site);
        Assert.Equal(("10", "24", "7", false, false), (design.CheckMinutes, design.WarnAfterHours, design.HoldAfterDays, design.NeverWarns, design.NeverHolds));
        Assert.Equal((StationSection.List, "How old the list and the facts may be"), (Part(design).Section, Part(design).Name));
        Assert.False(Part(design).Changed);

        design.CheckMinutes = "5";
        design.WarnAfterHours = " 1.5 ";
        design.HoldAfterDays = "1";
        Assert.Equal((5, 1.5, 1), Times(design));
        Assert.Equal(("Read every 5 minutes. A warning after 1.5 hours, and no labels after 1 day.", true), (Part(design).Summary, Part(design).Changed));

        design.NeverWarns = true;
        design.NeverHolds = true;
        Assert.Equal((5, null, null), Times(design));
        Assert.Equal((string.Empty, string.Empty), (design.WarnAfterHours, design.HoldAfterDays));
        Assert.Equal("Read every 5 minutes. Never a warning, and labels never held.", Part(design).Summary);

        await design.SaveStationsCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        DesignerViewModel again = Open(temp, site);
        Assert.Equal((5, null, null), Times(again));
        Assert.True(again.NeverWarns && again.NeverHolds);

        // Out of Never, by its button or by a number.
        again.NeverWarns = false;
        again.HoldAfterDays = "3";
        Assert.Equal((5, 24, 3), Times(again));
        Assert.Equal((false, "24", false), (again.NeverWarns, again.WarnAfterHours, again.NeverHolds));
    }

    [Theory]
    [InlineData(nameof(DesignerViewModel.CheckMinutes), "0", "Minutes between reads must be a number from 1 to 1,440, not \"0\".")]
    [InlineData(nameof(DesignerViewModel.CheckMinutes), "0.5", "Minutes between reads must be a number from 1 to 1,440, not \"0.5\".")]
    [InlineData(nameof(DesignerViewModel.CheckMinutes), "1441", "Minutes between reads must be a number from 1 to 1,440, not \"1441\".")]
    [InlineData(nameof(DesignerViewModel.CheckMinutes), "", "Minutes between reads must be a number from 1 to 1,440.")]
    [InlineData(nameof(DesignerViewModel.WarnAfterHours), "0", "Hours before a warning must be a number above 0, up to 87,600, not \"0\".")]
    [InlineData(nameof(DesignerViewModel.WarnAfterHours), "-3", "Hours before a warning must be a number above 0, up to 87,600, not \"-3\".")]
    [InlineData(nameof(DesignerViewModel.HoldAfterDays), "a week", "Days before labels are held must be a number above 0, up to 3,650, not \"a week\".")]
    [InlineData(nameof(DesignerViewModel.HoldAfterDays), "3651", "Days before labels are held must be a number above 0, up to 3,650, not \"3651\".")]
    public void WhatIsNoTimeSaysSoAndChangesNothing(string box, string typed, string note)
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        (string, string, string) before = (design.CheckMinutes, design.WarnAfterHours, design.HoldAfterDays);
        var raised = new List<string?>();
        design.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        typeof(DesignerViewModel).GetProperty(box)!.SetValue(design, typed);

        Assert.Equal(note, design.AgesNote);
        Assert.Equal(before, (design.CheckMinutes, design.WarnAfterHours, design.HoldAfterDays));
        Assert.Contains(box, raised); // so that the box shows what is set again
        Assert.False(design.IsDirty);

        design.HoldAfterDays = "6";
        Assert.Empty(design.AgesNote);
    }

    /// <summary>Each station has its own times, and choosing another shows that one's.</summary>
    [Fact]
    public void AnotherStationShowsItsOwnTimes()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp, new RunningStation(temp).Site);
        StationProfile first = design.SelectedStation!;
        design.HoldAfterDays = "2";
        var raised = new List<string?>();
        design.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        design.SelectedStation = design.Stations.First(s => s != first);

        Assert.Equal("7", design.HoldAfterDays);
        Assert.Contains(nameof(DesignerViewModel.HoldAfterDays), raised);
        Assert.Contains(nameof(DesignerViewModel.NeverHolds), raised);
    }

    /// <summary>A box emptied says neither a time nor never, so what was set stays.</summary>
    [Fact]
    public void AnEmptyBoxChangesNothing()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        design.WarnAfterHours = "";
        design.NeverHolds = true;
        design.HoldAfterDays = "";

        Assert.Equal((10, 24, null), Times(design));
        Assert.Empty(design.AgesNote);
    }

    [Fact]
    public void AWarningAfterTheHoldIsSaidInThePart()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        design.WarnAfterHours = "48";
        design.HoldAfterDays = "1";

        StationProblem problem = Assert.Single(Part(design).Problems);
        Assert.Contains("the warning comes after labels are already held", problem.Text, StringComparison.Ordinal);
        Assert.False(problem.Blocks);
    }

    /// <summary>The counter's notice of an age is its own line, which a screen reader is told of as it comes and not for each hour.</summary>
    [Fact]
    public void TheCounterSaysAnAgeInALineOfItsOwn()
    {
        XDocument main = XDocument.Load(Path.Combine(Repo.Root, "src", "Gumption.Station", "MainWindow.xaml"));
        XElement said = Assert.Single(main.Descendants(), e => e.Name.LocalName == "TextBlock" && (string?)e.Attribute("Text") == "{Binding AgeNote}");
        Assert.Equal(("Polite", "True"), ((string?)said.Attributes().Single(a => a.Name.LocalName == "Announce.Changes"), (string?)said.Attributes().Single(a => a.Name.LocalName == "Announce.ExceptNumbers")));
        Assert.Contains(said.Parent!.Elements(), e => (string?)e.Attribute("Content") == "{Binding AgeMark}");
    }
}
