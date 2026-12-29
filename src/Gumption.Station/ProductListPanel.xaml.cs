using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Gumption.Station.ViewModels;
using Microsoft.Win32;

namespace Gumption.Station;

/// <summary>
/// Where a station's products come from, on a <see cref="DesignerViewModel"/>: Stations
/// (D14) and the guided setup's products step (D15), one panel in both.
/// </summary>
public partial class ProductListPanel : UserControl
{
    public ProductListPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged before)
            {
                before.PropertyChanged -= OnViewModelChanged;
            }

            if (e.NewValue is INotifyPropertyChanged after)
            {
                after.PropertyChanged += OnViewModelChanged;
            }

            ShowPassword();
        };
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DesignerViewModel.NewDatabasePassword):
                ShowPassword();
                break;

            // The keyboard was in the field or on a button that is gone now: it goes to what took its place.
            case nameof(DesignerViewModel.TypesDatabasePassword) when PasswordPart.IsKeyboardFocusWithin && sender is DesignerViewModel vm:
                bool types = vm.TypesDatabasePassword;
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                {
                    if ((types ? PasswordBox : (Control)ChangePassword) is { IsVisible: true } now && !(types ? ChangePassword : (Control)PasswordBox).IsVisible)
                    {
                        now.Focus();
                    }
                });
                break;
        }
    }

    /// <summary>Shows the database password's part, with the keyboard where the next thing to do about it is.</summary>
    public void GoToPassword()
    {
        PasswordPart.BringIntoView();
        UpdateLayout(); // Taking the keyboard then scrolls on, when the part is taller than the page, to what has it.
        ((DataContext as DesignerViewModel)?.TypesDatabasePassword == true ? PasswordBox : (Control)ChangePassword).Focus();
    }

    /// <summary>
    /// A password box cannot be bound, so it is given the view model's password here: none
    /// once it is kept, and what was typed before when Stations is opened again.
    /// </summary>
    private void ShowPassword()
    {
        string typed = (DataContext as DesignerViewModel)?.NewDatabasePassword ?? string.Empty;
        if (PasswordBox.Password != typed)
        {
            PasswordBox.Password = typed;
        }
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is DesignerViewModel vm)
        {
            vm.NewDatabasePassword = PasswordBox.Password;
        }
    }

    private void OnChooseList(object sender, RoutedEventArgs e)
    {
        if (DataContext is not DesignerViewModel vm)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Filter = "Product lists (*.csv;*.tsv;*.txt;*.xlsx;*.xlsm)|*.csv;*.tsv;*.txt;*.xlsx;*.xlsm|All files|*.*",
            InitialDirectory = vm.Config?.BaseDirectory,
        };
        bool chosen = Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) == true : dialog.ShowDialog() == true;
        if (chosen)
        {
            vm.ChooseList(dialog.FileName);
        }
    }
}
