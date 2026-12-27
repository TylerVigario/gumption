using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Tests;
using Xunit;

namespace Gumption.Core.Tests;

/// <summary><c>{labelNumber}</c> and <c>{labelCount}</c> (D41).</summary>
public sealed class LabelNumberTests
{
    private static readonly Dictionary<string, string> None = [];

    private static Dictionary<string, string> Typed(string numbers) => new() { ["Label numbers"] = numbers };

    [Theory]
    [InlineData("", 12, "1-12 of 12")]
    [InlineData("7", 12, "7 of 12")]
    [InlineData(" 7 - 12 ", 12, "7-12 of 12")]
    [InlineData("", 1, "1 of 1")]
    public void WhatIsChosenIsKeptAndReadBack(string typed, int count, string kept)
    {
        IReadOnlyList<LabelNumber> chosen = LabelNumbers.Chosen(Typed(typed), count, out string? problem);
        Assert.Null(problem);
        Assert.Equal(kept, LabelNumbers.Written(chosen));
        Assert.Equal((chosen[0].Number, chosen[^1].Number, count), LabelNumbers.Read(kept));
    }

    [Fact]
    public void WhereNothingSaysHowManyPrintItShowsTheLongest()
    {
        (LabelConfig config, StationProfile station) = Repo.LoadStarter();
        TemplateSpec template = config.Templates[0];
        var context = new FieldContext(ProductLoader.Load(config, station).Products[0], station, template, new DateTime(2026, 12, 26));
        Assert.Equal("Box 999 of 999", FieldFormatter.Expand("Box {labelNumber} of {labelCount}", context));
        Assert.Equal("Box 03 of 12", FieldFormatter.Expand("Box {labelNumber:D2} of {labelCount}", context with { Answers = None, Number = new LabelNumber(3, 12) }));
    }

    /// <summary>A serial number is never on two of an item, and these begin again with every print.</summary>
    [Fact]
    public void ANumberInAGs1SerialIsWarnedOf()
    {
        string Zone(string data) => $$"""{ "id": "b", "type": "barcode", "symbology": "Gs1DataMatrix", "x": "0in", "y": "0in", "width": "1in", "height": "1in", "text": "{{data}}" }""";
        Assert.Contains(ConfigurationTests.ValidateZone(Zone("(01){gtin}(21){labelNumber}")), i => i.Message.Contains("starts again at 1", StringComparison.Ordinal));
        Assert.DoesNotContain(ConfigurationTests.ValidateZone(Zone("(01){gtin}(10){labelNumber}")), i => i.Message.Contains("starts again at 1", StringComparison.Ordinal));
    }
}
