using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace Gumption.Station.Tests;

/// <summary>
/// Runs a test on one thread of its own, what follows each await included, as a window runs
/// its view model. WPF ties a list's view to the thread that first showed it, and refuses a
/// change to the list from another; the test runner continues after an await on any thread,
/// so a test that awaits a read and then changes such a list fails now and then without this.
/// </summary>
internal static class OneThread
{
    public static void Run(Func<Task> test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.BeginInvoke(async () =>
            {
                try
                {
                    await test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                }
            });
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
