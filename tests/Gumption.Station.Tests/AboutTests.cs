using System.Reflection;
using System.Xml.Linq;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// Settings' About section: Gumption's copyright, that it is free software with no
/// warranty, and its licence to read, as the AGPL asks a program with a screen to show.
/// </summary>
public sealed class AboutTests
{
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
        using var temp = new TempFolder();
        SettingsViewModel settings = Settings(temp);

        Assert.Contains("About", settings.Sections);
        Assert.Equal(typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()!.Copyright, settings.Copyright);
        Assert.StartsWith("Copyright (C) ", settings.Copyright, StringComparison.Ordinal);
        Assert.Contains("GNU Affero General Public License, version 3 or (at your option) any later version", settings.LicenceStatement, StringComparison.Ordinal);
        Assert.Contains("no warranty", settings.LicenceStatement, StringComparison.Ordinal);

        // The licence itself, as it ships beside Gumption, flowed to wrap to the screen.
        Assert.Equal(LegalNotices.Flow(File.ReadAllText(Path.Combine(Repo.Root, "LICENSE"))), settings.LicenceText);
    }

    [Fact]
    public void AboutShowsTheNoticesOfThePartsGumptionIsBuiltOn()
    {
        using var temp = new TempFolder();
        SettingsViewModel settings = Settings(temp);
        var changed = new List<string?>();
        settings.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        settings.Licence = settings.Licences.Single(c => c.Label == "Parts it is built on").Value;

        Assert.Contains(nameof(SettingsViewModel.LicenceText), changed);
        Assert.Contains(nameof(SettingsViewModel.LicenceTitle), changed);
        Assert.Equal("The notices of the parts Gumption is built on", settings.LicenceTitle);
        Assert.Equal(LegalNotices.Flow(File.ReadAllText(Path.Combine(Repo.Root, "THIRD-PARTY-NOTICES.txt"))), settings.LicenceText);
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
        Assert.Contains(".NET: the runtime, Windows Presentation Foundation, and the Microsoft.Extensions libraries for configuration, " +
            "dependency injection, hosting, logging and options.", notices);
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

        string text = LegalNotices.Read(temp.Path, LegalNotices.LicenceFile);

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
