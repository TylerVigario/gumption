using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>Where this computer gets its designs, and where it publishes them (D8).</summary>
public partial class SharedSiteWindow : Window
{
    private readonly SharedSiteViewModel _vm;

    public SharedSiteWindow(SharedSiteViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        _vm.Choose = (message, first, second) => ConfirmWindow.Ask(this, message, first, second);
        DataContext = viewModel;
        Keys.HideRequested += (_, _) => Keys.Visibility = Visibility.Collapsed;
        PreviewTouchUp += OnPreviewTouchUp;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (TypingKeyboard.FocusedField(this) is TextBox box)
        {
            TypingKeyboard.Commit(box);
        }

        _vm.SaveCommand.Execute(null);
        if (_vm.Saved)
        {
            DialogResult = true;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox { DataContext: RemoteFields fields } box)
        {
            fields.Password = box.Password;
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
        for (DependencyObject? d = e.OriginalSource as DependencyObject; d is not null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is TextBox or PasswordBox)
            {
                Keys.Visibility = Visibility.Visible;
                var field = (FrameworkElement)d;
                Dispatcher.BeginInvoke(() => field.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
                return;
            }
        }
    }
}
