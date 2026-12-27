using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>What a screen reader is told, and when (D55).</summary>
public sealed class AnnounceTests
{
    /// <summary>Runs a test on a message on a screen, giving it what was said since it last asked.</summary>
    private static void OnScreen(Func<TextBlock, Func<Task<string[]>>, Task> test) => OneThread.Run(async () =>
    {
        using var source = new HwndSource(new HwndSourceParameters("said") { Width = 100, Height = 100 });
        var message = new TextBlock();
        source.RootVisual = new Grid { Children = { message } };
        var said = new List<string>();
        void Saying(FrameworkElement element)
        {
            if (ReferenceEquals(element, message)) // Tests of other screens may be running.
            {
                said.Add(message.Text);
            }
        }

        async Task<string[]> Said()
        {
            await message.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            string[] all = [.. said];
            said.Clear();
            return all;
        }

        Announce.Saying += Saying;
        try
        {
            await test(message, Said);
        }
        finally
        {
            Announce.Saying -= Saying;
        }
    });

    [Fact]
    public void AMessageIsSaidWhenItChangesAndNotWhenItGoes() => OnScreen(async (message, said) =>
    {
        Announce.SetChanges(message, AutomationLiveSetting.Polite);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(message));
        Assert.Empty(await said());

        message.Text = "Printing 3 x Trail Mix...";
        Assert.Equal(["Printing 3 x Trail Mix..."], await said());

        message.Text = string.Empty;
        Assert.Empty(await said());

        // Together, only what it ends as.
        message.Text = "Reading";
        message.Text = "Read";
        Assert.Equal(["Read"], await said());
    });

    /// <summary>A screen reader drops what it is saying when the keyboard moves, as it does to Print when a print ends.</summary>
    [Fact]
    public void AMessageIsSaidAfterTheKeyboardHasLanded() => OnScreen(async (message, said) =>
    {
        Announce.SetChanges(message, AutomationLiveSetting.Polite);
        message.Text = "Sent to the printer";
        var order = new List<string>();
        Announce.Saying += Saying;
        _ = message.Dispatcher.BeginInvoke(() => order.Add("keyboard"), DispatcherPriority.Input);
        Assert.Equal(["Sent to the printer"], await said());
        Announce.Saying -= Saying;
        Assert.Equal(["keyboard", "said"], order);

        void Saying(FrameworkElement element)
        {
            if (ReferenceEquals(element, message))
            {
                order.Add("said");
            }
        }
    });

    [Fact]
    public void AFailedPrintInterruptsAndTheRestWait() => OnScreen(async (message, said) =>
    {
        Announce.SetChanges(message, AutomationLiveSetting.Polite);
        Announce.SetUrgentWhen(message, "NOT PRINTED");
        message.Text = "NOT PRINTED: the printer is off";
        Assert.Single(await said());
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(message));

        message.Text = "Trail Mix: 3 sent";
        Assert.Single(await said());
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(message));
    });

    [Fact]
    public void AnAgeThatGoesUpIsNotSaidAgain() => OnScreen(async (message, said) =>
    {
        Announce.SetExceptNumbers(message, true);
        Announce.SetChanges(message, AutomationLiveSetting.Polite);
        message.Text = "Printing from this computer's copy, confirmed current 10 min ago";
        Assert.Single(await said());
        message.Text = "Printing from this computer's copy, confirmed current 20 min ago";
        Assert.Empty(await said());
        message.Text = "Designs published 27 Dec 10:15 by the desk";
        Assert.Single(await said());
    });

    [Fact]
    public void AValueIsSaidOnceItChanges() => OnScreen(async (message, said) =>
    {
        Announce.SetExceptFirst(message, true);
        Announce.SetChanges(message, AutomationLiveSetting.Polite);
        message.Text = "9100";
        Assert.Empty(await said());
        message.Text = "9101";
        Assert.Equal(["9101"], await said());
    });

    [Fact]
    public void AMessageOffTheScreenIsNotSaid() => OnScreen(async (message, said) =>
    {
        Announce.SetChanges(message, AutomationLiveSetting.Polite);
        message.Visibility = Visibility.Collapsed;
        message.Text = "Reading the setup";
        Assert.Empty(await said());

        // Shown again, one whose words never change is said each time, if asked for.
        message.Visibility = Visibility.Visible;
        Assert.Empty(await said());
        Announce.SetWhenShown(message, true);
        message.Visibility = Visibility.Collapsed;
        message.Visibility = Visibility.Visible;
        Assert.Equal(["Reading the setup"], await said());
    });

    /// <summary>The label is a picture, and this is what it says to someone who cannot see it.</summary>
    [Fact]
    public async Task ThePreviewSaysTheWordsOnTheLabel()
    {
        using var temp = new TempFolder();
        MainViewModel view = TestStation.Starter(temp.File("station"), temp.File("site")).View;
        view.Initialize();
        Assert.False(view.HasLoadErrors, string.Join(Environment.NewLine, view.LoadErrors));
        view.SelectedProduct = view.VisibleProducts[0];
        for (int i = 0; i < 200 && view.PreviewText.Length == 0; i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.StartsWith("Label preview: ", view.PreviewText, StringComparison.Ordinal);
        Assert.Contains(view.SelectedProduct.Name, view.PreviewText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(view.Problems.Count > 0, view.ProblemsText.StartsWith("Will not print: ", StringComparison.Ordinal));
        view.SelectedProduct = null;
        Assert.Empty(view.PreviewText);
        Assert.Empty(view.ProblemsText);
    }
}
