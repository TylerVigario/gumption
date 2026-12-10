using System.Xml.Linq;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>What screen readers, and tools/ui, can reach on the station's screens.</summary>
public sealed class AccessibilityTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    /// WPF exposes a tab's contents to UI Automation through the content presenter named
    /// PART_SelectedContentHost. A restyled TabControl without that name shows its tabs to
    /// a screen reader and nothing in them: the Design screen's whole Properties panel was
    /// hidden that way, and the touch audit measured around it without saying so.
    /// </summary>
    [Fact]
    public void EveryRestyledTabControlShowsItsContentsToUiAutomation()
    {
        string screens = Path.Combine(Repo.Root, "src", "Gumption.Station");
        var presenters = Directory.EnumerateFiles(screens, "*.xaml", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(file => XDocument.Load(file).Descendants()
                .Where(e => e.Name.LocalName == "ContentPresenter" && (string?)e.Attribute("ContentSource") == "SelectedContent")
                .Select(e => (File: Path.GetFileName(file), Name: (string?)e.Attribute(Xaml + "Name"))))
            .ToList();

        Assert.NotEmpty(presenters);
        Assert.All(presenters, p => Assert.True(p.Name == "PART_SelectedContentHost",
            $"{p.File}: a tab's content presenter is named '{p.Name}', not PART_SelectedContentHost"));
    }
}
