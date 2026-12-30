using Gumption.Configuration;
using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The Design screen's Publish sends the designs, and Stations' sends the stations (D73).
/// Each says what it leaves, and asks only about what someone else changed too.
/// </summary>
public sealed class PublishingTests
{
    private const string Shelf = "designs/templates/shelf-2x1.json";
    private const string Product = "designs/templates/product-4x6.json";
    private const string StationFile = "stations/station.json";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The Design screen of a computer following a site that someone at a desk publishes to as well.</summary>
    private sealed class Screen
    {
        private SitePointer _last = null!;

        public required PublishedSite Site { get; init; }

        public required TestStation Computer { get; init; }

        public required DesignerViewModel Design { get; init; }

        /// <summary>What was asked, in order.</summary>
        public List<string> Asked { get; } = [];

        public string Work => new SiteWork(Path.Combine(Computer.Machine, "shared")).Folder;

        /// <param name="reads">Where the computer reads the site, when it is a copy of where it is published.</param>
        public static async Task<Screen> Open(TempFolder temp, string? reads = null)
        {
            PublishedSite site = await PublishedSite.Make(temp);
            if (reads is not null)
            {
                Copy(site.Share, reads);
            }

            TestStation computer = TestStation.Following(temp.File("computer"), Sites.Folder(reads ?? site.Share), publish: Sites.Folder(site.Share));
            Assert.Equal(FollowOutcome.Installed, (await new SiteFollower(computer.Machine, Sites.Folder(reads ?? site.Share)).RefreshAsync(Ct)).Outcome);
            DesignerViewModel design = computer.Design();
            design.Start(null);
            var screen = new Screen { Site = site, Computer = computer, Design = design, _last = site.First.Pointer! };
            screen.Answer(_ => throw new InvalidOperationException("nothing was to be asked"));
            return screen;
        }

        public void Answer(Func<string, bool> answer) => Design.Choose = (question, _, _) =>
        {
            Asked.Add(question);
            return answer(question);
        };

        /// <summary>Change a design's name, as typing it on the Design screen does.</summary>
        public void Rename(string id, string name)
        {
            Design.SelectedTemplate = Design.Templates.Single(t => t.Id == id);
            Design.TemplateName = name;
        }

        public async Task<SitePointer> TheyPublish(Action<string> change)
        {
            change(Site.Desk);
            PublishResult result = await Sites.Publish(Site.Share, Site.Desk, _last.Snapshot, by: "the desk", at: DateTimeOffset.UtcNow.AddMinutes(1));
            Assert.True(result.Outcome == PublishOutcome.Published, result.Message);
            return _last = result.Pointer!;
        }

        public Task<SitePointer> TheyRename(string file, string from, string to) =>
            TheyPublish(desk => Sites.Edit(Path.Combine(desk, file), $"\"name\": \"{from}", $"\"name\": \"{to}"));

        /// <summary>A file as another computer that follows the site gets it now.</summary>
        public async Task<string> Elsewhere(string file)
        {
            var other = new SiteFollower(Path.Combine(Computer.Machine, "..", "other"), Sites.Folder(Site.Share));
            FollowResult result = await other.RefreshAsync(Ct);
            Assert.True(result.Outcome is FollowOutcome.Installed or FollowOutcome.Current, result.Problem);
            string path = Path.Combine(other.InstalledFolder!, file);
            return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        }

        private static void Copy(string from, string to)
        {
            foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(to, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
        }
    }

    private static void On(Func<TempFolder, Task> test) => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        await test(temp);
    });

    [Fact]
    public void EachScreenPublishesItsOwnAndSaysWhatWaits() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        DesignerViewModel design = screen.Design;
        Assert.Equal($"Editing the shared setup at {screen.Site.Share}. Publish sends the designs you change to every station.", design.SiteNote);
        Assert.Equal($"Editing the shared setup at {screen.Site.Share}. Publish sends the stations you change to every station.", design.StationsSiteNote);

        screen.Rename("shelf-2x1", "My shelf tag");
        design.StationColumns.Single(c => c.Field == "name").Column = "itemNumber";
        await design.SaveCommand.ExecuteAsync(null);

        const string Waiting = "the station \"Label station\"", Waits = $"{Waiting} (Which column gives what)";
        Assert.StartsWith($"Published the design \"My shelf tag\" to {screen.Site.Share}.", design.Status, StringComparison.Ordinal);
        Assert.EndsWith($"; this one now. Still to publish on Stations: {Waiting}.", design.Status, StringComparison.Ordinal);
        Assert.False(design.IsDirty);
        Assert.Contains("My shelf tag", await screen.Elsewhere(Shelf), StringComparison.Ordinal);
        Assert.DoesNotContain("itemNumber", await screen.Elsewhere(StationFile), StringComparison.Ordinal);
        Assert.Contains("itemNumber", File.ReadAllText(Path.Combine(screen.Work, StationFile)), StringComparison.Ordinal);
        Assert.EndsWith($" to every station. Still to publish on Stations: {Waits}.", design.SiteNote, StringComparison.Ordinal);
        Assert.Equal($"Not published yet: {Waits}. Publish sends it to every station.", design.StationsSiteNote);

        // Nothing of the Design screen's is left: its Publish says so, and leaves the station.
        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal($"Nothing to publish: no design has changed since the last publish. Still to publish on Stations: {Waiting}.", design.Status);
        Assert.DoesNotContain("itemNumber", await screen.Elsewhere(StationFile), StringComparison.Ordinal);

        await design.SaveStationsCommand.ExecuteAsync(null);
        Assert.StartsWith($"Published {Waiting} to ", design.Status, StringComparison.Ordinal);
        Assert.Contains("itemNumber", await screen.Elsewhere(StationFile), StringComparison.Ordinal);
        Assert.StartsWith("Editing the shared setup", design.StationsSiteNote, StringComparison.Ordinal);
        Assert.DoesNotContain("Still to publish", design.SiteNote, StringComparison.Ordinal);
        await design.SaveStationsCommand.ExecuteAsync(null);
        Assert.Equal("Nothing to publish: nothing has changed since the last publish.", design.Status);
        Assert.Empty(screen.Asked);
    });

    [Fact]
    public void StationsLeavesTheDesignsAndADesignNotFinishedDoesNotStopIt() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        DesignerViewModel design = screen.Design;
        screen.Rename("shelf-2x1", "Not finished");
        design.SelectedTemplate!.Zones[0].X = Length.FromInches(9); // Off the label: no station could load it.
        design.IsDirty = true;
        await design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Not published, but kept on this computer: ", design.Status, StringComparison.Ordinal);

        design.StationName = "North";
        await design.SaveStationsCommand.ExecuteAsync(null);
        Assert.StartsWith("Published the station \"North\" to ", design.Status, StringComparison.Ordinal);
        Assert.EndsWith(" Still to publish on the Design screen: the design \"Not finished\".", design.Status, StringComparison.Ordinal);
        Assert.Contains("North", await screen.Elsewhere(StationFile), StringComparison.Ordinal);
        Assert.DoesNotContain("Not finished", await screen.Elsewhere(Shelf), StringComparison.Ordinal);
    });

    [Fact]
    public void WhatOthersPublishedIsKeptAndOpenedAndNothingIsAsked() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        screen.Rename("shelf-2x1", "My shelf tag");
        await screen.TheyRename(Product, "Product", "Their product");

        await screen.Design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Published the design \"My shelf tag\" to ", screen.Design.Status, StringComparison.Ordinal);
        Assert.Empty(screen.Asked);
        Assert.Contains("My shelf tag", await screen.Elsewhere(Shelf), StringComparison.Ordinal);
        Assert.Contains("Their product", await screen.Elsewhere(Product), StringComparison.Ordinal);
        Assert.Contains(screen.Design.Templates, t => t.Name.StartsWith("Their product", StringComparison.Ordinal));
        Assert.Equal("My shelf tag", screen.Design.SelectedTemplate!.Name); // The same design is still open.
        Assert.Empty(screen.Design.NewerNote);
    });

    [Fact]
    public void WhatIsTypedWhilePublishingIsNotLostToWhatOthersPublished() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        screen.Rename("shelf-2x1", "My shelf tag");
        await screen.TheyRename(Product, "Product", "Their product");

        Task publishing = screen.Design.SaveCommand.ExecuteAsync(null);
        screen.Design.TemplateName = "Typed on";
        await publishing;
        Assert.StartsWith("Published the design ", screen.Design.Status, StringComparison.Ordinal);
        Assert.Equal("Typed on", screen.Design.SelectedTemplate!.Name);
        Assert.True(screen.Design.IsDirty);
        Assert.Equal("Someone else has published newer designs. Publish adds yours to them, and asks about any that you both changed.", screen.Design.NewerNote);

        await screen.Design.SaveCommand.ExecuteAsync(null);
        Assert.Empty(screen.Asked); // Not even for the design this computer published a moment ago.
        Assert.Contains("Typed on", await screen.Elsewhere(Shelf), StringComparison.Ordinal);
        Assert.Contains("Their product", await screen.Elsewhere(Product), StringComparison.Ordinal);
        Assert.Contains(screen.Design.Templates, t => t.Name.StartsWith("Their product", StringComparison.Ordinal));
    });

    [Fact]
    public void EachDesignBothChangedIsAskedAboutByItself() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        screen.Rename("shelf-2x1", "My shelf tag");
        screen.Rename("product-4x6", "My product label");
        await screen.TheyPublish(desk =>
        {
            Sites.Edit(Path.Combine(desk, Shelf), "\"name\": \"Shelf", "\"name\": \"Their shelf");
            Sites.Edit(Path.Combine(desk, Product), "\"name\": \"Product", "\"name\": \"Their product");
        });
        screen.Answer(question => question.Contains("My shelf tag", StringComparison.Ordinal));

        await screen.Design.SaveCommand.ExecuteAsync(null);
        Assert.Equal(2, screen.Asked.Count);
        string shelf = Assert.Single(screen.Asked, q => q.Contains("My shelf tag", StringComparison.Ordinal));
        Assert.Matches("^the desk changed the design \"My shelf tag\" and published that \\d+ \\w+ \\d\\d:\\d\\d\\. You changed it too\\.\n\nPublish mine puts yours in place of theirs at every station\\.", shelf);
        Assert.StartsWith("Published the design \"My shelf tag\" to ", screen.Design.Status, StringComparison.Ordinal);
        Assert.Contains("My shelf tag", await screen.Elsewhere(Shelf), StringComparison.Ordinal);
        Assert.Contains("Their product", await screen.Elsewhere(Product), StringComparison.Ordinal);
        Assert.Contains(screen.Design.Templates, t => t.Name.StartsWith("Their product", StringComparison.Ordinal));
        Assert.StartsWith("Editing the shared setup", screen.Design.SiteNote, StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADesignTheyPublishAgainWhileItIsAskedAboutIsAskedAboutAgain(bool mineThen) => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        await screen.TheyRename(Shelf, "Shelf", "Their shelf");
        screen.Rename("shelf-2x1", "My shelf");
        screen.Answer(_ =>
        {
            if (screen.Asked.Count > 1)
            {
                return mineThen;
            }

            Task.Run(() => screen.TheyRename(Shelf, "Their shelf", "Their newer shelf")).GetAwaiter().GetResult();
            return false;
        });

        await screen.Design.SaveCommand.ExecuteAsync(null);

        Assert.Equal(2, screen.Asked.Count);
        Assert.StartsWith(mineThen ? "Published the design \"My shelf" : "Kept theirs: your change to the design \"My shelf", screen.Design.Status, StringComparison.Ordinal);
        Assert.Contains(mineThen ? "\"My shelf" : "\"Their newer shelf", await screen.Elsewhere(Shelf), StringComparison.Ordinal);
        Assert.Contains(mineThen ? "\"My shelf" : "\"Their newer shelf", File.ReadAllText(Path.Combine(screen.Work, Shelf)), StringComparison.Ordinal);
    });

    [Fact]
    public void ADesignTheyDeletedIsAskedAboutAsDeleted() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        await screen.TheyPublish(desk => File.AppendAllText(Path.Combine(desk, "sample", "products.csv"), "\n"));
        await screen.TheyPublish(desk => File.Delete(Path.Combine(desk, Shelf)));
        screen.Rename("shelf-2x1", "My shelf tag");
        screen.Answer(_ => true);

        await screen.Design.SaveCommand.ExecuteAsync(null);

        // Two publishes since: the last to publish is not said to be who deleted it.
        Assert.StartsWith("Someone else has deleted the design \"My shelf tag\" and published that. The last to publish was the desk, ", Assert.Single(screen.Asked), StringComparison.Ordinal);
        Assert.Contains(" You changed it.\n", screen.Asked[0], StringComparison.Ordinal);
        Assert.Contains("My shelf tag", await screen.Elsewhere(Shelf), StringComparison.Ordinal);
    });

    [Fact]
    public void ADeletionLetGoIsSaidAsAChange() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        File.Delete(Path.Combine(screen.Work, Shelf));
        await screen.Design.ReloadAsync();
        Assert.StartsWith("Not published yet: the deletion of the design \"Shelf tag 2 x 1\".", screen.Design.SiteNote, StringComparison.Ordinal);
        await screen.TheyRename(Shelf, "Shelf", "Their shelf");
        screen.Answer(_ => false);

        await screen.Design.SaveCommand.ExecuteAsync(null);

        Assert.Contains(" You deleted it.\n", Assert.Single(screen.Asked), StringComparison.Ordinal);
        Assert.StartsWith("Kept theirs: your change to the design \"Shelf tag 2 x 1\" was let go", screen.Design.Status, StringComparison.Ordinal);
        Assert.Contains(screen.Design.Templates, t => t.Name.StartsWith("Their shelf", StringComparison.Ordinal));
    });

    /// <summary>
    /// A computer that reads the site through a copy that has not caught up, as a CDN can be,
    /// and publishes to what is behind it: theirs is read from there, so it can be opened.
    /// </summary>
    [Fact]
    public void TheirsIsOpenedWhenItIsKept() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp, reads: temp.File("cache"));
        screen.Rename("shelf-2x1", "My shelf tag");
        SitePointer theirs = await screen.TheyRename(Shelf, "Shelf", "Their shelf");
        screen.Answer(_ => false);

        // Something of this computer's in the way of theirs: nothing is let go until it can be opened.
        string inTheWay = Path.Combine(screen.Computer.Machine, "shared", "sites", theirs.Name);
        File.WriteAllText(inTheWay, string.Empty);
        await screen.Design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("What is published could not be opened here (", screen.Design.Status, StringComparison.Ordinal);
        Assert.Contains("My shelf tag", File.ReadAllText(Path.Combine(screen.Work, Shelf)), StringComparison.Ordinal);
        Assert.StartsWith("Not published yet: the design \"My shelf tag\".", screen.Design.SiteNote, StringComparison.Ordinal);

        File.Delete(inTheWay);
        await screen.Design.SaveCommand.ExecuteAsync(null);
        Assert.Equal(2, screen.Asked.Count);
        Assert.Equal("Kept theirs: your change to the design \"My shelf tag\" was let go, and what was published last is open.", screen.Design.Status);
        Assert.StartsWith("Their shelf", screen.Design.SelectedTemplate!.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("My shelf tag", File.ReadAllText(Path.Combine(screen.Work, Shelf)), StringComparison.Ordinal);
        Assert.Contains("Their shelf", await screen.Elsewhere(Shelf), StringComparison.Ordinal);
        Assert.StartsWith("Editing the shared setup", screen.Design.SiteNote, StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStationOnADesignNotPublishedYetAsksToSendBoth(bool both) => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        DesignerViewModel design = screen.Design;
        design.NewTemplateCommand.Execute(null);
        design.TemplateId = "new-tag";
        design.TemplateName = "New tag";
        design.StationTemplate = "new-tag";
        screen.Answer(_ => both);

        await design.SaveStationsCommand.ExecuteAsync(null);
        Assert.Equal("What you are publishing needs the design \"New tag\", changed on the Design screen and not published yet. Without it: no template has id \"new-tag\".\n\nPublish it too?", Assert.Single(screen.Asked));
        Assert.Equal(both, (await screen.Elsewhere("designs/templates/new-tag.json")).Length > 0);
        Assert.Equal(both, (await screen.Elsewhere(StationFile)).Contains("new-tag", StringComparison.Ordinal));
        if (both)
        {
            Assert.StartsWith("Published the design \"New tag\" and the station \"Label station\" to ", design.Status, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal("Not published, but saved on this computer: it needs the design \"New tag\". Without it: no template has id \"new-tag\".", design.Status);
            Assert.Contains("Still to publish on the Design screen: the design \"New tag\".", design.StationsSiteNote, StringComparison.Ordinal);
        }
    });

    [Fact]
    public void ADesignCanGoWithoutALineTheStationHasYetToGive() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        Sites.Edit(Path.Combine(screen.Work, Product), "{station.packedBy}", "{station.keptAt}");
        Sites.Edit(Path.Combine(screen.Work, StationFile), "\"values\": {", "\"values\": { \"keptAt\": \"Keep cold\",");
        await screen.Design.ReloadAsync();
        screen.Answer(_ => false);

        await screen.Design.SaveCommand.ExecuteAsync(null);
        Assert.Contains("so its labels print without that line", Assert.Single(screen.Asked), StringComparison.Ordinal);
        Assert.StartsWith("Published the design ", screen.Design.Status, StringComparison.Ordinal);
        Assert.Contains("keptAt", await screen.Elsewhere(Product), StringComparison.Ordinal);
        Assert.DoesNotContain("keptAt", await screen.Elsewhere(StationFile), StringComparison.Ordinal);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASetupRemovedFromItsLocationIsPublishedAgainOnlyWhenAsked(bool again) => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        screen.Rename("shelf-2x1", "My shelf tag");
        File.Delete(Path.Combine(screen.Site.Share, SitePointer.FileName));
        screen.Answer(_ => again);

        await screen.Design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith($"What was published to {screen.Site.Share} has been removed.", Assert.Single(screen.Asked), StringComparison.Ordinal);
        Assert.Equal(again, File.Exists(Path.Combine(screen.Site.Share, SitePointer.FileName)));
        Assert.StartsWith(again ? "Published the design \"My shelf tag\" to " : "Not published, but saved on this computer. What was published ", screen.Design.Status, StringComparison.Ordinal);
        if (again)
        {
            Assert.Contains("Label station", await screen.Elsewhere(StationFile), StringComparison.Ordinal); // The whole setup is there again.
        }
    });

    [Fact]
    public void ManyChangesAreCounted() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        string shelf = File.ReadAllText(Path.Combine(screen.Work, Shelf));
        foreach (string id in new[] { "a", "b", "c", "d", "e" })
        {
            File.WriteAllText(Path.Combine(screen.Work, "designs", "templates", id + ".json"), shelf.Replace("shelf-2x1", id, StringComparison.Ordinal).Replace("Shelf tag 2 x 1", id, StringComparison.Ordinal));
        }

        await screen.Design.ReloadAsync();
        Assert.StartsWith("Not published yet: the designs \"a\", \"b\" and \"c\" and 2 more. Publish sends them ", screen.Design.SiteNote, StringComparison.Ordinal);
        File.Delete(Path.Combine(screen.Work, "designs", "templates", "e.json"));
        await screen.Design.ReloadAsync();
        Assert.StartsWith("Not published yet: the designs \"a\", \"b\", \"c\" and \"d\".", screen.Design.SiteNote, StringComparison.Ordinal);

        await screen.Design.SaveCommand.ExecuteAsync(null);
        File.Delete(Path.Combine(screen.Work, "designs", "templates", "d.json"));
        await screen.Design.ReloadAsync();
        Assert.StartsWith("Not published yet: the deletion of the design \"d\". Publish sends it ", screen.Design.SiteNote, StringComparison.Ordinal);
    });

    [Fact]
    public void WithLittleRoomAScreenCountsWhatWaitsAndSaysNothingOfNothing() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        DesignerViewModel design = screen.Design;
        design.FitNote(SiteScope.Designs, 399);
        Assert.Empty(design.SiteNote);
        Assert.StartsWith("Editing the shared setup", design.StationsSiteNote, StringComparison.Ordinal); // Each screen by its own room.

        Sites.Edit(Path.Combine(screen.Work, Shelf), "\"name\": \"Shelf", "\"name\": \"My shelf");
        Sites.Edit(Path.Combine(screen.Work, StationFile), "Label station", "North");
        await screen.TheyRename(Shelf, "Shelf", "Their shelf");
        await design.CheckPublishedAsync();
        Assert.Equal("Not published yet: 1 change here, 1 on Stations. Someone else changed it too.", design.SiteNote);
        Sites.Edit(Path.Combine(screen.Work, Product), "\"name\": \"Product", "\"name\": \"My product");
        await design.ReloadAsync();
        Assert.Equal("Not published yet: 2 changes here, 1 on Stations. Someone else changed 1 of them too.", design.SiteNote);

        screen.Answer(_ => true);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Still to publish on Stations: 1 change.", design.SiteNote);
        design.FitNote(SiteScope.Designs, 400);
        Assert.EndsWith(" Still to publish on Stations: the station \"North\".", design.SiteNote, StringComparison.Ordinal);
    });

    [Fact]
    public void AFileInUseLeavesWhatIsNotPublishedYetToBeOpened() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        Sites.Edit(Path.Combine(screen.Work, Shelf), "\"name\": \"Shelf", "\"name\": \"My shelf");
        await screen.TheyRename(Product, "Product", "Their product");
        await new SiteFollower(screen.Computer.Machine, Sites.Folder(screen.Site.Share)).RefreshAsync(Ct);

        DesignerViewModel again = screen.Computer.Design();
        using (File.Open(Path.Combine(screen.Work, "gumption.jsonc"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            again.Start(null);
            Assert.Contains(again.Templates, t => t.Name.StartsWith("My shelf", StringComparison.Ordinal));
            Assert.Contains(" What was published last could not be opened here yet: ", again.SiteNote, StringComparison.Ordinal);
        }

        await again.ReloadAsync();
        Assert.Contains(again.Templates, t => t.Name.StartsWith("My shelf", StringComparison.Ordinal));
        Assert.Contains(again.Templates, t => t.Name.StartsWith("Their product", StringComparison.Ordinal));
        Assert.DoesNotContain("could not be opened", again.SiteNote, StringComparison.Ordinal);
    });

    [Fact]
    public void ALocationThatDoesNotAnswerKeepsTheChangeAndSaysSo() => On(async temp =>
    {
        Screen screen = await Screen.Open(temp);
        screen.Rename("shelf-2x1", "My shelf tag");
        Directory.Move(screen.Site.Share, screen.Site.Share + "-away");

        await screen.Design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Saved on this computer, not published: ", screen.Design.Status, StringComparison.Ordinal);
        Assert.StartsWith("Not published yet: the design \"My shelf tag\".", screen.Design.SiteNote, StringComparison.Ordinal);

        Directory.Move(screen.Site.Share + "-away", screen.Site.Share);
        await screen.Design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Published the design \"My shelf tag\" to ", screen.Design.Status, StringComparison.Ordinal);
    });

    [Fact]
    public void EachWindowPublishesItsOwn()
    {
        string folder = Path.Combine(Repo.Root, "src", "Gumption.Station");
        Assert.Contains("{Binding SaveCommand}", File.ReadAllText(Path.Combine(folder, "DesignWindow.xaml")), StringComparison.Ordinal);
        string stations = File.ReadAllText(Path.Combine(folder, "StationsWindow.xaml.cs"));
        Assert.Contains("_vm.SaveStationsCommand.ExecuteAsync", stations, StringComparison.Ordinal);
        Assert.DoesNotContain("_vm.SaveCommand", stations, StringComparison.Ordinal);
    }
}
