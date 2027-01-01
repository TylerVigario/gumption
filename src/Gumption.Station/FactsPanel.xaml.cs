using System.Windows;
using System.Windows.Controls;
using Gumption.Station.ViewModels;
using Microsoft.Win32;

namespace Gumption.Station;

/// <summary>A station's table of product facts, and how the list's products find theirs (D82).</summary>
public partial class FactsPanel : UserControl
{
    public FactsPanel()
    {
        InitializeComponent();
    }

    private void OnChooseFacts(object sender, RoutedEventArgs e) => Choose("Product facts", "*.csv;*.txt;*.xlsx;*.xlsm;*.json", (vm, file) => vm.ChooseFacts(file));

    private void OnChooseKeys(object sender, RoutedEventArgs e) => Choose("Linking file", "*.csv;*.txt;*.xlsx;*.xlsm", (vm, file) => vm.ChooseKeys(file));

    private void Choose(string what, string files, Action<DesignerViewModel, string> use)
    {
        if (DataContext is not DesignerViewModel vm)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Filter = $"{what} ({files})|{files}|All files|*.*",
            InitialDirectory = vm.Config?.BaseDirectory,
        };
        bool chosen = Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) == true : dialog.ShowDialog() == true;
        if (chosen)
        {
            use(vm, dialog.FileName);
        }
    }

    /// <summary>The button goes once it is pressed, so the keyboard goes on to the choice it made, and not to the top of the page.</summary>
    private void OnUseFactsMatch(object sender, RoutedEventArgs e)
    {
        if (sender is Button { IsKeyboardFocused: true })
        {
            ListColumnBox.Focus();
        }
    }
}
