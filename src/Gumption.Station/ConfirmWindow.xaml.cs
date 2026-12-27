using System.Windows;

namespace Gumption.Station;

/// <summary>A yes-or-no question sized for a finger.</summary>
public partial class ConfirmWindow : Window
{
    public ConfirmWindow(string message, string yes = "Yes", string no = "No")
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        Message.Text = message;
        YesButton.Content = yes;
        NoButton.Content = no;
        Loaded += (_, _) => NoButton.Focus();
    }

    /// <summary>Ask, and say whether the answer was yes.</summary>
    public static bool Ask(Window owner, string message, string yes = "Yes", string no = "No") =>
        new ConfirmWindow(message, yes, no) { Owner = owner }.ShowDialog() == true;

    private void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnNo(object sender, RoutedEventArgs e) => DialogResult = false;
}
