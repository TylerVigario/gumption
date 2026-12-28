using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>A message with the mark of how much it matters (D63).</summary>
public sealed class NoticeTests
{
    private static (ContentControl Mark, TextBlock Words) Parts(Notice notice)
    {
        UIElementCollection parts = Assert.IsType<DockPanel>(notice.Child).Children;
        return (Assert.IsType<ContentControl>(parts[0]), Assert.IsType<TextBlock>(parts[1]));
    }

    [Fact]
    public void WithNothingToSayItTakesNoRoom() => OneThread.Run(() =>
    {
        var notice = new Notice();
        Assert.Equal(Visibility.Collapsed, notice.Visibility);
        notice.Text = "Not saved: the disk is full.";
        Assert.Equal((Visibility.Visible, "Not saved: the disk is full."), (notice.Visibility, Parts(notice).Words.Text));
        notice.Text = string.Empty;
        Assert.Equal(Visibility.Collapsed, notice.Visibility);
        return Task.CompletedTask;
    });

    /// <summary>The marks are the product list's, so one shape means one thing on every screen.</summary>
    [Theory]
    [InlineData(NoticeKind.Problem, PreflightStatus.Blocked)]
    [InlineData(NoticeKind.Caution, PreflightStatus.Review)]
    [InlineData(NoticeKind.Good, PreflightStatus.Ok)]
    [InlineData(NoticeKind.Waiting, null)]
    public void ItHasTheProductListsMark(NoticeKind kind, PreflightStatus? mark) => OneThread.Run(() =>
    {
        ContentControl shown = Parts(new Notice { Text = "x", Kind = kind }).Mark;
        Assert.Equal((Visibility.Visible, (object?)mark), (shown.Visibility, shown.Content));
        return Task.CompletedTask;
    });

    [Fact]
    public void OneThatOnlyTellsHasNoMark() => OneThread.Run(() =>
    {
        Assert.Equal(Visibility.Collapsed, Parts(new Notice { Text = "x", Kind = NoticeKind.None }).Mark.Visibility);
        return Task.CompletedTask;
    });

    /// <summary>A text WPF takes for part of a control's template is left out of what a screen reader is shown.</summary>
    [Fact]
    public void AScreenReaderIsShownItsWords() => OneThread.Run(() =>
    {
        using var source = new HwndSource(new HwndSourceParameters("notice") { Width = 100, Height = 100 });
        var notice = new Notice { Text = "x" };
        source.RootVisual = notice;
        TextBlock words = Parts(notice).Words;
        Assert.True(new TextBlockAutomationPeer(words).IsControlElement());
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(words));
        notice.Said = AutomationLiveSetting.Assertive;
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(words));
        notice.Said = AutomationLiveSetting.Off;
        Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(words));
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("NOT PRINTED: the printer is off", true)]
    [InlineData("NOTHING PRINTED: 1 product cannot print", true)]
    [InlineData("Not saved: the disk is full", true)]
    [InlineData("Could not load the setup", true)]
    [InlineData("Nothing to save: no changes since the last save.", false)]
    [InlineData("Nothing is ticked", false)]
    [InlineData("Saved", false)]
    [InlineData("Notes kept", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ALineOfWhatWasDoneIsMarkedWhenItWasNot(string? outcome, bool failed) => Assert.Equal(failed, OutcomeMark.Failed(outcome));
}
