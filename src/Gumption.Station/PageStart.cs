using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Gumption.Station;

/// <summary>
/// Puts the keyboard on a page's heading as the page comes up (D60): a screen reader then says
/// which page it is, and the Tab key goes on to what it asks.
/// </summary>
/// <remarks>
/// Left where it was, on Next, the keyboard was at the end of a page nobody had been told of.
/// On the page's first button instead, an Enter pressed once too often would work it, and on
/// one page that prints a label.
/// </remarks>
public static class PageStart
{
    /// <summary>Set on a page's heading. The Tab key does not stop at it.</summary>
    public static readonly DependencyProperty TakesKeyboardProperty = DependencyProperty.RegisterAttached(
        "TakesKeyboard", typeof(bool), typeof(PageStart), new PropertyMetadata(false, OnChanged));

    public static bool GetTakesKeyboard(DependencyObject heading) => (bool)heading.GetValue(TakesKeyboardProperty);

    public static void SetTakesKeyboard(DependencyObject heading, bool value) => heading.SetValue(TakesKeyboardProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement heading)
        {
            return;
        }

        heading.IsVisibleChanged -= OnVisible;
        heading.Focusable = (bool)e.NewValue;
        KeyboardNavigation.SetIsTabStop(heading, false);
        if ((bool)e.NewValue)
        {
            heading.IsVisibleChanged += OnVisible;
        }
    }

    /// <summary>Once the page is laid out, and before Next, enabled again, would take the keyboard back.</summary>
    private static void OnVisible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue)
        {
            var heading = (FrameworkElement)sender;
            heading.Dispatcher.BeginInvoke(() =>
            {
                if (heading.IsVisible)
                {
                    heading.Focus();
                }
            }, DispatcherPriority.Loaded);
        }
    }
}
