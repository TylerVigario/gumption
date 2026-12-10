using System.Windows;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>About Gumption, over <paramref name="owner"/>: as large as it is, up to 1024 x 768.</summary>
public partial class AboutWindow : Window
{
    public AboutWindow(Window owner)
    {
        InitializeComponent();
        Owner = owner;
        DataContext = new AboutViewModel();
        Width = Math.Max(MinWidth, Math.Min(Width, owner.ActualWidth));
        Height = Math.Max(MinHeight, Math.Min(Height, owner.ActualHeight));
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
