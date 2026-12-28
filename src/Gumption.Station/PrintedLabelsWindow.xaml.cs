using System.Windows;
using System.Windows.Controls;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>What this station printed, to print again (D27). It fills the station screen and prints nothing itself.</summary>
public partial class PrintedLabelsWindow : Window
{
    private readonly MainViewModel _vm;

    public PrintedLabelsWindow(Window owner, MainViewModel viewModel)
    {
        InitializeComponent();
        Owner = owner;
        MinimizesWithOwner.Apply(this);
        Width = Math.Max(MinWidth, Math.Min(Width, owner.ActualWidth));
        Height = Math.Max(MinHeight, Math.Min(Height, owner.ActualHeight));
        _vm = viewModel;
        Loaded += async (_, _) => await ShowAsync();
    }

    private async Task ShowAsync()
    {
        try
        {
            IReadOnlyList<PrintedRow> rows = await _vm.PrintedLabelsAsync();
            Labels.ItemsSource = rows;
            Note.Text = !_vm.KeepsPrintLog ? "This station keeps no print log, so there is nothing to list. Its printLog setting names one."
                : rows.Count == 0 ? "Nothing has been printed at this station yet."
                : rows.Count == MainViewModel.MostPrinted ? $"The last {rows.Count} prints at this station, newest first."
                : "What was printed at this station, newest first.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Note.Kind = NoticeKind.Problem;
            Note.Text = $"The print log cannot be read: {ex.Message}";
        }
    }

    private void OnChosen(object sender, SelectionChangedEventArgs e) => Again.IsEnabled = Labels.SelectedItem is PrintedRow { CanPrintAgain: true };

    private void OnAgain(object sender, RoutedEventArgs e)
    {
        if (Labels.SelectedItem is PrintedRow row)
        {
            _vm.PrintAgain(row);
            Close();
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
