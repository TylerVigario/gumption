using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace Gumption.Station;

/// <summary>
/// Has a screen reader say a message when it changes (D55), wherever the keyboard is: what a
/// print did, why a label will not print, that something is being read.
/// </summary>
/// <remarks>
/// WPF's AutomationProperties.LiveSetting only says how urgent a change would be. The program
/// has to raise the event for each change itself, or nothing is said.
/// </remarks>
public static class Announce
{
    /// <summary>
    /// That a change is said, and how: Polite waits for what is being said to finish, and
    /// Assertive interrupts it. Of a TextBlock, its text is watched; of anything else, its
    /// AutomationProperties.Name.
    /// </summary>
    public static readonly DependencyProperty ChangesProperty = DependencyProperty.RegisterAttached(
        "Changes", typeof(AutomationLiveSetting), typeof(Announce), new PropertyMetadata(AutomationLiveSetting.Off, OnChanges));

    /// <summary>How a message starts that interrupts, where the others wait, such as "NOT PRINTED".</summary>
    public static readonly DependencyProperty UrgentWhenProperty = DependencyProperty.RegisterAttached(
        "UrgentWhen", typeof(string), typeof(Announce), new PropertyMetadata(null));

    /// <summary>
    /// Whether a change of its numbers alone is left unsaid. A station printing from its copy
    /// says how long ago that was confirmed, and would say so again every few minutes.
    /// </summary>
    public static readonly DependencyProperty ExceptNumbersProperty = DependencyProperty.RegisterAttached(
        "ExceptNumbers", typeof(bool), typeof(Announce), new PropertyMetadata(false));

    /// <summary>Whether what it says at first is left unsaid: a value beside its buttons, which is news once they change it.</summary>
    public static readonly DependencyProperty ExceptFirstProperty = DependencyProperty.RegisterAttached(
        "ExceptFirst", typeof(bool), typeof(Announce), new PropertyMetadata(false));

    /// <summary>Whether it is said each time it comes on the screen as well, for a message whose words never change.</summary>
    public static readonly DependencyProperty WhenShownProperty = DependencyProperty.RegisterAttached(
        "WhenShown", typeof(bool), typeof(Announce), new PropertyMetadata(false, OnWhenShown));

    private static readonly DependencyProperty MessageProperty = DependencyProperty.RegisterAttached(
        "Message", typeof(string), typeof(Announce), new PropertyMetadata(string.Empty, OnMessage));

    private static readonly DependencyProperty WaitingProperty = DependencyProperty.RegisterAttached(
        "Waiting", typeof(bool), typeof(Announce), new PropertyMetadata(false));

    /// <summary>For the tests: an element whose message is being said.</summary>
    internal static event Action<FrameworkElement>? Saying;

    public static AutomationLiveSetting GetChanges(DependencyObject element) => (AutomationLiveSetting)element.GetValue(ChangesProperty);

    public static void SetChanges(DependencyObject element, AutomationLiveSetting value) => element.SetValue(ChangesProperty, value);

    public static string? GetUrgentWhen(DependencyObject element) => (string?)element.GetValue(UrgentWhenProperty);

    public static void SetUrgentWhen(DependencyObject element, string? value) => element.SetValue(UrgentWhenProperty, value);

    public static bool GetExceptNumbers(DependencyObject element) => (bool)element.GetValue(ExceptNumbersProperty);

    public static void SetExceptNumbers(DependencyObject element, bool value) => element.SetValue(ExceptNumbersProperty, value);

    public static bool GetExceptFirst(DependencyObject element) => (bool)element.GetValue(ExceptFirstProperty);

    public static void SetExceptFirst(DependencyObject element, bool value) => element.SetValue(ExceptFirstProperty, value);

    public static bool GetWhenShown(DependencyObject element) => (bool)element.GetValue(WhenShownProperty);

    public static void SetWhenShown(DependencyObject element, bool value) => element.SetValue(WhenShownProperty, value);

    private static void OnChanges(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var setting = (AutomationLiveSetting)e.NewValue;
        AutomationProperties.SetLiveSetting(d, setting);
        if (setting == AutomationLiveSetting.Off)
        {
            BindingOperations.ClearBinding(d, MessageProperty);
        }
        else if ((AutomationLiveSetting)e.OldValue == AutomationLiveSetting.Off)
        {
            BindingOperations.SetBinding(d, MessageProperty, new Binding
            {
                RelativeSource = RelativeSource.Self,
                Path = new PropertyPath(d is TextBlock ? TextBlock.TextProperty : AutomationProperties.NameProperty),
                Mode = BindingMode.OneWay,
            });
        }
    }

    private static void OnWhenShown(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element)
        {
            element.IsVisibleChanged -= OnShown;
            if ((bool)e.NewValue)
            {
                element.IsVisibleChanged += OnShown;
            }
        }
    }

    private static void OnShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if ((bool)e.NewValue)
        {
            SaySoon((FrameworkElement)sender);
        }
    }

    private static void OnMessage(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || string.IsNullOrWhiteSpace((string?)e.NewValue))
        {
            return; // A message taken away is not one.
        }

        if ((GetExceptNumbers(element) && WithoutNumbers(e.OldValue) == WithoutNumbers(e.NewValue))
            || (GetExceptFirst(element) && string.IsNullOrEmpty((string?)e.OldValue)))
        {
            return;
        }

        if (GetUrgentWhen(element) is { } urgent)
        {
            AutomationProperties.SetLiveSetting(element, ((string)e.NewValue).StartsWith(urgent, StringComparison.Ordinal)
                ? AutomationLiveSetting.Assertive
                : GetChanges(element));
        }

        SaySoon(element);
    }

    private static string WithoutNumbers(object? message) => string.Concat(((string?)message ?? string.Empty).Where(c => !char.IsDigit(c)));

    /// <summary>
    /// Once the screen has settled: the text is on it, and the keyboard is where it is going.
    /// A screen reader drops what it is saying when the keyboard moves, and Print takes the
    /// keyboard back just as its print ends. Several changes before then are said once.
    /// </summary>
    private static void SaySoon(FrameworkElement element)
    {
        if ((bool)element.GetValue(WaitingProperty))
        {
            return;
        }

        element.SetValue(WaitingProperty, true);
        element.Dispatcher.BeginInvoke(() =>
        {
            element.SetValue(WaitingProperty, false);
            if (!element.IsVisible)
            {
                return;
            }

            Saying?.Invoke(element);
            if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            {
                UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        }, DispatcherPriority.ContextIdle);
    }
}
