using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Gumption.Station;

/// <summary>
/// A screen opened over another without a taskbar button of its own (Stations, the guided
/// setup, About), minimized, takes the window it was opened over to the taskbar: the
/// nearest under it with a button there, such as the station screen or the Design screen.
/// Windows hides the screen with it, and shows it again when that window is restored.
/// </summary>
/// <remarks>
/// Minimized itself, a window with no taskbar button is left as a small title bar at the
/// bottom left of the desktop, while the screen under it waits for it. The command to
/// minimize is taken before the window changes state at all. Windows shows it again at its
/// normal size, so it is then put back as it was, maximized or not. A taskbar button for
/// each screen was not chosen: these screens are opened over another, which waits for
/// them, so a button of their own would bring back a screen without the one under it.
/// </remarks>
internal static class MinimizesWithOwner
{
    private const int SysCommand = 0x0112;
    private const int Minimize = 0xF020;

    public static void Apply(Window window) =>
        window.SourceInitialized += (_, _) =>
            HwndSource.FromHwnd(new WindowInteropHelper(window).Handle)?.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (msg == SysCommand && (wParam.ToInt64() & 0xFFF0) == Minimize && WithTaskbarButton(window) is { } under)
                {
                    WindowState kept = window.WindowState;
                    void Restored(object? sender, EventArgs e)
                    {
                        if (under.WindowState != WindowState.Minimized)
                        {
                            under.StateChanged -= Restored;
                            window.Dispatcher.BeginInvoke(() => window.WindowState = kept, DispatcherPriority.ApplicationIdle);
                        }
                    }

                    under.StateChanged += Restored;
                    under.WindowState = WindowState.Minimized;
                    handled = true;
                }

                return IntPtr.Zero;
            });

    /// <summary>The nearest window under <paramref name="window"/> with a taskbar button, or else the first it was opened over; null when it was opened over none.</summary>
    private static Window? WithTaskbarButton(Window window)
    {
        Window? under = window.Owner;
        while (under is { ShowInTaskbar: false, Owner: { } next })
        {
            under = next;
        }

        return under;
    }
}
