using Gumption.Configuration;
using Gumption.Data;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// Stations (D17): which of the list's rows a station reads, the rule that reads each
/// product's weight from the end of its name, and the item values, set on screen; and the
/// station's products as they read them, the held first.
/// </summary>
public sealed class ItemRulesStationTests
{
    private static string TwoStores => Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores");

    [Fact]
    public async Task AFilterTheWeightRuleAndTheItemValuesAreSetOnStationsAndShowWhatTheyRead()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        string configFile = Path.Combine(site, "gumption.jsonc");
        File.WriteAllLines(Path.Combine(site, "items", "bagged.csv"),
        [
            "code,name,price,uom,net_wt,template,dept,ingredients",
            "300001,Raw Almonds 28oz,9.99,FW,,A,Bagged,Almonds.",
            "300002,Dry Roasted Almonds 1,9.99,FW,,A,Bagged,Almonds.",
            "300003,Smoked Almonds 1.5lb,9.99,FW,,A,Bagged,Almonds.",
            "300004,Fudge Vanilla,5.00,FW,8,A,Fudge,Sugar.",
            "300005,Old Stock 8oz,1.00,FW,,A,Gone,Almonds.",
        ]);
        File.WriteAllLines(Path.Combine(site, "items", "values.csv"), ["itemNumber,fixedWeight,name", "300002,14,Dry Roasted Almonds"]);
        DesignerViewModel design = TestStation.Own(temp.File("station"), configFile, new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        StationProfile north = design.SelectedStation!;
        design.ProductsPath = "items/bagged.csv";
        Assert.False(design.HasRules);

        // A filter: the column's values to choose, each with how many rows have it.
        design.AddFilterCommand.Execute(null);
        RowFilter filter = Assert.Single(design.Filters);
        Assert.Equal("Choose the column first.", filter.Note);
        filter.Column = "dept";
        Assert.True(filter.Picks);
        Assert.Equal(["Bagged  3", "Fudge  1", "Gone  1"], filter.Values.Select(v => v.Label));
        Assert.Equal("Choose the values whose rows it keeps.", filter.Note);
        filter.UseName = "Leave out";
        filter.Values.Single(v => v.Value == "Gone").Chosen = true;
        Assert.Equal("^(?:Gone)$", north.Products.Exclude["dept"]);
        Assert.Empty(north.Products.Include);
        Assert.DoesNotContain(design.Products, p => p.Code == "300005");
        Assert.True(design.IsDirty);

        // Keeping instead moves the pattern, and back.
        filter.UseName = "Keep";
        Assert.Equal("^(?:Gone)$", north.Products.Include["dept"]);
        Assert.Empty(north.Products.Exclude);
        filter.UseName = "Leave out";
        Assert.Empty(north.Products.Include);

        // The weight from the end of the name: no unit until the site chooses its own.
        design.WeightSource = DesignerViewModel.WeightSources[1];
        ItemRule rule = Assert.Single(north.Products.Rules);
        Assert.Equal((RuleStep.Quantity, "name", "name"), (rule.Step, rule.From, rule.Rest));
        Assert.Empty(rule.Units);
        Assert.Equal("Given by rule weight-from-name, from name: the column is not used.", design.StationColumns.Single(c => c.Field == "fixedWeight").Note);
        Assert.Equal(["oz", "lb", "lbs", "#", "ct", "cnt", "count", "pc", "pcs"], design.WeightUnits.Select(u => u.Unit));
        Assert.StartsWith("Choose the units the names end in", design.WeightNote, StringComparison.Ordinal);
        Assert.True(design.HasRules);
        Assert.Contains(design.Problems, p => p.Section == StationSection.Rules && p.Blocks && p.Text.StartsWith("rules[0].units: names no unit", StringComparison.Ordinal));
        Assert.Equal("Rules, 1 problem, changed", design.Sections[(int)StationSection.Rules].ToString());

        design.WeightUnits.Single(u => u.Unit == "oz").Chosen = true;
        design.WeightUnits.Single(u => u.Unit == "lb").Chosen = true;
        Assert.Equal(["oz", "lb"], rule.Units);
        Assert.Empty(design.WeightNote);
        Assert.DoesNotContain(design.Problems, p => p.Section == StationSection.Rules);
        design.WeightCutAt = "21";
        Assert.Equal(21, rule.CutAt);
        design.WeightCutAt = "twenty";
        Assert.Equal(21, rule.CutAt);
        Assert.Equal("\"twenty\" is not a number of characters.", design.WeightNote);

        // Only for the bagged: fudge keeps its weight from its column.
        design.WeightScope = DesignerViewModel.WeightScopes[1];
        RowFilter where = Assert.Single(design.WeightWhere);
        Assert.False(where.IsRowFilter);
        where.Column = "dept";
        where.Values.Single(v => v.Value == "Bagged").Chosen = true;
        Assert.Equal("^(?:Bagged)$", rule.Where["dept"]);
        Assert.Equal("Given by rule weight-from-name, from name, for the products its filter matches; this column, for the rest.", design.StationColumns.Single(c => c.Field == "fixedWeight").Note);
        Assert.Empty(design.StationColumns.Single(c => c.Field == "name").Note);

        // As the rules read them: the held first, then what is to check.
        Assert.Equal("4 products: a weight read by the rules for 2, given by the item values for 0; 1 held, 0 to check.", design.RulesSummary);
        Assert.Equal(["Held (1)", "To check (0)", "All (4)"], design.RuleViews.Select(v => v.ToString()));
        Assert.Equal("Held", design.SelectedRuleView!.Name);
        RuleRow held = Assert.Single(design.RuleRows);
        Assert.Equal(("300002", "Held"), (held.Code, held.Status));
        Assert.Equal("weight-from-name: name \"Dry Roasted Almonds 1\" has no weight in oz or lb at the end; it is 21 characters, the most its source keeps, so its end may have been cut off: give its fixedWeight in the item values", held.Reason);

        design.SelectedRuleView = design.RuleViews.Single(v => v.Name == "All");
        Assert.Equal(["300002 Dry Roasted Almonds 1: Held", "300001 Raw Almonds: Read", "300003 Smoked Almonds: Read", "300004 Fudge Vanilla: Read"], design.RuleRows.Select(r => r.ToString()));
        RuleRow almonds = design.RuleRows.Single(r => r.Code == "300001");
        Assert.Equal(("Raw Almonds 28oz", "28 oz"), (almonds.Before, almonds.Weight));
        Assert.Equal("24 oz", design.RuleRows.Single(r => r.Code == "300003").Weight);
        Assert.Equal(("8 oz", ""), (design.RuleRows.Single(r => r.Code == "300004").Weight, design.RuleRows.Single(r => r.Code == "300004").Before));

        // The item values give what the name lost.
        design.ItemValuesPath = "items/values.csv";
        Assert.Equal("items/values.csv", north.Products.ItemValues);
        Assert.Equal("It gives values for 1 item.", design.ItemValuesNote);
        Assert.Equal("4 products: a weight read by the rules for 2, given by the item values for 1; 0 held, 0 to check.", design.RulesSummary);
        Product dry = design.Products.Single(p => p.Code == "300002");
        Assert.Equal(("Dry Roasted Almonds", "14"), (dry.Name, dry.Get("fixedWeight")));
        Assert.Empty(dry.Holds);

        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        LoadResult loaded = ConfigLoader.Load(configFile);
        Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));
        StationProfile saved = loaded.Config!.FindStation("north")!;
        Assert.Equal("^(?:Gone)$", saved.Products.Exclude["dept"]);
        ItemRule savedRule = Assert.Single(saved.Products.Rules);
        Assert.Equal((RuleStep.Quantity, "name", "name", 21), (savedRule.Step, savedRule.From, savedRule.Rest, savedRule.CutAt));
        Assert.Equal(["oz", "lb"], savedRule.Units);
        Assert.Equal("^(?:Bagged)$", savedRule.Where["dept"]);
        Assert.Equal("items/values.csv", saved.Products.ItemValues);

        // Read again, the screen shows what was saved; and the weight rule taken away takes its where with it.
        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        design.SelectedStation = design.Stations.Single(s => s.Id == "north");
        Assert.Equal(["dept"], design.Filters.Select(f => f.Column));
        Assert.Equal(["Gone"], design.Filters[0].Values.Where(v => v.Chosen).Select(v => v.Value));
        Assert.Equal("Leave out", design.Filters[0].UseName);
        Assert.Equal(DesignerViewModel.WeightScopes[1], design.WeightScope);
        Assert.Equal("21", design.WeightCutAt);
        design.WeightSource = DesignerViewModel.WeightSources[0];
        Assert.Empty(design.SelectedStation!.Products.Rules);
        Assert.Empty(design.WeightWhere);
    }

    /// <summary>
    /// A weight rule whose units name a count's word reads counts too (D19), and the review
    /// says what each product's net quantity was read as: a weight, a count, or both.
    /// </summary>
    [Fact]
    public void AWeightRuleReadsCountsWhereItsUnitsNameThemAndTheReviewSaysWhichWasRead()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        File.WriteAllLines(Path.Combine(site, "items", "counted.csv"),
        [
            "code,name,price,uom,net_wt,template,dept,ingredients",
            "400001,Caramel Chews 6ct,4.99,FW,,A,Candy,Sugar.",
            "400002,Licorice Twist 1 pc,0.99,FW,,A,Candy,Sugar.",
            "400003,Toffee 8oz,6.99,FW,,A,Candy,Sugar.",
            "400004,Truffles,9.99,FW,,A,Candy,Sugar.",
        ]);
        File.WriteAllLines(Path.Combine(site, "items", "values.csv"), ["itemNumber,fixedWeight,count", "400001,3,", "400004,,4"]);
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        design.ProductsPath = "items/counted.csv";
        design.WeightSource = DesignerViewModel.WeightSources[1];
        foreach (string unit in new[] { "oz", "ct", "pc" })
        {
            design.WeightUnits.Single(u => u.Unit == unit).Chosen = true;
        }

        design.ItemValuesPath = "items/values.csv";
        Assert.Equal("4 products: a weight read by the rules for 1, given by the item values for 1; a count read by the rules for 2, given by the item values for 1; 0 held, 0 to check.", design.RulesSummary);
        design.SelectedRuleView = design.RuleViews.Single(v => v.Name == "All");
        Assert.Equal(
            [("400001", "3 oz, 6 pieces"), ("400002", "1 piece, no weight"), ("400003", "8 oz"), ("400004", "4 pieces, no weight")],
            design.RuleRows.Select(r => (r.Code, r.Weight)).OrderBy(r => r.Code));
    }

    /// <summary>
    /// A column with too many values to choose from, or a pattern written by hand, is typed:
    /// one a station could not run in time is refused there, saying why, and not written.
    /// </summary>
    [Fact]
    public void APatternIsTypedWhereTheValuesAreTooManyAndOneThatCannotRunIsNotWritten()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        StationProfile north = design.SelectedStation!;

        design.AddFilterCommand.Execute(null);
        RowFilter filter = design.Filters[0];
        filter.Column = "code";
        Assert.True(filter.Picks);
        filter.Column = "name";
        Assert.Equal(5, filter.Values.Count);

        // Not one the choices write: typed, and kept as it is.
        filter.PatternText = "^Roasted";
        Assert.Equal("^Roasted", north.Products.Include["name"]);
        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        design.SelectedStation = design.Stations.Single(s => s.Id == "north");
        filter = Assert.Single(design.Filters);
        Assert.True(filter.Typed);
        Assert.Equal("Written as a pattern, by hand.", filter.Note);
        Assert.Equal(["100001"], design.Products.Select(p => p.Code));

        filter.PatternText = "^(?!Gift)";
        Assert.Equal("^Roasted", north.Products.Include["name"]);
        Assert.Contains("negative lookahead", filter.Note, StringComparison.Ordinal);

        // A list of more values than are offered: typed.
        File.WriteAllLines(Path.Combine(site, "items", "many.csv"), ["code,name,price,uom,net_wt", .. Enumerable.Range(1, 41).Select(i => $"{200000 + i},Item {i},1.00,EA,0")]);
        design.ProductsPath = "items/many.csv";
        design.AddFilterCommand.Execute(null);
        RowFilter many = design.Filters[^1];
        many.Column = "code";
        Assert.True(many.Typed);
        Assert.Equal("code has 41 different values, too many to choose from: type a pattern the values must match.", many.Note);
    }

    [Theory]
    [InlineData(new[] { "Bagged" }, "^(?:Bagged)$")]
    [InlineData(new[] { "A|B", "C.D", "" }, @"^(?:A\|B|C\.D|)$")]
    public void ChosenValuesAreWrittenAsAPatternMatchingExactlyThemAndReadBack(string[] values, string pattern)
    {
        Assert.Equal(pattern, DesignerViewModel.Pattern(values));
        Assert.Equal(values.ToHashSet(), DesignerViewModel.Chosen(pattern));
    }

    [Theory]
    [InlineData("^Bagged")]
    [InlineData("^(?:Bag+ed)$")]
    [InlineData("^(?:A)$|^B$")]
    public void APatternWrittenOtherwiseIsNotReadAsChoices(string pattern) => Assert.Null(DesignerViewModel.Chosen(pattern));

    private static string Copy(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(from, file);
            if (relative.StartsWith("output", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string target = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        return to;
    }
}
