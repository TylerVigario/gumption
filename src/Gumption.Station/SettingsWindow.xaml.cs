using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Microsoft.Win32;

namespace Gumption.Station;

/// <summary>This machine's settings, laid out for a finger on a 1024x768 touchscreen.</summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;
    private readonly LabelSession _session;

    public SettingsWindow(SettingsViewModel viewModel, LabelSession session)
    {
        InitializeComponent();
        _vm = viewModel;
        _session = session;
        DataContext = viewModel;
        Keys.Serve(this);
        SizeChanged += (_, _) => Arrange();
        TextSize.Rearranges(this, Arrange);
    }

    private void Arrange() => DockPanel.SetDock(Build, TextSize.BesideOrUnder(ActualWidth));

    private void OnToggleKeyboard(object sender, RoutedEventArgs e) => Keys.Toggle(this);

    /// <summary>Whether the Sharing screen saved, which reloads the station whether or not these settings are saved.</summary>
    public bool SharedSiteChanged { get; private set; }

    /// <summary>The Sharing screen. The PIN was asked to open Settings, so it is not asked again.</summary>
    private async void OnSharedSite(object sender, RoutedEventArgs e)
    {
        if (new SharedSiteWindow(new SharedSiteViewModel(_session)) { Owner = this }.ShowDialog() == true)
        {
            SharedSiteChanged = true;
            _vm.Status = "Saved where this computer gets its designs. Reading them...";
            await _session.LoadAsync();
            _vm.SharedSite = SharedSiteViewModel.Describe(_session);
            _vm.Status = "Saved where this computer gets its designs. The station has loaded them again; the settings here are as they were.";
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        _vm.SaveCommand.Execute(null);
        if (_vm.Saved)
        {
            DialogResult = true;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}

/// <summary>Shows a page when the selected section, or the guided setup's step, is its name.</summary>
public sealed class SectionVisibility : IValueConverter
{
    public static SectionVisibility Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter as string, StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
