using Velopack;

namespace Gumption.Station;

/// <summary>
/// Gumption's entry point. Velopack runs first (D11): when its installer or its updater
/// starts Gumption to run a step of an install, update or uninstall, it does that step and
/// exits before any window opens. Otherwise Gumption starts as it always has.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main()
    {
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
