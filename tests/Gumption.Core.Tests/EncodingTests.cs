using System.Text;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A list is read in the encoding it was saved in, and a byte that is not text in it is
/// reported with its line, never printed: "Jalapeño" from a register's Windows export
/// once reached a label as "Jalape�o", with no word from the preflight.
/// </summary>
public sealed class EncodingTests
{
    private const string Header = "code,name,price,uom,net_wt,template\n";

    private static readonly Encoding Windows1252 = TextEncodings.Find("windows-1252")!;

    private static byte[] Items(Encoding encoding, string rows, byte[]? mark = null) =>
        [.. mark ?? [], .. encoding.GetBytes(Header + rows)];

    private static string Write(TempFolder temp, byte[] bytes)
    {
        string path = temp.File("items.csv");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void AWindowsExportReadAsUtf8IsReportedWithItsLineAndNotGuessed()
    {
        using TempFolder temp = Fixture.Temp();
        string path = Write(temp, Items(Windows1252, "100001,Jalapeño Cashews,6.49,FW,9,A\n"));

        CsvTable table = CsvTable.Load(path);

        Assert.Equal("Jalape�o Cashews", table.Get(table.Rows[0], "name"));
        string problem = Assert.Single(table.Problems);
        Assert.StartsWith($"{path}: line 2 has bytes that are not utf-8 text", problem, StringComparison.Ordinal);
        Assert.Contains("set its \"encoding\" to that one, e.g. \"windows-1252\"", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void ManyLinesAreCountedAndTheFirstNamed()
    {
        using TempFolder temp = Fixture.Temp();
        string path = Write(temp, Items(Windows1252, "100001,Plain,1.00,FW,9,A\n100002,Jalapeño,1.00,FW,9,A\n100003,Crème,1.00,FW,9,A\n"));

        string problem = Assert.Single(CsvTable.Load(path).Problems);
        Assert.StartsWith($"{path}: 2 lines have, the first line 3, bytes that are not utf-8 text", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void ItsEncodingReadsItWhole()
    {
        using TempFolder temp = Fixture.Temp();
        string path = Write(temp, Items(Windows1252, "100001,Jalapeño Cashews,6.49,FW,9,A\n"));

        CsvTable table = CsvTable.Load(path, Windows1252);

        Assert.Equal("Jalapeño Cashews", table.Get(table.Rows[0], "name"));
        Assert.Empty(table.Problems);
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16")]
    [InlineData("utf-16BE")]
    public void AByteOrderMarkOverridesTheSetting(string saved)
    {
        Encoding encoding = TextEncodings.Find(saved)!;
        using TempFolder temp = Fixture.Temp();
        string path = Write(temp, Items(encoding, "100001,Jalapeño Cashews,6.49,FW,9,A\n", encoding.GetPreamble()));

        CsvTable table = CsvTable.Load(path, Windows1252);

        Assert.Equal("code", table.Header[0]);
        Assert.Equal("Jalapeño Cashews", table.Get(table.Rows[0], "name"));
        Assert.Empty(table.Problems);
    }

    [Theory]
    [InlineData("utf-8", true)]
    [InlineData(" Windows-1252 ", true)]
    [InlineData("iso-8859-1", true)]
    [InlineData("klingon", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AnEncodingIsOneThisComputerKnows(string? name, bool known) =>
        Assert.Equal(known, TextEncodings.Find(name) is not null);

    [Fact]
    public void AnUnknownEncodingIsAnErrorWhereItIsSet()
    {
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        north.Products.Encoding = "klingon";
        north.Products.Facts!.Encoding = "latin-9000";

        IReadOnlyList<ConfigIssue> issues = ConfigLoader.Validate(config);

        Assert.Equal(IssueSeverity.Error, Assert.Single(issues, i => i.Where == "stations[north].products.encoding").Severity);
        Assert.Contains("\"latin-9000\" is not an encoding", Assert.Single(issues, i => i.Where == "stations[north].products.facts.encoding").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AStationReadsItsListInItsEncodingAndRefusesALabelItCannotRead()
    {
        using TempFolder temp = Fixture.Temp();
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        north.Products.Path = Write(temp, Items(Windows1252, "100001,Jalapeño Cashews,6.49,FW,9,A\n"));
        TemplateSpec template = config.FindTemplate("standard")!;

        ProductLoadResult asUtf8 = ProductLoader.Load(config, north);
        Assert.Contains(asUtf8.Problems, p => p.Contains("line 2 has bytes that are not utf-8 text", StringComparison.Ordinal));
        LabelRender refused = new LabelRenderer(config).Render(north, template, asUtf8.Products.Single(), DateTime.Today);
        ZoneOutcome name = refused.Zones.Single(z => z.ZoneId == "name");
        Assert.Equal(ZoneStatus.Refused, name.Status);
        Assert.StartsWith("holds �, where its data could not be read", name.Detail, StringComparison.Ordinal);
        Assert.False(refused.Printable);

        north.Products.Encoding = "windows-1252";
        ProductLoadResult as1252 = ProductLoader.Load(config, north);
        Assert.DoesNotContain(as1252.Problems, p => p.Contains("not windows-1252 text", StringComparison.Ordinal));
        Product product = as1252.Products.Single();
        Assert.Equal("Jalapeño Cashews", product.Name);
        Assert.Equal(ZoneStatus.Drawn, new LabelRenderer(config).Render(north, template, product, DateTime.Today).Zones.Single(z => z.ZoneId == "name").Status);
    }

    [Fact]
    public void ABarcodeItCannotReadIsRefused()
    {
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        Product product = Product.FromFields("1000�1", new Dictionary<string, string>
        {
            ["name"] = "Roasted Almonds",
            ["price"] = "7.99",
            ["uom"] = "FW",
            ["fixedWeight"] = "7",
        });

        LabelRender render = new LabelRenderer(config).Render(north, config.FindTemplate("standard")!, product, DateTime.Today);

        ZoneOutcome barcode = render.Zones.Single(z => z.ZoneId == "barcode");
        Assert.Equal(ZoneStatus.Refused, barcode.Status);
        Assert.StartsWith("holds �", barcode.Detail, StringComparison.Ordinal);
    }
}
