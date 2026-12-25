using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gumption.Configuration;
using Gumption.Sharing;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A published site names what it uses that an earlier Gumption would pass over, and print
/// another label without; a Gumption that does not know one keeps the setup it has, and
/// follows again once it is updated (D33).
/// </summary>
public sealed class SiteNeedsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Settings newer than 0.4.2 that change no label where they are passed over: without
    /// them staff may only date a label today.
    /// </summary>
    private static readonly string[] ChangeNoLabel = ["StationProfile.PackDaysBack", "StationProfile.PackDaysAhead"];

    /// <summary>
    /// Every setting is one 0.4.2 knew, or <see cref="SiteNeeds"/> says who needs it. A new
    /// setting fails this until it is put in one place or the other: does a label print
    /// otherwise at a station that passes over it?
    /// </summary>
    [Fact]
    public void EverySettingNewerThan042SaysWhetherAStationNeedsToKnowIt()
    {
        string[] then = File.ReadAllLines(Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "settings-0.4.2.txt"));
        Assert.True(then.Length > 150, "the settings 0.4.2 knew were not read");
        SortedSet<string> now = Settings();
        string[] said = [.. SiteNeeds.All.SelectMany(k => k.Settings), .. ChangeNoLabel];

        Assert.Empty(now.Except(then).Except(said));
        Assert.Empty(said.Except(now)); // one renamed or taken out
        Assert.Empty(said.Intersect(then));
        Assert.Equal(SiteNeeds.All.Count, SiteNeeds.All.Select(k => k.Need.Feature).Distinct().Count());
        Assert.Null(SiteNeeds.Problem([.. SiteNeeds.All.Select(k => k.Need)]));
    }

    [Theory]
    [InlineData("\"text\": \"{name}\"", "\"text\": \"<b>{name}</b>\", \"boldFace\": { \"family\": \"Arial\", \"weight\": \"Black\" }", "bold-runs")]
    [InlineData("\"text\": \"{name}\"", "\"text\": \"{name} {ask:Lot code}\"", "ask")]
    [InlineData("\"when\": \"{fixedWeight}\"", "\"when\": \"{ask:Lot code (optional)}\"", "ask")]
    [InlineData("\"text\": \"${price:0.00}\"", "\"text\": \"${totalPrice:0.00}\"", "weighed")]
    [InlineData("{netQuantity:upper lb-oz grams}", "{netQuantity:upper lb-decimal grams NO-MAN-WT}", "weighed")]
    [InlineData("\"text\": \"{name}\"", "\"text\": \"{barcodeDigits}\"", "barcode-price")]
    [InlineData("\"text\": \"{name}\"", "\"text\": \"212345{barcodePrice:5}\"", "barcode-price")]
    [InlineData("\"text\": \"{name}\"", "\"type\": \"nutritionFacts\"", "nutrition-facts")]
    [InlineData("\"text\": \"{name}\"", "\"text\": \"{name}\", \"boldFace\": { \"family\": \"Arial\" }", null)]
    public void WhatADesignUsesIsNamed(string from, string to, string? feature)
    {
        using TempFolder dir = Fixture.Temp();
        string design = Path.Combine(Site(dir), "designs", "templates", "standard.json");
        Sites.Edit(design, from, to);
        LabelConfig config = Fixture.Load();
        TemplateSpec changed = JsonSerializer.Deserialize<TemplateSpec>(File.ReadAllText(design), ConfigLoader.JsonOptions)!;
        config.Templates[config.Templates.FindIndex(t => t.Id == changed.Id)] = changed;

        Assert.Equal(feature is null ? [] : [feature], SiteNeeds.Of(config).Select(n => n.Feature));
    }

    [Fact]
    public void WhatAStationUsesIsNamed()
    {
        Assert.Empty(Named(_ => { }));
        Assert.Empty(Named(s => s.DateLabelLaws = []));
        Assert.Empty(Named(s => (s.PackDaysBack, s.PackDaysAhead) = (3, 1)));
        Assert.Equal(["date-label-laws"], Named(s => s.DateLabelLaws = ["US-CA"]));
        Assert.Equal(["include-any"], Named(s => s.Products.IncludeAny["name"] = "^Honey"));
        Assert.Equal(["weighed"], Named(s => s.Products.Columns["weighed"] = "by weight"));
        Assert.Equal(["excel-list"], Named(s => s.Products.ReadFile("items.xlsx")));

        static IEnumerable<string> Named(Action<StationProfile> change)
        {
            LabelConfig config = Fixture.Load();
            change(config.FindStation("south")!); // any station's
            return SiteNeeds.Of(config).Select(n => n.Feature);
        }
    }

    [Fact]
    public void NeedsReadAsASentence()
    {
        SiteNeed[] needs = [new("a", "bold words", "0.4.2"), new("b", "a question", "0.10.0"), new("c", "a filter", "0.9.1"), new("d", "a law", "0.4.2"), new("e", "a list", "0.4.2")];

        Assert.Equal("bold words", SiteNeeds.Words(needs[..1]));
        Assert.Equal("bold words and a question", SiteNeeds.Words(needs[..2]));
        Assert.Equal("bold words, a question, a filter, a law and 1 more", SiteNeeds.Words(needs));
        Assert.Equal("0.10.0", SiteNeeds.After(needs)); // not 0.9.1, which is only the later word
    }

    /// <summary>
    /// A site an earlier Gumption prints right is published as it always was. Once it is not,
    /// the pointer is in a format that one refuses, and whoever publishes is asked first, once.
    /// </summary>
    [Fact]
    public async Task AStationNotUpdatedIsLeftBehindOnlyWhenItMustBeAndWhoeverPublishesAgrees()
    {
        using TempFolder dir = Fixture.Temp();
        string share = Directory.CreateDirectory(dir.File("share")).FullName, site = Site(dir), pointer = Path.Combine(share, SitePointer.FileName);
        PublishResult first = await Sites.Publish(share, site, null);
        Assert.Equal(SitePointer.CurrentFormat, first.Pointer!.Format);
        Assert.DoesNotContain("needs", File.ReadAllText(pointer), StringComparison.Ordinal);

        Sites.Edit(Path.Combine(site, "gumption.jsonc"), "\"name\": \"North Store\",", "\"name\": \"North Store\", \"dateLabelLaws\": [\"US-CA\"],");
        PublishResult asked = await Sites.Publish(share, site, first.Pointer.Snapshot);
        Assert.Equal(PublishOutcome.LeavesOldBehind, asked.Outcome);
        Assert.Equal(
            "This setup now uses a state's law on date labels, which Gumption 0.4.2 and earlier do not know. A computer that follows it with one of those " +
            "keeps the setup it has until its Gumption is updated, and stops printing after 7 days.",
            asked.Message);
        Assert.Equal(first.Pointer.Snapshot, SitePointer.FromJson(File.ReadAllBytes(pointer)).Snapshot);

        PublishResult agreed = await Sites.Publish(share, site, first.Pointer.Snapshot, leaveOldBehind: true);
        Assert.Equal(PublishOutcome.Published, agreed.Outcome);
        SitePointer read = SitePointer.FromJson(File.ReadAllBytes(pointer));
        Assert.Equal(SitePointer.NeedsFormat, read.Format);
        Assert.Equal(["date-label-laws"], read.Needs!.Select(n => n.Feature));

        // Agreed to already: the next change is not asked about, and one that needs nothing is for every station again.
        Sites.Edit(Path.Combine(site, "gumption.jsonc"), "North Store\", \"dateLabelLaws", "North Shop\", \"dateLabelLaws");
        PublishResult next = await Sites.Publish(share, site, agreed.Pointer!.Snapshot);
        Assert.Equal(PublishOutcome.Published, next.Outcome);
        Sites.Edit(Path.Combine(site, "gumption.jsonc"), " \"dateLabelLaws\": [\"US-CA\"],", string.Empty);
        Assert.Equal(SitePointer.CurrentFormat, (await Sites.Publish(share, site, next.Pointer!.Snapshot)).Pointer!.Format);
    }

    [Fact]
    public async Task AStationWithoutWhatASiteNeedsKeepsItsSetupAndCannotPublishOverIt()
    {
        using TempFolder dir = Fixture.Temp();
        string share = Directory.CreateDirectory(dir.File("share")).FullName, site = Site(dir), current = Path.Combine(share, SitePointer.FileName);
        PublishResult first = await Sites.Publish(share, site, null);
        var station = new SiteFollower(dir.File("station"), Sites.Folder(share));
        Assert.Equal(FollowOutcome.Installed, (await station.RefreshAsync(Ct)).Outcome);

        // A later Gumption publishes. Its snapshot is not even there to fetch: it is not asked for.
        SitePointer newer = first.Pointer! with
        {
            Format = SitePointer.NeedsFormat,
            Snapshot = "snapshots/site-20990101T000000Z-aaaaaaaaaaaa.zip",
            BasedOn = first.Pointer!.Snapshot,
            Published = first.Pointer.Published.AddMinutes(1),
            Needs = [SiteNeeds.All[0].Need, new SiteNeed("holograms", "holograms", "0.9.0")],
        };
        File.WriteAllBytes(current, newer.ToJson());

        FollowResult refused = await station.RefreshAsync(Ct);
        Assert.Equal(FollowOutcome.Refused, refused.Outcome);
        Assert.Equal($"not installed: it uses holograms, which {BuildInfo.Name} on this computer does not know; it is installed once Gumption here is updated", refused.Problem);
        Assert.Equal(first.Pointer.Snapshot, station.State.Installed!.Snapshot);
        Assert.True(ConfigLoader.Load(station.InstalledConfig!).Ok);

        foreach (bool replaceTheirs in new[] { false, true })
        {
            PublishResult over = await Sites.Publish(share, site, first.Pointer.Snapshot, replaceTheirs: replaceTheirs, leaveOldBehind: true);
            Assert.Equal(PublishOutcome.Refused, over.Outcome);
            Assert.Contains("a newer Gumption published the setup at", over.Message, StringComparison.Ordinal);
            Assert.Contains("update Gumption here first", over.Message, StringComparison.Ordinal);
        }

        Assert.Equal(newer.Snapshot, SitePointer.FromJson(File.ReadAllBytes(current)).Snapshot);
    }

    /// <summary>
    /// A station remembers what it refused, so as not to fetch it at every check. A Gumption
    /// updated since, or a font installed, may take it: it is tried once more after a start.
    /// </summary>
    [Fact]
    public async Task WhatWasRefusedBeforeGumptionWasUpdatedIsTriedAgainOnce()
    {
        using TempFolder dir = Fixture.Temp();
        string share = Directory.CreateDirectory(dir.File("share")).FullName, site = Site(dir), machine = dir.File("station");
        PublishResult first = await Sites.Publish(share, site, null);
        Assert.Equal(FollowOutcome.Installed, (await Started().RefreshAsync(Ct)).Outcome);
        Sites.Edit(Path.Combine(site, "gumption.jsonc"), "North Store", "North Shop");
        PublishResult second = await Sites.Publish(share, site, first.Pointer!.Snapshot);

        // As an earlier Gumption leaves it, having refused what this one reads.
        string state = Path.Combine(machine, "shared", "state.json");
        Dictionary<string, object?> kept = JsonSerializer.Deserialize<Dictionary<string, object?>>(File.ReadAllBytes(state))!;
        kept["refused"] = second.Pointer!.Snapshot;
        kept["refusal"] = kept["problem"] = "not installed: the setup has 1 error on this computer";
        File.WriteAllBytes(state, JsonSerializer.SerializeToUtf8Bytes(kept));

        SiteFollower updated = Started();
        Assert.Equal(FollowOutcome.Installed, (await updated.RefreshAsync(Ct)).Outcome);
        Assert.Null(updated.State.Refused);
        Assert.Null(updated.State.Problem);

        // Refused by this one too, it is fetched once for each start and no more.
        string snapshot = Path.Combine(share, second.Pointer.Snapshot);
        File.WriteAllBytes(Path.Combine(share, SitePointer.FileName), (second.Pointer with { Sha256 = new string('0', 64), Published = second.Pointer.Published.AddMinutes(1), BasedOn = second.Pointer.Snapshot }).ToJson());
        Assert.Equal(FollowOutcome.Refused, (await updated.RefreshAsync(Ct)).Outcome);
        byte[] zip = File.ReadAllBytes(snapshot);
        File.Delete(snapshot);
        Assert.Equal(FollowOutcome.Refused, (await updated.RefreshAsync(Ct)).Outcome);
        Assert.Equal(FollowOutcome.Unreachable, (await Started().RefreshAsync(Ct)).Outcome); // looked for again
        File.WriteAllBytes(snapshot, zip);
        Assert.Equal(FollowOutcome.Refused, (await Started().RefreshAsync(Ct)).Outcome);

        SiteFollower Started() => new(machine, Sites.Folder(share), refusedThisRun: new ConcurrentDictionary<string, string>());
    }

    [Theory]
    [InlineData("gumption.site/3", "[]", "if a newer Gumption published it, update Gumption here")]
    [InlineData("gumption.site/2", "null", "does not say what the setup needs")]
    [InlineData("gumption.site/2", "[]", "does not say what the setup needs")]
    [InlineData("gumption.site/2", "[null]", "does not say what the setup needs")]
    [InlineData("gumption.site/2", "[{ \"feature\": \"x\", \"after\": \"0.4.2\" }]", "does not say what the setup needs")]
    [InlineData("gumption.site/2", "[{ \"feature\": \"x\", \"what\": \"two\\nlines\", \"after\": \"0.4.2\" }]", "does not say what the setup needs")]
    [InlineData("gumption.site/2", "[{ \"feature\": \"Not A Name\", \"what\": \"x\", \"after\": \"0.4.2\" }]", "does not say what the setup needs")]
    [InlineData("gumption.site/2", "[{ \"feature\": \"x\", \"what\": \"x\", \"after\": \"soon\" }]", "does not say what the setup needs")]
    public void APointerGumptionWouldNotHaveWrittenIsRefused(string format, string needs, string why)
    {
        string json = $$"""
            { "format": "{{format}}", "snapshot": "snapshots/site-1.zip", "sha256": "{{new string('a', 64)}}", "size": 10, "contentId": "id", "published": "2026-12-25T00:00:00+00:00", "by": "desk", "needs": {{needs}} }
            """;

        InvalidDataException ex = Assert.Throws<InvalidDataException>(() => SitePointer.FromJson(System.Text.Encoding.UTF8.GetBytes(json)));

        Assert.Contains(why, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>A copy of the made-up two stores, which use nothing newer than 0.4.2.</summary>
    private static string Site(TempFolder dir)
    {
        string site = dir.File("site");
        foreach (string file in Directory.EnumerateFiles(Fixture.Folder, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(site, Path.GetRelativePath(Fixture.Folder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        return site;
    }

    /// <summary>Every setting of a site, as <c>Type.Property</c>, and every value of its choices, as <c>Enum=Value</c>.</summary>
    private static SortedSet<string> Settings()
    {
        var seen = new HashSet<Type>();
        var found = new SortedSet<string>(StringComparer.Ordinal);
        Walk(typeof(LabelConfig));
        return found;

        void Walk(Type type)
        {
            Type t = Nullable.GetUnderlyingType(type) ?? type;
            foreach (Type part in t.IsArray ? [t.GetElementType()!] : t.IsGenericType ? t.GetGenericArguments() : [])
            {
                Walk(part);
            }

            if (t.IsArray || t.IsGenericType || t.Assembly != typeof(LabelConfig).Assembly || !seen.Add(t))
            {
                return;
            }

            if (t.IsEnum)
            {
                found.UnionWith(Enum.GetNames(t).Select(n => $"{t.Name}={n}"));
                return;
            }

            foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetCustomAttribute<JsonIgnoreAttribute>() is { Condition: JsonIgnoreCondition.Always } || (!p.CanWrite && !typeof(IEnumerable).IsAssignableFrom(p.PropertyType)))
                {
                    continue;
                }

                found.Add($"{t.Name}.{p.Name}");
                Walk(p.PropertyType);
            }
        }
    }
}
