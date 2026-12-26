using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>The run (D28): what is in it, and printing it, together or a product at a time.</summary>
public partial class RunWindow : Window
{
    private readonly MainViewModel _vm;

    public RunWindow(Window owner, MainViewModel viewModel)
    {
        InitializeComponent();
        Owner = owner;
        MinimizesWithOwner.Apply(this);
        Width = Math.Max(MinWidth, Math.Min(Width, owner.ActualWidth));
        Height = Math.Max(MinHeight, Math.Min(Height, owner.ActualHeight));
        _vm = viewModel;
        DataContext = viewModel;
        viewModel.PropertyChanged += OnRunChanged;
        Closed += (_, _) => viewModel.PropertyChanged -= OnRunChanged;
        Allow();
    }

    private RunLine? Chosen => Lines.SelectedItem as RunLine;

    private void OnRunChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsBusy) or nameof(MainViewModel.RunSummary))
        {
            Allow();
        }
    }

    private void OnChosen(object sender, SelectionChangedEventArgs e) => Allow();

    private void Allow()
    {
        bool one = Chosen is not null && !_vm.IsBusy;
        Only.IsEnabled = one;
        Change.IsEnabled = one;
        Remove.IsEnabled = one;
        PrintRun.IsEnabled = _vm.Run.Count > 0 && !_vm.IsBusy;
        Save.IsEnabled = _vm.Run.Count > 0 && !_vm.IsBusy;
        Cancel.IsEnabled = _vm.IsMakingRun && !_vm.IsBusy;
    }

    private async void OnPrint(object sender, RoutedEventArgs e) => await _vm.PrintRunAsync(_vm.RunRoll);

    private async void OnPrintOnly(object sender, RoutedEventArgs e)
    {
        if (Chosen is { } line)
        {
            await _vm.PrintRunAsync([line]);
        }
    }

    private void OnChange(object sender, RoutedEventArgs e)
    {
        if (Chosen is { } line && _vm.ChangeInRun(line))
        {
            Close();
        }
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Chosen is { } line)
        {
            _vm.RemoveFromRun(line);
        }
    }

    private void OnCancelRun(object sender, RoutedEventArgs e)
    {
        if (_vm.Run.Count == 0 || ConfirmWindow.Ask(this, "Cancel the run? What is still in it will not print.", "Cancel the run", "Keep it"))
        {
            _vm.EndRun();
            Close();
        }
    }

    private void OnSave(object sender, RoutedEventArgs e) => new SaveRunWindow(this, _vm).ShowDialog();

    private void OnBack(object sender, RoutedEventArgs e) => Close();
}
