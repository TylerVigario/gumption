using System.Windows;
using System.Windows.Threading;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Gumption.Station;

/// <summary>
/// Composition root: the .NET Generic Host, so configuration, dependency injection and
/// logging work as in any current .NET application.
/// </summary>
public partial class App : Application
{
    private readonly IHost _host;

    public App()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(Environment.GetCommandLineArgs()[1..]);

        // --config <path> and --station <id> from the command line.
        builder.Services.Configure<LabelAppOptions>(builder.Configuration);

        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();

        builder.Services.AddSingleton<LabelSession>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainWindow>();

        _host = builder.Build();
        DispatcherUnhandledException += OnUnhandledException;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        await _host.StartAsync();

        MainWindow window = _host.Services.GetRequiredService<MainWindow>();
        _host.Services.GetRequiredService<MainViewModel>().Initialize();
        window.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        await _host.StopAsync(TimeSpan.FromSeconds(2));
        _host.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _host.Services.GetService<ILogger<App>>()?.LogError(e.Exception, "Unhandled exception");
        MessageBox.Show(
            $"Something went wrong and nothing was printed:\n\n{e.Exception.Message}",
            "Gumption",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
