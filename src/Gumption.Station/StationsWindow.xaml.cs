using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>
/// Stations (D14): each station of the setup, on the Design screen's working copy. From the
/// menu it has a working copy of its own, and closing with changes unsaved asks first. From
/// the Design screen it shows that screen's, so the two never hold different changes to one
/// site: what is left unsaved here stays there, for its Save, or its question on closing.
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
    }

    public DesignerViewModel ViewModel => _vm;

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

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        CommitField();
        if (_vm.SaveCommand.CanExecute(null))
        {
            await _vm.SaveCommand.ExecuteAsync(null);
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
