using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Gumption.Configuration;
using Gumption.Sharing;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// <c>null</c> written by hand in a site's files (D77): refused with the file and the place,
/// but where a setting has a meaning for it.
/// </summary>
public sealed class NullSettingTests
{
    private const string Optional = "null is no value for this setting: give it one, or take the setting out to have its default";
    private const string Required = "null is no value for this setting, which must have one";
    private const string Station = "stations/station.json";
    private const string Design = "designs/templates/product-4x6.json";

    [Theory]
    [InlineData(Station, "\"products\": {", "\"products\": { \"rules\": null,", "$.products.rules", Optional)]
    [InlineData(Station, "\"products\": {", "\"products\": { \"alsoShow\": [\"Dept\", null],", "$.products.alsoShow", "entry 2 is null: give it a value, or take it out")]
    [InlineData(Station, "\"products\": {", "\"products\": { \"include\": { \"Dept\": null },", "$.products.include", "\"Dept\" is null: give it a value, or take it out")]
    [InlineData(Station, "\"products\": {", "\"products\": { \"rules\": [{ \"step\": \"replace\", \"units\": null }],", "$.products.rules[0].units", Optional)]
    [InlineData(Station, "\"printer\": {", "\"printer\": { \"port\": null,", "$.printer.port", Optional)]
    [InlineData(Station, "\"printer\": {", "\"printer\": { \"language\": null,", "$.printer.language", Optional)]
    [InlineData(Station, "\"printer\": {", "\"printer\": { \"offsetX\": null,", "$.printer.offsetX", Optional)]
    [InlineData(Station, "\"id\": \"station\"", "\"id\": null", "$.id", Required)]
    [InlineData(Design, "\"zones\": [", "\"weightFormats\": null, \"zones\": [", "$.weightFormats", Optional)]
    [InlineData(Design, "\"zones\": [", "\"zones\": [ null,", "$.zones", "entry 1 is null: give it a value, or take it out")]
    public void ItIsRefusedWithTheFileAndThePlace(string file, string from, string to, string place, string message)
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        Sites.Edit(Path.Combine(site, file), from, to);

        ConfigIssue issue = ConfigLoader.Load(Path.Combine(site, SiteFolder.ConfigFileName)).Issues.First(i => i.Severity == IssueSeverity.Error);

        Assert.Equal(message, issue.Message);
        Assert.EndsWith($"{Path.GetFileName(file)} {place}", issue.Where, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileWithNothingElseInItIsSaid()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        File.WriteAllText(Path.Combine(site, Station), "null");

        ConfigIssue issue = ConfigLoader.Load(Path.Combine(site, SiteFolder.ConfigFileName)).Issues.First(i => i.Severity == IssueSeverity.Error);

        Assert.Equal((Station, "there is nothing in it"), (issue.Where, issue.Message));
    }

    [Fact]
    public void GumptionsOwnFileSaysItToo()
    {
        LoadResult loaded = ConfigLoader.Parse("""{ "updates": null }""", Path.GetTempPath(), "gumption.jsonc");

        ConfigIssue issue = Assert.Single(loaded.Issues);
        Assert.Equal(("gumption.jsonc $.updates", Optional), (issue.Where, issue.Message));
    }

    /// <summary>Where null turns something off, and leaving the setting out does not, it still does.</summary>
    [Fact]
    public void WhereItHasAMeaningItKeepsIt()
    {
        StationProfile station = JsonSerializer.Deserialize<StationProfile>(
            """
            { "id": "s", "name": "S", "template": "t", "printer": {}, "values": {},
              "products": { "offline": { "refuseAfterDays": null }, "facts": { "table": "facts.csv", "statusColumn": null } } }
            """,
            ConfigLoader.JsonOptions)!;

        Assert.Null(station.Products.Offline.RefuseAfterDays);
        Assert.Null(station.Products.Facts!.StatusColumn);
        Assert.Equal(7, new OfflineSpec().RefuseAfterDays);
        Assert.Equal("status", new FactsSpec { Table = "facts.csv" }.StatusColumn);
        Assert.Null(DesignStore.Clone(station).Products.Offline.RefuseAfterDays);
    }

    /// <summary>A choice misspelt is said as it was, with its place once.</summary>
    [Fact]
    public void AValueOfAnotherKindIsRefusedAsBefore()
    {
        JsonException wrong = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PrinterProfile>("""{ "output": "pgn" }""", ConfigLoader.JsonOptions));

        Assert.Equal("$.output", wrong.Path);
        Assert.StartsWith("The JSON value could not be converted to Gumption.Configuration.PrinterOutput. Path: $.output |", wrong.Message, StringComparison.Ordinal);
        Assert.Equal(8080, JsonSerializer.Deserialize<PrinterProfile>("""{ "port": 8080 }""", ConfigLoader.JsonOptions)!.Port);
    }

    /// <summary>A computer's own settings with null in them are damaged, so the copy kept of them is read (D62).</summary>
    [Fact]
    public void AComputersOwnSettingsAreReadFromTheirCopy()
    {
        using var temp = new TempFolder();
        string file = temp.File("settings.json");
        new LocalSettings { Station = "north", Printer = new PrinterProfile { Queue = "Labels" } }.Save(file);
        File.WriteAllText(file, """{ "station": "north", "printer": { "calibration": null } }""");

        LocalSettings settings = LocalSettings.Load(file, out string? error);

        Assert.Null(error);
        Assert.Equal("Labels", settings.Printer!.Queue);
        Assert.Contains(Optional, settings.Fault!.Why, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASiteWithItIsNotPublished()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        Sites.Edit(Path.Combine(site, Station), "\"products\": {", "\"products\": { \"rules\": null,");

        PublishResult result = await Sites.Publish(temp.File("share"), site, basedOn: null);

        Assert.Equal(PublishOutcome.Refused, result.Outcome);
        Assert.Contains($"{Station} $.products.rules: {Optional}", result.Message, StringComparison.Ordinal);
    }

    /// <summary>What is here already is copied as it is: a copy is no file someone wrote.</summary>
    [Fact]
    public void ACopyIsMadeOfWhateverIsThere()
    {
        var spec = new ProductSourceSpec { Path = null! };

        Assert.Null(DesignStore.Clone(spec).Path);
    }

    /// <summary>
    /// Every setting of every type a site's files, and a computer's own, are read into: null is
    /// refused unless the type says it may be null, and so is null in a list or a map.
    /// </summary>
    [Fact]
    public void EverySettingRefusesItUnlessItsTypeSaysOtherwise()
    {
        var seen = new HashSet<Type>();
        int refused = 0, taken = 0;
        Look(typeof(LabelConfig));
        Look(typeof(LocalSettings));
        Assert.True(seen.Count > 15 && refused > 80 && taken > 40, $"{seen.Count} types, {refused} settings refused null, {taken} took it");

        void Look(Type type)
        {
            foreach (Type part in type.IsGenericType ? type.GetGenericArguments() : [type])
            {
                if (part.Assembly != typeof(LabelConfig).Assembly || ConfigLoader.JsonOptions.GetTypeInfo(part) is not { Kind: JsonTypeInfoKind.Object } info || !seen.Add(part))
                {
                    continue;
                }

                foreach (JsonPropertyInfo property in info.Properties.Where(p => !p.IsExtensionData && p.Set is not null))
                {
                    var member = (PropertyInfo)property.AttributeProvider!;
                    string at = $"{part.Name}.{property.Name}", expected = property.IsRequired ? Required : Optional;
                    bool mayBeNull = new NullabilityInfoContext().Create(member).WriteState == NullabilityState.Nullable;
                    Assert.True((Problem(part, $$"""{ "{{property.Name}}": null }""") == expected) != mayBeNull, $"{at} {(mayBeNull ? "refuses" : "takes")} null");
                    _ = mayBeNull ? taken++ : refused++;

                    if (typeof(IDictionary).IsAssignableFrom(property.PropertyType))
                    {
                        Assert.Equal((at, "\"a\" is null: give it a value, or take it out"), (at, Problem(part, $$"""{ "{{property.Name}}": { "a": null } }""")));
                    }
                    else if (typeof(IList).IsAssignableFrom(property.PropertyType))
                    {
                        Assert.Equal((at, "entry 1 is null: give it a value, or take it out"), (at, Problem(part, $$"""{ "{{property.Name}}": [null] }""")));
                    }

                    Look(property.PropertyType);
                }
            }
        }

        static string? Problem(Type type, string json)
        {
            try
            {
                JsonSerializer.Deserialize(json, type, ConfigLoader.JsonOptions);
                return null;
            }
            catch (JsonException ex)
            {
                return ex.Message;
            }
        }
    }
}
