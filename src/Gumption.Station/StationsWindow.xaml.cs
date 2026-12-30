using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Gumption.Configuration;
using Gumption.Sharing;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>
/// Stations (D14): each station of the setup, on the Design screen's working copy. From the
/// menu it has a working copy of its own, and closing with changes unsaved asks first. From
/// the Design screen it shows that screen's, so the two never hold different changes to one
/// site: what is left unsaved here stays there, for its Save, or its question on closing.
/// A station is shown in five sections (D18); Ctrl+Tab and Ctrl+PageDown go to the next,
/// with Shift, or Ctrl+PageUp, the one before.
/// </summary>
public partial class StationsWindow : Window
{
    private readonly DesignerViewModel _vm;
    private readonly bool _ownsWorkingCopy;
    private readonly Func<string, bool> _confirm;
    private readonly Func<string, string, string, bool> _choose;

    /// <param name="viewModel">The working copy the stations are edited in.</param>
    /// <param name="ownsWorkingCopy">
    /// True when it is this screen's own, so closing with changes unsaved asks; false when it
    /// is the Design screen's, which keeps them.
    /// </param>
    public StationsWindow(DesignerViewModel viewModel, bool ownsWorkingCopy)
    {
        InitializeComponent();
        _vm = viewModel;
        _ownsWorkingCopy = ownsWorkingCopy;

        // Questions are asked over this window while it is open, and over the Design screen again after.
        _confirm = viewModel.Confirm;
        _choose = viewModel.Choose;
        viewModel.Confirm = message => ConfirmWindow.Ask(this, message);
        viewModel.Choose = (message, first, second) => ConfirmWindow.Ask(this, message, first, second);
        Closed += (_, _) =>
        {
            viewModel.Confirm = _confirm;
            viewModel.Choose = _choose;
        };

        DataContext = viewModel;
        Keys.HideRequested += (_, _) => Keys.Visibility = Visibility.Collapsed;
        PreviewTouchUp += OnPreviewTouchUp;
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
        MinimizesWithOwner.Apply(this);
        ContentRendered += (_, _) =>
        {
            if (AtPassword)
            {
                viewModel.Part[nameof(StationPart.ProductList)].IsOpen = true;
                UpdateLayout(); // The part is folded until then, and what is in it cannot take the keyboard.
                ListPanel.GoToPassword();
            }
        };

        // A field's text is committed when it loses focus; a section put away keeps its
        // focus, so whatever changes the section commits the field first, as Save does.
        viewModel.PropertyChanging += OnViewModelChanging;
        viewModel.SectionOpened += OnSectionOpened;
        SizeChanged += (_, _) => Arrange();
        TextSize.Rearranges(this, Arrange);
        Closed += (_, _) =>
        {
            viewModel.PropertyChanging -= OnViewModelChanging;
            viewModel.SectionOpened -= OnSectionOpened;
        };
    }

    public DesignerViewModel ViewModel => _vm;

    /// <summary>Whether it was opened for this computer's database password, which is then shown with the keyboard on it (D65).</summary>
    public bool AtPassword { get; init; }

    /// <summary>With less room than this, the sections' names take two rows.</summary>
    private const double OneRowRoom = 400;

    private void Arrange()
    {
        double room = TextSize.Room(ActualWidth);
        _vm.FitNote(SiteScope.Stations, TextSize.Room(ActualHeight));
        _vm.FitTo(room);
        Resources["SectionRows"] = room < OneRowRoom ? 2 : 1;
    }

    /// <summary>
    /// A field still being typed in is committed first: a tap on a button leaves the keyboard in it, so
    /// tapping one would otherwise leave the field's text unsaid.
    /// </summary>
    private void CommitField()
    {
        if (TypingKeyboard.FocusedField(this) is TextBox box)
        {
            TypingKeyboard.Commit(box);
        }
        else if (Keyboard.FocusedElement is DependencyObject focused && FindAncestor<ComboBox>(focused) is { IsEditable: true } combo)
        {
            combo.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
        }
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        CommitField();
        if (_vm.SaveStationsCommand.CanExecute(null))
        {
            await _vm.SaveStationsCommand.ExecuteAsync(null);
        }

        // Saved, but not ready: the problems are said where focus, and so a screen reader, goes.
        if (_vm.BlockingCount > 0)
        {
            FrameworkElement said = _vm.Section == StationSection.Station ? ProblemsHeading : BarHeadingText;
            _ = Dispatcher.BeginInvoke(() => said.Focus(), DispatcherPriority.Loaded);
        }
    }

    private void OnViewModelChanging(object? sender, PropertyChangingEventArgs e)
    {
        if (e.PropertyName is nameof(DesignerViewModel.SelectedSection) or nameof(DesignerViewModel.SelectedStation) or nameof(DesignerViewModel.StationListOpen))
        {
            CommitField();
        }
    }

    /// <summary>A section opened from a button is shown from its top; a part of it opened with it then comes to the top itself.</summary>
    private void OnSectionOpened(object? sender, StationSection section)
    {
        ScrollViewer page = section switch
        {
            StationSection.List => ListPage,
            StationSection.Rules => RulesPage,
            StationSection.Review => ReviewPage,
            StationSection.Labels => LabelsPage,
            _ => StationPage,
        };
        page.ScrollToTop();
    }

    /// <summary>On a narrow window, a station tapped in the list is opened, even the one already chosen.</summary>
    private void OnStationTapped(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindAncestor<ListBoxItem>(source) is not null)
        {
            _vm.StationListOpen = false;
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        CommitField();
        if (_ownsWorkingCopy)
        {
            e.Cancel = !_vm.ConfirmClose();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OnSave(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if ((e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.Control) || (e.Key == Key.PageDown && Keyboard.Modifiers == ModifierKeys.Control))
        {
            _vm.NextSectionCommand.Execute(null);
            e.Handled = true;
        }
        else if ((e.Key == Key.Tab && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) || (e.Key == Key.PageUp && Keyboard.Modifiers == ModifierKeys.Control))
        {
            _vm.PreviousSectionCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnToggleKeyboard(object sender, RoutedEventArgs e)
    {
        Keys.Visibility = Keys.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

        // On a short screen the keyboard covers most of the page: keep the field being typed in above it.
        if (Keys.Visibility == Visibility.Visible && TypingKeyboard.FocusedField(this) is FrameworkElement field)
        {
            Dispatcher.BeginInvoke(() => field.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    /// <summary>A finger on a field brings up the keyboard, and keeps the field above it.</summary>
    private void OnPreviewTouchUp(object? sender, TouchEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && FindAncestor<TextBox>(source) is { IsReadOnly: false } field)
        {
            Keys.Visibility = Visibility.Visible;
            Dispatcher.BeginInvoke(() => field.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private static T? FindAncestor<T>(DependencyObject? d)
        where T : DependencyObject
    {
        for (; d is not null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is T found)
            {
                return found;
            }
        }

        return null;
    }
}

/// <summary>
/// A station's status in the station list: its problems and unsaved changes, from
/// <see cref="DesignerViewModel.StationStatuses"/>. With "named", its name first, for what UI
/// Automation, and so a screen reader, names its row.
/// </summary>
public sealed class StationStatusText : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not StationProfile station)
        {
            return string.Empty;
        }

        string status = values[1] is IReadOnlyDictionary<StationProfile, string> statuses && statuses.TryGetValue(station, out string? s) ? s : string.Empty;
        return parameter as string == "named"
            ? status.Length == 0 ? station.Name : $"{station.Name}, {status}"
            : status;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
