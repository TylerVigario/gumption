using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Gumption.Typography.Rules;
using Xunit;

namespace Gumption.Tests;

/// <summary>A Proposition 65 warning is held to California's safe harbor for a food's label (D37).</summary>
public sealed class Prop65WarningTests
{
    private const string Short = "Cancer risk from exposure to lead. See www.P65Warnings.ca.gov/food.";

    private static (LabelConfig Config, TemplateSpec Template, ZoneSpec Warning) Design()
    {
        LabelConfig config = Fixture.Load();
        TemplateSpec template = config.FindTemplate("standard")!;
        FaceConfig face = template.Zones.Single(z => z.Id == "ingredients").Face!;
        template.Zones.RemoveAll(z => z.Id != "name");
        var warning = new ZoneSpec
        {
            Id = "prop65",
            X = Length.FromInches(0.1),
            Y = Length.FromInches(1),
            Width = Length.FromInches(2),
            Height = Length.FromInches(1.4),
            Text = "<b>WARNING:</b> {warnings}",
            Face = face,
            BoldFace = new FaceConfig { Family = "Arial", Weight = "Bold" },
            MinSize = Length.FromPoints(4),
            MaxSize = Length.FromPoints(9),
        };
        template.Zones.Add(warning);
        template.Zones.Add(new ZoneSpec
        {
            Id = "box",
            Type = ZoneType.Box,
            X = Length.FromInches(0.05),
            Y = Length.FromInches(0.95),
            Width = Length.FromInches(2.1),
            Height = Length.FromInches(1.5),
            Stroke = Length.FromPoints(1),
        });
        return (config, template, warning);
    }

    private static string[] Findings(string warnings, Action<TemplateSpec, ZoneSpec>? change = null)
    {
        var (config, template, warning) = Design();
        change?.Invoke(template, warning);
        var product = Product.FromFields("100001", new Dictionary<string, string> { ["name"] = "Snack Mix", ["ingredients"] = "Raisins", ["warnings"] = warnings });
        PreflightRow row = Assert.Single(Preflight.Run(config, config.FindStation("north")!, [product], template));
        Assert.NotEqual(PreflightStatus.Blocked, row.Status);
        return [.. row.Findings.Where(f => f.StartsWith("prop65:", StringComparison.Ordinal) || f.Contains("{warnings}", StringComparison.Ordinal))];
    }

    /// <summary>Every text of the regulation, with chemicals in it, for one chemical and for several.</summary>
    [Fact]
    public void EachOfCaliforniasWarningsPasses()
    {
        Prop65Rules rules = Prop65Rules.Food;
        foreach (string text in rules.Full.Value.Concat(rules.ShortForm.Value).Concat(rules.Acrylamide.Value))
        {
            string one = text.Replace("[name of one or more chemicals]", "lead", StringComparison.Ordinal).Replace("[name of chemical]", "lead", StringComparison.Ordinal);
            Assert.Empty(Findings(one.Replace("is [are]", "is", StringComparison.Ordinal)));
            Assert.Empty(Findings(one.Replace("lead", "arsenic (inorganic), cadmium and lead", StringComparison.Ordinal).Replace("is [are]", "are", StringComparison.Ordinal)));
        }
    }

    [Theory]
    [InlineData("Consuming this product can expose you to lead, which is known to the State of California to cause cancer. For more information go to www.P65Warnings.ca.gov/food")]
    [InlineData("Consuming this product can expose you to acrylamide. The US EPA has found that acrylamide is likely to be carcinogenic to humans. Many factors affect your cancer risk, including the frequency and amount of the chemical consumed.")]
    [InlineData("Do not feed honey to infants under one year old.")]
    [InlineData("")]
    public void SoDoTheseWarnings(string warnings) => Assert.Empty(Findings(warnings));

    [Theory]
    [InlineData("Cancer - www.P65Warnings.ca.gov", "are not ones California gives for a food's label; a food's points to www.P65Warnings.ca.gov/food")]
    [InlineData("Cancer \u2014 www.P65Warnings.ca.gov/food", "it names no chemical")]
    [InlineData("Cancer risk from exposure to lead. See www.P65Warnings.ca.gov.", "a food's points to www.P65Warnings.ca.gov/food")]
    [InlineData("This product contains chemicals known to the State of California to cause cancer.", "are not ones California gives")]
    [InlineData("Cancer risk from exposure to [name of chemical]. See www.P65Warnings.ca.gov/food.", "are not ones California gives")]
    public void OtherWordsAreSaid(string warnings, string says) =>
        Assert.Contains(says, Assert.Single(Findings(warnings)), StringComparison.Ordinal);

    [Fact]
    public void TheSignalWordIsCapitalsAndBold()
    {
        Assert.Contains("does not open with \"WARNING:\", \"CA WARNING:\" or \"CALIFORNIA WARNING:\"", Assert.Single(Findings(Short, (_, z) => z.Text = "<b>Warning:</b> {warnings}")), StringComparison.Ordinal);
        Assert.Contains("\"WARNING:\" is not in bold", Assert.Single(Findings(Short, (_, z) => z.Text = "WARNING: {warnings}")), StringComparison.Ordinal);
        Assert.Contains("\"CA WARNING:\" is not in bold", Assert.Single(Findings(Short, (_, z) => z.Text = "CA <b>WARNING:</b> {warnings}")), StringComparison.Ordinal);
        Assert.Empty(Findings(Short, (_, z) => z.Text = "<b>CALIFORNIA WARNING:</b> {warnings}"));
        Assert.Empty(Findings(Short, (_, z) => (z.Text, z.Face) = ("WARNING: {warnings}", z.BoldFace)));
        Assert.Empty(Findings($"WARNING: {Short}", (_, z) => (z.Text, z.Face) = ("{warnings}", z.BoldFace)));
    }

    /// <summary>The full form has no size of its own.</summary>
    [Fact]
    public void TheShortFormIsSixPointsOrMore()
    {
        static void Small(TemplateSpec template, ZoneSpec zone) => zone.MaxSize = Length.FromPoints(5.5);
        Assert.Contains("the short warning prints at 5.5", Assert.Single(Findings(Short, Small)), StringComparison.Ordinal);
        Assert.Empty(Findings(Short, (_, z) => z.MaxSize = Length.FromPoints(6)));
        Assert.Empty(Findings("Consuming this product can expose you to lead, which is known to the State of California to cause cancer. For more information go to www.P65Warnings.ca.gov/food.", Small));
    }

    [Fact]
    public void ItIsAloneInABox()
    {
        const string Box = "is enclosed in a box with nothing else in it";
        Assert.Contains(Box, Assert.Single(Findings(Short, (t, _) => t.Zones.RemoveAll(z => z.Id == "box"))), StringComparison.Ordinal);
        Assert.Contains(Box, Assert.Single(Findings(Short, (t, _) => t.Zones.Single(z => z.Id == "box").Stroke = null)), StringComparison.Ordinal);
        Assert.Contains(Box, Assert.Single(Findings(Short, (t, _) => t.Zones.Single(z => z.Id == "box").Width = Length.FromInches(1))), StringComparison.Ordinal);

        // A border round the whole label sets nothing off.
        Assert.Contains(Box, Assert.Single(Findings(Short, (t, _) =>
        {
            ZoneSpec box = t.Zones.Single(z => z.Id == "box");
            (box.X, box.Y, box.Width, box.Height) = (Length.Zero, Length.Zero, t.Stock.Width, t.Stock.Height);
        })), StringComparison.Ordinal);
        Assert.Contains("set off from other text", Assert.Single(Findings(Short, (_, z) => z.Text = "Keep cool.\n<b>WARNING:</b> {warnings}")), StringComparison.Ordinal);
    }

    [Fact]
    public void ADesignThatLeavesTheWarningsOffIsSaid()
    {
        const string Says = "this design prints the ingredients and not {warnings}, which this product has";
        Assert.Equal([Says], Findings("Do not feed honey to infants.", (_, z) => z.Text = "{ingredients}"));
        Assert.Empty(Findings("", (_, z) => z.Text = "{ingredients}"));
        Assert.Empty(Findings("Do not feed honey to infants.", (_, z) => z.Text = "{price}"));
    }
}
