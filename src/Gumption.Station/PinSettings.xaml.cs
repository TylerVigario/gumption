using System.Windows;
using System.Windows.Controls;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>The settings PIN, on a <see cref="SettingsViewModel"/>: Settings' PIN section, and the guided setup's last step (D15).</summary>
public partial class PinSettings : UserControl
{
    public PinSettings() => InitializeComponent();

    /// <summary>A new PIN, asked for twice on the PIN pad over this control's window.</summary>
    private void OnSetPin(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel settings)
        {
            return;
        }

        string? pin = PinWindow.ChooseNew(Window.GetWindow(this), out string? problem);
        if (pin is not null)
        {
            settings.SetPin(pin);
        }
        else if (problem is not null)
        {
            settings.Status = problem;
        }
    }
}
