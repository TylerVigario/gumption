using System.Windows;
using System.Windows.Controls;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>Where this computer's setup comes from, and where it publishes it (D8).</summary>
public partial class SharedSiteWindow : Window
{
    private readonly SharedSiteViewModel _vm;

    public SharedSiteWindow(SharedSiteViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        _vm.Choose = (message, first, second) => ConfirmWindow.Ask(this, message, first, second);
        DataContext = viewModel;
        Keys.Serve(this);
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

    private void OnToggleKeyboard(object sender, RoutedEventArgs e) => Keys.Toggle(this);
}
