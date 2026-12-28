using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Gumption.Configuration;
using Gumption.Station.ViewModels;

namespace Gumption.Station;

/// <summary>
/// A touch keypad for the settings PIN, which a keyboard types into too: either checking
/// one, or choosing a new one. Not security -- a guard against changes by accident at the
/// counter.
/// </summary>
public partial class PinWindow : Window
{
    private readonly Func<string, bool>? _check;
    private readonly PinChoice? _choice;
    private readonly PinEntry _entry = new();

    /// <param name="prompt">What to ask, e.g. "Enter the settings PIN".</param>
    /// <param name="check">Accepts or refuses what was typed.</param>
    public PinWindow(string prompt, Func<string, bool> check)
    {
        InitializeComponent();
        Prompt.Text = prompt;
        _check = check;
    }

    /// <summary>A window choosing a new PIN, asking for it twice.</summary>
    private PinWindow(PinChoice choice)
    {
        InitializeComponent();
        Prompt.Text = choice.Prompt;
        _choice = choice;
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

    /// <summary>
    /// Ask for a new PIN, then for it again, in one window (<see cref="PinChoice"/>). Returns
    /// it, or null if cancelled.
    /// </summary>
    public static string? ChooseNew(Window owner)
    {
        var window = new PinWindow(new PinChoice()) { Owner = owner };
        return window.ShowDialog() == true ? window.EnteredPin : null;
    }

    private void ShowEntered()
    {
        System.Windows.Automation.AutomationProperties.SetName(Dots, $"{Counted.Of(_entry.Entered.Length, "digit")} entered");
        Dots.Text = _entry.Dots;
        Message.Text = string.Empty;
    }

    /// <summary>Digits typed on a keyboard, whatever in the window has focus.</summary>
    private void OnTyped(object sender, TextCompositionEventArgs e)
    {
        if (_entry.Type(e.Text))
        {
            ShowEntered();
        }

        e.Handled = true;
    }

    /// <summary>
    /// Backspace, Delete, Enter and Esc, before a button that has focus sees them: Enter on
    /// a digit tapped last would otherwise type it again, not answer OK.
    /// </summary>
    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.FocusedElement is System.Windows.Controls.Button)
        {
            return; // Cancel or OK, whichever the Tab key is on.
        }

        switch (PinEntry.For(e.Key))
        {
            case PinKey.Backspace:
                OnBackspace(sender, e);
                break;
            case PinKey.Clear:
                OnClear(sender, e);
                break;
            case PinKey.Ok:
                OnOk(sender, e);
                break;
            case PinKey.Cancel:
                OnCancel(sender, e);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnDigit(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Content: string digit } && _entry.Type(digit))
        {
            ShowEntered();
        }
    }

    private void OnBackspace(object sender, RoutedEventArgs e)
    {
        _entry.Backspace();
        ShowEntered();
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        _entry.Clear();
        ShowEntered();
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (_choice is not null)
        {
            (bool done, string? message) = _choice.Ok(_entry.Entered);
            if (done)
            {
                EnteredPin = _choice.Chosen!;
                DialogResult = true;
                return;
            }

            Prompt.Text = _choice.Prompt;
            Refuse(message ?? string.Empty);
            return;
        }

        if (_check!(_entry.Entered))
        {
            EnteredPin = _entry.Entered;
            DialogResult = true;
            return;
        }

        Refuse("That is not the PIN");
    }

    /// <summary>Clears what was entered, for the next try, and says why.</summary>
    private void Refuse(string message)
    {
        _entry.Clear();
        System.Windows.Automation.AutomationProperties.SetName(Dots, string.Empty);
        Dots.Text = string.Empty;
        Message.Text = string.Empty; // Said again, though the same is wrong again.
        Message.Text = message;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
