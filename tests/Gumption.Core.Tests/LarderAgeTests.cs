using System.Text.Json;
using System.Text.Json.Nodes;
using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// How old a file from Larder is (D86): as old as it says, however often it is read, since one
/// nobody makes any more reads as well as ever and has none of what was stopped since.
/// </summary>
public sealed class LarderAgeTests
{
    private static readonly DateTimeOffset Made = new(2027, 1, 15, 14, 30, 0, TimeSpan.Zero);

    private static LarderStore Store(DateTimeOffset? made = null) => new(f => f["madeAt"] = made ?? Made);

    private static FactsLoad Load(LarderStore store, DateTimeOffset now, OfflineSpec? policy = null) =>
        new OfflineFactsSource(ProductSources.Facts(store.Config, store.Station.Products)!, new FactsCopyStore(Path.Combine(store.Folder, "copy")), policy ?? new OfflineSpec(), new TestClock(now)).Load();

    [Fact]
    public void ReadingAFileAgainDoesNotMakeItNewer()
    {
        using LarderStore store = Store();

        Assert.Equal(Made, Load(store, Made.AddHours(1)).AsOf);
        FactsLoad week = Load(store, Made.AddDays(7));
        Assert.Equal((Made, null, null), (week.AsOf, week.CopyConfirmed, week.Hold));

        FactsLoad old = Load(store, Made.AddDays(8));
        Assert.Null(old.CopyConfirmed); // It was read, and holds all the same.
        Assert.Equal("Larder's file is 8 days old, more than the 7 days this setup allows, and what was stopped or corrected since is not known here; this station needs a newer one before printing", old.Hold);
        Assert.Null(Load(store, Made.AddDays(8), new OfflineSpec { RefuseAfterDays = null }).Hold);
        Assert.Null(Load(store, Made.AddDays(8), new OfflineSpec { RefuseAfterDays = 9 }).Hold);

        store.Write(f => f["madeAt"] = Made.AddDays(8));
        FactsLoad next = Load(store, Made.AddDays(8).AddHours(1));
        Assert.Equal((Made.AddDays(8), null), (next.AsOf, next.Hold));
    }

    /// <summary>The copy of it is as old as the file was, not as its last read.</summary>
    [Fact]
    public void TheCopyOfAFileIsAsOldAsTheFile()
    {
        using LarderStore store = Store();
        Load(store, Made.AddHours(20));
        File.Delete(store.Snapshot);

        FactsLoad copy = Load(store, Made.AddHours(30));

        Assert.Equal((Made, Made), (copy.AsOf, copy.CopyConfirmed));
        Assert.EndsWith("); printing from this station's copy, 30 h old", copy.Problems[0], StringComparison.Ordinal);
        Assert.Equal("facts: the copy is older than this setup's 24 h warning", copy.Problems[1]);
        Assert.NotNull(Load(store, Made.AddDays(7).AddMinutes(1)).Hold);
    }

    /// <summary>One dated ahead would never age by its date, so it is as old as its first read here.</summary>
    [Fact]
    public void AFileDatedAheadAgesFromItsFirstRead()
    {
        DateTimeOffset first = Made.AddDays(-30);
        using LarderStore store = Store();

        Assert.Equal(first, Load(store, first).AsOf);
        FactsLoad later = Load(store, first.AddDays(8));
        Assert.Equal(first, later.AsOf);
        Assert.NotNull(later.Hold);

        // Another file, dated ahead too, begins its own age.
        store.Write(f => f["madeAt"] = Made.AddHours(1));
        FactsLoad next = Load(store, first.AddDays(8));
        Assert.Equal((first.AddDays(8), null), (next.AsOf, next.Hold));
    }

    [Fact]
    public void WithNowhereToKeepACopyItIsAsOldAsItSays()
    {
        using LarderStore store = Store();
        File.WriteAllText(Path.Combine(store.Folder, "copy"), "a file where the folder would be");

        FactsLoad load = Load(store, Made.AddDays(8));

        Assert.Equal(Made, load.AsOf);
        Assert.NotNull(load.Hold);
        Assert.Contains(load.Problems, p => p.Contains("the offline copy could not be saved", StringComparison.Ordinal));
    }

    /// <summary>A table does not say when it was so, and is as old as its last read.</summary>
    [Fact]
    public void ATableIsAsOldAsItsLastRead()
    {
        using TempFolder dir = Fixture.Temp();
        var table = new FactsTableSource(new FactsSpec { Table = "t" }, Path.Combine(Fixture.Folder, "facts", "products.csv"), null);

        FactsLoad load = new OfflineFactsSource(table, new FactsCopyStore(dir.Path), new OfflineSpec(), new TestClock(Made.AddDays(90))).Load();

        Assert.Equal((Made.AddDays(90), null), (load.AsOf, load.Hold));
        Assert.Null(load.Copy.MadeAt);
    }

    /// <summary>What tells a station to load again is what the labels come from, and the file's date is none of it.</summary>
    [Fact]
    public void OnlyWhatTheLabelsComeFromIsAChange()
    {
        string Hash(Action<JsonNode>? change = null)
        {
            var file = LarderFile.Read(System.Text.Encoding.UTF8.GetBytes(LarderStore.Changed(change)));
            return FactsCopy.OfLarder("north.json", file, []).ContentHash();
        }

        Assert.Equal(Hash(), Hash(f => f["madeAt"] = Made.AddDays(3)));
        Assert.NotEqual(Hash(), Hash(f => f.Of("roasted-almonds")["stops"] = new JsonArray(new JsonObject
        {
            ["reason"] = "Recalled", ["since"] = "2027-01-15", ["versions"] = "all", ["shelfTags"] = "allowed",
        })));

        var unread = FactsCopy.OfLarder("north.json", null, ["north.json: not there"]);
        Assert.NotEqual(unread.ContentHash(), FactsCopy.OfLarder("north.json", null, ["north.json: for another store"]).ContentHash());
    }

    // ---- what is said ----

    [Theory]
    [InlineData(23, 24.0, 7.0, null)]
    [InlineData(25, 24.0, 7.0, "Larder's file is 25 h old, and what was stopped or corrected since is not known here. Labels are held after 7 days.")]
    [InlineData(25, 24.0, 1.5, "Larder's file is 25 h old, and what was stopped or corrected since is not known here. Labels are held after 1.5 days.")]
    [InlineData(25, 24.0, 1.0, "Larder's file is 25 h old, and what was stopped or corrected since is not known here. No label prints until this station has a newer one.")]
    [InlineData(13, 12.0, 1.0, "Larder's file is 13 h old, and what was stopped or corrected since is not known here. Labels are held after 1 day.")]
    [InlineData(25, 24.0, null, "Larder's file is 25 h old, and what was stopped or corrected since is not known here.")]
    [InlineData(25, null, 7.0, null)]
    [InlineData(200, null, 7.0, "Larder's file is 8 days old, and what was stopped or corrected since is not known here. No label prints until this station has a newer one.")]
    public void TheCounterSaysHowOldAFileIs(int hours, double? warn, double? refuse, string? said) =>
        Assert.Equal(said, OfflineFactsSource.Old(new OfflineSpec { WarnAfterHours = warn, RefuseAfterDays = refuse }, TimeSpan.FromHours(hours), larder: true));

    [Fact]
    public void ATableAndAListSayWhenTheyWereLastRead()
    {
        Assert.Equal("The product facts were last read 25 h ago, and what was corrected since is not on these labels. Labels are held after 7 days.",
            OfflineFactsSource.Old(new OfflineSpec(), TimeSpan.FromHours(25)));
        Assert.Equal("The product facts were last read 8 days ago, and what was corrected since is not on these labels. No label prints until they are read again.",
            OfflineFactsSource.Old(new OfflineSpec(), TimeSpan.FromDays(8)));
        Assert.Equal("The product list was last read 25 h ago, and a price or a name changed since is not on these labels. Labels are held after 2 days.",
            OfflineItemSource.Old(new OfflineSpec { RefuseAfterDays = 2 }, TimeSpan.FromHours(25)));
        Assert.Equal("The product list was last read 25 h ago, and a price or a name changed since is not on these labels. No label prints until it is read again.",
            OfflineItemSource.Old(new OfflineSpec { RefuseAfterDays = 1 }, TimeSpan.FromHours(25)));
        Assert.Null(OfflineItemSource.Old(new OfflineSpec(), TimeSpan.FromHours(23)));
    }

    /// <summary>Clocks differ by a little everywhere; what is past that is said, and the file is taken.</summary>
    [Theory]
    [InlineData(-60, false)]
    [InlineData(5, false)]
    [InlineData(6, true)]
    public void AFileDatedAheadSaysThatAClockIsWrong(int minutes, bool said)
    {
        string? ahead = OfflineFactsSource.Ahead(Made.AddMinutes(minutes), Made);

        Assert.Equal(said, ahead is not null);
        if (said)
        {
            Assert.StartsWith($"Larder's file is dated {Made.AddMinutes(minutes).LocalDateTime:MMM d, yyyy, h:mm tt}, ahead of this computer's clock", ahead, StringComparison.Ordinal);
        }

        Assert.Equal(said ? 1 : 0, OfflineFactsSource.Notes(new OfflineSpec(), Made.AddMinutes(minutes), Made).Count);
    }

    [Theory]
    [InlineData("checkMinutes", 1441, "must be from 1 to 1440 minutes")]
    [InlineData("warnAfterHours", 87601, "must be more than 0, and 87600 at most, or null to never warn")]
    [InlineData("refuseAfterDays", 3651, "must be more than 0, and 3650 at most, or null to never hold labels")]
    public void ATimeLongerThanAnyoneMeansIsAnError(string name, double value, string why)
    {
        using TempFolder dir = Fixture.Temp();
        LabelConfig config = Fixture.Load();
        OfflineSpec offline = config.Stations[0].Products.Offline;
        switch (name)
        {
            case "checkMinutes": offline.CheckMinutes = value; break;
            case "warnAfterHours": offline.WarnAfterHours = value; break;
            default: offline.RefuseAfterDays = value; break;
        }

        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Error && i.Where.EndsWith($"products.offline.{name}", StringComparison.Ordinal) && i.Message == why);
    }
}
