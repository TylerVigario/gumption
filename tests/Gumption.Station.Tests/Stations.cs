using Gumption.Configuration;
using Gumption.Sharing;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// One computer running Gumption, as the program sets it up: its own machine folder and
/// settings, a clock the test sets, and the station screen's view model over its session.
/// Nothing in it opens a window.
/// </summary>
internal sealed class TestStation
{
    private TestStation(string machine, LocalSettings settings, string? config)
    {
        Machine = Directory.CreateDirectory(machine).FullName;
        SettingsPath = Path.Combine(Machine, "settings.json");
        settings.Save(SettingsPath);
        Options = Microsoft.Extensions.Options.Options.Create(new LabelAppOptions { Settings = SettingsPath, Config = config });
        Session = new LabelSession(Options, NullLogger<LabelSession>.Instance, Clock);
        View = new MainViewModel(Session, NullLogger<MainViewModel>.Instance);
    }

    public string Machine { get; }

    public string SettingsPath { get; }

    public IOptions<LabelAppOptions> Options { get; }

    public TestClock Clock { get; } = new(DateTimeOffset.UtcNow);

    public LabelSession Session { get; }

    public MainViewModel View { get; }

    /// <summary>A computer that follows the shared site at <paramref name="read"/>, publishing to <paramref name="publish"/> if that is elsewhere.</summary>
    public static TestStation Following(string machine, RemoteSpec read, RemoteSpec? publish = null) =>
        new(machine, new LocalSettings { Shared = new SharedSiteSettings { Read = read, Publish = publish } }, null);

    /// <summary>A computer with a site of its own, named as <c>--config</c> names it, and settings of its own if given.</summary>
    public static TestStation Own(string machine, string config, LocalSettings? settings = null) => new(machine, settings ?? new LocalSettings(), config);

    /// <summary>
    /// A computer with the starter's site, copied to <paramref name="site"/>, set up as the
    /// guided setup leaves it with no printer: writing pictures of the labels, chosen as such (D15).
    /// </summary>
    public static TestStation Starter(string machine, string site) =>
        Own(machine, Path.Combine(Sites.CopyStarter(site), "gumption.jsonc"), new LocalSettings { Printer = new PrinterProfile { Output = PrinterOutput.Png } });

    /// <summary>The Design screen's view model on this computer, as the station opens it.</summary>
    public DesignerViewModel Design() => new(Options, NullLogger<DesignerViewModel>.Instance);
}

/// <summary>A shared site to follow: the starter, published by a desk to a folder.</summary>
internal sealed record PublishedSite(string Share, string Desk, PublishResult First)
{
    public static async Task<PublishedSite> Make(TempFolder temp)
    {
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string desk = Sites.CopyStarter(temp.File("desk"));
        PublishResult first = await Sites.Publish(share, desk, null, by: "the desk");
        Assert.True(first.Outcome == PublishOutcome.Published, first.Message);
        return new PublishedSite(share, desk, first);
    }

    /// <summary>A change made at the desk and published on top of <paramref name="basedOn"/>.</summary>
    public async Task<PublishResult> PublishChange(string by, string basedOn)
    {
        File.AppendAllText(Path.Combine(Desk, "sample", "products.csv"), "\n");
        PublishResult result = await Sites.Publish(Share, Desk, basedOn, by: by, at: DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.True(result.Outcome == PublishOutcome.Published, result.Message);
        return result;
    }
}
