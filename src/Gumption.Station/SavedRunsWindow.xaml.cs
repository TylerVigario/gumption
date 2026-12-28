using System.Windows;
using System.Windows.Controls;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>The runs saved at this station (D40). Opening one fills the run, and prints nothing.</summary>
public partial class SavedRunsWindow : Window
{
    private readonly MainViewModel _vm;

    public SavedRunsWindow(Window owner, MainViewModel viewModel)
    {
        InitializeComponent();
        Owner = owner;
        MinimizesWithOwner.Apply(this);
        Width = Math.Max(MinWidth, Math.Min(Width, owner.ActualWidth));
        Height = Math.Max(MinHeight, Math.Min(Height, owner.ActualHeight));
        _vm = viewModel;
        ShowRuns();
    }

    /// <summary>Whether one was opened, whose run is then what to look at.</summary>
    public bool Opened { get; private set; }

    private void ShowRuns()
    {
        try
        {
            IReadOnlyList<SavedRunRow> runs = _vm.SavedRuns();
            Runs.ItemsSource = runs;
            Note.Kind = NoticeKind.None;
            Note.Text = !_vm.IsReady ? "The station is not ready to print. Close this to see why."
                : runs.Count == 0 ? "No run is saved yet. Tick the products, press Review, and press Save the run there."
                : "Opening one puts its products in the run, dated today. Nothing prints until you press Print there.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Runs.ItemsSource = null;
            Note.Kind = NoticeKind.Problem;
            Note.Text = $"The saved runs cannot be read: {ex.Message}";
        }
    }

    private void OnChosen(object sender, SelectionChangedEventArgs e) => Open.IsEnabled = Delete.IsEnabled = Runs.SelectedItem is SavedRunRow;

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        if (Runs.SelectedItem is SavedRunRow row)
        {
            _vm.OpenRun(row.Run);
            Opened = true;
            Close();
        }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (Runs.SelectedItem is not SavedRunRow row || !ConfirmWindow.Ask(this, $"Delete the saved run {row.Name}?", "Delete", "Keep it"))
        {
            return;
        }

        try
        {
            _vm.DeleteSavedRun(row.Name);
            ShowRuns();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Note.Kind = NoticeKind.Problem;
            Note.Text = $"{row.Name} could not be deleted: {ex.Message}";
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
