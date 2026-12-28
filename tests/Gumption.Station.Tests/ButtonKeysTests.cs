using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Xml.Linq;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>The Tab key reaches every button, and a tap on one leaves the keyboard where it was (D54).</summary>
public sealed class ButtonKeysTests
{
    private static Button Tapped()
    {
        var button = new Button();
        ButtonKeys.SetTapLeavesFocus(button, true);
        return button;
    }

    [Fact]
    public void ATapDoesNotTakeTheKeyboardAndTheTabKeyStillCan() => OneThread.Run(async () =>
    {
        static IInputElement? FocusAfterPress(Button pressed)
        {
            var pane = new StackPanel { Children = { pressed } };
            FocusManager.SetIsFocusScope(pane, true);
            foreach (RoutedEvent press in new[] { UIElement.PreviewMouseLeftButtonDownEvent, UIElement.MouseLeftButtonDownEvent })
            {
                pressed.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = press });
            }

            return FocusManager.GetFocusedElement(pane);
        }

        var plain = new Button();
        Assert.Same(plain, FocusAfterPress(plain)); // What WPF's own button does.

        Button button = Tapped();
        Assert.Null(FocusAfterPress(button));
        await button.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.True(button.Focusable);
    });

    /// <summary>Held on Print, each repeat would be another print.</summary>
    /// <summary>
    /// A disabled button's keyboard goes to the nearest thing around it that can have it: the
    /// window, or the tabs that the Design screen's Checks are on, where Narrator was heard to
    /// lose it on 2026-12-27 (D58). Anywhere else, someone put it there, and it stays.
    /// </summary>
    [Fact]
    public void AButtonDisabledAsItWorksGetsTheKeyboardBackFromWhatIsAroundIt() => OneThread.Run(() =>
    {
        var button = new Button();
        var beside = new TextBox();
        var around = new StackPanel { Children = { button, beside } };
        Assert.True(ButtonKeys.IsLeftNear(button, null));
        Assert.True(ButtonKeys.IsLeftNear(button, new Border { Child = around }));
        Assert.True(ButtonKeys.IsLeftNear(button, around));
        Assert.False(ButtonKeys.IsLeftNear(button, beside));
        Assert.False(ButtonKeys.IsLeftNear(button, button));
        return Task.CompletedTask;
    });

    /// <summary>The Design screen's own buttons, two of which are switched off while they work, get the keyboard back.</summary>
    [Fact]
    public void TheDesignScreensButtonsGetTheKeyboardBack()
    {
        XElement design = XDocument.Load(Path.Combine(Repo.Root, "src", "Gumption.Station", "DesignWindow.xaml")).Root!;
        XElement style = design.Descendants().Single(e => e.Name.LocalName == "Style" && (string?)e.Attribute("TargetType") == "Button" && e.Attribute("BasedOn") is null);
        Assert.Contains(style.Elements(), s => (string?)s.Attribute("Property") == "local:ButtonKeys.GetsFocusBack" && (string?)s.Attribute("Value") == "True");
    }

    [Fact]
    public void AnEnterHeldDownPressesOnce() => OneThread.Run(() =>
    {
        using var source = new HwndSource(new HwndSourceParameters("keys") { Width = 10, Height = 10 });
        Button button = Tapped();
        source.RootVisual = button;
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        foreach (bool repeat in new[] { false, true, true })
        {
            var preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            typeof(KeyEventArgs).GetMethod("SetRepeat", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(preview, [repeat]);
            button.RaiseEvent(preview);
            if (!preview.Handled)
            {
                button.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent });
            }
        }

        Assert.Equal(1, clicks);
        return Task.CompletedTask;
    });

    /// <summary>
    /// Only the keys that stand in for a keyboard's own are out of the Tab key's reach: the
    /// PIN pad's and the on-screen keyboard's. Until 2026-12-27 the style nearly every button
    /// takes was, so Print, Save and Close needed a finger or a mouse.
    /// </summary>
    [Fact]
    public void TheTabKeyReachesEveryButton()
    {
        string[] kinds = ["Button", "ToggleButton", "RepeatButton", "CheckBox", "RadioButton"];
        var unreached = new List<string>();
        foreach (string file in Directory.EnumerateFiles(Path.Combine(Repo.Root, "src", "Gumption.Station"), "*.xaml"))
        {
            foreach (XElement e in XDocument.Load(file).Descendants())
            {
                bool off = kinds.Contains(e.Name.LocalName) && ((string?)e.Attribute("Focusable") == "False" || (string?)e.Attribute("IsTabStop") == "False");
                bool style = e.Name.LocalName == "Style" && kinds.Contains((string?)e.Attribute("TargetType"))
                    && e.Elements().Any(s => (string?)s.Attribute("Property") is "Focusable" or "IsTabStop" && (string?)s.Attribute("Value") == "False");
                if (off || style)
                {
                    unreached.Add($"{Path.GetFileName(file)}: {(string?)e.Attribute("Content") ?? (string?)e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")}");
                }
            }
        }

        Assert.Equal(
            ["App.xaml: DropDownToggle", "MainWindow.xaml: space", "MainWindow.xaml: {Binding}", "MainWindow.xaml: ⌫", .. "1234567890C⌫".Select(k => $"PinWindow.xaml: {k}")],
            unreached.Order(StringComparer.Ordinal).OrderBy(o => o.StartsWith("PinWindow", StringComparison.Ordinal) ? "1234567890C⌫".IndexOf(o[^1], StringComparison.Ordinal) : -1));
    }
}
