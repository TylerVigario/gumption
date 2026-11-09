using System.Windows;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Configuration;

namespace Gumption.Station;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly LabelSession _session;

    public MainWindow(MainViewModel viewModel, LabelSession session)
    {
        InitializeComponent();
        _vm = viewModel;
        _session = session;
        DataContext = viewModel;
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

        var settings = new SettingsWindow(new SettingsViewModel(_session)) { Owner = this };
        if (settings.ShowDialog() == true)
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
