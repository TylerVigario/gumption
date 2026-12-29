using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Gumption.Station;

/// <summary>
/// An on-screen keyboard that types into the focused text field, for a touchscreen
/// station that has no physical keyboard. Letters, digits and the punctuation designs
/// use: braces for fields, units, quotes. Its keys cannot take focus, so the field being
/// edited keeps it.
/// </summary>
/// <remarks>
/// Enter commits a one-line field to what it edits (a multi-line field gets a new line),
/// as leaving the field does. Shift capitalises the next letter, or gives the next symbol
/// key its second symbol, which together reach every printable ASCII character: a share's
/// backslashes, an address's <c>@</c>, anything a password holds. It types into a password
/// box too, at its end, since a password box shows no caret to move.
/// </remarks>
public partial class TypingKeyboard : UserControl
{
    /// <summary>Each symbol key's second symbol, under Shift.</summary>
    private static readonly Dictionary<string, string> Shifted = new(StringComparer.Ordinal)
    {
        ["1"] = "!", ["2"] = "@", ["3"] = "#", ["4"] = "$", ["5"] = "%", ["6"] = "^", ["7"] = "&", ["8"] = "*", ["9"] = "(", ["0"] = ")",
        ["."] = ">", ["-"] = "_", ["{"] = "[", ["}"] = "]", ["/"] = "\\", [":"] = ";", ["\""] = "?", ["'"] = "`",
        [","] = "<", ["("] = "=", [")"] = "+", ["%"] = "~", ["&"] = "|",
    };

    private readonly List<Button> _symbols = [];
    private const string Backspace = "⌫";
    private const string Enter = "↵";
    private const string Shift = "⇧";
    // Arrows, not the triangles that nudge an element on the Design screen.
    private const string Left = "←";
    private const string Right = "→";
    private const string Space = "space";
    private const string Hide = "Hide";

    /// <summary>What a screen reader calls the keys that show a sign.</summary>
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        [Backspace] = "Backspace", [Enter] = "Enter", [Shift] = "Shift", [Left] = "Left", [Right] = "Right",
    };

    private static readonly string[][] KeyRows =
    [
        ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0", ".", "-", Backspace],
        ["q", "w", "e", "r", "t", "y", "u", "i", "o", "p", "{", "}", "/"],
        ["a", "s", "d", "f", "g", "h", "j", "k", "l", ":", "\"", "'", Enter],
        [Shift, "z", "x", "c", "v", "b", "n", "m", ",", "(", ")", "%", "&"],
    ];

    private readonly List<Button> _letters = [];
    private bool _shift;

    public TypingKeyboard()
    {
        InitializeComponent();
        foreach (string[] row in KeyRows)
        {
            var grid = new UniformGrid { Rows = 1, Columns = row.Length };
            foreach (string key in row)
            {
                grid.Children.Add(Key(key));
            }

            Rows.Children.Add(grid);
        }

        // The last row: hide, the caret, a wide space bar, and three more symbols.
        var last = new Grid();
        foreach (double share in new double[] { 2, 1, 1, 6, 1, 1, 1 })
        {
            last.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        }

        string[] keys = [Hide, Left, Right, Space, "$", "#", "+"];
        for (int i = 0; i < keys.Length; i++)
        {
            Button button = Key(keys[i]);
            Grid.SetColumn(button, i);
            last.Children.Add(button);
        }

        Rows.Children.Add(last);
    }

    /// <summary>Raised by the Hide key.</summary>
    public event EventHandler? HideRequested;

    private Button Key(string key)
    {
        var button = new Button
        {
            Content = key,
            Tag = key,
            MinWidth = 0,
            MinHeight = 48,
            Margin = new Thickness(2),
            Focusable = false,
        };
        if (Names.TryGetValue(key, out string? name))
        {
            System.Windows.Automation.AutomationProperties.SetName(button, name);
        }

        button.SetResourceReference(StyleProperty, "KeyButton");
        button.SetResourceReference(FontSizeProperty, "Text18");
        button.Click += OnKey;
        if (key.Length == 1 && char.IsLetter(key[0]))
        {
            _letters.Add(button);
        }
        else if (Shifted.ContainsKey(key))
        {
            _symbols.Add(button);
        }

        return button;
    }

    private void OnKey(object sender, RoutedEventArgs e)
    {
        string key = (string)((Button)sender).Tag;
        switch (key)
        {
            case Hide:
                HideRequested?.Invoke(this, EventArgs.Empty);
                return;
            case Shift:
                SetShift(!_shift);
                return;
        }

        string typed = _shift ? Shifted.GetValueOrDefault(key, key.ToUpperInvariant()) : key;
        if (FocusedField(this) is PasswordBox password)
        {
            switch (key)
            {
                case Backspace when password.Password.Length > 0:
                    password.Password = password.Password[..^1];
                    break;
                case Space:
                    password.Password += " ";
                    break;
                case Backspace or Enter or Left or Right:
                    break;
                default:
                    password.Password += typed;
                    SetShift(false);
                    break;
            }

            return;
        }

        if (FocusedField(this) is not TextBox box)
        {
            return;
        }

        switch (key)
        {
            case Backspace:
                DeleteBack(box);
                break;
            case Enter when box.AcceptsReturn:
                Type(box, Environment.NewLine);
                break;
            case Enter:
                if (!PressEnter(box))
                {
                    Commit(box);
                }

                break;
            case Left:
                box.Select(Math.Max(0, box.SelectionStart - 1), 0);
                break;
            case Right:
                box.Select(Math.Min(box.Text.Length, box.SelectionStart + box.SelectionLength + 1), 0);
                break;
            case Space:
                Type(box, " ");
                break;
            default:
                Type(box, typed);
                SetShift(false);
                break;
        }
    }

    private void SetShift(bool on)
    {
        _shift = on;
        foreach (Button letter in _letters)
        {
            string key = (string)letter.Tag;
            letter.Content = on ? key.ToUpperInvariant() : key;
        }

        foreach (Button symbol in _symbols)
        {
            string key = (string)symbol.Tag;
            symbol.Content = on ? Shifted[key] : key;
        }
    }

    private static void Type(TextBox box, string text)
    {
        int start = box.SelectionStart;
        box.SelectedText = text;
        box.Select(start + text.Length, 0);
    }

    private static void DeleteBack(TextBox box)
    {
        if (box.SelectionLength > 0)
        {
            int start = box.SelectionStart;
            box.SelectedText = string.Empty;
            box.Select(start, 0);
            return;
        }

        int caret = box.SelectionStart;
        if (caret == 0)
        {
            return;
        }

        // A new line is two characters; one key takes both.
        int count = caret >= 2 && box.Text[(caret - 2)..caret] == "\r\n" ? 2 : 1;
        box.Select(caret - count, count);
        box.SelectedText = string.Empty;
        box.Select(caret - count, 0);
    }

    /// <summary>
    /// The field being edited in the window holding <paramref name="element"/>: its logical
    /// focus, which the window keeps even while another window is active, where keyboard
    /// focus is cleared.
    /// </summary>
    public static IInputElement? FocusedField(DependencyObject element) =>
        Window.GetWindow(element) is { } window ? FocusManager.GetFocusedElement(window) : Keyboard.FocusedElement;

    /// <summary>
    /// Make this keyboard <paramref name="window"/>'s, docked in it and hidden until wanted:
    /// its Hide key hides it, and a finger on a field brings it up, keeping the field above it.
    /// </summary>
    public void Serve(Window window)
    {
        HideRequested += (_, _) => Visibility = Visibility.Collapsed;
        window.PreviewTouchUp += (_, e) =>
        {
            for (DependencyObject? d = e.OriginalSource as DependencyObject; d is not null; d = System.Windows.Media.VisualTreeHelper.GetParent(d))
            {
                if (d is TextBox or PasswordBox)
                {
                    Show(window, true, (FrameworkElement)d);
                    return;
                }
            }
        };
    }

    /// <summary>Show the keyboard if hidden, or hide it, as its window's keyboard button does.</summary>
    public void Toggle(Window window) => Show(window, Visibility != Visibility.Visible);

    /// <summary>
    /// On a short screen the keyboard covers most of the page: keep the field being typed in
    /// above it, the one touched or else the one with focus.
    /// </summary>
    private void Show(Window window, bool show, FrameworkElement? touched = null)
    {
        Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show && (touched ?? FocusedField(window) as FrameworkElement) is { } field)
        {
            Dispatcher.BeginInvoke(() => field.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    /// <summary>
    /// Enter, as a keyboard's reaches the field, for a field that does something with it,
    /// such as a font family field choosing the family it found. True if the field took it;
    /// a field that does not is handed its text, as leaving it would.
    /// </summary>
    private static bool PressEnter(TextBox box)
    {
        if (PresentationSource.FromVisual(box) is not { } source)
        {
            return false;
        }

        var enter = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, System.Windows.Input.Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        box.RaiseEvent(enter);
        return enter.Handled;
    }

    /// <summary>Hand the field's text to what it edits, as leaving the field would.</summary>
    public static void Commit(TextBox box)
    {
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();

        // An editable drop-down's text box belongs to the drop-down, which holds the binding.
        if (box.TemplatedParent is ComboBox combo)
        {
            combo.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
        }
    }

    /// <summary>Whether something is typed in the field that <see cref="Commit"/>, or leaving it, has yet to hand on.</summary>
    public static bool HoldsWords(TextBox box) =>
        box.GetBindingExpression(TextBox.TextProperty) is { IsDirty: true }
        || (box.TemplatedParent is ComboBox combo && combo.GetBindingExpression(ComboBox.TextProperty) is { IsDirty: true });
}
