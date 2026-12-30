using Gumption.Configuration;
using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// Save, on a design no station could load (D69). On a computer's own setup the station reads
/// what Save writes, and one such design once stopped every label. On a shared site it is
/// kept in the working copy, and not published.
/// </summary>
public sealed class SaveNotLoadableTests
{
    private const string NoSize = "Element \"name\": no type size: give a fixed size, or the smallest it may be fitted at.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DesignerViewModel Own(TempFolder temp, Action<string>? before = null)
    {
        string site = Sites.CopyStarter(temp.File("site"));
        before?.Invoke(site);
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        Open(design, "product-4x6");
        return design;
    }

    private static void Open(DesignerViewModel design, string id) => design.SelectedTemplate = design.Templates.Single(t => t.Id == id);

    private static ZoneViewModel Zone(DesignerViewModel design, string id) => design.Zones.Single(z => z.Zone.Id == id);

    private static string Design(TempFolder temp, string id) => Path.Combine(temp.File("site"), "designs", "templates", $"{id}.json");

    private static bool StationLoads(TempFolder temp) => ConfigLoader.Load(Path.Combine(temp.File("site"), "gumption.jsonc")).Ok;

    [Fact]
    public async Task ItIsRefusedNamedAndBroughtUp()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Own(temp);
        string was = File.ReadAllText(Design(temp, "product-4x6"));
        string size = Zone(design, "name").MinSizeText;
        Zone(design, "name").MinSizeText = string.Empty;
        Open(design, "shelf-2x1");

        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal($"Not saved: no station could load the design \"Product label 4 x 6\". {NoSize}", design.Status);
        Assert.Equal(("product-4x6", "name"), (design.SelectedTemplate!.Id, design.SelectedZone!.Zone.Id));
        Assert.True(design.IsDirty);
        Assert.Equal(was, File.ReadAllText(Design(temp, "product-4x6")));
        Assert.True(StationLoads(temp));

        design.SelectedZone.MinSizeText = size;
        design.SelectedZone.XText = "0.3in";
        await design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Saved 1 file", design.Status, StringComparison.Ordinal);
        Assert.True(StationLoads(temp));
    }

    /// <summary>What is wrong with a design itself has no element to bring up.</summary>
    [Fact]
    public async Task AnErrorOfTheDesignItselfIsRefused()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Own(temp);
        design.SelectedTemplate!.WeightFormats["ZZ"] = "{netQuantity:nonsense}";
        Zone(design, "name").XText = "0.3in";

        await design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Not saved: no station could load the design \"Product label 4 x 6\": {netQuantity:nonsense}", design.Status, StringComparison.Ordinal);
        Assert.Null(design.SelectedZone);
        Assert.True(StationLoads(temp));
    }

    /// <summary>A stock made smaller stops the designs on it, though none of them was changed.</summary>
    [Fact]
    public async Task AStockItsDesignsNoLongerFitIsRefused()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Own(temp);
        design.StockWidth = "2in";

        await design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Not saved: no station could load the design ", design.Status, StringComparison.Ordinal);
        Assert.Contains("extends past the 2in x 6in stock", design.Status, StringComparison.Ordinal);
        Assert.NotNull(design.SelectedZone);
        Assert.True(StationLoads(temp));
    }

    [Fact]
    public async Task AStockWithNoWidthIsRefused()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Own(temp);
        design.StockWidth = "0in";

        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal($"Not saved: no station could load the stock \"{design.SelectedStock!.Name}\": width and height must both be positive.", design.Status);
        Assert.True(StationLoads(temp));
    }

    /// <summary>One broken before, as by hand, does not stop another being saved, but the station is still stopped by it.</summary>
    [Fact]
    public async Task OneBrokenBeforeIsSaidAndStopsNoOther()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Own(temp, site =>
        {
            string file = Path.Combine(site, "designs", "templates", "shelf-2x1.json");
            Sites.Edit(file, "\"id\": \"name\",", "\"id\": \"name\", \"rotate\": 45,");
        });
        Assert.False(StationLoads(temp));
        Zone(design, "name").XText = "0.3in";

        await design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Saved 1 file", design.Status, StringComparison.Ordinal);
        Assert.EndsWith(
            ". This computer's station still cannot load the setup: no station could load the design \"Shelf tag 2 x 1\". Element \"name\": 45 is not supported; use 0, 90 or 270.",
            design.Status,
            StringComparison.Ordinal);
        Assert.Contains("0.3in", File.ReadAllText(Design(temp, "product-4x6")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnASharedSiteItIsKeptAndNotPublished()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(site.Share));
        Assert.Equal(FollowOutcome.Installed, (await new SiteFollower(station.Machine, Sites.Folder(site.Share)).RefreshAsync(Ct)).Outcome);
        DesignerViewModel design = station.Design();
        design.Start(null);
        Open(design, "product-4x6");
        string pointer = File.ReadAllText(Path.Combine(site.Share, SitePointer.FileName));
        string size = Zone(design, "name").MinSizeText;
        Zone(design, "name").MinSizeText = string.Empty;
        Zone(design, "name").XText = "0.3in";
        string refused = $"Not published, but kept on this computer: no station could load the design \"Product label 4 x 6\". {NoSize} Stations print what was published last.";

        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal(refused, design.Status);
        Assert.False(design.IsDirty);
        Assert.Contains("0.3in", File.ReadAllText(Path.Combine(station.Machine, "shared", "work", "designs", "templates", "product-4x6.json")), StringComparison.Ordinal);

        // Pressed again with nothing more changed, it says so again.
        Open(design, "shelf-2x1");
        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal(refused, design.Status);
        Assert.Equal("name", design.SelectedZone!.Zone.Id);
        Assert.Equal(pointer, File.ReadAllText(Path.Combine(site.Share, SitePointer.FileName)));

        design.SelectedZone.MinSizeText = size;
        await design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Published", design.Status, StringComparison.Ordinal);
        Assert.NotEqual(pointer, File.ReadAllText(Path.Combine(site.Share, SitePointer.FileName)));
    }
}
