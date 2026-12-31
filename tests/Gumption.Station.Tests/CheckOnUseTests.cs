using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// What someone publishes reaches a station as staff begin to use it, and an open Design
/// screen, without waiting for the next check (D64), and undoes nothing that they had begun.
/// </summary>
public sealed class CheckOnUseTests
{
    private const string Design = "product-4x6";

    /// <summary>A station following a site whose design asks for a lot, with its first product picked and a quantity and a lot entered.</summary>
    private sealed class Counter(PublishedSite site, TestStation station)
    {
        public TestStation Station { get; } = station;

        public MainViewModel View => Station.View;

        private string _last = site.First.Pointer!.Snapshot;

        public static async Task<Counter> Open(TempFolder temp)
        {
            string share = Directory.CreateDirectory(temp.File("share")).FullName;
            string desk = Sites.CopyStarter(temp.File("desk"));
            Sites.Edit(DesignFile(desk), "Packed {packDate:MM/dd/yyyy}", "{ask:Lot code}");
            PublishResult first = await Sites.Publish(share, desk, null, by: "the desk");
            var site = new PublishedSite(share, desk, first);
            TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(share));
            Setting(station);
            await station.View.LoadAsync();
            Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
            return new Counter(site, station);
        }

        private static void Setting(TestStation station)
        {
            Configuration.LocalSettings settings = Configuration.LocalSettings.Load(station.SettingsPath, out _);
            settings.Printer = new Configuration.PrinterProfile { Output = Configuration.PrinterOutput.Png };
            settings.Save(station.SettingsPath);
        }

        private static string DesignFile(string desk) => Path.Combine(desk, "designs", "templates", Design + ".json");

        public async Task Pick(int at = 0)
        {
            View.SelectedProduct = View.VisibleProducts[at];
            await Drawn();
        }

        public Task Drawn() => Waiting.Until(() => View.Preview is not null && (View.LabelPrintable || View.Problems.Count > 0));

        /// <summary>Someone at the desk changes a file of the site and publishes it.</summary>
        public async Task<string> Publish(Action<string> change)
        {
            change(site.Desk);
            PublishResult result = await Sites.Publish(site.Share, site.Desk, _last, by: "the desk", at: DateTimeOffset.UtcNow.AddMinutes(1));
            Assert.True(result.Outcome == PublishOutcome.Published, result.Message);
            _last = result.Pointer!.Snapshot;
            return result.Pointer.Name;
        }

        public Task<string> PublishDesign(string old, string now) => Publish(desk => Sites.Edit(DesignFile(desk), old, now));

        public bool Prints(string name) => Station.Session.ConfigPath.Contains(name, StringComparison.Ordinal) && !Station.Session.IsLoading;

        public void Later(TimeSpan by) => Station.Clock.Now += by;
    }

    [Fact]
    public void PickingAProductBringsWhatWasPublishedLast() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        await counter.Pick();
        string published = await counter.PublishDesign("{ask:Lot code}", "{ask:Batch}");

        // Just looked, as the station started: another product does not ask again.
        await counter.Pick(1);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.False(counter.Prints(published));

        counter.Later(MainViewModel.PickChecksAfter);
        await counter.Pick(0);
        await Waiting.Until(() => counter.Prints(published));
        await Waiting.Until(() => counter.View.Entries.Any(e => e.Label == "Batch"));
        Assert.Equal(counter.View.VisibleProducts[0], counter.View.SelectedProduct);
    });

    [Fact]
    public void ALoadNobodyAskedForKeepsWhatStaffHadBegun() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        MainViewModel view = counter.View;
        await counter.Pick();
        ProductRow row = view.SelectedProduct!;
        CounterEntry lot = Assert.Single(view.Entries);
        view.TypeInto(lot);
        lot.Text = "A1";
        view.DigitCommand.Execute("1");
        view.DigitCommand.Execute("2");
        await counter.Drawn();
        ProductRow[] rows = [.. view.VisibleProducts];

        string published = await counter.PublishDesign("\"stock\": \"label-4x6\",", "\"stock\":  \"label-4x6\",");
        await view.CheckSiteAsync();
        Assert.True(counter.Prints(published));

        // The same rows and the same field, so that neither the list nor the keyboard loses its place.
        Assert.Same(row, view.SelectedProduct);
        Assert.Equal(rows, view.VisibleProducts);
        Assert.Same(lot, Assert.Single(view.Entries));
        Assert.Equal(("A1", "12", Design), (lot.Text, view.Quantity, view.SelectedTemplate!.Id));
        Assert.Contains(view.SelectedTemplate, view.Templates); // The one just read, not the one before.
        view.KeyCommand.Execute("7");
        Assert.Equal("A17", lot.Text);
        await counter.Drawn();
        Assert.True(view.LabelPrintable, string.Join(Environment.NewLine, view.Problems));
        Assert.DoesNotContain("just changed", view.StatusMessage, StringComparison.Ordinal); // It had not.
    });

    [Theory]
    [InlineData("{ask:Lot code}", "Lot {ask:Lot code}")] // what it says
    [InlineData("\"x\": \"16diu\"", "\"x\": \"8diu\"")] // only how it looks
    public void ALabelThatChangedUnderStaffIsSaidToHave(string old, string now) => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        MainViewModel view = counter.View;
        await counter.Pick();
        view.Entries[0].Text = "A1";
        await counter.Drawn();

        await counter.PublishDesign(old, now);
        await view.CheckSiteAsync();
        await Waiting.Until(() => view.StatusMessage.Contains("just changed", StringComparison.Ordinal));
        Assert.Equal($"{view.SelectedProduct!.NameInFull}: this label just changed. Look at it again before printing", view.StatusMessage);
        Assert.Equal("A1", view.Entries[0].Text);
    });

    [Fact]
    public void WhatCannotStayAsItWasIsLetGo() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        MainViewModel view = counter.View;
        await counter.Pick();
        view.Quantity = "5";
        string code = view.SelectedProduct!.Code;

        await counter.Publish(desk =>
        {
            string list = Path.Combine(desk, "sample", "products.csv");
            File.WriteAllLines(list, File.ReadAllLines(list).Where(l => !l.StartsWith(code, StringComparison.Ordinal)));
        });
        await view.CheckSiteAsync();
        Assert.DoesNotContain(view.VisibleProducts, r => r.Code == code);
        Assert.Null(view.SelectedProduct);
        Assert.Equal("1", view.Quantity);
        await Waiting.Until(() => view.Preview is null);
    });

    [Fact]
    public void ADesignStaffChoseStaysChosenWhileThereIsOne() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        MainViewModel view = counter.View;
        await counter.Pick();
        Configuration.TemplateSpec chosen = view.Templates.First(t => t.Id != Design);
        view.SelectedTemplate = chosen;
        await counter.Drawn();

        await counter.PublishDesign("\"name\": \"Product", "\"name\": \"Newer product");
        await view.CheckSiteAsync();
        Assert.Equal(chosen.Id, view.SelectedTemplate!.Id);
        Assert.NotSame(chosen, view.SelectedTemplate);

        // Printed on the product's own design instead, it would not be the label they chose.
        await counter.Publish(desk =>
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(desk, "designs", "templates")).Where(f => Path.GetFileNameWithoutExtension(f) == chosen.Id))
            {
                File.Delete(file);
            }
        });
        await view.CheckSiteAsync();
        Assert.DoesNotContain(view.Templates, t => t.Id == chosen.Id);
        Assert.Null(view.SelectedProduct);
    });

    /// <summary>Its mark in the list is found again on that design, which is one of those that may have changed (D78).</summary>
    [Fact]
    public void AMarkOnADesignStaffChoseIsOfThatDesignAsPublished() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        MainViewModel view = counter.View;
        await counter.Publish(ProductMarksTests.AddDesigns);
        await view.CheckSiteAsync();
        await counter.Pick();
        view.SelectedTemplate = view.Templates.Single(t => t.Id == "tight-4x6");
        ProductRow row = view.SelectedProduct!;
        await Waiting.Until(() => row.Status == Rendering.PreflightStatus.Blocked);

        await counter.Publish(desk => Sites.Edit(Path.Combine(desk, "designs", "templates", "tight-4x6.json"), "\"height\": \"8diu\"", "\"height\": \"156diu\""));
        await view.CheckSiteAsync();
        Assert.Equal("tight-4x6", view.SelectedTemplate!.Id);
        Assert.Equal("product-4x6", view.UsualDesign!.Id);
        Assert.Contains(view.UsualDesign, view.Templates);
        await Waiting.Until(() => row.Status == Rendering.PreflightStatus.Review);
    });

    [Fact]
    public void ATickedLabelOnTheScreenIsStillTheRuns() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        MainViewModel view = counter.View;
        view.Tick(view.VisibleProducts[0]);
        view.Tick(view.VisibleProducts[1]);
        view.Quantity = "4";
        await counter.PublishDesign("\"name\": \"Product", "\"name\": \"Newer product");
        await view.CheckSiteAsync();

        view.Quantity = "6";
        view.Entries[0].Text = "B2";
        Assert.Equal([1, 6], view.Run.Select(l => l.Quantity));
        Assert.Equal("Lot code: B2", view.Run[1].Entered);
        Assert.Equal([1, 6], view.VisibleProducts.Take(2).Select(r => r.ToPrint!.Value));
    });

    [Fact]
    public void APriceChangeShowsOnTheLabelPicked() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        MainViewModel view = running.Station.View;
        ProductRow row = view.VisibleProducts.Single(r => r.Code == "100001");
        view.SelectedProduct = row;
        view.Quantity = "3";
        await Waiting.Until(() => view.Preview is not null);

        File.WriteAllText(running.Items, File.ReadAllText(running.Items).Replace("Roasted Almonds,7.99", "Roasted Almonds,8.49", StringComparison.Ordinal));
        await view.CheckSourcesAsync();
        Assert.Same(row, view.SelectedProduct);
        Assert.Equal(("$8.49", "3"), (row.PriceText, view.Quantity));
        await Waiting.Until(() => view.StatusMessage.Contains("just changed", StringComparison.Ordinal));
    });

    [Fact]
    public void ADesignPublishedDuringAPrintIsLoadedAsItEnds() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        MainViewModel view = counter.View;
        await counter.Pick();
        view.Entries[0].Text = "A1";
        await counter.Drawn();
        string published = await counter.PublishDesign("{ask:Lot code}", "Lot {ask:Lot code}");

        Task check = view.CheckSiteAsync();
        view.IsBusy = true; // Print is pressed while the site is being read.
        await check;
        Assert.False(counter.Prints(published));
        view.IsBusy = false;
        await Waiting.Until(() => counter.Prints(published));
    });

    [Fact]
    public void WhatBecameOfAPrintIsNotTalkedOver() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        MainViewModel view = counter.View;
        await counter.Pick();
        view.Entries[0].Text = "A1";
        await counter.Drawn();
        await view.PrintCommand.ExecuteAsync(null);
        string said = view.StatusMessage;
        Assert.StartsWith(view.SelectedProduct!.Name, said, StringComparison.Ordinal);

        await counter.PublishDesign("\"stock\": \"label-4x6\",", "\"stock\":  \"label-4x6\",");
        await view.CheckSiteAsync();
        await counter.Drawn();
        Assert.Equal(said, view.StatusMessage);

        await counter.PublishDesign("{ask:Lot code}", "Lot {ask:Lot code}");
        await view.CheckSiteAsync();
        await Waiting.Until(() => view.StatusMessage != said);
        Assert.Equal($"{said}. {view.SelectedProduct!.NameInFull}: this label just changed. Look at it again before printing", view.StatusMessage);
    });

    [Fact]
    public void AnOpenDesignScreenOpensWhatSomeoneElsePublishes() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        DesignerViewModel design = counter.Station.Design();
        design.Start(null);
        design.SelectedZone = design.Zones[2];
        string element = design.SelectedZone.Id;
        await design.ComeBackAsync(); // Nothing newer.
        Assert.Empty(design.NewerNote);

        await counter.PublishDesign("\"name\": \"Product", "\"name\": \"Newer product");
        await design.ComeBackAsync(); // Just looked.
        Assert.DoesNotContain(design.Templates, t => t.Name.StartsWith("Newer ", StringComparison.Ordinal));

        counter.Later(MainViewModel.PickChecksAfter);
        await design.ComeBackAsync();
        Assert.StartsWith("Newer ", design.SelectedTemplate!.Name, StringComparison.Ordinal);
        Assert.Equal((Design, element), (design.SelectedTemplate.Id, design.SelectedZone!.Id));
        Assert.StartsWith("Opened the designs the desk published ", design.Status, StringComparison.Ordinal);
        Assert.Empty(design.NewerNote);
        Assert.False(design.IsDirty);
    });

    [Fact]
    public void ChangesHereAreKeptAndTheScreenSaysTheresAreThere() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        DesignerViewModel design = counter.Station.Design();
        design.Start(null);
        design.TemplateName = "Mine";
        await counter.PublishDesign("\"name\": \"Product", "\"name\": \"Newer product");

        await design.CheckPublishedAsync();
        Assert.Equal("Mine", design.SelectedTemplate!.Name);
        Assert.StartsWith("the desk published newer designs ", design.NewerNote, StringComparison.Ordinal);
        Assert.EndsWith(". Publish adds yours to them, and asks about any that you both changed.", design.NewerNote, StringComparison.Ordinal);

        // As it says: this one was, and theirs replaces it when theirs is kept.
        string? asked = null;
        design.Choose = (question, _, _) => { asked = question; return false; };
        await design.SaveCommand.ExecuteAsync(null);
        Assert.NotNull(asked);
        Assert.StartsWith("Newer ", design.SelectedTemplate!.Name, StringComparison.Ordinal);
        Assert.Empty(design.NewerNote);
    });

    [Fact]
    public void SomeoneInTheMiddleOfSomethingIsToldAndTheirsOpensOnceTheyAreDone() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        DesignerViewModel design = counter.Station.Design();
        design.Start(null);
        bool typing = true;
        design.InUse = () => typing;
        await counter.PublishDesign("\"name\": \"Product", "\"name\": \"Newer product");

        await design.CheckPublishedAsync();
        Assert.DoesNotContain(design.Templates, t => t.Name.StartsWith("Newer ", StringComparison.Ordinal));
        Assert.EndsWith(". Reload, under Designs, opens them.", design.NewerNote, StringComparison.Ordinal);

        design.IsDirty = true; // The field is left, and what was typed is a change.
        Assert.EndsWith("Publish adds yours to them, and asks about any that you both changed.", design.NewerNote, StringComparison.Ordinal);
        design.IsDirty = false;

        typing = false;
        await design.ComeBackAsync(); // Nothing is asked again: it is known already.
        Assert.StartsWith("Newer ", design.SelectedTemplate!.Name, StringComparison.Ordinal);
        Assert.Empty(design.NewerNote);
    });

    [Fact]
    public void ADesignFileChangedByHandIsNotLostToTheirs() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        DesignerViewModel design = counter.Station.Design();
        design.Start(null);
        string mine = Path.Combine(Path.GetDirectoryName(design.ConfigPath)!, "designs", "templates", Design + ".json");
        Sites.Edit(mine, "\"name\": \"Product", "\"name\": \"My product");
        await counter.PublishDesign("\"name\": \"Product", "\"name\": \"Newer product");

        await design.CheckPublishedAsync();
        Assert.StartsWith("My product", design.SelectedTemplate!.Name, StringComparison.Ordinal);
        Assert.EndsWith("Publish asks whose to keep.", design.SiteNote, StringComparison.Ordinal);
        Assert.EndsWith(", with your changes not yet published kept", design.Status, StringComparison.Ordinal);
    });

    [Fact]
    public void AFileInUseLeavesTheDesignsOnTheScreenWhole() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        Counter counter = await Counter.Open(temp);
        DesignerViewModel design = counter.Station.Design();
        design.Start(null);
        string work = Path.GetDirectoryName(design.ConfigPath)!;
        await counter.PublishDesign("\"name\": \"Product", "\"name\": \"Newer product");

        using (File.Open(design.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await design.CheckPublishedAsync();
            Assert.Contains("They could not be opened here yet: ", design.NewerNote, StringComparison.Ordinal);
            Assert.NotEmpty(design.Templates);
            Assert.True(File.Exists(Path.Combine(work, "designs", "templates", Design + ".json")));
        }

        // Not taken for changes made here, which Save would publish over theirs.
        await design.ReloadAsync();
        Assert.StartsWith("Newer ", design.SelectedTemplate!.Name, StringComparison.Ordinal);
        Assert.StartsWith("Editing the shared setup", design.SiteNote, StringComparison.Ordinal);
        Assert.Empty(design.NewerNote);
    });
}
