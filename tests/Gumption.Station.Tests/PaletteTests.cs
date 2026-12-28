using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// Gumption's colors (D56): words are 4.5:1 and marks and edges 3:1 on what they are drawn
/// on, in Gumption's own colors, with any site's accent, and in Windows' contrast themes.
/// </summary>
public partial class PaletteTests
{
    /// <summary>The colors in Windows 11's four contrast themes, from the files it keeps them in.</summary>
    private static readonly Dictionary<string, ContrastColors> Themes = new()
    {
        ["Aquatic"] = Theme(0x202020, 0xFFFFFF, 0x8EE3F0, 0x263B50, 0x202020, 0xFFFFFF),
        ["Desert"] = Theme(0xFFFAEF, 0x3D3D3D, 0x903909, 0xFFF5E3, 0xFFFAEF, 0x202020),
        ["Dusk"] = Theme(0x2D3236, 0xFFFFFF, 0xA1BFDE, 0x212D3B, 0x2D3236, 0xB6F6F0),
        ["Night sky"] = Theme(0x000000, 0xFFFFFF, 0xD6B4FD, 0x2B2B2B, 0x000000, 0xFFEE32),
    };

    /// <summary>What is written on what.</summary>
    private static readonly (string[] Words, string[] On)[] Written =
    [
        (["Ink", "Muted"], ["Surface", "Panel", "Bar", "Tray", "Info", "AccentSoft", "CautionSoft"]),
        (["Danger"], ["Surface", "Panel", "Bar", "DangerSoft", "AccentSoft"]),
        (["Caution"], ["Surface", "Panel", "CautionSoft", "GoSoft", "AccentSoft"]),
        (["Go"], ["Surface", "Panel", "GoSoft", "AccentSoft"]),
        (["Ink"], ["Selected", "GoSoft", "DangerSoft", "FieldFill", "Key"]),
        (["OnHeader", "OnHeaderSoft"], ["Header"]),
        (["OnHeaderKey"], ["HeaderKey"]),
        (["OnKey"], ["Key"]),
        (["OnFill"], ["GoFill", "CautionFill"]),
        (["OnAccent"], ["Accent"]),
        (["OnPaper"], ["Paper"]),
    ];

    /// <summary>The edges and marks something is found or told by, and what they are beside.</summary>
    private static readonly (string[] Marks, string[] On)[] Drawn =
    [
        (["FieldLine"], ["Surface", "Panel", "Bar", "Tray", "Info", "AccentSoft"]),
        (["AccentLine"], ["Surface", "Panel", "AccentSoft"]),
        (["Go", "Amber", "Danger"], ["Surface", "Panel", "Bar", "AccentSoft"]),
        (["Go", "Amber"], ["GoSoft"]),
        (["Amber"], ["CautionSoft"]),
        (["Danger"], ["DangerSoft"]),
        (["MarkSign"], ["Go", "Amber", "Danger"]),
        (["Caution"], ["Surface", "CautionSoft"]),
    ];

    [Fact]
    public void GumptionsOwnColorsAreReadable() => OneThread.Run(() =>
    {
        Assert.Empty(TooFaint(Own()));
        return Task.CompletedTask;
    });

    /// <summary>Pale, dark, middling and see-through: a site picks its own, and need not know about contrast.</summary>
    [Theory]
    [InlineData("#FFC400")]
    [InlineData("#8BC34A")]
    [InlineData("#00BCD4")]
    [InlineData("#777777")]
    [InlineData("#001F5B")]
    [InlineData("#C62828")]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    [InlineData("#401F6FEB")]
    public void AnySitesAccentIsReadable(string accent) => OneThread.Run(() =>
    {
        Dictionary<string, Color> colors = Own();
        foreach ((string key, Color color) in Palette.ForAccent((Color)ColorConverter.ConvertFromString(accent), Dictionary()))
        {
            colors[key] = color;
        }

        Assert.Empty(TooFaint(colors));
        return Task.CompletedTask;
    });

    /// <summary>A site that names Gumption's own accent gets Gumption's own colors, but for a rounding of the tint.</summary>
    [Fact]
    public void AnAccentThatCanBeReadIsLeftAsItIs() => OneThread.Run(() =>
    {
        Dictionary<string, Color> own = Own();
        Dictionary<string, Color> site = Palette.ForAccent(own["Accent"], Dictionary());
        Assert.Equal((own["Accent"], own["OnAccent"], own["AccentLine"]), (site["Accent"], site["OnAccent"], site["AccentLine"]));
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("Aquatic")]
    [InlineData("Desert")]
    [InlineData("Dusk")]
    [InlineData("Night sky")]
    public void AContrastThemesColorsAreReadable(string theme) => OneThread.Run(() =>
    {
        Dictionary<string, Color> colors = Own();
        foreach ((string key, Color color) in Palette.InContrast(Themes[theme]))
        {
            colors[key] = color;
        }

        // A row's words change with the row, so they are checked on it below.
        Assert.All(TooFaint(colors), fault => Assert.Matches("on (AccentSoft|Selected):", fault));
        foreach ((Ground ground, string face) in new[] { (Ground.Highlight, "AccentSoft"), (Ground.Highlight, "Selected"), (Ground.Key, "Key") })
        {
            Dictionary<string, Color> on = Palette.InContrast(Themes[theme], ground);
            foreach (string key in new[] { "Ink", "Muted", "Danger", "Caution", "Go", "Amber", "AccentLine", "FieldLine" })
            {
                Assert.True(Palette.Ratio(on[key], colors[face]) >= 4.5, $"{key} on {face} in {theme}");
            }

            Assert.True(Palette.Ratio(on["MarkSign"], on["Danger"]) >= 4.5, $"a mark's sign on {face} in {theme}");
            Assert.True(Palette.Ratio(on["OnAccent"], on["Accent"]) >= 4.5, $"a tick on {face} in {theme}");
        }

        return Task.CompletedTask;
    });

    /// <summary>One left out would stay Gumption's own in a contrast theme: dark on a dark screen, or a bright patch.</summary>
    [Fact]
    public void AContrastThemeReplacesEveryColorButTheLabels() => OneThread.Run(() =>
    {
        string[] kept = [.. Own().Keys.Except(Palette.InContrast(Themes["Dusk"]).Keys).Order()];
        Assert.Equal(["OnPaper", "Paper", "Scrim"], kept);
        return Task.CompletedTask;
    });

    /// <summary>A theme turned off while Gumption runs, or an accent taken out of a site, leaves nothing of itself.</summary>
    [Fact]
    public void AColorThatIsNoLongerReplacedGoesBack() => OneThread.Run(() =>
    {
        ResourceDictionary over = [];
        System.Windows.Controls.Border screen = new();
        screen.Resources.MergedDictionaries.Add(Dictionary());
        screen.Resources.MergedDictionaries.Add(over);
        screen.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "Panel");
        Color Shown() => ((SolidColorBrush)screen.Background).Color;

        Assert.Equal(Colors.White, Shown());
        Palette.Fill(over, Palette.InContrast(Themes["Dusk"]));
        Assert.Equal(Themes["Dusk"].Window, Shown());
        Palette.Fill(over, new() { ["Accent"] = Colors.Red });
        Assert.Equal(Colors.White, Shown());
        Palette.Fill(over, Palette.InContrast(Themes["Desert"]));
        Palette.Fill(over, []);
        Assert.Equal(Colors.White, Shown());
        return Task.CompletedTask;
    });

    /// <summary>A color of its own is one that neither a site's accent nor a contrast theme reaches.</summary>
    [Fact]
    public void NoScreenHasAColorOfItsOwn()
    {
        List<string> faults = [];
        HashSet<string> palette = [];
        string folder = Path.Combine(Repo.Root, "src", "Gumption.Station");
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (XElement brush in XDocument.Load(Path.Combine(folder, "Palette.xaml")).Descendants().Where(e => e.Name.LocalName == "SolidColorBrush"))
        {
            palette.Add((string)brush.Attribute(x + "Key")!);
        }

        string[] painted = ["Background", "Foreground", "BorderBrush", "Fill", "Stroke", "CaretBrush"];
        foreach (string file in Directory.EnumerateFiles(folder, "*.xaml").Where(f => Path.GetFileName(f) != "Palette.xaml"))
        {
            foreach (XElement element in XDocument.Load(file, LoadOptions.SetLineInfo).Descendants())
            {
                string? property = element.Name.LocalName == "Setter" ? ((string?)element.Attribute("Property"))?.Split('.')[^1] : null;
                foreach (XAttribute attribute in element.Attributes())
                {
                    string name = property is not null && attribute.Name.LocalName == "Value" ? property : attribute.Name.LocalName.Split('.')[^1];
                    string where = $"{Path.GetFileName(file)}:{((System.Xml.IXmlLineInfo)attribute).LineNumber} {name}={attribute.Value}";
                    if (painted.Contains(name) && !attribute.Value.StartsWith('{') && attribute.Value != "Transparent")
                    {
                        faults.Add(where);
                    }

                    if (attribute.Name == x + "Key" && palette.Contains(attribute.Value))
                    {
                        faults.Add(where + " hides the color of that name from what is inside");
                    }

                    if (Static().Match(attribute.Value) is { Success: true } named && palette.Contains(named.Groups[1].Value))
                    {
                        faults.Add(where + " never changes: DynamicResource");
                    }
                }
            }
        }

        Assert.Empty(faults);
    }

    /// <summary>
    /// In a contrast theme, words take the color made for what they are on: the page's on a
    /// button are two colors nobody chose to go together.
    /// </summary>
    [Fact]
    public void WhatIsFilledSaysWhatItsWordsAre()
    {
        // A named style counts for the words it sets, on the fill or in the bar.
        Dictionary<string, string[]> words = new()
        {
            ["Key"] = ["{DynamicResource OnKey}", "Key"],
            ["Accent"] = ["{DynamicResource OnAccent}"],
            ["GoFill"] = ["{DynamicResource OnFill}"],
            ["CautionFill"] = ["{DynamicResource OnFill}", "{StaticResource PrintButton}"],
            ["HeaderKey"] = ["{DynamicResource OnHeaderKey}"],
            ["Header"] = ["{DynamicResource OnHeader}", "{StaticResource HeaderButton}"],
        };
        List<string> faults = [];
        int filled = 0;
        foreach (string file in Directory.EnumerateFiles(Path.Combine(Repo.Root, "src", "Gumption.Station"), "*.xaml"))
        {
            foreach (XElement element in XDocument.Load(file, LoadOptions.SetLineInfo).Descendants())
            {
                string? fill = element.Name.LocalName == "Setter" && ((string?)element.Attribute("Property"))?.Split('.')[^1] == "Background"
                    ? (string?)element.Attribute("Value")
                    : (string?)element.Attribute("Background");
                if (fill is null || Dynamic().Match(fill) is not { Success: true } named || !words.TryGetValue(named.Groups[1].Value, out string[]? said))
                {
                    continue;
                }

                filled++;
                XElement whole = element.Ancestors().FirstOrDefault(e => e.Name.LocalName == "Style") ?? element;
                if (!whole.DescendantsAndSelf().Attributes().Any(a => said.Contains(a.Value)))
                {
                    faults.Add($"{Path.GetFileName(file)}:{((System.Xml.IXmlLineInfo)element).LineNumber} {fill} without {said[0]}");
                }
            }
        }

        Assert.True(filled > 20, $"{filled} found");
        Assert.Empty(faults);
    }

    [Fact]
    public void AThemesFileGivesItsColors()
    {
        using TempFolder temp = new();
        string file = temp.File("my.theme");
        File.WriteAllText(file, """
            [Theme]
            DisplayName=Mine
            [Control Panel\Colors]
            ButtonFace=45 50 54
            ButtonText=182 246 240
            GrayText=166 166 166
            Hilight=161 191 222
            HilightText=33 45 59
            Window=45 50 54
            WindowText=255 255 255
            """);
        Assert.Equal(Themes["Dusk"], ContrastColors.FromThemeFile(file));
        File.WriteAllText(file, "[Control Panel\\Colors]\nWindow=45 50\n");
        Assert.Null(ContrastColors.FromThemeFile(file));
        Assert.Null(ContrastColors.FromThemeFile(temp.File("none.theme")));
    }

    [GeneratedRegex(@"^\{StaticResource (\w+)\}$")]
    private static partial Regex Static();

    [GeneratedRegex(@"^\{DynamicResource (\w+)\}$")]
    private static partial Regex Dynamic();

    private static List<string> TooFaint(Dictionary<string, Color> colors) =>
    [
        .. Written.SelectMany(p => p.Words.SelectMany(words => p.On.Select(on => (One: words, On: on, Least: 4.5))))
            .Concat(Drawn.SelectMany(p => p.Marks.SelectMany(mark => p.On.Select(on => (One: mark, On: on, Least: 3.0)))))
            .Where(pair => Palette.Ratio(colors[pair.One], colors[pair.On]) < pair.Least)
            .Select(pair => $"{pair.One} on {pair.On}: {Palette.Ratio(colors[pair.One], colors[pair.On]):0.00}, not {pair.Least}"),
    ];

    private static ResourceDictionary Dictionary()
    {
        using FileStream file = File.OpenRead(Path.Combine(Repo.Root, "src", "Gumption.Station", "Palette.xaml"));
        return (ResourceDictionary)XamlReader.Load(file);
    }

    private static Dictionary<string, Color> Own()
    {
        ResourceDictionary own = Dictionary();
        return own.Keys.Cast<string>().ToDictionary(key => key, key => ((SolidColorBrush)own[key]).Color);
    }

    private static ContrastColors Theme(int window, int text, int highlight, int highlightText, int button, int buttonText)
    {
        static Color Of(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return new(Of(window), Of(text), Of(highlight), Of(highlightText), Of(button), Of(buttonText), Of(0xA6A6A6));
    }
}
