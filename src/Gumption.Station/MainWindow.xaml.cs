using System.Windows;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Configuration;

namespace Gumption.Station;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly LabelSession _session;
    private readonly Func<DesignWindow> _designWindow;

    public MainWindow(MainViewModel viewModel, LabelSession session, Func<DesignWindow> designWindow)
    {
        InitializeComponent();
        _vm = viewModel;
        _session = session;
        _designWindow = designWindow;
        DataContext = viewModel;
    }

    /// <summary>
    /// The Design screen, behind the settings PIN, opened on the design and product on
    /// screen. It opens even when the configuration has errors, since a design is often
    /// what needs fixing; then it asks for the PIN if it can read the configuration's.
    /// </summary>
    private void OnDesign(object sender, RoutedEventArgs e)
    {
        LabelConfig? config = _session.Config ?? ConfigLoader.Load(_session.ConfigPath).Config;
        if (config is not null &&
            !PinWindow.Allows(this, LocalSettings.Load(_session.LocalSettingsPath, out _), config, "Enter the settings PIN to change designs"))
        {
            return;
        }

        DesignWindow design = _designWindow();
        design.Owner = this;
        design.WindowState = WindowState.Maximized;
        design.ViewModel.Start(_session.Station is { } station
            ? new DesignContext(station.Id, _session.Products, _vm.SelectedTemplate?.Id, _vm.SelectedProduct?.Code)
            : null);
        design.ShowDialog();

        // What was saved is what this station prints from now on.
        if (design.ViewModel.SavedAny)
        {
            _vm.ReloadCommand.Execute(null);
        }
    }

    /// <summary>
    /// Where this computer gets its designs (D8), behind the settings PIN. It opens when
    /// nothing has loaded too, since a shared site that cannot be reached is what it fixes;
    /// then the PIN is the one in the last copy this machine installed, or in its own site.
    /// </summary>
    private void OnSharedSite(object sender, RoutedEventArgs e)
    {
        if (OpenSharedSite(this, _session))
        {
            _vm.ShowSession(); // the session has already reloaded with the new settings
        }
    }

    /// <summary>The Shared site screen over <paramref name="owner"/>, after the PIN; true when it saved.</summary>
    internal static bool OpenSharedSite(Window owner, LabelSession session)
    {
        LabelConfig config = session.Config
            ?? (session.Following?.InstalledConfig is { } installed ? ConfigLoader.Load(installed).Config : null)
            ?? ConfigLoader.Load(session.OwnSite().Path).Config
            ?? new LabelConfig();
        if (!PinWindow.Allows(owner, LocalSettings.Load(session.LocalSettingsPath, out _), config, "Enter the settings PIN to change where designs come from"))
        {
            return false;
        }

        return new SharedSiteWindow(new SharedSiteViewModel(session)) { Owner = owner }.ShowDialog() == true;
    }

    /// <summary>This machine's settings, behind the PIN if the configuration sets one.</summary>
    private void OnSettings(object sender, RoutedEventArgs e)
    {
        if (_session.Config is null)
        {
            MessageBox.Show(this, "The configuration has to load before this machine's settings can be changed.", "Settings");
            return;
        }

        LabelConfig config = _session.Config;
        if (_session.Local.PinRequired(config) &&
            new PinWindow("Enter the settings PIN", pin => _session.Local.PinMatches(config, pin)) { Owner = this }.ShowDialog() != true)
        {
            return;
        }

        var settings = new SettingsWindow(new SettingsViewModel(_session), _session) { Owner = this };
        if (settings.ShowDialog() == true || settings.SharedSiteChanged)
        {
            _vm.ShowSession(); // the session has already reloaded with the new settings
        }
    }
}

/// <summary>Rows of the on-screen keyboards.</summary>
public static class KeyboardRows
{
    public static string[] Digits { get; } = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0"];

    public static string[] Top { get; } = ["Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P"];

    public static string[] Middle { get; } = ["A", "S", "D", "F", "G", "H", "J", "K", "L"];

    public static string[] Bottom { get; } = ["Z", "X", "C", "V", "B", "N", "M"];

    // A printer's network address: an IP, or a host name.
    public static string[] HostTop { get; } = ["q", "w", "e", "r", "t", "y", "u", "i", "o", "p"];

    public static string[] HostMiddle { get; } = ["a", "s", "d", "f", "g", "h", "j", "k", "l", "-"];

    public static string[] HostBottom { get; } = ["z", "x", "c", "v", "b", "n", "m", "."];
}
