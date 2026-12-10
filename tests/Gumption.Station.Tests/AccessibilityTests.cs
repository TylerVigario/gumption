using System.Xml.Linq;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>What screen readers, and tools/ui, can reach on the station's screens.</summary>
public sealed class AccessibilityTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    /// Controls a person fills in, chooses from or reads through, which a screen reader
    /// announces by name alone: a document's name says what it is before its text is read.
    /// </summary>
    private static readonly string[] Fields = ["TextBox", "PasswordBox", "ComboBox", "ListBox", "Slider", "FlowDocumentScrollViewer"];

    private static IEnumerable<(string File, XDocument Xaml)> Screens() =>
        Directory.EnumerateFiles(Path.Combine(Repo.Root, "src", "Gumption.Station"), "*.xaml", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(file => (Path.GetFileName(file), XDocument.Load(file, LoadOptions.SetLineInfo)));

    /// <summary>
    /// Every field and list has a name for UI Automation: the label a person sees beside it
    /// (AutomationProperties.LabeledBy), or, with none, AutomationProperties.Name. Without
    /// one, a screen reader says only "edit" or "list", and Axe.Windows fails the screen, as
    /// it failed every screen before 2026-12-10. Parts of a control's own template are not
    /// fields.
    /// </summary>
    [Fact]
    public void EveryFieldIsNamedForScreenReaders()
    {
        var fields = Screens()
            .SelectMany(s => s.Xaml.Descendants()
                .Where(e => Fields.Contains(e.Name.LocalName) && !e.Ancestors().Any(a => a.Name.LocalName == "ControlTemplate"))
                .Select(e => (s.File, Line: ((System.Xml.IXmlLineInfo)e).LineNumber, Element: e)))
            .ToList();

        Assert.True(fields.Count > 60, $"only {fields.Count} fields found: is the search looking in the right place?");
        Assert.All(fields, f => Assert.True(
            f.Element.Attribute("AutomationProperties.LabeledBy") is not null || f.Element.Attribute("AutomationProperties.Name") is not null,
            $"{f.File}:{f.Line}: a {f.Element.Name.LocalName} with no AutomationProperties.LabeledBy or AutomationProperties.Name"));
    }

    /// <summary>A field labelled by an element names one in the same file, and that element is a label.</summary>
    [Fact]
    public void EveryLabelAFieldNamesIsThere()
    {
        var references = Screens()
            .SelectMany(s => s.Xaml.Descendants()
                .Select(e => (string?)e.Attribute("AutomationProperties.LabeledBy"))
                .OfType<string>()
                .Select(binding => (s.File, s.Xaml, Target: System.Text.RegularExpressions.Regex.Match(binding, @"ElementName=(\w+)").Groups[1].Value)))
            .ToList();

        Assert.NotEmpty(references);
        Assert.All(references, r =>
        {
            XElement? label = r.Xaml.Descendants().SingleOrDefault(e => (string?)e.Attribute(Xaml + "Name") == r.Target);
            Assert.True(label is not null, $"{r.File}: a field is labelled by '{r.Target}', which is not there");
            Assert.Equal("TextBlock", label.Name.LocalName);
            Assert.False(string.IsNullOrWhiteSpace((string?)label.Attribute("Text")), $"{r.File}: the label '{r.Target}' has no text");
        });
    }

    /// <summary>
    /// WPF exposes a tab's contents to UI Automation through the content presenter named
    /// PART_SelectedContentHost. A restyled TabControl without that name shows its tabs to
    /// a screen reader and nothing in them: the Design screen's whole Properties panel was
    /// hidden that way, and the touch audit measured around it without saying so.
    /// </summary>
    [Fact]
    public void EveryRestyledTabControlShowsItsContentsToUiAutomation()
    {
        var presenters = Screens()
            .SelectMany(s => s.Xaml.Descendants()
                .Where(e => e.Name.LocalName == "ContentPresenter" && (string?)e.Attribute("ContentSource") == "SelectedContent")
                .Select(e => (s.File, Name: (string?)e.Attribute(Xaml + "Name"))))
            .ToList();

        Assert.NotEmpty(presenters);
        Assert.All(presenters, p => Assert.True(p.Name == "PART_SelectedContentHost",
            $"{p.File}: a tab's content presenter is named '{p.Name}', not PART_SelectedContentHost"));
    }
}
