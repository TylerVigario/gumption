using System.Reflection;
using System.Xml.Linq;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// About Gumption: its copyright, that it is free software with no warranty, and its
/// licence to read, as the AGPL asks a program with a screen to show. Settings shows it
/// as a section, and the Design screen, which at a desk has no Settings, from its toolbar.
/// </summary>
public sealed class AboutTests
{
    private static string Screen(string file) => Path.Combine(Repo.Root, "src", "Gumption.Station", file);

    private static SettingsViewModel Settings(TempFolder temp)
    {
        TestStation station = TestStation.Own(temp.File("station"), Path.Combine(Repo.Root, "config", "gumption.jsonc"));
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        return new SettingsViewModel(station.Session);
    }

    [Fact]
    public void AboutShowsTheCopyrightTheLicenceAndThatThereIsNoWarranty()
    {
        var about = new AboutViewModel();

        Assert.Equal(typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()!.Copyright, about.Copyright);
        Assert.StartsWith("Copyright (C) ", about.Copyright, StringComparison.Ordinal);
        Assert.Contains("GNU Affero General Public License, version 3 or (at your option) any later version", about.Statement, StringComparison.Ordinal);
        Assert.Contains("no warranty", about.Statement, StringComparison.Ordinal);

        // The licence itself, as it ships beside Gumption, flowed to wrap to the screen.
        Assert.Equal(LegalNotices.Flow(File.ReadAllText(Path.Combine(Repo.Root, "LICENSE"))), about.Text);
        Assert.Equal("Gumption's licence, the GNU Affero General Public License", about.Title);
    }

    /// <summary>About says where the source code is: the repository Directory.Build.props names, as the build carries it.</summary>
    [Fact]
    public void AboutSaysWhereTheSourceCodeIs()
    {
        string url = XDocument.Load(Path.Combine(Repo.Root, "Directory.Build.props"))
            .Descendants().Single(e => e.Name.LocalName == "RepositoryUrl").Value;

        Assert.StartsWith("https://", url, StringComparison.Ordinal);
        Assert.Equal(url, BuildInfo.SourceUrl);
        Assert.Equal($"Source code: {url}", new AboutViewModel().Source);
    }

    [Fact]
    public void AboutShowsTheNoticesOfThePartsGumptionIsBuiltOn()
    {
        var about = new AboutViewModel();
        var changed = new List<string?>();
        about.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        about.Shown = about.Texts.Single(c => c.Label == "Parts it is built on").Value;

        Assert.Contains(nameof(AboutViewModel.Text), changed);
        Assert.Contains(nameof(AboutViewModel.Title), changed);
        Assert.Equal("The notices of the parts Gumption is built on", about.Title);
        Assert.Equal(LegalNotices.Flow(File.ReadAllText(Path.Combine(Repo.Root, "THIRD-PARTY-NOTICES.txt"))), about.Text);
    }

    /// <summary>
    /// The station screen's menu and the Design screen's toolbar open About; Settings, which
    /// is what this computer is set to, does not show it. The Design screen's About offers
    /// no updates: installing one closes Gumption, and with it designs not yet saved.
    /// </summary>
    [Fact]
    public void TheMenuAndTheDesignScreenShowAboutAndSettingsDoesNot()
    {
        using var temp = new TempFolder();
        SettingsViewModel settings = Settings(temp);
        XDocument settingsWindow = XDocument.Load(Screen("SettingsWindow.xaml"));
        XDocument mainWindow = XDocument.Load(Screen("MainWindow.xaml"));
        XDocument designWindow = XDocument.Load(Screen("DesignWindow.xaml"));
        XDocument aboutWindow = XDocument.Load(Screen("AboutWindow.xaml"));

        Assert.DoesNotContain("About", settings.Sections);
        Assert.DoesNotContain(settingsWindow.Descendants(), e => e.Name.LocalName == "AboutPanel");
        Assert.Contains(mainWindow.Descendants(), e => e.Name.LocalName == "Button" && (string?)e.Attribute("AutomationProperties.Name") == "About" && (string?)e.Attribute("Click") == "OnAbout");
        Assert.Contains(designWindow.Descendants(), e => e.Name.LocalName == "Button" && (string?)e.Attribute("Content") == "About" && (string?)e.Attribute("Click") == "OnAboutClick");
        Assert.Contains(aboutWindow.Descendants(), e => e.Name.LocalName == "AboutPanel");
        Assert.Contains("new AboutWindow(this, _updates).ShowDialog()", File.ReadAllText(Screen("DesignWindow.xaml.cs")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("LICENSE")]
    [InlineData("THIRD-PARTY-NOTICES.txt")]
    public void FlowingALicenceChangesNoWord(string file)
    {
        string text = File.ReadAllText(Path.Combine(Repo.Root, file));
        string flowed = LegalNotices.Flow(text);

        Assert.Equal(Words(text), Words(flowed));
        Assert.True(Lines(flowed) < Lines(text) * 2 / 3, $"{file}: {Lines(text)} lines flowed to {Lines(flowed)}");
    }

    [Fact]
    public void FlowingJoinsTheLicencesWrappingAndKeepsItsHeadingsAndTheNoticesLabels()
    {
        string[] licence = LegalNotices.Flow(File.ReadAllText(Path.Combine(Repo.Root, "LICENSE"))).Split(Environment.NewLine);
        string[] notices = LegalNotices.Flow(File.ReadAllText(Path.Combine(Repo.Root, "THIRD-PARTY-NOTICES.txt"))).Split(Environment.NewLine);

        // A paragraph of section 5 is one line, its wrapping and indent gone; the next heading is still its own.
        Assert.Contains(
            "You may convey a work based on the Program, or the modifications to produce it from the Program, in the form of " +
            "source code under the terms of section 4, provided that you also meet all of these conditions:",
            licence);
        Assert.Contains("6. Conveying Non-Source Forms.", licence);

        // Headings centred for a page of 72 characters start at the left.
        Assert.Equal("GNU AFFERO GENERAL PUBLIC LICENSE", licence[0]);
        Assert.Contains("Preamble", licence);
        Assert.All(licence.Concat(notices), line => Assert.False(line.StartsWith(' '), $"indented: '{line}'"));

        // A part's description is one line; its labelled lines keep theirs, a value carried on
        // under its label joining it, and the padding that lines values up in Notepad gone.
        Assert.Contains(".NET: the runtime, Windows Presentation Foundation, the Microsoft.Extensions libraries for configuration, " +
            "dependency injection, hosting, logging and options, and its ODBC library, which reads an item list from a database.", notices);
        Assert.Contains("Packages: Serilog, Serilog.Extensions.Logging, Serilog.Sinks.File", notices);
        Assert.Contains("From: https://github.com/serilog", notices);
        Assert.Contains("Copyright: Copyright Serilog Contributors; Serilog.Extensions.Logging also Copyright (c) .NET Foundation", notices);
        Assert.Contains("Copyright: Copyright ZXing.Net authors, and the ZXing authors whose work it carries to .NET", notices);
    }

    [Fact]
    public void FlowingKeepsShortLinesThatWereNotWrapped()
    {
        string text = string.Join(Environment.NewLine,
            "A list, kept as it is written",
            "first",
            "second",
            "",
            "A paragraph wrapped by hand at about seventy characters, as licences are,",
            "which flows into one line.");

        Assert.Equal(
            string.Join(Environment.NewLine,
                "A list, kept as it is written",
                "first",
                "second",
                "",
                "A paragraph wrapped by hand at about seventy characters, as licences are, which flows into one line."),
            LegalNotices.Flow(text));
    }

    private static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static int Lines(string text) => text.ReplaceLineEndings("\n").Split('\n').Length;

    [Fact]
    public void ALicenceNotBesideGumptionSaysWhereToReadIt()
    {
        using var temp = new TempFolder();

        string text = new AboutViewModel(temp.Path).Text;

        Assert.Contains(LegalNotices.LicenceFile, text, StringComparison.Ordinal);
        Assert.Contains(LegalNotices.LicenceOnline, text, StringComparison.Ordinal);
    }

    /// <summary>A section added to the list with nothing to show would leave Settings blank when it is picked.</summary>
    [Fact]
    public void EverySettingsSectionHasAPageToShow()
    {
        using var temp = new TempFolder();
        SettingsViewModel settings = Settings(temp);
        XDocument window = XDocument.Load(Path.Combine(Repo.Root, "src", "Gumption.Station", "SettingsWindow.xaml"));
        var pages = window.Descendants()
            .Where(e => e.Name.LocalName == "Binding" && (string?)e.Attribute("Path") == "Section")
            .Select(e => (string?)e.Attribute("ConverterParameter"))
            .ToList();

        Assert.Equal(settings.Sections.Order(), pages.Order());
    }
}
