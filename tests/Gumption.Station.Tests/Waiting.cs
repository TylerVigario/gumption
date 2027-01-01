using CommunityToolkit.Mvvm.Input;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// Loads waited for, for a test that has nothing to look at until one is over. The load runs
/// off the test's thread, so waiting for it here cannot keep it from ending.
/// </summary>
internal static class Waiting
{
    public static void Initialize(this MainViewModel view) => Wait(() => view.LoadAsync());

    public static void Load(this LabelSession session, bool refresh = true) => Wait(() => session.LoadAsync(refresh));

    public static void ExecuteAndWait(this IAsyncRelayCommand command) => Wait(() => command.ExecuteAsync(null));

    /// <summary>
    /// The label on screen, drawn and said. A test has no screen's thread for the drawing to come
    /// back to, so one that looks as soon as there is a problem to see may look before its note is there.
    /// </summary>
    public static async Task Settled(MainViewModel view)
    {
        for (Task? drawn = null; drawn != view.PreviewBeingDrawn;)
        {
            await (drawn = view.PreviewBeingDrawn).WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Waits, letting what else runs on this thread run, for something a read brings; fails when it has not come in a minute.</summary>
    public static async Task Until(Func<bool> there)
    {
        for (DateTime until = DateTime.UtcNow.AddMinutes(1); !there(); await Task.Delay(20))
        {
            Assert.True(DateTime.UtcNow < until, "waited a minute for it");
        }
    }

    private static void Wait(Func<Task> what) => Task.Run(what).GetAwaiter().GetResult();
}
