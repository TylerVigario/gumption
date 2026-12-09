using System.Windows;
using System.Windows.Controls;
using Gumption.Configuration;

namespace Gumption.Station;

/// <summary>
/// A touch keypad for the settings PIN: either checking one, or choosing a new one.
/// Not security -- a guard against changes by accident at the counter.
/// </summary>
public partial class PinWindow : Window
{
    private readonly Func<string, bool>? _check;
    private string _entered = string.Empty;

    /// <param name="prompt">What to ask, e.g. "Enter the settings PIN".</param>
    /// <param name="check">Accepts or refuses what was typed; null when choosing a new PIN.</param>
    public PinWindow(string prompt, Func<string, bool>? check)
    {
        InitializeComponent();
        Prompt.Text = prompt;
        _check = check;
    }

    /// <summary>What was typed, once OK was accepted.</summary>
    public string EnteredPin { get; private set; } = string.Empty;

    /// <summary>
    /// Whether this machine lets a guarded screen open: no PIN is set here, or the right
    /// one was typed. Settings and the Design screen share the one PIN.
    /// </summary>
    /// <param name="owner">The window to centre on; null before any window is shown.</param>
    public static bool Allows(Window? owner, LocalSettings local, LabelConfig config, string prompt)
    {
        if (!local.PinRequired(config))
        {
            return true;
        }

        var pin = new PinWindow(prompt, entered => local.PinMatches(config, entered));
        if (owner is not null)
        {
            pin.Owner = owner;
        }
        else
        {
            pin.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return pin.ShowDialog() == true;
    }

    /// <summary>Ask for a new PIN twice. Returns it, or null if cancelled or the two differ.</summary>
    public static string? ChooseNew(Window owner, out string? problem)
    {
        problem = null;
        var first = new PinWindow("Choose a settings PIN (4 or more digits)", pin => pin.Length >= 4) { Owner = owner };
        if (first.ShowDialog() != true)
        {
            return null;
        }

        var second = new PinWindow("Enter the new PIN again", null) { Owner = owner };
        if (second.ShowDialog() != true)
        {
            return null;
        }

        if (!string.Equals(first.EnteredPin, second.EnteredPin, StringComparison.Ordinal))
        {
            problem = "The two PINs were different; nothing was changed.";
            return null;
        }

        return first.EnteredPin;
    }

    private void ShowEntered()
    {
        Dots.Text = new string('●', _entered.Length);
        Message.Text = string.Empty;
    }

    private void OnDigit(object sender, RoutedEventArgs e)
    {
        if (_entered.Length < 12 && sender is Button { Content: string digit })
        {
            _entered += digit;
            ShowEntered();
        }
    }

    private void OnBackspace(object sender, RoutedEventArgs e)
    {
        _entered = _entered.Length > 0 ? _entered[..^1] : string.Empty;
        ShowEntered();
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        _entered = string.Empty;
        ShowEntered();
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (_check is null || _check(_entered))
        {
            EnteredPin = _entered;
            DialogResult = true;
            return;
        }

        _entered = string.Empty;
        Dots.Text = string.Empty;
        Message.Text = _check is not null && Prompt.Text.StartsWith("Choose", StringComparison.Ordinal)
            ? "Use at least 4 digits"
            : "That is not the PIN";
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
