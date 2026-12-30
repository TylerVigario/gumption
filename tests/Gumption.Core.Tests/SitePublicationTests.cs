using Gumption.Configuration;
using Gumption.Sharing;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A publish sends what it pertains to and nothing else (D73): the designs from the Design
/// screen, the stations from Stations, on top of whatever was published last.
/// </summary>
public sealed class SitePublicationTests
{
    private const string Shelf = "designs/templates/shelf-2x1.json";
    private const string Product = "designs/templates/product-4x6.json";
    private const string Nutrition = "designs/templates/nutrition-4x6.json";
    private const string Station = "stations/station.json";
    private const string List = "sample/products.csv";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A share with the starter published to it by someone at another desk, and a computer following it.</summary>
    private sealed class Shared : IDisposable
    {
        private readonly TempFolder _temp = Fixture.Temp();
        private int _minutes;

        public Shared()
        {
            Share = Directory.CreateDirectory(_temp.File("share")).FullName;
            Theirs = Sites.CopyStarter(_temp.File("theirs"));
            Follower = new SiteFollower(_temp.File("computer"), Sites.Folder(Share));
            Work = new SiteWork(Follower.SharedFolder);
        }

        public string Share { get; }

        /// <summary>The setup of someone else, who publishes it whole.</summary>
        public string Theirs { get; }

        public SiteFollower Follower { get; }

        public SiteWork Work { get; }

        public SitePointer Last { get; private set; } = null!;

        public static async Task<(Shared Site, WorkStatus Status)> Make()
        {
            var site = new Shared();
            await site.TheyPublish();
            return (site, await site.Open());
        }

        /// <summary>Someone else publishes their setup, with <paramref name="edit"/> made to it.</summary>
        public async Task TheyPublish(Action<string>? edit = null)
        {
            edit?.Invoke(Theirs);
            PublishResult result = await Sites.Publish(Share, Theirs, Last?.Snapshot, by: "someone else", at: DateTimeOffset.UtcNow.AddMinutes(++_minutes));
            Assert.True(result.Outcome == PublishOutcome.Published, result.Message);
            Last = result.Pointer!;
        }

        /// <summary>Fetch what is published and open the working copy, as a screen does.</summary>
        public async Task<WorkStatus> Open()
        {
            FollowResult followed = await Follower.RefreshAsync(Ct);
            Assert.True(followed.Outcome is FollowOutcome.Installed or FollowOutcome.Current, followed.Problem);
            return Work.Prepare(Follower.State.Installed!, Follower.InstalledFolder!);
        }

        public SitePublication Publication(WorkStatus status, SiteScope scope) =>
            new(SiteRemotes.Open(Sites.Folder(Share), null), Follower, Work, status, scope);

        /// <summary>Publish with nothing to ask, and install it here.</summary>
        public async Task<(PublishPlan Plan, WorkStatus Status)> Publish(WorkStatus status, SiteScope scope)
        {
            using SitePublication publication = Publication(status, scope);
            PublishPlan plan = await publication.PlanAsync(Ct);
            Assert.Null(plan.Unusable);
            Assert.Empty(plan.Asks);
            Assert.Null(plan.Needs);
            return (plan, await Send(publication));
        }

        public async Task<WorkStatus> Send(SitePublication publication)
        {
            PublishResult result = await publication.SendAsync("this computer", "it", DateTimeOffset.UtcNow.AddMinutes(++_minutes), Ct);
            Assert.True(result.Outcome == PublishOutcome.Published, result.Message);
            Assert.Equal(Last.Snapshot, result.Pointer!.BasedOn); // What Earlier versions follows back (D44).
            Last = result.Pointer;
            Assert.Equal(FollowOutcome.Installed, Follower.Install(result.Pointer, result.Zip!).Outcome);
            return publication.Record(result.Pointer);
        }

        public string Here(string path) => File.ReadAllText(Path.Combine(Work.Folder, path));

        /// <summary>A file as every station gets it.</summary>
        public string Published(string path) => File.ReadAllText(Path.Combine(Follower.InstalledFolder!, path));

        public bool IsPublished(string path) => File.Exists(Path.Combine(Follower.InstalledFolder!, path));

        public void Dispose() => _temp.Dispose();
    }

    private static string[] Paths(IEnumerable<SiteChange> changes) => [.. changes.Select(c => c.Path)];

    private static void Name(string folder, string path, string from, string to) => Sites.Edit(Path.Combine(folder, path), $"\"name\": \"{from}", $"\"name\": \"{to}");

    private static void Add(string folder, string path, string text)
    {
        string file = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    /// <summary>A design added to a setup, a copy of the shelf tag under another id.</summary>
    private static void AddDesign(string folder, string id) =>
        Add(folder, $"designs/templates/{id}.json", File.ReadAllText(Path.Combine(folder, Shelf)).Replace("\"id\": \"shelf-2x1\"", $"\"id\": \"{id}\"", StringComparison.Ordinal));

    [Fact]
    public async Task ADesignIsPublishedWithoutTheStationsChanges()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        string station = site.Published(Station), list = site.Published(List);
        Name(site.Work.Folder, Shelf, "Shelf", "My shelf");
        Name(site.Work.Folder, Station, "Label", "My label");
        File.AppendAllText(Path.Combine(site.Work.Folder, List), "\n");

        (PublishPlan plan, status) = await site.Publish(status, SiteScope.Designs);
        Assert.Equal([Shelf], Paths(plan.Sends));
        Assert.Equal([List, Station], Paths(plan.Waits));
        Assert.Contains("\"My shelf", site.Published(Shelf), StringComparison.Ordinal);
        Assert.Equal(station, site.Published(Station));
        Assert.Equal(list, site.Published(List));

        // They are still here, and still known not to be published, after the screen is opened again.
        Assert.Equal([List, Station], Paths(status.Changes));
        Assert.False(status.Behind);
        Assert.Equal(site.Last.Snapshot, status.BasedOn);
        status = await site.Open();
        Assert.Equal([List, Station], Paths(status.Changes));
        Assert.Contains("\"My label", site.Here(Station), StringComparison.Ordinal);

        (plan, status) = await site.Publish(status, SiteScope.Stations);
        Assert.Equal([List, Station], Paths(plan.Sends));
        Assert.Empty(plan.Waits);
        Assert.Contains("\"My label", site.Published(Station), StringComparison.Ordinal);
        Assert.False(status.HasChanges);
        Assert.False((await site.Open()).HasChanges);
    }

    [Fact]
    public async Task WhatOthersPublishedMeanwhileStaysPublished()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        Name(site.Work.Folder, Shelf, "Shelf", "My shelf");
        await site.TheyPublish(folder =>
        {
            Name(folder, Product, "Product", "Their product");
            File.AppendAllText(Path.Combine(folder, List), "\n");
            File.Delete(Path.Combine(folder, Nutrition));
        });

        // This computer has not looked since, so theirs is fetched to be added to.
        (PublishPlan plan, status) = await site.Publish(status, SiteScope.Designs);
        Assert.Equal([Shelf], Paths(plan.Sends));
        Assert.Contains("\"My shelf", site.Published(Shelf), StringComparison.Ordinal);
        Assert.Contains("\"Their product", site.Published(Product), StringComparison.Ordinal);
        Assert.Equal(File.ReadAllText(Path.Combine(site.Theirs, List)), site.Published(List));
        Assert.False(site.IsPublished(Nutrition));

        // The screen has not opened theirs, and says so; opening it again brings them in.
        Assert.True(status.Behind);
        Assert.DoesNotContain("\"Their product", site.Here(Product), StringComparison.Ordinal);
        status = await site.Open();
        Assert.False(status.HasChanges);
        Assert.Contains("\"Their product", site.Here(Product), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(site.Work.Folder, Nutrition)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyWhatBothChangedIsAskedAbout(bool mine)
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        Name(site.Work.Folder, Shelf, "Shelf", "My shelf");
        Name(site.Work.Folder, Nutrition, "Nutrition", "My nutrition");
        await site.TheyPublish(folder =>
        {
            Name(folder, Shelf, "Shelf", "Their shelf");
            Name(folder, Product, "Product", "Their product");
        });

        using SitePublication publication = site.Publication(status, SiteScope.Designs);
        PublishPlan plan = await publication.PlanAsync(Ct);
        SiteChange both = Assert.Single(plan.Asks);
        Assert.Equal(new SiteChange(Shelf, SiteChangeKind.Changed, Both: true), both);
        await Assert.ThrowsAsync<InvalidOperationException>(() => publication.SendAsync("me", "it", DateTimeOffset.UtcNow, Ct));

        publication.Answer(both, mine);
        plan = await publication.PlanAsync(Ct);
        Assert.Empty(plan.Asks);
        Assert.Equal(mine ? [Nutrition, Shelf] : [Nutrition], Paths(plan.Sends));
        status = await site.Send(publication);
        Assert.Contains(mine ? "\"My shelf" : "\"Their shelf", site.Published(Shelf), StringComparison.Ordinal);
        Assert.Contains("\"My nutrition", site.Published(Nutrition), StringComparison.Ordinal);
        Assert.Contains("\"Their product", site.Published(Product), StringComparison.Ordinal);

        Assert.True(status.Behind);
        status = await site.Open();
        Assert.False(status.HasChanges);
        Assert.Equal(site.Published(Shelf), site.Here(Shelf));
    }

    [Fact]
    public async Task TheirsIsOpenedWhenItIsKeptAndNothingElseIsPublished()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        Name(site.Work.Folder, Shelf, "Shelf", "My shelf");
        Name(site.Work.Folder, Station, "Label", "My label");
        await site.TheyPublish(folder => Name(folder, Shelf, "Shelf", "Their shelf"));

        // The screen was opened again meanwhile, so the rest of theirs is here already.
        status = await site.Open();
        Assert.Equal([new SiteChange(Shelf, SiteChangeKind.Changed, Both: true), new SiteChange(Station, SiteChangeKind.Changed, Both: false)], status.Changes);
        Assert.Contains("\"My shelf", site.Here(Shelf), StringComparison.Ordinal);
        Assert.Equal(status.Changes, site.Work.Look(status).Changes);

        using SitePublication publication = site.Publication(status, SiteScope.Designs);
        publication.Answer(Assert.Single((await publication.PlanAsync(Ct)).Asks), mine: false);
        PublishPlan plan = await publication.PlanAsync(Ct);
        Assert.Empty(plan.Sends);
        Assert.Equal(FollowOutcome.Current, publication.InstallTheirs().Outcome);
        status = publication.Record(plan.Theirs!);
        Assert.True(status.Behind);
        Assert.Equal([Station], Paths(status.Changes));

        status = await site.Open();
        Assert.Contains("\"Their shelf", site.Here(Shelf), StringComparison.Ordinal);
        Assert.Contains("\"My label", site.Here(Station), StringComparison.Ordinal);
        Assert.Equal([Station], Paths(status.Changes));
    }

    [Fact]
    public async Task WhatWaitsIsNotAskedAboutUntilItIsPublished()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        Name(site.Work.Folder, Shelf, "Shelf", "My shelf");
        Name(site.Work.Folder, Station, "Label", "My label");
        await site.TheyPublish(folder => Name(folder, Station, "Label", "Their label"));

        (_, status) = await site.Publish(status, SiteScope.Designs);
        Assert.Contains("\"Their label", site.Published(Station), StringComparison.Ordinal);
        status = await site.Open();
        Assert.Contains("\"My label", site.Here(Station), StringComparison.Ordinal);

        using SitePublication publication = site.Publication(status, SiteScope.Stations);
        Assert.Equal([Station], Paths((await publication.PlanAsync(Ct)).Asks));
    }

    [Fact]
    public async Task ADesignDeletedHereAndChangedThereIsAskedAbout()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        File.Delete(Path.Combine(site.Work.Folder, Nutrition));
        await site.TheyPublish(folder => Name(folder, Nutrition, "Nutrition", "Their nutrition"));

        using SitePublication publication = site.Publication(status, SiteScope.Designs);
        SiteChange both = Assert.Single((await publication.PlanAsync(Ct)).Asks);
        Assert.Equal(new SiteChange(Nutrition, SiteChangeKind.Deleted, Both: true), both);
        publication.Answer(both, mine: true);
        await publication.PlanAsync(Ct);
        await site.Send(publication);
        Assert.False(site.IsPublished(Nutrition));
    }

    [Fact]
    public async Task AStationThatUsesANewDesignNeedsThatDesignAndNoOther()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        AddDesign(site.Work.Folder, "new-shelf");
        Name(site.Work.Folder, Nutrition, "Nutrition", "My nutrition");
        Sites.Edit(Path.Combine(site.Work.Folder, Station), "\"template\": \"product-4x6\"", "\"template\": \"new-shelf\"");

        using (SitePublication alone = site.Publication(status, SiteScope.Stations))
        {
            await alone.PlanAsync(Ct);
            alone.SendAlone();
            Assert.Null((await alone.PlanAsync(Ct)).Needs);
            PublishResult refused = await alone.SendAsync("me", "it", DateTimeOffset.UtcNow, Ct);
            Assert.Equal(PublishOutcome.Refused, refused.Outcome);
            Assert.Contains("no template has id \"new-shelf\"", refused.Message, StringComparison.Ordinal);
        }

        using SitePublication publication = site.Publication(status, SiteScope.Stations);
        PublishNeeds needs = (await publication.PlanAsync(Ct)).Needs!;
        Assert.Equal(["designs/templates/new-shelf.json"], Paths(needs.Changes));
        Assert.True(needs.Stops);
        Assert.Equal("no template has id \"new-shelf\"", needs.Why);

        publication.SendToo(needs);
        PublishPlan plan = await publication.PlanAsync(Ct);
        Assert.Null(plan.Needs);
        Assert.Equal(["designs/templates/new-shelf.json", Station], Paths(plan.Sends));
        Assert.Equal([Nutrition], Paths(plan.Waits));
        status = await site.Send(publication);
        Assert.True(site.IsPublished("designs/templates/new-shelf.json"));
        Assert.DoesNotContain("My nutrition", site.Published(Nutrition), StringComparison.Ordinal);
        Assert.Equal([Nutrition], Paths(status.Changes));
    }

    [Fact]
    public async Task ADesignRenamedNeedsTheStationThatPrintsIt()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        AddDesign(site.Work.Folder, "other"); // Published with it, and needing nothing.
        string text = site.Here(Product).Replace("\"id\": \"product-4x6\"", "\"id\": \"renamed\"", StringComparison.Ordinal);
        File.Delete(Path.Combine(site.Work.Folder, Product));
        Add(site.Work.Folder, "designs/templates/renamed.json", text);
        Sites.Edit(Path.Combine(site.Work.Folder, Station), "\"template\": \"product-4x6\"", "\"template\": \"renamed\"");
        File.AppendAllText(Path.Combine(site.Work.Folder, List), "\n");

        using SitePublication publication = site.Publication(status, SiteScope.Designs);
        PublishNeeds needs = (await publication.PlanAsync(Ct)).Needs!;
        Assert.Equal([Station], Paths(needs.Changes));
        Assert.True(needs.Stops);
    }

    [Fact]
    public async Task ADesignWhoseLineTheStationHasYetToGiveIsAskedAboutAndCanGoAlone()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        Sites.Edit(Path.Combine(site.Work.Folder, Product), "{station.packedBy}", "{station.keptAt}");
        Sites.Edit(Path.Combine(site.Work.Folder, Station), "\"values\": {", "\"values\": { \"keptAt\": \"Keep cold\",");

        using SitePublication publication = site.Publication(status, SiteScope.Designs);
        PublishNeeds needs = (await publication.PlanAsync(Ct)).Needs!;
        Assert.Equal([Station], Paths(needs.Changes));
        Assert.False(needs.Stops); // A warning: it would load, and its labels print without the line.

        publication.SendAlone();
        PublishPlan plan = await publication.PlanAsync(Ct);
        Assert.Null(plan.Needs);
        Assert.Equal([Product], Paths(plan.Sends));
        await site.Send(publication);
        Assert.DoesNotContain("keptAt", site.Published(Station), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SomeonePublishingInTheSameMomentIsAddedTo()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        Name(site.Work.Folder, Shelf, "Shelf", "My shelf");
        using SitePublication publication = site.Publication(status, SiteScope.Designs);
        await publication.PlanAsync(Ct);
        await site.TheyPublish(folder => Name(folder, Product, "Product", "Their product"));

        PublishResult late = await publication.SendAsync("me", "it", DateTimeOffset.UtcNow, Ct);
        Assert.Equal(PublishOutcome.Conflict, late.Outcome);
        Assert.Equal([Shelf], Paths((await publication.PlanAsync(Ct)).Sends));
        await site.Send(publication);
        Assert.Contains("\"My shelf", site.Published(Shelf), StringComparison.Ordinal);
        Assert.Contains("\"Their product", site.Published(Product), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAnswerIsForWhatWasAskedAboutAndNotForALaterChange()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        Name(site.Work.Folder, Shelf, "Shelf", "My shelf");
        await site.TheyPublish(folder => Name(folder, Shelf, "Shelf", "Their shelf"));
        using SitePublication publication = site.Publication(status, SiteScope.Designs);
        publication.Answer(Assert.Single((await publication.PlanAsync(Ct)).Asks), mine: true);

        await site.TheyPublish(folder => Name(folder, Shelf, "Their shelf", "Their better shelf"));
        Assert.Equal([Shelf], Paths((await publication.PlanAsync(Ct)).Asks));
    }

    [Fact]
    public async Task AFileReplacedUnderAnOpenScreenIsAskedAboutAndNotWrittenOver()
    {
        (Shared site, WorkStatus opened) = await Shared.Make();
        using Shared shared = site;

        // Another Gumption on this computer opens what someone else published meanwhile.
        await site.TheyPublish(folder => Name(folder, Shelf, "Shelf", "Their shelf"));
        await site.Open();
        Assert.Contains("\"Their shelf", site.Here(Shelf), StringComparison.Ordinal);

        // This one still shows the design as it was, and saves a change to it.
        Name(site.Work.Folder, Shelf, "Their shelf", "My shelf");
        using SitePublication publication = site.Publication(opened, SiteScope.Designs);
        Assert.Equal([Shelf], Paths((await publication.PlanAsync(Ct)).Asks));
    }

    /// <summary>
    /// With no record of what each file was when published, as before D73, nothing changed here
    /// is lost: what differs from what is published now is a change, and asked about if the
    /// copy is not of what is published now.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACopyThatDoesNotSayWhatItsFilesWereKeepsItsChanges(bool publishedSince)
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        Name(site.Work.Folder, Shelf, "Shelf", "My shelf");
        Name(site.Work.Folder, Station, "Label", "My label");
        File.WriteAllText(Path.Combine(site.Follower.SharedFolder, "work.json"), $$"""{ "basedOn": "{{status.BasedOn}}", "contentId": "x" }""");
        if (publishedSince)
        {
            await site.TheyPublish(folder => Name(folder, Product, "Product", "Their product"));
        }

        status = await site.Open();

        Assert.Equal(publishedSince ? [Product, Shelf, Station] : [Shelf, Station], Paths(status.Changes));
        Assert.All(status.Changes, c => Assert.Equal(publishedSince, c.Both));
        Assert.Contains("\"My shelf", site.Here(Shelf), StringComparison.Ordinal);
        Assert.Contains("\"My label", site.Here(Station), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASetupThatWasRemovedIsPublishedAgainOnlyWhenAsked()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        Name(site.Work.Folder, Shelf, "Shelf", "My shelf");
        Name(site.Work.Folder, Station, "Label", "My label");
        File.Delete(Path.Combine(site.Share, SitePointer.FileName));

        using SitePublication publication = site.Publication(status, SiteScope.Designs);
        PublishPlan plan = await publication.PlanAsync(Ct);
        Assert.Contains("has been removed", plan.Unusable, StringComparison.Ordinal);
        Assert.Empty(plan.Sends);

        publication.StartAgain();
        plan = await publication.PlanAsync(Ct);
        Assert.Null(plan.Unusable);
        Assert.Equal([Shelf], Paths(plan.Sends));
        PublishResult result = await publication.SendAsync("me", "it", DateTimeOffset.UtcNow.AddMinutes(5), Ct);
        Assert.True(result.Outcome == PublishOutcome.Published, result.Message);
        Assert.Null(result.Pointer!.BasedOn);
        site.Follower.Install(result.Pointer, result.Zip!);
        Assert.Contains("\"My shelf", site.Published(Shelf), StringComparison.Ordinal);
        Assert.DoesNotContain("\"My label", site.Published(Station), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASnapshotNoStationCanFetchIsReplacedOnlyWhenAsked(bool damaged)
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        Name(site.Work.Folder, Shelf, "Shelf", "My shelf");
        await site.TheyPublish(folder => Name(folder, Product, "Product", "Their product"));
        string snapshot = Path.Combine(site.Share, site.Last.Snapshot);
        if (damaged)
        {
            File.AppendAllText(snapshot, "x");
        }
        else
        {
            File.Delete(snapshot);
        }

        using SitePublication publication = site.Publication(status, SiteScope.Designs);
        Assert.Contains(damaged ? "is damaged" : "is missing there", (await publication.PlanAsync(Ct)).Unusable, StringComparison.Ordinal);
        publication.StartAgain();
        Assert.Null((await publication.PlanAsync(Ct)).Unusable);
        await site.Send(publication);
        Assert.Contains("\"My shelf", site.Published(Shelf), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APathIntoTheWorkingCopyIsNotPublished()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        string full = Path.Combine(site.Work.Folder, "sample", "products.csv").Replace("\\", "\\\\", StringComparison.Ordinal);
        Sites.Edit(Path.Combine(site.Work.Folder, Station), "\"path\": \"sample/products.csv\"", $"\"path\": \"{full}\"");

        using SitePublication publication = site.Publication(status, SiteScope.Stations);
        await publication.PlanAsync(Ct);
        PublishResult result = await publication.SendAsync("me", "it", DateTimeOffset.UtcNow, Ct);
        Assert.Equal(PublishOutcome.Refused, result.Outcome);
        Assert.Contains("by its full path", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALocationThatCannotBeWrittenSaysSo()
    {
        (Shared site, WorkStatus status) = await Shared.Make();
        using Shared shared = site;
        using SiteRemote web = SiteRemotes.Open(new RemoteSpec { Location = "https://labels.invalid/site/" }, null);
        using var publication = new SitePublication(web, site.Follower, site.Work, status, SiteScope.Designs);
        Exception said = await Assert.ThrowsAnyAsync<IOException>(() => publication.PlanAsync(Ct));
        Assert.Contains("can be read but not published to", said.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("designs/templates/shelf-2x1.json", SiteScope.Designs, "the design \"Shelf tag 2 x 1\"")]
    [InlineData("designs/templates/gone.json", SiteScope.Designs, "the design \"gone\"")]
    [InlineData("designs/stocks/label-2x1.json", SiteScope.Designs, null)]
    [InlineData("fonts/Label Sans.ttf", SiteScope.Designs, "the font \"Label Sans.ttf\"")]
    [InlineData("pictures/seal.PNG", SiteScope.Designs, "the picture \"seal.PNG\"")]
    [InlineData("pictures/logo.png", SiteScope.Stations, "the picture \"logo.png\"")]
    [InlineData("stations/station.json", SiteScope.Stations, null)]
    [InlineData("sample/products.csv", SiteScope.Stations, "the product list \"products.csv\"")]
    [InlineData("lists/values.csv", SiteScope.Stations, "the item values \"values.csv\"")]
    [InlineData("lists/other.csv", SiteScope.Stations, "the file \"other.csv\"")]
    [InlineData("gumption.jsonc", SiteScope.Stations, "the setup's own settings")]
    public void EachFileHasAScreenAndAName(string path, SiteScope scope, string? name)
    {
        using var temp = Fixture.Temp();
        string folder = Sites.CopyStarter(temp.File("site"));
        LabelConfig config = ConfigLoader.Load(Path.Combine(folder, "gumption.jsonc")).Config!;
        config.Branding ??= new BrandingSpec();
        config.Branding.Logo = "pictures/logo.png";
        config.Stations[0].Products.ItemValues = "lists/values.csv";
        Assert.Equal(scope, SiteParts.ScopeOf(path, config));
        string said = SiteParts.PartOf(path, config, null, temp.File("not there"), folder).ToString();
        Assert.Equal(name ?? said, said);
        Assert.StartsWith(path.Contains("stocks", StringComparison.Ordinal) ? "the stock \"" : path.StartsWith("stations", StringComparison.Ordinal) ? "the station \"" : "the ", said, StringComparison.Ordinal);
    }
}
