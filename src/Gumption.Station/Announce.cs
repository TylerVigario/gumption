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
/// <para>
/// Told that a text changed, Narrator reads the text. Told that a button or a list changed, it
/// reads all there is in it, its scroll bars included, so why a label will not print was heard
/// three times over (D59). For anything but a text the event is a notification, which has the
/// very words to say.
/// </para>
/// </remarks>
public static class Announce
{
    /// <summary>
    /// That a change is said, and how: Polite waits for what is being said to finish, and
    /// Assertive interrupts it. Of a TextBlock, its text is watched; of anything else, its
    /// AutomationProperties.Name, or its Words if it is given any.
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

    /// <summary>What is said in place of an element's text or name: of a list, what has become of it.</summary>
    public static readonly DependencyProperty WordsProperty = DependencyProperty.RegisterAttached(
        "Words", typeof(string), typeof(Announce), new PropertyMetadata(null, OnMessage));

    /// <summary>
    /// How many milliseconds without another change before it is said: for what changes with each
    /// letter typed, which is worth hearing once the typing stops, and for a list that says it is
    /// being read, which is worth hearing when that takes a while.
    /// </summary>
    public static readonly DependencyProperty AfterProperty = DependencyProperty.RegisterAttached(
        "After", typeof(int), typeof(Announce), new PropertyMetadata(0));

    /// <summary>Whether it is said each time it comes on the screen as well, for a message whose words never change.</summary>
    public static readonly DependencyProperty WhenShownProperty = DependencyProperty.RegisterAttached(
        "WhenShown", typeof(bool), typeof(Announce), new PropertyMetadata(false, OnWhenShown));

    private static readonly DependencyProperty MessageProperty = DependencyProperty.RegisterAttached(
        "Message", typeof(string), typeof(Announce), new PropertyMetadata(string.Empty, OnMessage));

    private static readonly DependencyProperty WaitingProperty = DependencyProperty.RegisterAttached(
        "Waiting", typeof(bool), typeof(Announce), new PropertyMetadata(false));

    private static readonly DependencyProperty PauseProperty = DependencyProperty.RegisterAttached(
        "Pause", typeof(DispatcherTimer), typeof(Announce), new PropertyMetadata(null));

    /// <summary>For the tests: an element whose message is being said, and the words.</summary>
    internal static event Action<FrameworkElement, string>? Saying;

    public static AutomationLiveSetting GetChanges(DependencyObject element) => (AutomationLiveSetting)element.GetValue(ChangesProperty);

    public static void SetChanges(DependencyObject element, AutomationLiveSetting value) => element.SetValue(ChangesProperty, value);

    public static string? GetUrgentWhen(DependencyObject element) => (string?)element.GetValue(UrgentWhenProperty);

    public static void SetUrgentWhen(DependencyObject element, string? value) => element.SetValue(UrgentWhenProperty, value);

    public static bool GetExceptNumbers(DependencyObject element) => (bool)element.GetValue(ExceptNumbersProperty);

    public static void SetExceptNumbers(DependencyObject element, bool value) => element.SetValue(ExceptNumbersProperty, value);

    public static bool GetExceptFirst(DependencyObject element) => (bool)element.GetValue(ExceptFirstProperty);

    public static void SetExceptFirst(DependencyObject element, bool value) => element.SetValue(ExceptFirstProperty, value);

    public static string? GetWords(DependencyObject element) => (string?)element.GetValue(WordsProperty);

    public static void SetWords(DependencyObject element, string? value) => element.SetValue(WordsProperty, value);

    public static int GetAfter(DependencyObject element) => (int)element.GetValue(AfterProperty);

    public static void SetAfter(DependencyObject element, int value) => element.SetValue(AfterProperty, value);

    public static bool GetWhenShown(DependencyObject element) => (bool)element.GetValue(WhenShownProperty);

    public static void SetWhenShown(DependencyObject element, bool value) => element.SetValue(WhenShownProperty, value);

    private static void OnChanges(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var setting = (AutomationLiveSetting)e.NewValue;
        if (d is TextBlock)
        {
            AutomationProperties.SetLiveSetting(d, setting);
        }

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
        if (d is not FrameworkElement element || (e.Property == MessageProperty && GetWords(d) is not null))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace((string?)e.NewValue))
        {
            (element.GetValue(PauseProperty) as DispatcherTimer)?.Stop();
            return; // A message taken away is not one.
        }

        if ((GetExceptNumbers(element) && WithoutNumbers(e.OldValue) == WithoutNumbers(e.NewValue))
            || (GetExceptFirst(element) && string.IsNullOrEmpty((string?)e.OldValue)))
        {
            return;
        }

        if (element is TextBlock && GetUrgentWhen(element) is { } urgent)
        {
            AutomationProperties.SetLiveSetting(element, ((string)e.NewValue).StartsWith(urgent, StringComparison.Ordinal)
                ? AutomationLiveSetting.Assertive
                : GetChanges(element));
        }

        if (GetAfter(element) is > 0 and var wait)
        {
            SayAfter(element, TimeSpan.FromMilliseconds(wait));
        }
        else
        {
            SaySoon(element);
        }
    }

    private static void SayAfter(FrameworkElement element, TimeSpan wait)
    {
        if (element.GetValue(PauseProperty) is not DispatcherTimer pause)
        {
            pause = new DispatcherTimer(DispatcherPriority.Background, element.Dispatcher);
            pause.Tick += (_, _) =>
            {
                pause.Stop();
                SaySoon(element);
            };
            element.SetValue(PauseProperty, pause);
        }

        pause.Stop();
        pause.Interval = wait;
        pause.Start();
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

        bool named = GetWords(element) is null;
        element.SetValue(WaitingProperty, true);
        element.Dispatcher.BeginInvoke(() =>
        {
            element.SetValue(WaitingProperty, false);
            string words = GetWords(element) ?? (string)element.GetValue(MessageProperty);
            if (!element.IsVisible || string.IsNullOrWhiteSpace(words))
            {
                return;
            }

            if (named && GetWords(element) is not null && GetAfter(element) > 0)
            {
                return; // Its name, from before it was given its words, which wait for their pause.
            }

            Saying?.Invoke(element, words);
            if (element is TextBlock)
            {
                if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                {
                    UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                }
            }
            else if (AutomationPeer.ListenerExists(AutomationEvents.Notification))
            {
                // Said after what is being said, and only the last of several from one place.
                UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseNotificationEvent(
                    AutomationNotificationKind.Other,
                    GetChanges(element) == AutomationLiveSetting.Assertive ? AutomationNotificationProcessing.ImportantMostRecent : AutomationNotificationProcessing.CurrentThenMostRecent,
                    words,
                    $"Gumption.{(element.Name.Length > 0 ? element.Name : element.GetType().Name)}");
            }
        }, DispatcherPriority.ContextIdle);
    }
}
