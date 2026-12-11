using Velopack;

namespace Gumption.Station;

/// <summary>
/// Gumption's entry point. Velopack runs first: when its installer or its updater starts
/// Gumption to run a step of an install, update or uninstall, it does that step and exits
/// before any window opens. Otherwise Gumption starts as it always has.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        VelopackApp.Build().Run();

        // On trial: --update-from <folder or address> checks there for a newer version, and
        // downloads and applies it, then exits. What a station does in the end is undecided.
        int at = Array.FindIndex(args, a => a.Equals("--update-from", StringComparison.OrdinalIgnoreCase));
        if (at >= 0)
        {
            return at + 1 < args.Length ? ProgramUpdate.Apply(args[at + 1]) : 2;
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
