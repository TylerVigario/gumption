using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Microsoft.Win32;

namespace Gumption.Station;

/// <summary>The guided setup (D15), over the station screen until it is finished or left for later.</summary>
public partial class SetupWindow : Window
{
    private readonly SetupViewModel _vm;
    private readonly LabelSession _session;

    /// <summary>Set once what the page holds has been saved for leaving, so closing does not save it again.</summary>
    private bool _left;

    /// <summary>Set while leaving is saving, so a second tap on Finish later, or on the window's close, waits for the first.</summary>
    private bool _leaving;

    public SetupWindow(SetupViewModel viewModel, LabelSession session)
    {
        InitializeComponent();
        _vm = viewModel;
        _session = session;
        _vm.Designer.Confirm = message => ConfirmWindow.Ask(this, message);
        _vm.Designer.Choose = (message, first, second) => ConfirmWindow.Ask(this, message, first, second);
        _vm.Finished += (_, _) =>
        {
            _left = true;
            Close();
        };
        DataContext = viewModel;
        Keys.HideRequested += (_, _) => Keys.Visibility = Visibility.Collapsed;
        PreviewTouchUp += OnPreviewTouchUp;
        Closing += OnClosing;
    }

    /// <summary>
    /// A field still being typed in is committed first: the buttons never take focus, so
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

    private async void OnNext(object sender, RoutedEventArgs e)
    {
        CommitField();
        await _vm.NextCommand.ExecuteAsync(null);
    }

    private async void OnBack(object sender, RoutedEventArgs e)
    {
        CommitField();
        await _vm.BackCommand.ExecuteAsync(null);
    }

    /// <summary>Finish later: what this page holds is saved, and the station says what it still needs.</summary>
    private async void OnLater(object sender, RoutedEventArgs e)
    {
        if (_leaving || _left)
        {
            return;
        }

        _leaving = true;
        try
        {
            CommitField();
            if (await _vm.LeaveAsync() || ConfirmWindow.Ask(this, $"{_vm.Problem}\n\nLeave the setup without this step?", "Leave", "Stay"))
            {
                _left = true;
                Close();
            }
        }
        finally
        {
            _leaving = false;
        }
    }

    /// <summary>
    /// The window's own close is Finish later, so a half-answered page is kept as Back and
    /// Next keep it. It runs once this close is over: a window cannot be closed again while
    /// it is closing, and saving the page can finish at once.
    /// </summary>
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_left)
        {
            e.Cancel = true;
            Dispatcher.BeginInvoke(() => OnLater(this, new RoutedEventArgs()));
        }
    }

    /// <summary>The Shared setup screen. The PIN was asked to open the setup, so it is not asked again.</summary>
    private void OnSharedSite(object sender, RoutedEventArgs e)
    {
        if (new SharedSiteWindow(new SharedSiteViewModel(_session)) { Owner = this }.ShowDialog() == true)
        {
            _vm.SourceChanged();
        }
    }

    private void OnChooseList(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Product lists (*.csv;*.txt)|*.csv;*.txt|All files|*.*",
            InitialDirectory = _vm.Designer.Config?.BaseDirectory,
        };
        if (dialog.ShowDialog(this) == true)
        {
            _vm.ChooseList(dialog.FileName);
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
