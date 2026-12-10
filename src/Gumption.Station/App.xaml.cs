using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Gumption.Configuration;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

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
        // --design is a switch, but the command-line configuration takes a value for every
        // key (and would take the next argument as it), so it is given one here.
        string[] args =
        [
            .. Environment.GetCommandLineArgs()[1..].Select(a =>
                a.Equals("--design", StringComparison.OrdinalIgnoreCase) || a.Equals("/design", StringComparison.OrdinalIgnoreCase)
                    ? "--design=true"
                    : a),
        ];
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

        // --config <path>, --station <id>, --settings <path> and --design from the command line.
        builder.Services.Configure<LabelAppOptions>(builder.Configuration);

        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<LabelSession>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainWindow>();

        // The Design screen: a fresh one each time it opens, so nothing unsaved lingers.
        builder.Services.AddTransient<DesignerViewModel>();
        builder.Services.AddTransient<DesignWindow>();
        builder.Services.AddSingleton<Func<DesignWindow>>(services => services.GetRequiredService<DesignWindow>);

        _host = builder.Build();
        DispatcherUnhandledException += OnUnhandledException;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A finger panning a list past its end would otherwise drag the whole window with it.
        EventManager.RegisterClassHandler(
            typeof(Window),
            UIElement.ManipulationBoundaryFeedbackEvent,
            new EventHandler<ManipulationBoundaryFeedbackEventArgs>((_, args) => args.Handled = true));

        await _host.StartAsync();

        LabelAppOptions options = _host.Services.GetRequiredService<IOptions<LabelAppOptions>>().Value;
        if (options.Design)
        {
            StartDesigning(options);
            return;
        }

        MainWindow window = _host.Services.GetRequiredService<MainWindow>();
        _host.Services.GetRequiredService<MainViewModel>().Initialize();
        window.Show();
    }

    /// <summary>The Design screen alone, as at a desk: <c>Gumption.exe --design</c>.</summary>
    private void StartDesigning(LabelAppOptions options)
    {
        // Made first, so it is the application's main window and closing it ends the
        // program -- not the PIN pad, which is asked for before it is shown.
        DesignWindow window = _host.Services.GetRequiredService<DesignWindow>();
        window.ViewModel.Start(null);

        // The same PIN as at the counter, so a station cannot be edited around it.
        if (window.ViewModel.Config is { } config &&
            !PinWindow.Allows(null, LocalSettings.Load(options.SettingsPath, out _), config, "Enter the settings PIN to change designs"))
        {
            Shutdown();
            return;
        }

        if (SystemParameters.WorkArea.Width < window.Width || SystemParameters.WorkArea.Height < window.Height)
        {
            window.WindowState = WindowState.Maximized;
        }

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
