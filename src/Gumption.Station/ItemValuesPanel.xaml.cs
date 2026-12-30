using System.Windows;
using System.Windows.Controls;
using Gumption.Station.ViewModels;
using Microsoft.Win32;

namespace Gumption.Station;

/// <summary>The file of values given item by item (D17), or a list of the shop's own read as it is (D70).</summary>
public partial class ItemValuesPanel : UserControl
{
    public ItemValuesPanel()
    {
        InitializeComponent();
    }

    private void OnChooseItemValues(object sender, RoutedEventArgs e)
    {
        if (DataContext is not DesignerViewModel vm)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Filter = "Item values (*.csv;*.txt;*.xlsx;*.xlsm)|*.csv;*.txt;*.xlsx;*.xlsm|All files|*.*",
            InitialDirectory = vm.Config?.BaseDirectory,
        };
        bool chosen = Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) == true : dialog.ShowDialog() == true;
        if (chosen)
        {
            vm.ChooseItemValues(dialog.FileName);
        }
    }
}
