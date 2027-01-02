using System.Text.RegularExpressions;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The parts of a station's sections (D72): each folded to a line that says what is set in it
/// and whether it needs a look, open where it does, and opened by a problem in it.
/// </summary>
public sealed class StationPartsTests
{
    private static string TwoStores => Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores");

    private static StationPart[] Open(DesignerViewModel design) => [.. design.Part.Values.Where(p => p.IsOpen).Select(p => p.Part)];

    private static StationPart[] Changed(DesignerViewModel design) => [.. design.Part.Values.Where(p => p.Changed).Select(p => p.Part)];

    [Fact]
    public void EachPartSaysWhatIsSetInItWhileItIsFolded()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp);
        string Line(StationPart part) => design.Part[part.ToString()].Summary;
        int read = design.Products.Count;

        Assert.Empty(Open(design));
        Assert.Equal($"items/north.csv: {read} products read.", Line(StationPart.ProductList));
        Assert.Equal(design.RowsRead, Line(StationPart.RowsRead));
        Assert.Equal($"facts/products.csv: for {read - 1} of {read} products.", Line(StationPart.Facts));
        Assert.Equal("None.", Line(StationPart.ItemValues));
        Assert.Equal("10 columns of the list chosen, the rest by their own names.", Line(StationPart.Columns));
        Assert.Equal("A weight column.", Line(StationPart.Weight));
        Assert.Equal("None.", Line(StationPart.Rules));
        Assert.Equal("None.", Line(StationPart.Examples));
        Assert.Contains(Line(StationPart.Statements), design.SelectedStation!.Values.Values);
        Assert.Equal("Not chosen yet.", Line(StationPart.DateLaws));
        Assert.Equal("Today only.", Line(StationPart.PackDates));
        Assert.Equal("Read every 10 minutes. A warning after 24 hours, and no labels after 7 days.", Line(StationPart.Ages));
        Assert.NotEmpty(Line(StationPart.Designs));

        design.DateLaws[0].Chosen = true;
        Assert.Equal("California.", Line(StationPart.DateLaws));
        design.DateLaws[2].Chosen = true;
        Assert.Equal("None of these states.", Line(StationPart.DateLaws));
        design.PackDaysBack = "1";
        Assert.Equal("Today, or up to 1 day back.", Line(StationPart.PackDates));
        design.WeightSource = DesignerViewModel.WeightSources[1];
        design.WeightUnits.Single(u => u.Unit == "oz").Chosen = true;
        design.WeightUnits.Single(u => u.Unit == "lb").Chosen = true;
        Assert.Equal("Read from the end of name, in oz or lb.", Line(StationPart.Weight));
        Assert.Equal("1 rule: weight-from-name.", Line(StationPart.Rules));

        // A screen reader has only the name of a folded part, so the line is in it.
        PartEntry weight = design.Part[nameof(StationPart.Weight)];
        Assert.Equal($"Weight or count, {weight.Summary.TrimEnd('.')}, {weight.Status}", weight.Spoken);
        Assert.EndsWith("changed", weight.Spoken, StringComparison.Ordinal);
        Assert.Equal(weight.Spoken, weight.ToString());
    }

    [Fact]
    public void APartThatNeedsALookIsOpenWhenItsStationIsShown()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp, "\"products\": {", "\"products\": { \"itemValues\": \"items/none.csv\",");
        Assert.Equal([StationPart.ItemValues], Open(design));
        Assert.Equal(NoticeKind.Problem, design.Part[nameof(StationPart.ItemValues)].NoteKind);

        // Another station has none of it, so it is folded there; back again, it is open.
        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        Assert.Empty(Open(design));
        design.SelectedStation = design.Stations.Single(s => s.Id == "north");
        Assert.Equal([StationPart.ItemValues], Open(design));

        // What a person opens stays open from station to station; what they fold is not opened under them.
        design.Part[nameof(StationPart.PackDates)].IsOpen = true;
        design.Part[nameof(StationPart.ItemValues)].IsOpen = false;
        design.StationName = "Renamed";
        Assert.Equal([StationPart.PackDates], Open(design));
        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        Assert.Equal([StationPart.PackDates], Open(design));
    }

    /// <summary>
    /// The item values say what they lack themselves. A choice not made holds every product, so
    /// it is said on List's own name and opens its part; products the file lacks are said in the
    /// part's line, and do not open it each time, since a list may never have them all.
    /// </summary>
    [Fact]
    public void ItemValuesToFinishAreSaidOnListAndOnesThatLackAProductAreNot()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp, "\"products\": {", "\"products\": { \"itemValues\": \"items/ours.csv\", \"itemValuesColumns\": { \"name\": \"label name\" },");
        string code = design.Products[0].Code;
        File.WriteAllLines(Path.Combine(temp.Path, "site", "items", "ours.csv"), ["shop no,label name", $"{code},Given"]);
        PartEntry values = design.Part[nameof(StationPart.ItemValues)];
        void Back()
        {
            design.SelectedStation = design.Stations.Single(s => s.Id == "south");
            design.SelectedStation = design.Stations.Single(s => s.Id == "north");
        }

        Back();
        Assert.Equal(("to finish", NoticeKind.Waiting, true), (values.Note, values.NoteKind, values.IsOpen));
        Assert.Equal("1 to check", design.Sections[(int)StationSection.List].Note);
        Assert.Equal("items/ours.csv: what to read of it is to be chosen.", values.Summary);

        design.FieldRows.Single(r => r.Field == ItemValueTable.ItemNumber).Values!.Column = "shop no";
        Assert.Equal(("to check", NoticeKind.Caution), (values.Note, values.NoteKind));
        Assert.Matches(@"^items/ours\.csv: values for 1 item, and \d+ products not in it\.$", values.Summary);
        Assert.Equal(string.Empty, design.Sections[(int)StationSection.List].Note);
        Assert.True(values.IsOpen);
        Back();
        Assert.False(values.IsOpen);
    }

    [Fact]
    public void AProblemIsSaidInItsPartAndOpensIt()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp);
        StationValue packer = design.StationValues.Single(v => v.Key == "packedBy");
        string was = packer.Value;
        packer.Value = string.Empty;
        design.WeightSource = DesignerViewModel.WeightSources[1];

        // Nothing opens or folds under a person's finger.
        Assert.Empty(Open(design));
        PartEntry statements = design.Part[nameof(StationPart.Statements)], weight = design.Part[nameof(StationPart.Weight)];
        Assert.Equal(("1 problem, changed", NoticeKind.Problem), (statements.Status, statements.NoteKind));
        Assert.Contains("packedBy", Assert.Single(statements.Problems).Text, StringComparison.Ordinal);
        Assert.Equal("1 problem, changed", weight.Status);
        Assert.StartsWith("rules[0].units:", Assert.Single(weight.Problems).Text, StringComparison.Ordinal);
        Assert.Empty(design.Part[nameof(StationPart.Rules)].Problems);

        // A problem on Station's list opens its section, and its part.
        int shown = 0;
        weight.Shown += (_, _) => shown++;
        design.OpenSectionCommand.Execute(weight.Problems[0]);
        Assert.Equal((StationSection.Rules, 1), (design.Section, shown));
        Assert.Equal([StationPart.Weight], Open(design));

        // The bar names only the section: it opens on what is wrong there.
        design.OpenSectionCommand.Execute(design.BarSections.Single(b => b.Section == StationSection.Labels));
        Assert.Equal([StationPart.Weight, StationPart.Statements], Open(design));

        // Put right, it stays open: it is being worked in.
        packer.Value = was;
        Assert.Empty(statements.Problems);
        Assert.Equal(string.Empty, statements.Status);
        Assert.True(statements.IsOpen);
    }

    [Fact]
    public void AStationWithNoListOpensWhereItIsChosen()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp, "\"path\": \"items/north.csv\",", string.Empty);
        Assert.Contains(StationPart.ProductList, Open(design));
        Assert.Equal("No product list yet.", design.Part[nameof(StationPart.ProductList)].Summary);
    }

    [Fact]
    public void AChangeIsSaidOfThePartItWasMadeIn()
    {
        using var temp = new TempFolder();
        const string rules = """
            "products": { "rules": [
              { "step": "replace", "from": "name", "pattern": "^Old ", "with": "" },
              { "step": "quantity", "from": "name", "rest": "name", "units": ["oz"] },
              { "step": "replace", "from": "name", "pattern": " $", "with": "" }],
            """;
        DesignerViewModel design = North(temp, "\"products\": {", rules);
        Assert.Empty(Changed(design));

        design.WeightCutAt = "21";
        Assert.Equal([StationPart.Weight], Changed(design));
        design.StationColumns.Single(c => c.Field == "name").Column = "code";
        Assert.Equal([StationPart.Columns, StationPart.Weight], Changed(design));
        design.PackDaysAhead = "2";
        Assert.Equal([StationPart.Columns, StationPart.Weight, StationPart.PackDates], Changed(design));
        Assert.Equal(["List", "Rules", "Labels"], design.Sections.Where(s => s.Changed).Select(s => s.Name));
    }

    /// <summary>The order is the rules' own, so moving the rule that reads the weight changes it, though each rule is as it was.</summary>
    [Fact]
    public void MovingTheWeightRuleChangesTheOrderOfTheRules()
    {
        using var temp = new TempFolder();
        const string rules = """
            "products": { "rules": [
              { "step": "replace", "from": "name", "pattern": "^Old ", "with": "" },
              { "step": "quantity", "from": "name", "rest": "name", "units": ["oz"] }],
            """;
        DesignerViewModel design = North(temp, "\"products\": {", rules);
        design.RuleCards[1].MoveUpCommand.Execute(null);
        Assert.Equal(RuleStep.Quantity, design.SelectedStation!.Products.Rules[0].Step);
        Assert.Equal([StationPart.Rules], Changed(design));
        Assert.Equal("Rules, changed", design.Sections[(int)StationSection.Rules].ToString());
    }

    /// <summary>One row a field: the item values' column is beside the product list's while only chosen ones are read, and not there otherwise.</summary>
    [Fact]
    public void EachFieldHasOneRowWithBothItsColumns()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp);
        File.WriteAllLines(Path.Combine(temp.Path, "site", "items", "ours.csv"), ["shop no,label name", "1,Given"]);
        Assert.Equal(design.StationColumns.Select(c => c.Field), design.FieldRows.Select(r => r.Field));
        Assert.All(design.FieldRows, r => Assert.False(r.HasValues));
        Assert.Equal("name", design.FieldRows.Single(r => r.Field == "name").ListName);
        Assert.False(design.Part[nameof(StationPart.Columns)].IsOpen);

        // Which column gives what is the next thing to say, so its part opens.
        design.ItemValuesPath = "items/ours.csv";
        Assert.True(design.ChoosesItemValuesColumns);
        Assert.True(design.Part[nameof(StationPart.Columns)].IsOpen);
        Assert.Equal(design.FieldRows.Count, design.FieldRows.Select(r => r.Field).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(design.ItemValuesColumns, c => Assert.Same(c, design.FieldRows.Single(r => r.Field == c.Field).Values));
        Assert.All(design.StationColumns, c => Assert.Same(c, design.FieldRows.Single(r => r.Field == c.Field).List));
        FieldRow name = design.FieldRows.Single(r => r.Field == "name");
        Assert.Equal(("name, from the product list", "name, from the item values"), (name.ListName, name.ValuesName));

        FieldRow[] rows = [.. design.FieldRows];
        name.Values!.Column = "label name";
        Assert.Equal(rows, design.FieldRows); // The rows a person is choosing in stay.
        Assert.Equal("10 columns of the list chosen, the rest by their own names; 1 of the item values.", design.Part[nameof(StationPart.Columns)].Summary);

        design.ItemValuesPath = string.Empty;
        Assert.All(design.FieldRows, r => Assert.False(r.HasValues));
    }

    /// <summary>Each part is on Stations once: one the window left out could not be set, and a problem in it would open nothing.</summary>
    [Fact]
    public void EveryPartIsOnStationsOnce()
    {
        string folder = Path.Combine(Repo.Root, "src", "Gumption.Station");
        string[] files = ["StationsWindow.xaml", "ItemRulesPanel.xaml"];
        IEnumerable<string> bound = files.SelectMany(f => Regex.Matches(File.ReadAllText(Path.Combine(folder, f)), @"PartFold Entry=""\{Binding Part\[(\w+)\]\}""")).Select(m => m.Groups[1].Value);
        Assert.Equal(Enum.GetNames<StationPart>().Order(), bound.Order());
    }

    [Theory]
    [InlineData("name", null)]
    [InlineData("printer.dpi", null)]
    [InlineData("printLog", null)]
    [InlineData("orders.folder", null)]
    [InlineData("products.path", StationPart.ProductList)]
    [InlineData("products.columns", StationPart.Columns)]
    [InlineData("products.odbc.query", StationPart.ProductList)]
    [InlineData("products.facts.encoding", StationPart.Facts)]
    [InlineData("products.offline.checkMinutes", StationPart.Ages)]
    [InlineData("products.offline", StationPart.Ages)]
    [InlineData("products.include", StationPart.RowsRead)]
    [InlineData("products.includeAny[dept]", StationPart.RowsRead)]
    [InlineData("products.exclude[dept]", StationPart.RowsRead)]
    [InlineData("products.rules[0].units", StationPart.Rules)]
    [InlineData("products.cases[1]", StationPart.Examples)]
    [InlineData("products.itemValues", StationPart.ItemValues)]
    [InlineData("products.itemValuesSheet", StationPart.ItemValues)]
    [InlineData("products.approved", StationPart.Columns)]
    [InlineData("products.itemValuesColumns[name]", StationPart.Columns)]
    [InlineData("template", StationPart.Designs)]
    [InlineData("templateCodes[A]", StationPart.Designs)]
    [InlineData("values", StationPart.Statements)]
    [InlineData("dateLabelLaws[0]", StationPart.DateLaws)]
    [InlineData("packDaysBack", StationPart.PackDates)]
    public void EachPartOfAStationsFileIsEditedInOnePart(string where, StationPart? part) =>
        Assert.Equal(part, DesignerViewModel.PartOf(where));

    private static DesignerViewModel North(TempFolder temp, string? old = null, string? with = null)
    {
        string site = temp.File("site");
        foreach (string file in Directory.EnumerateFiles(TwoStores, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(site, Path.GetRelativePath(TwoStores, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        string config = Path.Combine(site, "gumption.jsonc");
        if (old is not null)
        {
            string text = File.ReadAllText(config);
            int at = text.IndexOf(old, StringComparison.Ordinal);
            Assert.True(at >= 0, $"no {old} in the fixture");
            File.WriteAllText(config, text[..at] + with + text[(at + old.Length)..]);
        }

        DesignerViewModel design = TestStation.Own(temp.File("station"), config, new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        Assert.Equal("north", design.SelectedStation?.Id);
        return design;
    }
}
