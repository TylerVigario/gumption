using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Gumption.Typography;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// Bold runs in a text zone's template (D21): <c>&lt;b&gt;...&lt;/b&gt;</c> in the design
/// prints in its bold face, and nothing in a field's value makes text bold.
/// </summary>
public sealed class BoldRunTests
{
    private const string Arial = """{ "family": "Arial", "expectFile": "arial.ttf" }""";
    private const string ArialBold = """{ "family": "Arial", "weight": "Bold", "expectFile": "arialbd.ttf" }""";

    private static FaceConfig Face(string family, string weight, string file) =>
        new() { Family = family, Weight = weight, ExpectFile = file };

    private static (string Text, IReadOnlyList<TextSpan> Bold) Expand(string template, Dictionary<string, string> fields)
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        var context = new FieldContext(Product.FromFields("1", fields), station, config.FindTemplate(station.Template)!, DateTime.Today);
        return BoldRuns.Split(FieldFormatter.ExpandText(template, context));
    }

    [Fact]
    public void ARunInTheTemplateIsMarkedAndItsTagsDoNotPrint()
    {
        var (text, bold) = Expand("<b>WARNING:</b> Can expose you to {chemical}.", new() { ["chemical"] = "lead" });

        Assert.Equal("WARNING: Can expose you to lead.", text);
        Assert.Equal([new TextSpan(0, 8)], bold);
    }

    [Fact]
    public void AFieldsValueIsPrintedAsItIsAndNeverMakesARun()
    {
        var (text, bold) = Expand("{name}", new() { ["name"] = "Nuts <b>bold</b> \uE000x\uE001" });

        Assert.Equal("Nuts <b>bold</b> x", text);
        Assert.Empty(bold);
    }

    [Fact]
    public void AFieldInsideARunPrintsInItWhole()
    {
        var (text, bold) = Expand("<b>{signal}</b> {body}", new() { ["signal"] = "CA WARNING:", ["body"] = "See the sign." });

        Assert.Equal("CA WARNING: See the sign.", text);
        Assert.Equal([new TextSpan(0, 11)], bold);
    }

    [Fact]
    public void AnEmptyRunLeavesNoSpaceAndALineOfEmptyFieldsIsLeftOut()
    {
        var (text, bold) = Expand("<b>{signal}</b> {body}\n<b>WARNING:</b> {warning}", new() { ["body"] = "Roasted." });

        Assert.Equal("Roasted.", text);
        Assert.Empty(bold);
    }

    [Theory]
    [InlineData("<b>WARNING:", "does not close it")]
    [InlineData("WARNING:</b>", "did not open")]
    [InlineData("<b>a <b>b</b></b>", "inside another")]
    [InlineData("<b>WARNING:\nCan expose</b>", "line 1")]
    public void ARunThatDoesNotCloseOnItsLineIsAnError(string template, string expected)
    {
        Assert.Contains(expected, BoldRuns.Problem(template), StringComparison.Ordinal);
    }

    [Fact]
    public void TheBoldButtonPutsWhatIsSelectedInARunAndTakesItOutAgain()
    {
        Assert.Equal(("<b>WARNING:</b> x", 0, 15), BoldRuns.Wrap("WARNING: x", 0, 8));
        Assert.Equal(("WARNING: x", 0, 8), BoldRuns.Wrap("<b>WARNING:</b> x", 0, 15));
        Assert.Equal(("<b></b>WARNING: x", 3, 0), BoldRuns.Wrap("WARNING: x", 0, 0));
    }

    [Fact]
    public void ARunIsMadeForEachLineSelectedAndNeverInsideAnother()
    {
        (string lines, _, _) = BoldRuns.Wrap("a\nb\r\nc", 0, 6);
        Assert.Equal("<b>a</b>\n<b>b</b>\r\n<b>c</b>", lines);
        Assert.Null(BoldRuns.Problem(lines));

        // A selection with a tag in it loses its tags rather than gaining a run around one.
        (string mixed, int at, int count) = BoldRuns.Wrap("<b>a</b> b c", 0, 10);
        Assert.Equal("a b c", mixed);
        Assert.Equal((0, 3), (at, count));
    }

    [Fact]
    public void TagsAreReadInEitherCaseAndPlainLeavesThemOut()
    {
        Assert.Null(BoldRuns.Problem("<B>WARNING:</B> x"));
        Assert.Equal("WARNING: x", BoldRuns.Plain("<B>WARNING:</B> x"));
    }

    [Fact]
    public void ARunWithNoBoldFaceIsWarnedOfAndAnUnclosedOneIsAnError()
    {
        var warned = ConfigurationTests.ValidateZone($$"""{ "id": "w", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "<b>WARNING:</b> {warning}", "regulated": true, "face": {{Arial}} }""");
        ConfigIssue issue = Assert.Single(warned, i => i.Where.EndsWith(".boldFace", StringComparison.Ordinal));
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Contains("give boldFace", issue.Message, StringComparison.Ordinal);

        var unclosed = ConfigurationTests.ValidateZone($$"""{ "id": "w", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "<b>WARNING: {warning}", "regulated": true, "face": {{Arial}}, "boldFace": {{ArialBold}} }""");
        Assert.Contains(unclosed, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".text", StringComparison.Ordinal));
    }

    [Fact]
    public void ABoldFaceIsHeldAsTheFaceIsAndNotedWhereNothingUsesIt()
    {
        var fine = ConfigurationTests.ValidateZone($$"""{ "id": "w", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "<b>WARNING:</b> {warning}", "regulated": true, "face": {{Arial}}, "boldFace": {{ArialBold}} }""");
        Assert.DoesNotContain(fine, i => i.Where.Contains("boldFace", StringComparison.Ordinal));

        var fallback = ConfigurationTests.ValidateZone($$"""{ "id": "w", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "<b>WARNING:</b> {warning}", "regulated": true, "face": {{Arial}}, "boldFace": { "family": "Arial", "weight": "Bold", "fallback": {{Arial}} } }""");
        Assert.Contains(fallback, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".boldFace.fallback", StringComparison.Ordinal));

        var unused = ConfigurationTests.ValidateZone($$"""{ "id": "w", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "WARNING: {warning}", "regulated": true, "face": {{Arial}}, "boldFace": {{ArialBold}} }""");
        Assert.Contains(unused, i => i.Severity == IssueSeverity.Warning && i.Message.Contains("not used", StringComparison.Ordinal));
    }

    private static LabelRender Render(string text, FaceConfig? boldFace, FaceConfig? face = null, Dictionary<string, string>? fields = null)
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec template = config.FindTemplate(station.Template)!;
        template.Zones.Add(new ZoneSpec
        {
            Id = "warning",
            X = Length.Parse("0.1in"),
            Y = Length.Parse("3.6in"),
            Width = Length.Parse("2.8in"),
            Height = Length.Parse("1.2in"),
            Text = text,
            Face = face ?? Face("Arial", "Normal", "arial.ttf"),
            BoldFace = boldFace,
            Regulated = true,
        });
        Product product = Product.FromFields("1", fields ?? new() { ["name"] = "Test", ["chemical"] = "lead" });
        return new LabelRenderer(config).Render(station, template, product, DateTime.Today);
    }

    [Fact]
    public void ARunPrintsInTheBoldFace()
    {
        LabelRender plain = Render("WARNING: Can expose you to {chemical}.", null);
        LabelRender bold = Render("<b>WARNING:</b> Can expose you to {chemical}.", Face("Arial", "Bold", "arialbd.ttf"));

        ZoneOutcome zone = bold.Zones.Single(z => z.ZoneId == "warning");
        Assert.Equal(ZoneStatus.Drawn, zone.Status);
        Assert.Equal("WARNING: Can expose you to lead.", zone.Text);
        Assert.Equal(plain.Zones.Single(z => z.ZoneId == "warning").Size, zone.Size);
        Assert.True(bold.Bitmap!.BlackDots() > plain.Bitmap!.BlackDots(), "the run is no heavier than plain text");
    }

    [Fact]
    public void ARunWithNoBoldFaceRefusesTheLabelAndSaysWhatToGive()
    {
        LabelRender r = Render("<b>WARNING:</b> Can expose you to {chemical}.", null);

        Assert.False(r.Printable);
        ZoneOutcome zone = r.Zones.Single(z => z.ZoneId == "warning");
        Assert.Equal(ZoneStatus.Refused, zone.Status);
        Assert.Contains("bold face", zone.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFloorIsTheHigherOfTheTwoFacesEachForItsOwnLetters()
    {
        // Times New Roman's lowercase is shorter than Verdana's, so the same height of "o"
        // needs a larger size: a run in it raises the floor of the whole text.
        const string Text = "Can expose you to {chemical}.";
        FaceConfig verdana = Face("Verdana", "Normal", "verdana.ttf");
        FaceConfig times = Face("Times New Roman", "Bold", "timesbd.ttf");

        Points alone = Render(Text, null, verdana).Zones.Single(z => z.ZoneId == "warning").Floor!.Value;
        Points withRun = Render("<b>Can expose</b> you to {chemical}.", times, verdana).Zones.Single(z => z.ZoneId == "warning").Floor!.Value;
        Points capsRun = Render("<b>WARNING:</b> " + Text, times, verdana).Zones.Single(z => z.ZoneId == "warning").Floor!.Value;

        Assert.True(withRun.Value > alone.Value, $"{withRun} is not above {alone}");
        // Capitals in the run are held to their own height, which Verdana's "o" already needs more than.
        Assert.Equal(alone, capsRun);
    }
}
