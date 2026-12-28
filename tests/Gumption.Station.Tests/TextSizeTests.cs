using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Xml;
using System.Xml.Linq;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Text as large as Windows' text size setting asks (D57), on every screen.</summary>
public partial class TextSizeTests
{
    private static readonly string Screens = Path.Combine(Repo.Root, "src", "Gumption.Station");

    [Fact]
    public void At100PercentTextIsItsOwnSize()
    {
        Assert.All(Named().Values, size => Assert.Equal(size, TextSize.Of(size, 1)));
        Assert.Equal(800, TextSize.Room(800));
    }

    /// <summary>What WinUI's own curve gives for the same setting, worked out by hand.</summary>
    [Theory]
    [InlineData(12, 2.25, 26.06)]
    [InlineData(14, 2.25, 27.53)]
    [InlineData(14, 1.5, 19.41)]
    [InlineData(22, 2.25, 34.00)]
    [InlineData(34, 2.25, 44.52)]
    public void LargerTextGrowsByASmallerShare(double size, double factor, double expected) =>
        Assert.Equal(expected, TextSize.Of(size, factor), 2);

    /// <summary>A heading stays larger than what it heads, at every setting.</summary>
    [Fact]
    public void SizesKeepTheirOrder()
    {
        double[] sizes = [.. Named().Values.Order()];
        for (double factor = 1; factor <= TextSize.Most; factor += 0.05)
        {
            double[] shown = [.. sizes.Select(size => TextSize.Of(size, factor))];
            Assert.Equal(shown.Order(), shown);
            Assert.Equal(shown.Distinct(), shown);
        }
    }

    /// <summary>Windows' setting goes from 100% to 225%; a value outside that is not one it wrote.</summary>
    [Theory]
    [InlineData(0.5, 1)]
    [InlineData(9, TextSize.Most)]
    public void AFactorOutsideWindowsOwnIsTheNearestOfThem(double asked, double taken) =>
        Assert.Equal(TextSize.Of(14, taken), TextSize.Of(14, asked));

    [Fact]
    public void EverySizeChangesAndGoesBack() => OneThread.Run(() =>
    {
        ResourceDictionary own = Own(), over = [];
        TextSize.Fill(over, [own, over], 2.25);
        Assert.All(Named(), named => Assert.Equal(TextSize.Of(named.Value, 2.25), over[named.Key]));
        Assert.Equal(TextWrapping.Wrap, over["LongNames"]);
        Assert.True(((GridLength)over["CodeWidth"]).Value > ((GridLength)own["CodeWidth"]).Value);

        TextSize.Fill(over, [own, over], 1);
        Assert.All(own.Keys.Cast<object>(), key => Assert.Equal(own[key], over[key]));
        return Task.CompletedTask;
    });

    /// <summary>Text with a size of its own would stay small while the rest grew.</summary>
    [Fact]
    public void NoScreenHasATextSizeOfItsOwn()
    {
        List<string> faults = [];
        foreach ((string file, XElement element) in Elements())
        {
            foreach ((string property, XAttribute value) in Set(element).Where(set => set.Property == "FontSize"))
            {
                // The names on the canvas are in the label's units, and grow with its zoom.
                bool onTheLabel = Path.GetFileName(file) == "DesignWindow.xaml" && value.Value == "5";
                if (!onTheLabel && !(Reference().Match(value.Value) is { Success: true } named && Named().ContainsKey(named.Groups[1].Value)))
                {
                    faults.Add(Where(file, value));
                }
            }

            if (element.Name.LocalName == "Window" && element.Attribute("FontSize") is null)
            {
                faults.Add($"{Path.GetFileName(file)}: the window names no size, so what it holds takes WPF's");
            }
        }

        foreach (string file in Directory.EnumerateFiles(Screens, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
        {
            faults.AddRange(InCode().Matches(File.ReadAllText(file)).Select(m => $"{Path.GetFileName(file)}: {m.Value}"));
        }

        Assert.Empty(faults);
    }

    /// <summary>A height in pixels fits today's text and cuts larger text: it is a least height, or so many lines.</summary>
    [Fact]
    public void NothingWithWordsHasAHeightThatCutsThem()
    {
        string[] words = ["TextBlock", "ComboBox", "Button", "ToggleButton", "RepeatButton", "CheckBox", "TextBox", "PasswordBox"];
        Assert.Empty(Elements()
            .Where(e => words.Contains(e.Element.Name.LocalName) && (string?)e.Element.Attribute("AcceptsReturn") != "True")
            .SelectMany(e => e.Element.Attributes()
                .Where(a => a.Name.LocalName is "Height" or "MaxHeight" && double.TryParse(a.Value, CultureInfo.InvariantCulture, out _))
                .Select(a => Where(e.File, a))));
    }

    [Fact]
    public void ALimitInLinesGrowsWithTheText()
    {
        double Lines(double size, int lines) => (double)LinesOfText.High.Convert(size, typeof(double), lines.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        Assert.Equal(55, Lines(13, 3));
        Assert.True(Lines(TextSize.Of(13, 2.25), 3) >= 3 * 1.33 * TextSize.Of(13, 2.25));
        Assert.Equal(55.0, LinesOfText.Holding.Convert(13.0, typeof(double), "3", CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(800, Dock.Right)]
    [InlineData(480, Dock.Right)]
    [InlineData(390, Dock.Bottom)]
    public void AStatusBarStacksWhereItHasNoRoom(double width, Dock expected) =>
        Assert.Equal(expected, TextSize.BesideOrUnder(width));

    private static Dictionary<string, double> Named()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return XDocument.Load(Path.Combine(Screens, "TextSizes.xaml")).Descendants()
            .Where(e => e.Name.LocalName == "Double")
            .ToDictionary(e => (string)e.Attribute(x + "Key")!, e => double.Parse(e.Value, CultureInfo.InvariantCulture));
    }

    private static ResourceDictionary Own()
    {
        using FileStream file = File.OpenRead(Path.Combine(Screens, "TextSizes.xaml"));
        return (ResourceDictionary)XamlReader.Load(file);
    }

    private static IEnumerable<(string File, XElement Element)> Elements() =>
        Directory.EnumerateFiles(Screens, "*.xaml")
            .SelectMany(file => XDocument.Load(file, LoadOptions.SetLineInfo).Descendants().Select(element => (file, element)));

    /// <summary>What an element sets, as attributes or as a style's setter.</summary>
    private static IEnumerable<(string Property, XAttribute Value)> Set(XElement element) =>
        element.Name.LocalName == "Setter"
            ? element.Attribute("Value") is { } value ? [(((string?)element.Attribute("Property"))?.Split('.')[^1] ?? "", value)] : []
            : element.Attributes().Select(a => (a.Name.LocalName.Split('.')[^1], a));

    private static string Where(string file, XAttribute attribute) =>
        $"{Path.GetFileName(file)}:{((IXmlLineInfo)attribute).LineNumber} {attribute.Name.LocalName}={attribute.Value}";

    [GeneratedRegex(@"^\{DynamicResource (Text\d+)\}$")]
    private static partial Regex Reference();

    [GeneratedRegex(@"\bFontSize\s*=\s*[\d.]+|SetValue\([\w.]*FontSizeProperty,\s*[\d.]+")]
    private static partial Regex InCode();
}
