using System.Windows;
using System.Windows.Controls;
using Gumption.Station.ViewModels;
using Microsoft.Win32;

namespace Gumption.Station;

/// <summary>
/// Where a station's products come from, on a <see cref="DesignerViewModel"/>: the Design
/// screen's Station tab (D14) and the guided setup's products step (D15), one panel in both.
/// </summary>
public partial class ProductListPanel : UserControl
{
    public ProductListPanel() => InitializeComponent();

    private void OnChooseList(object sender, RoutedEventArgs e)
    {
        if (DataContext is not DesignerViewModel vm)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Filter = "Product lists (*.csv;*.txt)|*.csv;*.txt|All files|*.*",
            InitialDirectory = vm.Config?.BaseDirectory,
        };
        bool chosen = Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) == true : dialog.ShowDialog() == true;
        if (chosen)
        {
            vm.ChooseList(dialog.FileName);
        }
    }
}
