using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Gumption.Station;

/// <summary>
/// How large the text of <c>TextSizes.xaml</c> is now, as Windows' text size setting asks
/// (Settings, Accessibility, Text size; D57). WPF does not follow it for text that has a
/// size of its own. It follows Windows while Gumption runs.
/// </summary>
public static class TextSize
{
    /// <summary>As large as Windows' setting goes: 225%.</summary>
    public const double Most = 2.25;

    /// <summary>What replaces the sizes of <c>TextSizes.xaml</c> everywhere.</summary>
    private static readonly ResourceDictionary Over = [];

    private static Application? _application;
    private static double? _pretend;

    /// <summary>Raised once the text has changed size, for a screen that lays itself out by it.</summary>
    public static event EventHandler? Changed;

    /// <summary>What Windows' setting asks: 1 for 100%, up to <see cref="Most"/>.</summary>
    public static double Factor { get; private set; } = 1;

    /// <summary>
    /// How large text of <paramref name="size"/> is at <paramref name="factor"/>. Larger text
    /// grows by a smaller share, since it can be read already: at 225%, 14 is 27.5 and 34 is
    /// 44.5. It is the curve WinUI has for the same setting.
    /// </summary>
    public static double Of(double size, double factor) =>
        size + (Math.Max(18 - (Math.E * Math.Log(Math.Max(size, 1))), 0) * (Math.Clamp(factor, 1, Most) - 1));

    /// <summary>How large text of <paramref name="size"/> is now.</summary>
    public static double Of(double size) => Of(size, Factor);

    /// <summary>
    /// How much a <paramref name="width"/> holds, as the width that holds as much text at
    /// 100%: what a screen that arranges itself by its width goes by.
    /// </summary>
    public static double Room(double width) => width * 16 / Of(16);

    /// <summary>
    /// Where a status bar of this <paramref name="width"/> puts what else it says: beside its
    /// message, or under it where that would leave the message a word or two to a line.
    /// </summary>
    public static Dock BesideOrUnder(double width) => Room(width) < 400 ? Dock.Bottom : Dock.Right;

    /// <summary>
    /// Has <paramref name="application"/> follow Windows' text size, or show
    /// <paramref name="pretend"/> as if that were it.
    /// </summary>
    public static void Follow(Application application, double? pretend = null)
    {
        (_application, _pretend) = (application, pretend is { } asked ? Math.Clamp(asked, 1, Most) : null);
        application.Resources.MergedDictionaries.Add(Over);

        // Looked at again a second later: nothing says Windows writes the setting before it
        // tells programs something changed.
        UserPreferenceChangedEventHandler changed = (_, _) => application.Dispatcher.BeginInvoke(
            async () =>
            {
                Refresh();
                await Task.Delay(TimeSpan.FromSeconds(1));
                Refresh();
            },
            DispatcherPriority.Background);
        SystemEvents.UserPreferenceChanged += changed;
        application.Exit += (_, _) => SystemEvents.UserPreferenceChanged -= changed;
        Refresh();
    }

    /// <summary>Has <paramref name="window"/>, while it is open, <paramref name="arrange"/> itself again once its text has changed size.</summary>
    public static void Rearranges(Window window, Action arrange)
    {
        EventHandler changed = (_, _) => window.Dispatcher.BeginInvoke(arrange, DispatcherPriority.Loaded);
        Changed += changed;
        window.Closed += (_, _) => Changed -= changed;
    }

    /// <summary>Has a <paramref name="panel"/> of a window, while it is shown, <paramref name="arrange"/> itself again once its text has changed size.</summary>
    public static void Rearranges(FrameworkElement panel, Action arrange)
    {
        EventHandler changed = (_, _) => panel.Dispatcher.BeginInvoke(arrange, DispatcherPriority.Loaded);
        panel.Loaded += (_, _) =>
        {
            Changed -= changed; // Loaded can come again with no Unloaded between.
            Changed += changed;
        };
        panel.Unloaded += (_, _) => Changed -= changed;
    }

    /// <summary>
    /// What Windows' setting is, from where Windows keeps it and Windows Forms reads it. The
    /// documented way is a Windows Runtime class, for which every Gumption would carry the
    /// whole projection of the Windows SDK.
    /// </summary>
    internal static double FromWindows()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility");
            return key?.GetValue("TextScaleFactor") is int percent ? Math.Clamp(percent / 100.0, 1, Most) : 1;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return 1;
        }
    }

    private static void Refresh()
    {
        double factor = _pretend ?? FromWindows();
        if (_application is null || factor == Factor)
        {
            return;
        }

        Factor = factor;
        Fill(Over, _application.Resources.MergedDictionaries, factor);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Puts every size in <paramref name="named"/> into <paramref name="over"/> as it is at <paramref name="factor"/>.</summary>
    internal static void Fill(ResourceDictionary over, IEnumerable<ResourceDictionary> named, double factor)
    {
        Dictionary<string, double> sizes = named.Where(d => d != over)
            .SelectMany(d => d.Keys.OfType<string>().Select(key => (Key: key, Size: d[key] as double?)))
            .Where(entry => entry.Size is not null)
            .ToDictionary(entry => entry.Key, entry => Of(entry.Size!.Value, factor));
        over.Clear();
        over.BeginInit();
        foreach ((string key, double size) in sizes)
        {
            over[key] = size;
        }

        over["CodeWidth"] = new GridLength(92 * Of(17, factor) / 17);
        over["LongNames"] = factor > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap;
        over.EndInit();
    }
}

/// <summary>The height of so many lines of text, from its size: a limit that grows with the text it limits.</summary>
public sealed class LinesOfText : IValueConverter
{
    /// <summary>So many lines, however large: for what can be opened in full.</summary>
    public static readonly LinesOfText High = new() { _keepsWords = false };

    /// <summary>As many lines as hold what so many hold at 100%, for what is said nowhere else.</summary>
    public static readonly LinesOfText Holding = new() { _keepsWords = true };

    private bool _keepsWords;

    /// <summary>Segoe UI's line is 1.33 of its size, and a little over once it is rounded to whole pixels.</summary>
    private const double Line = 1.4;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double lines = System.Convert.ToInt32(parameter, CultureInfo.InvariantCulture);
        return Math.Ceiling((double)value * Line * (_keepsWords ? Math.Ceiling(lines * TextSize.Of(16) / 16) : lines));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
