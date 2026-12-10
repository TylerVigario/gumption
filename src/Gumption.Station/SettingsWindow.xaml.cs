using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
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
    }

    /// <summary>Whether the Shared site screen saved, which reloads the station whether or not these settings are saved.</summary>
    public bool SharedSiteChanged { get; private set; }

    /// <summary>The Shared site screen. The PIN was asked to open Settings, so it is not asked again.</summary>
    private void OnSharedSite(object sender, RoutedEventArgs e)
    {
        if (new SharedSiteWindow(new SharedSiteViewModel(_session)) { Owner = this }.ShowDialog() == true)
        {
            SharedSiteChanged = true;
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

    private void OnBrowseItems(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Product lists (*.csv)|*.csv|All files|*.*" };
        if (dialog.ShowDialog(this) == true)
        {
            _vm.ItemsPath = dialog.FileName;
        }
    }

    private void OnClearItems(object sender, RoutedEventArgs e) => _vm.ItemsPath = string.Empty;

    private void OnSetPin(object sender, RoutedEventArgs e)
    {
        string? pin = PinWindow.ChooseNew(this, out string? problem);
        if (pin is not null)
        {
            _vm.SetPin(pin);
        }
        else if (problem is not null)
        {
            _vm.Status = problem;
        }
    }
}

/// <summary>Shows a settings page when the selected section is its name.</summary>
public sealed class SectionVisibility : IValueConverter
{
    public static SectionVisibility Instance { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        string.Equals(value as string, parameter as string, StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Text to read, such as the licence, as a document to show: each run of lines between
/// blank ones a paragraph, its lines kept apart, in the screen's own font, left-aligned.
/// The text comes flowed (<see cref="LegalNotices.Flow"/>), so each paragraph wraps to the
/// width it is shown at. Bound to the text and its title: the title names the document for
/// a screen reader, which UI Automation holds as an element of its own inside the viewer
/// showing it, and must name differently from the viewer.
/// </summary>
public sealed class ReadingDocument : IMultiValueConverter
{
    public static ReadingDocument Instance { get; } = new();

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        object? value = values.Length > 0 ? values[0] : null;
        string title = values.Length > 1 ? values[1] as string ?? string.Empty : string.Empty;
        var document = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 15,
            TextAlignment = TextAlignment.Left,
            PagePadding = new Thickness(0, 12, 16, 12),
        };
        System.Windows.Automation.AutomationProperties.SetName(document, title);
        string[] lines = (value as string ?? string.Empty).ReplaceLineEndings("\n").Split('\n');
        Paragraph? paragraph = null;
        foreach (string line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                paragraph = null;
                continue;
            }

            if (paragraph is null)
            {
                paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 12) };
                document.Blocks.Add(paragraph);
            }
            else
            {
                paragraph.Inlines.Add(new LineBreak());
            }

            paragraph.Inlines.Add(new Run(line));
        }

        return document;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
