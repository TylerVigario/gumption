using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Gumption.Station;

/// <summary>What a part of a screen lies on, which its words and lines have to be told from (D56).</summary>
public enum Ground
{
    /// <summary>The page, or a panel or list on it.</summary>
    Page,

    /// <summary>A button.</summary>
    Key,

    /// <summary>What is chosen, or pressed.</summary>
    Highlight,
}

/// <summary>
/// The colors of a Windows contrast theme that Gumption draws with. They go in pairs, and
/// each is only ever drawn on its own: a person can set any of them to anything.
/// </summary>
public sealed record ContrastColors(
    Color Window, Color WindowText, Color Highlight, Color HighlightText, Color Button, Color ButtonText, Color GrayText)
{
    /// <summary>Those Windows uses now.</summary>
    public static ContrastColors FromWindows() => new(
        SystemColors.WindowColor, SystemColors.WindowTextColor,
        SystemColors.HighlightColor, SystemColors.HighlightTextColor,
        SystemColors.ControlColor, SystemColors.ControlTextColor,
        SystemColors.GrayTextColor);

    /// <summary>Those in a <c>.theme</c> file, or null when it cannot be read or lacks one.</summary>
    public static ContrastColors? FromThemeFile(string path)
    {
        try
        {
            var values = File.ReadLines(path)
                .Select(line => line.Split('=', 2))
                .Where(parts => parts.Length == 2)
                .GroupBy(parts => parts[0].Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First()[1], StringComparer.OrdinalIgnoreCase);
            Color Read(string name)
            {
                byte[] parts = [.. values[name].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(part => byte.Parse(part, CultureInfo.InvariantCulture))];
                return Color.FromRgb(parts[0], parts[1], parts[2]);
            }

            return new(Read("Window"), Read("WindowText"), Read("Hilight"), Read("HilightText"), Read("ButtonFace"), Read("ButtonText"), Read("GrayText"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or KeyNotFoundException or FormatException
                                       or OverflowException or IndexOutOfRangeException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>
/// What the colors of <c>Palette.xaml</c> are now: Gumption's own, with a site's accent in
/// them, or those of the Windows contrast theme that is on (D56). It follows Windows while
/// Gumption runs.
/// </summary>
public static class Palette
{
    /// <summary>
    /// What <see cref="Ground.Key"/> and <see cref="Ground.Highlight"/> change for the parts
    /// that lie on them: nothing, outside a contrast theme.
    /// </summary>
    private static readonly ResourceDictionary OnKey = [];
    private static readonly ResourceDictionary OnHighlight = [];

    /// <summary>What replaces colors of <c>Palette.xaml</c> everywhere.</summary>
    private static readonly ResourceDictionary Over = [];

    private static Application? _application;
    private static ContrastColors? _pretend;
    private static (ContrastColors? Contrast, Color? Accent)? _shown;

    /// <summary>
    /// What a part lies on. Set on a row that is chosen or a button that is pressed, it
    /// turns the words, lines and marks inside it to the colors that go with it, whatever
    /// they are at rest.
    /// </summary>
    /// <remarks>
    /// Words with no color of their own take their parent's, so <c>Ink</c> is set beside this.
    /// What a button is given as its content belongs to the button and not to the border
    /// drawn around it, so on a button both go on the button.
    /// </remarks>
    public static readonly DependencyProperty GroundProperty = DependencyProperty.RegisterAttached(
        "Ground", typeof(Ground), typeof(Palette), new PropertyMetadata(Ground.Page, OnGroundChanged));

    /// <summary>A site's accent, or null for Gumption's own.</summary>
    public static Color? Accent
    {
        get;
        set
        {
            field = value;
            Refresh();
        }
    }

    public static Ground GetGround(DependencyObject element) => (Ground)element.GetValue(GroundProperty);

    public static void SetGround(DependencyObject element, Ground value) => element.SetValue(GroundProperty, value);

    /// <summary>
    /// Has <paramref name="application"/> follow Windows' contrast themes, or show
    /// <paramref name="pretend"/> as if that theme were on.
    /// </summary>
    public static void Follow(Application application, ContrastColors? pretend = null)
    {
        (_application, _pretend) = (application, pretend);
        application.Resources.MergedDictionaries.Add(Over);

        // One theme for another changes the colors alone, which only the second one tells of.
        SystemParameters.StaticPropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SystemParameters.HighContrast))
            {
                RefreshSoon();
            }
        };
        UserPreferenceChangedEventHandler changed = (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.Color or UserPreferenceCategory.Accessibility or UserPreferenceCategory.General)
            {
                RefreshSoon();
            }
        };
        SystemEvents.UserPreferenceChanged += changed;
        application.Exit += (_, _) => SystemEvents.UserPreferenceChanged -= changed;
        Refresh();
    }

    /// <summary>Every color in <c>Palette.xaml</c> as <paramref name="theme"/> has it.</summary>
    public static Dictionary<string, Color> InContrast(ContrastColors theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        Dictionary<string, Color> colors = [];
        void Are(Color color, params ReadOnlySpan<string> keys)
        {
            foreach (string key in keys)
            {
                colors.Add(key, color);
            }
        }

        Are(theme.Window, "Surface", "Panel", "Bar", "Tray", "Info", "GoSoft", "DangerSoft", "CautionSoft", "Desk", "FieldFill", "MarkSign", "Header", "OutlineGap");
        Are(theme.WindowText, "Ink", "Muted", "Go", "Danger", "Caution", "Amber", "Line", "Hairline", "FieldLine", "HeaderLine", "OnHeader", "OnHeaderSoft");
        Are(theme.Highlight, "Accent", "AccentLine", "AccentSoft", "Selected", "GoFill", "GoPressed", "CautionFill");
        Are(theme.HighlightText, "OnAccent", "OnFill");
        Are(theme.Button, "Key", "HeaderKey");
        Are(theme.GrayText, "Dimmed");
        Are(theme.ButtonText, "OnKey", "KeyLine", "OnHeaderKey", "HeaderKeyLine");
        return colors;
    }

    /// <summary>What differs from <see cref="InContrast"/> for the parts lying on <paramref name="ground"/>.</summary>
    public static Dictionary<string, Color> InContrast(ContrastColors theme, Ground ground)
    {
        ArgumentNullException.ThrowIfNull(theme);
        (Color on, Color face) = ground switch
        {
            Ground.Key => (theme.ButtonText, theme.Button),
            Ground.Highlight => (theme.HighlightText, theme.Highlight),
            _ => (theme.WindowText, theme.Window),
        };
        Dictionary<string, Color> colors = [];
        foreach (string key in new[] { "Ink", "Muted", "Go", "Danger", "Caution", "Amber", "Line", "Hairline", "FieldLine", "Accent", "AccentLine" })
        {
            colors.Add(key, on);
        }

        foreach (string key in new[] { "Panel", "FieldFill", "MarkSign", "OnAccent" })
        {
            colors.Add(key, face);
        }

        return colors;
    }

    /// <summary>
    /// A site's accent as the four colors it is used for, readable whatever it is: white or
    /// black words on it, a darker one for a line where it is too pale to be seen on
    /// <paramref name="own"/>'s page, and a tint pale enough for the words of a chosen row.
    /// </summary>
    public static Dictionary<string, Color> ForAccent(Color accent, ResourceDictionary own)
    {
        ArgumentNullException.ThrowIfNull(own);
        Color Own(string key) => ((SolidColorBrush)own[key]).Color;

        // One that lets what is under it through is what it looks like on white.
        Color fill = Mix(Colors.White, Color.FromRgb(accent.R, accent.G, accent.B), accent.A / 255.0);

        Color[] words = [Own("Ink"), Own("Muted"), Own("Go"), Own("Danger"), Own("Caution")];
        double share = 0.15;
        Color soft = Mix(Colors.White, fill, share);
        while (share > 0 && words.Any(word => Ratio(word, soft) < 4.5))
        {
            share -= 0.01;
            soft = Mix(Colors.White, fill, Math.Max(share, 0));
        }

        Color[] behind = [Own("Panel"), Own("Surface"), soft];
        double dark = 0;
        Color line = fill;
        while (dark < 1 && behind.Any(color => Ratio(line, color) < 3))
        {
            dark += 0.02;
            line = Mix(fill, Colors.Black, Math.Min(dark, 1));
        }

        return new()
        {
            ["Accent"] = fill,
            ["OnAccent"] = Ratio(Colors.White, fill) >= 4.5 ? Colors.White : Colors.Black,
            ["AccentLine"] = line,
            ["AccentSoft"] = soft,
        };
    }

    /// <summary>WCAG's contrast ratio of two opaque colors, from 1 to 21.</summary>
    public static double Ratio(Color one, Color other)
    {
        static double Luminance(Color color)
        {
            static double Linear(byte part)
            {
                double value = part / 255.0;
                return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
            }

            return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));
        }

        (double a, double b) = (Luminance(one), Luminance(other));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static Color Mix(Color from, Color to, double share)
    {
        byte Part(byte a, byte b) => (byte)Math.Round(a + ((b - a) * share));
        return Color.FromRgb(Part(from.R, to.R), Part(from.G, to.G), Part(from.B, to.B));
    }

    private static void OnGroundChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not FrameworkElement part)
        {
            return;
        }

        foreach (ResourceDictionary colors in new[] { OnKey, OnHighlight })
        {
            part.Resources.MergedDictionaries.Remove(colors);
        }

        if ((Ground)e.NewValue is not Ground.Page and var ground)
        {
            part.Resources.MergedDictionaries.Add(ground == Ground.Key ? OnKey : OnHighlight);
        }
    }

    /// <summary>Once Windows has told WPF of its new colors too, which it does separately.</summary>
    private static void RefreshSoon() =>
        _application?.Dispatcher.BeginInvoke(DispatcherPriority.Background, Refresh);

    private static void Refresh()
    {
        if (_application is not { } application)
        {
            return;
        }

        ContrastColors? contrast = _pretend ?? (SystemParameters.HighContrast ? ContrastColors.FromWindows() : null);
        if (_shown == (contrast, Accent))
        {
            return; // Windows also tells of changes that are none of ours, such as its wallpaper.
        }

        _shown = (contrast, Accent);
        if (contrast is null)
        {
            Fill(OnKey, []);
            Fill(OnHighlight, []);
            Fill(Over, Accent is { } accent ? ForAccent(accent, application.Resources.MergedDictionaries[0]) : []);
            return;
        }

        Fill(OnKey, InContrast(contrast, Ground.Key));
        Fill(OnHighlight, InContrast(contrast, Ground.Highlight));
        Fill(Over, InContrast(contrast));
        if (_pretend is not null)
        {
            // Windows' own parts, such as a scroll bar, look these up themselves.
            foreach ((ResourceKey key, Color color) in new[]
            {
                (SystemColors.WindowBrushKey, contrast.Window), (SystemColors.WindowTextBrushKey, contrast.WindowText),
                (SystemColors.ControlBrushKey, contrast.Button), (SystemColors.ControlTextBrushKey, contrast.ButtonText),
                (SystemColors.HighlightBrushKey, contrast.Highlight), (SystemColors.HighlightTextBrushKey, contrast.HighlightText),
                (SystemColors.GrayTextBrushKey, contrast.GrayText),
            })
            {
                Over[key] = Brush(color);
            }
        }
    }

    /// <summary>
    /// Has <paramref name="dictionary"/> hold <paramref name="colors"/> and nothing else. It
    /// is emptied before it is filled, not in the same go: WPF then looks again only at the
    /// names that are in it afterwards, and one that is gone would stay on the screen.
    /// </summary>
    internal static void Fill(ResourceDictionary dictionary, Dictionary<string, Color> colors)
    {
        dictionary.Clear();
        dictionary.BeginInit();
        foreach ((string key, Color color) in colors)
        {
            dictionary[key] = Brush(color);
        }

        dictionary.EndInit();
    }

    private static SolidColorBrush Brush(Color color)
    {
        SolidColorBrush brush = new(color);
        brush.Freeze();
        return brush;
    }
}
