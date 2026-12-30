using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gumption.Station.ViewModels;
using Microsoft.Win32;

namespace Gumption.Station;

/// <summary>Which rows a station reads, and the rules and item values that give its products' values (D17).</summary>
public partial class ItemRulesPanel : UserControl
{
    public ItemRulesPanel()
    {
        InitializeComponent();
    }

    /// <summary>
    /// The button goes once it is pressed, so the keyboard goes on to the first row under it,
    /// which is the item number's and has what was chosen, and not to the top of the page.
    /// </summary>
    private void OnUseItemNumberColumn(object sender, RoutedEventArgs e)
    {
        if (sender is Button { IsKeyboardFocused: true })
        {
            ItemValuesRows.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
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
