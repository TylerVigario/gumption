using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Xml.Linq;
using Gumption.Configuration;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>A page that comes up has the keyboard at its start (D60).</summary>
public sealed class PageStartTests
{
    [Fact]
    public void TheKeyboardGoesToTheHeadingOfThePageThatComesUp() => OneThread.Run(async () =>
    {
        static StackPanel Page(string name, out TextBlock heading)
        {
            heading = new TextBlock { Text = name };
            PageStart.SetTakesKeyboard(heading, true);
            return new StackPanel { Children = { heading, new TextBox() }, Visibility = Visibility.Collapsed };
        }

        StackPanel first = Page("Step 1", out TextBlock one);
        StackPanel second = Page("Step 2", out TextBlock two);
        var next = new Button { Content = "Next" };
        var window = new StackPanel { Children = { first, second, next } };
        FocusManager.SetIsFocusScope(window, true);
        using var source = new HwndSource(new HwndSourceParameters("pages") { Width = 300, Height = 200 }) { RootVisual = window };
        async Task Settled() => await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

        first.Visibility = Visibility.Visible;
        await Settled();
        Assert.Same(one, FocusManager.GetFocusedElement(window));
        Assert.False(KeyboardNavigation.GetIsTabStop(one)); // The Tab key goes past it, to what the page asks.

        // Next is off while the step is saved, which takes the keyboard from it.
        FocusManager.SetFocusedElement(window, null);
        first.Visibility = Visibility.Collapsed;
        second.Visibility = Visibility.Visible;
        await Settled();
        Assert.Same(two, FocusManager.GetFocusedElement(window));
    });

    /// <summary>Every step of the setup has a page, and each page one heading that says which step it is and takes the keyboard.</summary>
    [Fact]
    public void EveryPageOfTheSetupStartsAtItsHeading()
    {
        XElement setup = XDocument.Load(Path.Combine(Repo.Root, "src", "Gumption.Station", "SetupWindow.xaml")).Root!;
        XElement style = setup.Descendants().Single(e => e.Name.LocalName == "Style" && e.Attributes().Any(a => a.Value == "StepHeading"));
        Assert.Contains(style.Elements(), s => (string?)s.Attribute("Property") == "local:PageStart.TakesKeyboard" && (string?)s.Attribute("Value") == "True");
        Assert.All(Enum.GetValues<SetupStep>(), step =>
        {
            XElement page = Assert.Single(setup.Descendants(), e => (string?)e.Attribute("Visibility") is { } v && v.EndsWith($"ConverterParameter={step}}}", StringComparison.Ordinal) && e.Name.LocalName == "ScrollViewer");
            Assert.Single(page.Descendants(), e => (string?)e.Attribute("Style") == "{StaticResource StepHeading}");
        });
    }
}
