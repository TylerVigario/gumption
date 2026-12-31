using System.Windows.Media;
using Gumption.Configuration;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// What a wrong setting costs at the station: itself, and never the screen. A logo that
/// cannot be read is left off, and the printer can be aligned while the facts are away.
/// </summary>
public sealed class BadInputScreenTests
{
    private static string TwoStores => Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores");

    private static string Copy(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        return to;
    }

    /// <summary>It stopped the station with an error of .NET's that named nothing (D77).</summary>
    [Fact]
    public void AStationWithNullWhereAListBelongsSaysWhere()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        Sites.Edit(Path.Combine(site, "stations", "station.json"), "\"products\": {", "\"products\": { \"rules\": null,");

        TestStation station = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"));
        station.View.Initialize();

        Assert.True(station.View.HasLoadErrors);
        Assert.Equal("stations/station.json $.products.rules: null is no value for this setting: give it one, or take the setting out to have its default", station.View.LoadErrors[0]);
    }

    [Fact]
    public void AStationWhoseLogoOrAccentCannotBeReadOpensWithGumptionsOwn()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        File.WriteAllText(Path.Combine(site, "logo.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"/>");
        Sites.Edit(Path.Combine(site, "gumption.jsonc"),
            "// \"branding\": { \"name\": \"Your Business\", \"logo\": \"logo.png\", \"accent\": \"#1F6FEB\" },",
            "\"branding\": { \"name\": \"Your Business\", \"logo\": \"logo.svg\", \"accent\": \"#12345\" },");

        TestStation station = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"));
        station.View.Initialize();

        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        Assert.Null(station.View.Logo);
        Assert.Contains(station.Session.Issues, i => i.Where == "branding.logo" && i.Severity == IssueSeverity.Warning);
        Assert.Contains(station.Session.Issues, i => i.Where == "branding.accent" && i.Severity == IssueSeverity.Warning);
    }

    [Fact]
    public void AnIconFontIsNamedAsOneThatCannotBeMeasured()
    {
        Assert.SkipUnless(Fonts.SystemFontFamilies.Any(f => f.Source == "Segoe MDL2 Assets"), "Segoe MDL2 Assets is not installed");
        var zone = new ZoneViewModel(new ZoneSpec { Id = "icon", X = Length.Zero, Y = Length.Zero, Width = Length.FromInches(1), Height = Length.FromInches(0.25), Face = new FaceConfig { Family = "Arial" } });
        Assert.StartsWith("Resolves to arial.ttf", zone.Face.Resolution, StringComparison.Ordinal);

        zone.Face.Family = "Segoe MDL2 Assets";
        Assert.Contains("has no lowercase o", zone.Face.Resolution, StringComparison.Ordinal);
        zone.Face.PinFile(); // nothing to pin, and no fault
    }

    [Fact]
    public void ChoosingGumptionsFontsTakesItsFamilyAndDropsTheWindowsNotes()
    {
        // A Windows font's file and version are noted so a computer that differs is warned;
        // they mean nothing for a font Gumption ships, the same file everywhere (D16).
        var zone = new ZoneViewModel(new ZoneSpec
        {
            Id = "name", X = Length.Zero, Y = Length.Zero, Width = Length.FromInches(1), Height = Length.FromInches(0.25),
            Face = new FaceConfig { Family = "Arial", Weight = "Bold" },
        });
        zone.Face.PinFile();
        Assert.Equal("arialbd.ttf", zone.Face.ExpectFile);
        Assert.StartsWith("Version ", zone.Face.ExpectVersion, StringComparison.Ordinal);
        Assert.True(zone.Face.IsWindowsFont);
        Assert.Contains("Arial", zone.Face.Families);

        zone.Face.Source = Typography.FontSource.Gumption;

        Assert.Equal("Noto Sans", zone.Face.Family);
        Assert.Equal(string.Empty, zone.Face.ExpectFile);
        Assert.Equal(string.Empty, zone.Face.ExpectVersion);
        Assert.False(zone.Face.IsWindowsFont);
        Assert.Equal(["Noto Sans"], zone.Face.Families);
        Assert.Equal("Resolves to notosans-bold.ttf, Version 2.015, Gumption's own.", zone.Face.Resolution);

        zone.Face.Weight = "Black";
        Assert.StartsWith("Resolves to notosans-bold.ttf, Version 2.015, Gumption's own. Not the face named: Noto Sans has no Black face here", zone.Face.Resolution, StringComparison.Ordinal);
    }

    [Fact]
    public void ANewTextElementIsSetInGumptionsOwnFont()
    {
        var zone = new ZoneViewModel(new ZoneSpec { Id = "box", Type = ZoneType.Box, X = Length.Zero, Y = Length.Zero, Width = Length.FromInches(1), Height = Length.FromInches(0.25) });

        zone.Type = ZoneType.Text;

        Assert.Equal("Noto Sans", zone.Face.Family);
        Assert.Equal(Typography.FontSource.Gumption, zone.Face.Source);
    }

    [Fact]
    public void ThePrinterCanBeAlignedWhileTheFactsAreHeldButNoLabelPrints()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        TestStation station = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Station = "north" });
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));

        // The facts go, and the copy of them this computer keeps passes the 7 days the site allows.
        File.Move(Path.Combine(site, "facts", "products.csv"), Path.Combine(site, "facts", "products-away.csv"));
        station.Clock.Now += TimeSpan.FromDays(8);
        station.View.ReloadCommand.ExecuteAndWait();
        Assert.All(station.Session.Products, p => Assert.NotEmpty(p.Holds));

        var settings = new SettingsViewModel(station.Session);
        settings.PrintTestPatternCommand.ExecuteAndWait();
        Assert.StartsWith("Test pattern: ", settings.Status, StringComparison.Ordinal);

        settings.PrintTestLabelCommand.ExecuteAndWait();
        Assert.StartsWith("Not printed: ", settings.Status, StringComparison.Ordinal);
        Assert.Contains("7 days", settings.Status, StringComparison.Ordinal);

        // Asked again, it ends the same, which a screen reader says again (D60).
        string first = settings.Status;
        var said = new List<string>();
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.Status) && settings.Status.Length > 0)
            {
                said.Add(settings.Status);
            }
        };
        settings.PrintTestLabelCommand.ExecuteAndWait();
        Assert.Equal([first], said);
    }

    [Fact]
    public void ThePrinterCanBeAlignedBeforeTheStationHasAList()
    {
        // A station in its guided setup, its list not yet named: Settings opens, as the
        // setup's printer page does, to choose the printer and align it.
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"), setUp: false);
        LoadResult loaded = ConfigLoader.Load(Path.Combine(site, "gumption.jsonc"));
        StationProfile unlisted = loaded.Config!.Stations.Single();
        unlisted.Products.Path = string.Empty;
        StationStore.Save(loaded.Config, unlisted);
        TestStation station = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Printer = new PrinterProfile { Output = PrinterOutput.Png } });
        station.View.Initialize();
        Assert.False(station.Session.Station?.Products.HasList ?? true);

        var settings = new SettingsViewModel(station.Session);
        settings.PrintTestPatternCommand.ExecuteAndWait();
        Assert.StartsWith("Test pattern: ", settings.Status, StringComparison.Ordinal);

        settings.PrintTestLabelCommand.ExecuteAndWait();
        Assert.Equal("Not printed: this station has no product list yet, so there is no product to print; a test pattern prints without one.", settings.Status);
    }
}
