using System.Windows;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>The designs as they were before, to look at and put back (D44).</summary>
public partial class EarlierVersionsWindow : Window
{
    public EarlierVersionsWindow(Window owner, EarlierVersionsViewModel viewModel)
    {
        InitializeComponent();
        Owner = owner;
        MinimizesWithOwner.Apply(this);
        Width = Math.Max(MinWidth, Math.Min(Width, owner.ActualWidth));
        Height = Math.Max(MinHeight, Math.Min(Height, owner.ActualHeight));
        DataContext = viewModel;
        viewModel.Restored += (_, _) => Close();
        Loaded += (_, _) => viewModel.ReadMoreCommand.Execute(null);
        Closed += (_, _) => viewModel.Close();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
