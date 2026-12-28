using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Gumption.Printing;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>Keeps the run by a name (D40), asking before it takes another's.</summary>
public partial class SaveRunWindow : Window
{
    private readonly MainViewModel _vm;

    public SaveRunWindow(Window owner, MainViewModel viewModel)
    {
        InitializeComponent();
        Owner = owner;
        MinimizesWithOwner.Apply(this);
        Width = Math.Max(MinWidth, Math.Min(Width, owner.ActualWidth));
        Height = Math.Max(MinHeight, Math.Min(Height, owner.ActualHeight));
        _vm = viewModel;
        RunName.MaxLength = SavedRunStore.LongestName;
        RunName.Text = viewModel.RunName;
        Keys.Serve(this);
        Loaded += (_, _) =>
        {
            RunName.Focus();
            RunName.SelectAll();
        };
    }

    private void OnTyped(object sender, TextChangedEventArgs e) => Save.IsEnabled = RunName.Text.Trim().Length > 0;

    private void OnSave(object sender, RoutedEventArgs e)
    {
        string name = RunName.Text.Trim();
        try
        {
            if (_vm.SavedRuns().FirstOrDefault(r => SavedRunStore.Same(r.Name, name)) is { } there &&
                !ConfirmWindow.Ask(this, $"Replace the saved run {there.Name}? It has {there.What}: {there.Products}.", "Replace", "Keep it"))
            {
                return;
            }

            _vm.SaveRun(name);
            Close();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Note.Text = $"Not saved: {ex.Message}";
            Note.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
            Note.BringIntoView(); // On a short screen the keyboard leaves room for the name alone.
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
