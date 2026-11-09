using System.Windows;
using System.Windows.Threading;
using Gumption.Designer.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Gumption.Designer;

/// <summary>Composition root on the .NET Generic Host, as the station app.</summary>
public partial class App : Application
{
    private readonly IHost _host;

    public App()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(Environment.GetCommandLineArgs()[1..]);
        builder.Services.Configure<DesignerOptions>(builder.Configuration);
        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();
        builder.Services.AddSingleton<DesignerViewModel>();
        builder.Services.AddSingleton<MainWindow>();
        _host = builder.Build();
        DispatcherUnhandledException += OnUnhandledException;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        await _host.StartAsync();
        MainWindow window = _host.Services.GetRequiredService<MainWindow>();
        window.Show();
        _host.Services.GetRequiredService<DesignerViewModel>().Reload();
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
        MessageBox.Show($"Something went wrong:\n\n{e.Exception.Message}", "Gumption Designer", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
