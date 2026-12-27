using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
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
        };
    }

    /// <summary>
    /// A password box cannot be bound, so the view model's password is emptied here: after
    /// Save keeps it, after Forget, and when another station is shown.
    /// </summary>
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DesignerViewModel.NewDatabasePassword) && sender is DesignerViewModel { NewDatabasePassword.Length: 0 } && PasswordBox.Password.Length > 0)
        {
            PasswordBox.Clear();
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
