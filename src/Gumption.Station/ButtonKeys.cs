using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Gumption.Station;

/// <summary>
/// How Gumption's buttons take the keyboard (D54): the Tab key reaches them, as it does any
/// button, and a tap leaves the keyboard where it was, so the field being typed in keeps it.
/// </summary>
/// <remarks>
/// WPF's own button takes the keyboard whenever it is pressed. Its only setting against that,
/// Focusable, takes it away from the Tab key as well, which left these buttons to a finger
/// and a mouse alone.
/// </remarks>
public static class ButtonKeys
{
    /// <summary>Set by a button's style.</summary>
    public static readonly DependencyProperty TapLeavesFocusProperty = DependencyProperty.RegisterAttached(
        "TapLeavesFocus", typeof(bool), typeof(ButtonKeys), new PropertyMetadata(false, OnChanged));

    /// <summary>
    /// That a button disabled while it works gets the keyboard back, set by a button's style
    /// where a tap may take it: a field on the Design screen is read as the keyboard leaves it.
    /// </summary>
    public static readonly DependencyProperty GetsFocusBackProperty = DependencyProperty.RegisterAttached(
        "GetsFocusBack", typeof(bool), typeof(ButtonKeys), new PropertyMetadata(false, OnGetsBackChanged));

    /// <summary>That the button had the keyboard when it was disabled, as Print is while it prints.</summary>
    private static readonly DependencyProperty HadFocusProperty = DependencyProperty.RegisterAttached(
        "HadFocus", typeof(bool), typeof(ButtonKeys), new PropertyMetadata(false));

    public static bool GetTapLeavesFocus(DependencyObject button) => (bool)button.GetValue(TapLeavesFocusProperty);

    public static void SetTapLeavesFocus(DependencyObject button, bool value) => button.SetValue(TapLeavesFocusProperty, value);

    public static bool GetGetsFocusBack(DependencyObject button) => (bool)button.GetValue(GetsFocusBackProperty);

    public static void SetGetsFocusBack(DependencyObject button, bool value) => button.SetValue(GetsFocusBackProperty, value);

    private static void OnGetsBackChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ButtonBase button)
        {
            button.IsEnabledChanged -= OnEnabled;
            if ((bool)e.NewValue || GetTapLeavesFocus(button))
            {
                button.IsEnabledChanged += OnEnabled;
            }
        }
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ButtonBase button)
        {
            return;
        }

        button.PreviewMouseLeftButtonDown -= OnPress;
        button.PreviewKeyDown -= OnKey;
        button.IsEnabledChanged -= OnEnabled;
        if ((bool)e.NewValue || GetGetsFocusBack(button))
        {
            button.IsEnabledChanged += OnEnabled;
        }

        if ((bool)e.NewValue)
        {
            button.PreviewMouseLeftButtonDown += OnPress;
            button.PreviewKeyDown += OnKey;
        }
    }

    /// <summary>A finger's press comes as the mouse's. The button asks for the keyboard during it, and is refused.</summary>
    private static void OnPress(object sender, MouseButtonEventArgs e)
    {
        var button = (ButtonBase)sender;
        if (!button.Focusable || button.IsKeyboardFocused)
        {
            return;
        }

        button.SetCurrentValue(UIElement.FocusableProperty, false);
        button.Dispatcher.BeginInvoke(() => button.SetCurrentValue(UIElement.FocusableProperty, true), DispatcherPriority.Send);
    }

    /// <summary>
    /// A button clicks at every Enter, and a key held down sends one after another: on Print,
    /// a print for each. Only the first counts.
    /// </summary>
    private static void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.IsRepeat)
        {
            e.Handled = true;
        }
    }

    /// <summary>
    /// A disabled button loses the keyboard, and Tab would then start from the top of the
    /// screen. It gets it back once enabled, unless it has gone elsewhere since.
    /// </summary>
    private static void OnEnabled(object sender, DependencyPropertyChangedEventArgs e)
    {
        var button = (ButtonBase)sender;
        if (!button.IsEnabled)
        {
            button.SetValue(HadFocusProperty, button.IsKeyboardFocused);
        }
        else if ((bool)button.GetValue(HadFocusProperty))
        {
            button.SetValue(HadFocusProperty, false);
            button.Dispatcher.BeginInvoke(() =>
            {
                if (IsLeftNear(button, Keyboard.FocusedElement))
                {
                    button.Focus();
                }
            }, DispatcherPriority.Input);
        }
    }

    /// <summary>
    /// Whether the keyboard is where WPF puts it when a button is disabled, and so has gone
    /// nowhere since: the nearest thing around the button that can have it, such as its
    /// window, or the tabs of the Design screen's Checks.
    /// </summary>
    internal static bool IsLeftNear(ButtonBase button, IInputElement? focused) =>
        focused is null || (focused is Visual around && !ReferenceEquals(around, button) && around.IsAncestorOf(button));
}
