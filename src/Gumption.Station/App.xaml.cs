using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Gumption.Configuration;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog;

namespace Gumption.Station;

/// <summary>
/// Composition root: the .NET Generic Host, so configuration, dependency injection and
/// logging work as in any current .NET application.
/// </summary>
public partial class App : Application
{
    private readonly IHost _host;
    private readonly ILogger<App> _logger;

    /// <summary>Why every account cannot change the machine folder, if it cannot (D7).</summary>
    private readonly string? _machineFolderProblem;

    /// <summary>Set to open Gumption again once this one has let go of its log, printer and scale (D45).</summary>
    private bool _openAgain;

    public App()
    {
        // --design is a switch, but the command-line configuration takes a value for every
        // key (and would take the next argument as it), so it is given one here.
        string[] args =
        [
            .. Environment.GetCommandLineArgs()[1..].Select(a =>
                LabelAppOptions.IsDesignSwitch(a) ? "--design=true" : a),
        ];
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

        // --config <path>, --station <id>, --settings <path> and --design from the command line.
        builder.Services.Configure<LabelAppOptions>(builder.Configuration);
        LabelAppOptions options = builder.Configuration.Get<LabelAppOptions>() ?? new LabelAppOptions();

        // Every account on the computer may change the machine folder (D7). First, so that
        // the log and anything else written into it inherits that.
        _machineFolderProblem = options.UsesMachineFolder ? MachineFolderAccess.LetEveryAccountChange(SiteFolder.DefaultRoot) : null;

        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();
        LogLevel least = builder.Configuration.GetValue(GumptionLog.LevelSetting, LogLevel.Information);
        builder.Logging.AddSerilog(GumptionLog.Create(options.LogFolder, least), dispose: true);

        // The host's console messages ("Press Ctrl+C to shut down") mean nothing in a window.
        builder.Services.Configure<ConsoleLifetimeOptions>(o => o.SuppressStatusMessages = true);

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<LabelSession>();
        builder.Services.AddSingleton<MainViewModel>();
        builder.Services.AddSingleton<MainWindow>();

        // Gumption's own updates (D11): Velopack's installation, and the Settings section that offers them.
        builder.Services.AddSingleton<IProgramInstall, VelopackInstall>();
        builder.Services.AddSingleton<UpdatesViewModel>();

        // The Design screen: a fresh one each time it opens, so nothing unsaved lingers.
        builder.Services.AddTransient<DesignerViewModel>();
        builder.Services.AddTransient<DesignWindow>();
        builder.Services.AddSingleton<Func<DesignWindow>>(services => services.GetRequiredService<DesignWindow>);

        // Stations (D14): from the menu, a fresh working copy each time, as the Design screen's.
        builder.Services.AddSingleton<Func<DesignerViewModel>>(services => services.GetRequiredService<DesignerViewModel>);

        // The guided setup (D15): a fresh one each time, with the Design screen's working copy of its own.
        builder.Services.AddTransient<SetupViewModel>();
        builder.Services.AddSingleton<Func<SetupViewModel>>(services => services.GetRequiredService<SetupViewModel>);

        _host = builder.Build();
        _logger = _host.Services.GetRequiredService<ILogger<App>>();

        // An error nothing else caught, on any thread, is logged before anything else happens.
        DispatcherUnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnCrash;
        TaskScheduler.UnobservedTaskException += OnUnobserved;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A finger panning a list past its end would otherwise drag the whole window with it.
        EventManager.RegisterClassHandler(
            typeof(Window),
            UIElement.ManipulationBoundaryFeedbackEvent,
            new EventHandler<ManipulationBoundaryFeedbackEventArgs>((_, args) => args.Handled = true));

        LabelAppOptions options = _host.Services.GetRequiredService<IOptions<LabelAppOptions>>().Value;
        ContrastColors? contrast = options.Contrast is { Length: > 0 } theme ? ContrastColors.FromThemeFile(theme) : null;
        if (options.Contrast is not null && contrast is null)
        {
            _logger.LogWarning("--contrast {Theme} is not a Windows theme file with its colors in it", options.Contrast);
        }

        Palette.Follow(this, contrast);
        TextSize.Follow(this, options.TextSize / 100.0);
        bool design = LocalSettings.Load(options.SettingsPath, out _).OpensDesign(options.Design);
        _logger.LogInformation(
            "{Build} starting on Windows {Windows}{Design}; settings {Settings}",
            BuildInfo.Description, Environment.OSVersion.Version, design ? ", the Design screen alone" : string.Empty, options.SettingsPath);
        if (_machineFolderProblem is not null)
        {
            _logger.LogWarning("The machine folder: {Problem}", _machineFolderProblem);
        }

        await _host.StartAsync();

        // The updater installs a new version once Gumption has closed, so installing one closes it.
        UpdatesViewModel updates = _host.Services.GetRequiredService<UpdatesViewModel>();
        updates.RestartRequested += (_, _) => Dispatcher.BeginInvoke(() => Shutdown());

        if (design)
        {
            if (await StartDesigningAsync(options, updates))
            {
                await updates.StartAsync();
            }

            return;
        }

        MainWindow window = _host.Services.GetRequiredService<MainWindow>();
        window.UseChanged += (_, _) => OpenAgain();

        // The window first: a station whose database or share does not answer takes most of a
        // minute to load from its copy, and says so meanwhile (D46).
        Task load = _host.Services.GetRequiredService<MainViewModel>().LoadAsync();
        window.Show();
        await load;
        _ = Dispatcher.BeginInvoke(window.OfferSetup);

        // Once the station has loaded its site, which says whether, where and how often to
        // look.
        await updates.StartAsync();
    }

    /// <summary>
    /// Closes, and opens on the screen for what this computer is now for (D45). A new start
    /// rather than one window for another: the station screen holds a printer, a scale and
    /// timers for as long as the program runs.
    /// </summary>
    private void OpenAgain()
    {
        _openAgain = true;
        Dispatcher.BeginInvoke(() => Shutdown());
    }

    /// <summary>
    /// The Design screen alone: on a computer for designing (D45), or <c>Gumption.exe
    /// --design</c> on any. False when the PIN was not given.
    /// </summary>
    private async Task<bool> StartDesigningAsync(LabelAppOptions options, UpdatesViewModel updates)
    {
        // Made first, so it is the application's main window and closing it ends the
        // program -- not the PIN pad, which is asked for before it is shown.
        DesignWindow window = _host.Services.GetRequiredService<DesignWindow>();
        window.StartAlone(
            _host.Services.GetRequiredService<LabelSession>(),
            _host.Services.GetRequiredService<Func<SetupViewModel>>(),
            updates);
        window.UseChanged += (_, _) => OpenAgain();

        // The first start on a shared site has no copy yet, so no PIN to ask for until one is here.
        DesignerViewModel designs = window.ViewModel;
        bool opened = designs.Config is not null;
        if (!opened)
        {
            await designs.FetchAtStartAsync();
        }

        // The same PIN as at the counter, so a station cannot be edited around it.
        if (window.ViewModel.Config is { } config &&
            !PinWindow.Allows(null, LocalSettings.Load(options.SettingsPath, out _), config, "Enter the settings PIN to change designs"))
        {
            Shutdown();
            return false;
        }

        if (SystemParameters.WorkArea.Width < window.Width || SystemParameters.WorkArea.Height < window.Height)
        {
            window.WindowState = WindowState.Maximized;
        }

        window.Show();
        if (opened)
        {
            await designs.FetchAtStartAsync();
        }

        return true;
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        _logger.LogInformation("{Build} stopping", BuildInfo.Description);
        await _host.StopAsync(TimeSpan.FromSeconds(2));
        _host.Dispose();
        base.OnExit(e);
        if (_openAgain && Environment.ProcessPath is { } program)
        {
            using var again = System.Diagnostics.Process.Start(program, LabelAppOptions.WithoutDesign(Environment.GetCommandLineArgs()[1..]));
        }
    }

    /// <summary>An error on another thread that nothing caught: the process ends after this, so it is logged first.</summary>
    private void OnCrash(object sender, UnhandledExceptionEventArgs e) =>
        _logger.LogCritical(e.ExceptionObject as Exception, "Gumption is stopping on an error nothing caught");

    /// <summary>A task that failed with nothing waiting for it: logged, and the process carries on.</summary>
    private void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger.LogError(e.Exception, "A background task failed and nothing was waiting for it");
        e.SetObserved();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger.LogError(e.Exception, "Unhandled exception");
        MessageBox.Show(
            $"Something went wrong and nothing was printed:\n\n{e.Exception.Message}",
            "Gumption",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
