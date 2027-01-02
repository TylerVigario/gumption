using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>Labels are drawn on threads that are kept, since each one WPF draws on costs every program in the session.</summary>
public sealed class RenderThreadTests
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClipboardFormatName(uint atom, StringBuilder name, int length);

    /// <summary>
    /// The window classes WPF has registered on threads called <paramref name="thread"/>, in this
    /// program or another copy of it. Each is named for its program and its thread.
    /// </summary>
    private static int Registered(string thread = "Gumption render")
    {
        int found = 0;
        var name = new StringBuilder(256);
        for (uint atom = 0xC000; atom <= 0xFFFF; atom++)
        {
            if (GetClipboardFormatName(atom, name, name.Capacity) > 0 && name.ToString().Contains($"[{AppDomain.CurrentDomain.FriendlyName};{thread};", StringComparison.Ordinal))
            {
                found++;
            }
        }

        return found;
    }

    /// <summary>Other tests draw meanwhile, on a few threads of their own; a thread for each of these would leave 200.</summary>
    [Fact]
    public void ManyLabelsLeaveNoMoreBehindThanAFew()
    {
        Assert.Equal(ApartmentState.MTA, Thread.CurrentThread.GetApartmentState());
        Sta.Run(Draw);
        int before = Registered();
        Assert.True(before > 0, "the classes are not named as this looks for them");
        for (int i = 0; i < 100; i++)
        {
            Sta.Run(Draw);
        }

        Assert.InRange(Registered() - before, int.MinValue, 99);
    }

    /// <summary>Nor does saving a label as a picture leave any on the thread that asked.</summary>
    [Fact]
    public void SavingAPictureLeavesNoneOnTheThreadThatAsked()
    {
        string asking = $"asks {Environment.ProcessId}"; // Another run of these tests has names here too.
        using var temp = new TempFolder();
        Assert.Equal(1, On(() => _ = new DrawingVisual()));
        Assert.Equal(1, On(() => new MonoBitmap(8, 8).SavePng(temp.File("label.png"), 300)));
        Assert.True(File.Exists(temp.File("label.png")));

        int On(Action work)
        {
            var thread = new Thread(() => work()) { Name = asking };
            thread.Start();
            thread.Join();
            return Registered(asking);
        }
    }

    private static int Draw()
    {
        Assert.Equal(ApartmentState.STA, Thread.CurrentThread.GetApartmentState());
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black, null, new System.Windows.Rect(0, 0, 4, 4));
        }

        var target = new RenderTargetBitmap(8, 8, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return target.PixelWidth;
    }

    [Fact]
    public async Task ThoseDrawnAtOnceDoNotWaitForEachOther()
    {
        Sta.Run(Draw); // One is kept by now, which all four must not be given.
        using var together = new Barrier(4);
        bool[] met = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Factory.StartNew(
            () => Sta.Run(() => together.SignalAndWait(TimeSpan.FromSeconds(10))),
            TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default)));
        Assert.All(met, Assert.True);
    }

    /// <summary>What goes wrong in one is told as it was thrown, and the thread draws the next.</summary>
    [Fact]
    public void AFailureIsItsOwnAndTheNextIsDrawn()
    {
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal("no such face", Assert.Throws<InvalidOperationException>(() => Sta.Run<int>(() => throw new InvalidOperationException("no such face"))).Message);
            Assert.Equal(8, Sta.Run(Draw));
        }
    }

    /// <summary>Drawing that asks for a drawing thread is already on one.</summary>
    [Fact]
    public void OneInsideAnotherIsOnTheSameThread() =>
        Assert.True(Sta.Run(() => Environment.CurrentManagedThreadId == Sta.Run(() => Environment.CurrentManagedThreadId)));
}
