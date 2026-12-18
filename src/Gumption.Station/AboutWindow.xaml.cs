using System.Windows;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>
/// About Gumption, over <paramref name="owner"/>: as large as it is, up to 1024 x 768. With
/// <paramref name="updates"/>, it offers them too.
/// </summary>
public partial class AboutWindow : Window
{
    public AboutWindow(Window owner, UpdatesViewModel? updates = null)
    {
        InitializeComponent();
        Owner = owner;
        MinimizesWithOwner.Apply(this);
        DataContext = new AboutViewModel { Updates = updates };
        Width = Math.Max(MinWidth, Math.Min(Width, owner.ActualWidth));
        Height = Math.Max(MinHeight, Math.Min(Height, owner.ActualHeight));
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
