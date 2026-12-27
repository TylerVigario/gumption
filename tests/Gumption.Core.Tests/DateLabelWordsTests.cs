using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// The words a design prints beside <c>{bestBy}</c> are held to the law of each state the
/// station names, and a date that would be left off a label is said (D24).
/// </summary>
public sealed class DateLabelWordsTests
{
    private static readonly DateTime Packed = new(2026, 12, 24);
    private static readonly DateTime Packed2028 = new(2028, 7, 1);

    private static (LabelConfig Config, StationProfile Station, TemplateSpec Template) Standard(string text, params string[]? laws)
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec template = config.FindTemplate("standard")!;
        station.DateLabelLaws = laws is null ? null : [.. laws];

        // Room for the longest words, so that a refusal is the words' and never the fit's.
        ZoneSpec datecode = template.Zones.Single(z => z.Id == "datecode");
        datecode.Text = text;
        datecode.X = Length.Zero;
        datecode.Width = template.Stock.Width;
        datecode.Height = Length.FromInches(1);
        datecode.BoldFace = new FaceConfig { Family = "Arial", Weight = "Bold", ExpectFile = "arialbd.ttf" };
        return (config, station, template);
    }

    private static Product Almonds(string? shelfLifeDays = "90", string? exception = null)
    {
        var fields = new Dictionary<string, string>
        {
            ["name"] = "Roasted Almonds",
            ["price"] = "7.99",
            ["uom"] = "FW",
            ["fixedWeight"] = "7",
            ["ingredients"] = "Almonds, sea salt",
            ["allergens"] = "Contains almonds",
        };
        if (shelfLifeDays is not null)
        {
            fields["shelfLifeDays"] = shelfLifeDays;
        }

        if (exception is not null)
        {
            fields["dateException"] = exception;
        }

        return Product.FromFields("100001", fields);
    }

    private static ZoneOutcome Datecode(string text, string[]? laws, Product? product = null, DateTime? packed = null)
    {
        var (config, station, template) = Standard(text, laws);
        return new LabelRenderer(config).Render(station, template, product ?? Almonds(), packed ?? Packed).Zones.Single(z => z.ZoneId == "datecode");
    }

    private static PreflightRow Preflighted(string text, string[]? laws, Product? product = null, DateTime? packed = null)
    {
        var (config, station, template) = Standard(text, laws);
        return Assert.Single(Preflight.Run(config, station, [product ?? Almonds()], template, packed ?? Packed));
    }

    [Theory]
    [InlineData("BEST if Used by {bestBy:MM/dd/yy}")]
    [InlineData("Best if Used or Frozen by: {bestBy:MM/dd/yy}")]
    [InlineData("USE by {bestBy:MM/dd/yy}")]
    [InlineData("Use by or Freeze by\n{bestBy:MM/dd/yy}")]
    [InlineData("<b>BEST if Used by</b> {bestBy:MM/dd/yy}")]
    [InlineData("BEST if\nUsed by {bestBy:MM/dd/yy}")]
    [InlineData("Packed {packDate:MM/dd/yy} BEST if Used by {bestBy:MM/dd/yy}")]
    [InlineData("Keep cool. USE by { bestBy }")]
    public void CaliforniasWordsPrint(string text)
    {
        ZoneOutcome datecode = Datecode(text, ["US-CA"]);
        Assert.True(datecode.Status == ZoneStatus.Drawn, datecode.Detail);
    }

    [Theory]
    [InlineData("Best by {bestBy:MM/dd/yy}", "\"Best by\" is before the date; California's law takes \"BEST if Used by\", ")]
    [InlineData("BEST IF USED BY {bestBy:MM/dd/yy}", "\"BEST IF USED BY\" is before the date; ")]
    [InlineData("Best if Use by {bestBy:MM/dd/yy}", "\"Best if Use by\" is before the date; ")]
    [InlineData("Packed {packDate:MM/dd/yy}\nExp. {bestBy:MM/dd/yy}", "\"Exp.\" is before the date; ")]
    [InlineData("BEST if Used by {bestBy:MM/dd/yy} Expires {bestBy:MM/dd/yy}", "Expires\" is before the date; ")]
    [InlineData("{name} USE by {bestBy:MM/dd/yy}", "in those letters; start a line with them (")]
    [InlineData("{bestBy:MM/dd/yy}", "the date has no words before it; ")]
    [InlineData("BB {bestBy:MM/dd/yy}", "; BB and UB are only for a product whose dateException the law allows them for, such as too small (")]
    public void OtherWordsAreRefusedNamingTheOnesToUse(string text, string said)
    {
        ZoneOutcome datecode = Datecode(text, ["US-CA"]);
        Assert.Equal(ZoneStatus.Refused, datecode.Status);
        Assert.Contains(said, datecode.Detail, StringComparison.Ordinal);
        Assert.Contains("\"USE by\", \"USE by or Freeze by\", \"Use by\" or \"Use by or Freeze by\" for safety", datecode.Detail, StringComparison.Ordinal);
        Assert.EndsWith("(Cal. Food & Agric. Code 82001(a)(1); Cal. Food & Agric. Code 82001(a)(2))", datecode.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Sell by {bestBy:MM/dd/yy}")]
    [InlineData("SELL-BY {packDate:MM/dd/yy}")]
    [InlineData("BEST if Used by {bestBy:MM/dd/yy}\nsell\nby Friday")]
    public void SellByIsRefusedWhateverDateItIsBeside(string text)
    {
        ZoneOutcome datecode = Datecode(text, ["US-CA"]);
        Assert.Equal(ZoneStatus.Refused, datecode.Status);
        Assert.Equal("it says \"sell by\", which California's law refuses on food (Cal. Food & Agric. Code 82001(b)(2))", datecode.Detail);
    }

    /// <summary>A station that has not said, or says neither, prints as it did: no law Gumption holds is known to apply.</summary>
    [Fact]
    public void WordsAreCheckedOnlyForTheStatesNamed()
    {
        Assert.Equal(ZoneStatus.Drawn, Datecode("Sell by {bestBy:MM/dd/yy}", null).Status);
        Assert.Equal(ZoneStatus.Drawn, Datecode("Sell by {bestBy:MM/dd/yy}", []).Status);
        Assert.Equal(ZoneStatus.Drawn, Datecode("Packed {packDate:MM/dd/yy}", ["US-CA"]).Status);
    }

    [Fact]
    public void ACaptionInAnElementOfItsOwnGivesTheDateItsWords()
    {
        var (config, station, template) = Standard("{bestBy:MM/dd/yy}", "US-CA");
        ZoneSpec caption = DesignStore.Clone(template.Zones.Single(z => z.Id == "datecode"));
        caption.Id = "caption";
        caption.Text = "BEST if\nUsed by:";
        template.Zones.Add(caption);
        ZoneStatus Status() => new LabelRenderer(config).Render(station, template, Almonds(), Packed).Zones.Single(z => z.ZoneId == "datecode").Status;

        Assert.Equal(ZoneStatus.Drawn, Status());
        caption.When = "no";
        Assert.Equal(ZoneStatus.Refused, Status());
        caption.When = null;
        caption.Text = "Best by";
        Assert.Equal(ZoneStatus.Refused, Status());
    }

    [Theory]
    [InlineData("BB", "too small", "US-CA", true)]
    [InlineData("UB", "Too Small", "US-CA", true)]
    [InlineData("BB", "beverage", "US-CA", true)]
    [InlineData("UB", "beverage", "US-CA", false)]
    [InlineData("BB", "too small", "US-NY", true)]
    [InlineData("BB", "beverage", "US-NY", false)]
    [InlineData("Sell by", "eggs", "US-CA", true)]
    [InlineData("Sell by", "eggs", "US-NY", false)]
    [InlineData("Best by", "wine or spirits", "US-CA", false)]
    [InlineData("Best by", "wine or spirits", "US-NY", true)]
    public void AProductsExceptionIsEachStatesOwn(string words, string exception, string law, bool prints) =>
        Assert.Equal(
            prints ? ZoneStatus.Drawn : ZoneStatus.Refused,
            Datecode($"{words} {{bestBy:MM/dd/yy}}", [law], Almonds(exception: exception), Packed2028).Status);

    [Fact]
    public void AnExceptionNoLawHasIsRefusedNamingThem()
    {
        ZoneOutcome datecode = Datecode("USE by {bestBy:MM/dd/yy}", ["US-CA"], Almonds(exception: "small"));
        Assert.Equal(ZoneStatus.Refused, datecode.Status);
        Assert.Equal(
            "dateException is \"small\": too small, beverage, infant formula, eggs, beer, dietary supplement, shellfish or wine or spirits",
            datecode.Detail);
    }

    [Fact]
    public void ALabelSoldInTwoStatesTakesWordsBothHave()
    {
        string[] both = ["US-CA", "us-ny"];
        Assert.Equal(ZoneStatus.Drawn, Datecode("BEST if Used by {bestBy:MM/dd/yy}", both, packed: Packed2028).Status);

        ZoneOutcome mixed = Datecode("Best if Used by {bestBy:MM/dd/yy}", both, packed: Packed2028);
        Assert.Equal(ZoneStatus.Refused, mixed.Status);
        Assert.Contains(
            "the laws of California and New York together take \"BEST if Used by\" or \"BEST if Used or Frozen by\" for quality, or \"USE by\" or \"USE by or Freeze by\" for safety",
            mixed.Detail, StringComparison.Ordinal);
    }

    /// <summary>A law signed and not started prints the label, and the preflight says what is coming.</summary>
    [Fact]
    public void ALawNotStartedYetIsAFindingAndThenARefusal()
    {
        const string Text = "Best by {bestBy:MM/dd/yy}";
        PreflightRow before = Preflighted(Text, ["US-NY"], packed: Packed2028.AddDays(-1));
        Assert.Equal(PreflightStatus.Review, before.Status);
        Assert.Contains(before.Findings, f => f.StartsWith("datecode: refused for food made from 2028-07-01: \"Best by\" is before the date; New York's law takes ", StringComparison.Ordinal));

        Assert.Equal(PreflightStatus.Blocked, Preflighted(Text, ["US-NY"], packed: Packed2028).Status);
        Assert.DoesNotContain(Preflighted("BEST if Used by {bestBy:MM/dd/yy}", ["US-NY"]).Findings, f => f.Contains("2028", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("N/A")]
    [InlineData("-3")]
    [InlineData("90 days")]
    [InlineData("NaN")]
    public void AShelfLifeThatIsNotDaysIsRefusedNotLeftOff(string days)
    {
        ZoneOutcome datecode = Datecode("BEST if Used by {bestBy:MM/dd/yy}", null, Almonds(days));
        Assert.Equal(ZoneStatus.Refused, datecode.Status);
        Assert.Equal($"shelfLifeDays is \"{days}\": a number of days, such as 90, or 0 for no date", datecode.Detail);
    }

    [Fact]
    public void AProductWithNoShelfLifeIsSaidUnlessItIsZeroOrTheDesignLeavesTheLineOut()
    {
        const string Text = "Packed {packDate:MM/dd/yy}\nBEST if Used by {bestBy:MM/dd/yy}";
        static bool Said(PreflightRow row) => row.Findings.Any(f => f.StartsWith("datecode: no shelfLifeDays for this product, so its {bestBy} date does not print", StringComparison.Ordinal));

        Assert.True(Said(Preflighted(Text, null, Almonds(null))));
        Assert.True(Said(Preflighted("BEST if Used by {bestBy:MM/dd/yy}", null, Almonds(" "))));
        Assert.False(Said(Preflighted(Text, null, Almonds("0"))));
        Assert.False(Said(Preflighted(Text, null, Almonds())));
        Assert.Equal("Packed 12/24/26", Datecode(Text, ["US-CA"], Almonds("0")).Text);

        var (config, station, template) = Standard(Text, null);
        template.Zones.Single(z => z.Id == "datecode").When = "{shelfLifeDays}";
        Assert.False(Said(Assert.Single(Preflight.Run(config, station, [Almonds(null)], template, Packed))));
    }

    [Fact]
    public void AStationThatHasNotSaidIsWarnedOnlyWhileADesignItPrintsHasADate()
    {
        const string Where = "stations[north].dateLabelLaws";
        static ConfigIssue[] Issues(string text, params string[]? laws) =>
            [.. ConfigLoader.Validate(Standard(text, laws).Config).Where(i => i.Where == Where)];

        ConfigIssue unsaid = Assert.Single(Issues("BEST if Used by {bestBy:MM/dd/yy}", null));
        Assert.Equal(IssueSeverity.Warning, unsaid.Severity);
        Assert.Contains("so the words are not checked: \"US-CA\" (California) and \"US-NY\" (New York), whichever apply, or [] for neither", unsaid.Message, StringComparison.Ordinal);
        Assert.Single(Issues("Sell by {packDate:MM/dd/yy}", null));

        Assert.Empty(Issues("Packed {packDate:MM/dd/yy}", null));
        Assert.Empty(Issues("BEST if Used by {bestBy:MM/dd/yy}"));
        Assert.Empty(Issues("BEST if Used by {bestBy:MM/dd/yy}", "US-CA"));

        ConfigIssue unknown = Assert.Single(Issues("Packed {packDate:MM/dd/yy}", "US-CA", "California"));
        Assert.Equal(IssueSeverity.Error, unknown.Severity);
        Assert.StartsWith("\"California\" is not a state whose date-label law Gumption holds: \"US-CA\" (California)", unknown.Message, StringComparison.Ordinal);
    }
}
