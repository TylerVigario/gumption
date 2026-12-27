using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Gumption.Configuration;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A setting this Gumption does not know (D23), misspelt or a newer Gumption's: said in the
/// configuration's check, and still in the file when it is saved.
/// </summary>
public sealed class UnknownSettingTests
{
    private const string Newer = "this Gumption knows no such setting, so it does nothing here; if a newer Gumption wrote it, update this one";

    [Fact]
    public void EachIsSaidWithWhereItIsAndTheNearestItMayMean()
    {
        using var temp = new TempFolder();
        string config = Site(temp);

        LoadResult loaded = ConfigLoader.Load(config);

        Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));
        Assert.Equal(
        [
            "newerThing: " + Newer,
            "branding.acent: " + Nearest("accent"),
            "stocks[4x6].newerFinish: " + Newer,
            "stations/station.json $.printer.calibration[4x6].newerNudge: " + Newer,
            "stations/station.json $.products.inclde: " + Nearest("include"),
            "stations/station.json $.products.rules[0].newerRule: " + Newer,
            "templates[plain].zones[name].face.newerTracking: " + Newer,
        ], Unknown(loaded));
    }

    /// <summary>
    /// Saved, copied or taken out of gumption.jsonc, a station and a design still have what a
    /// newer Gumption wrote in them: an older one that saves a shared site takes nothing away.
    /// </summary>
    [Fact]
    public void WhatANewerGumptionWroteIsStillThereWhenThisOneSaves()
    {
        using var temp = new TempFolder();
        string file = Site(temp);
        LabelConfig config = ConfigLoader.Load(file).Config!;
        string[] before = Unknown(ConfigLoader.Load(file));

        StationProfile station = config.Stations[0];
        station.Name = "Renamed";
        StationStore.Save(config, station);
        TemplateSpec template = config.Templates.Single(t => t.Id == "plain");
        template.Name = "Renamed";
        DesignStore.Save(config, template);
        DesignStore.Save(config, config.Stocks.Single(s => s.Id == "4x6"));

        LoadResult again = ConfigLoader.Load(file);
        Assert.Equal(("Renamed", "Renamed"), (again.Config!.Stations[0].Name, again.Config.Templates.Single(t => t.Id == "plain").Name));
        Assert.Equal(before, Unknown(again));
        Assert.Contains("\"dept\": \"^A é$\"", File.ReadAllText(station.SourceFile!), StringComparison.Ordinal);

        Assert.Equal(StationStore.Serialize(station), StationStore.Serialize(DesignStore.Clone(station)));
        Assert.Equal(DesignStore.Serialize(template), DesignStore.Serialize(DesignStore.Clone(template)));
    }

    /// <summary>A computer put back to an earlier Gumption keeps what the later one had set.</summary>
    [Fact]
    public void AComputersOwnSettingsKeepWhatANewerGumptionWrote()
    {
        using var temp = new TempFolder();
        string file = temp.File("settings.json");
        File.WriteAllText(file, """{ "station": "north", "newerChoice": "yes", "shared": { "newerTransport": 2 } }""");

        LocalSettings settings = LocalSettings.Load(file, out string? error);
        Assert.Null(error);
        settings.Station = "south";
        settings.Save(file);

        using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(file));
        Assert.Equal("south", saved.RootElement.GetProperty("station").GetString());
        Assert.Equal("yes", saved.RootElement.GetProperty("newerChoice").GetString());
        Assert.Equal(2, saved.RootElement.GetProperty("shared").GetProperty("newerTransport").GetInt32());
    }

    [Fact]
    public void AnEditorsSchemaIsNoSetting()
    {
        LoadResult loaded = ConfigLoader.Parse("""{ "$schema": "https://example.com/gumption.json", "branding": { "$schema": "x" } }""", Path.GetTempPath());

        Assert.Empty(Unknown(loaded));
    }

    /// <summary>Every type a site's files are read into has a place for what it does not know, in what reads them and in what writes them.</summary>
    [Fact]
    public void EveryPartOfASiteKeepsWhatItDoesNotKnow()
    {
        var seen = new HashSet<Type>();
        foreach (JsonSerializerOptions options in new[] { ConfigLoader.JsonOptions, DesignStore.WriteOptions, StationStore.WriteOptions })
        {
            seen.Clear();
            Look(options, typeof(LabelConfig), seen);
            Look(options, typeof(LocalSettings), seen);
            Assert.True(seen.Count > 15, $"only {seen.Count} types were looked at");
        }

        static void Look(JsonSerializerOptions options, Type type, HashSet<Type> seen)
        {
            foreach (Type part in type.IsGenericType ? type.GetGenericArguments() : [type])
            {
                if (part.Assembly != typeof(LabelConfig).Assembly || options.GetTypeInfo(part) is not { Kind: JsonTypeInfoKind.Object } info || !seen.Add(part))
                {
                    continue;
                }

                Assert.True(info.Properties.Any(p => p.IsExtensionData), $"{part.Name} loses a setting it does not know");
                foreach (JsonPropertyInfo property in info.Properties.Where(p => !p.IsExtensionData && p.Get is not null))
                {
                    Look(options, property.PropertyType, seen);
                }
            }
        }
    }

    private static string Nearest(string meant) => $"this Gumption knows no such setting, so it does nothing here; \"{meant}\" is the nearest it knows";

    private static string[] Unknown(LoadResult loaded) =>
        [.. loaded.Issues.Where(i => i.Message.Contains("knows no such setting", StringComparison.Ordinal))
            .Select(i => { Assert.Equal(IssueSeverity.Warning, i.Severity); return $"{i.Where}: {i.Message}"; })];

    /// <summary>A site with a setting it does not know in each kind of place: the site's own, a section, a stock, a station's list, rule and calibration, and a design's face.</summary>
    private static string Site(TempFolder temp)
    {
        Write("gumption.jsonc", """
            {
              "newerThing": [1, 2], // whatever it is
              "branding": { "acent": "#112233" },
              "designFolder": "designs",
              "defaultStation": "station"
            }
            """);
        Write("designs/stocks/4x6.json", """{ "id": "4x6", "width": "4in", "height": "6in", "newerFinish": "matte" }""");
        Write("designs/templates/plain.json", """
            {
              "id": "plain", "name": "Plain", "stock": "4x6",
              "zones": [ { "id": "name", "type": "text", "x": "0.2in", "y": "0.2in", "width": "3in", "height": "0.5in", "text": "{name}", "size": "12pt",
                           "face": { "family": "Arial", "newerTracking": 0.5 } } ]
            }
            """);
        Write("stations/station.json", """
            {
              "id": "station", "name": "Station", "template": "plain",
              "printer": { "outputFolder": "out", "calibration": { "4x6": { "newerNudge": 3 } } },
              "products": {
                "path": "items.csv",
                "inclde": { "dept": "^A é$" },
                "rules": [ { "step": "trim", "from": "name", "newerRule": true } ]
              }
            }
            """);
        Write("items.csv", "itemNumber,name\r\n1,One\r\n");
        return temp.File("gumption.jsonc");

        void Write(string path, string text)
        {
            string file = temp.File(path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
    }
}
