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
        filter.UseName = "Must match";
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
    /// A station's file keeps one pattern for a column among the filters of a kind, so a second
    /// on the same column says so and changes nothing, rather than taking the first one's place
    /// while the screen shows both. It counts once the first is gone.
    /// </summary>
    [Fact]
    public void ASecondFilterOnAColumnNeverTakesTheFirstOnesPlace()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Kinds(temp);
        StationProfile north = design.SelectedStation!;
        RowFilter first = AddFilter(design, "Must match", "dept", "Bagged");
        RowFilter second = AddFilter(design, "Leave out", "dept", "Fudge");
        Assert.Empty(second.Note);

        second.UseName = "Must match";
        Assert.Equal("^(?:Bagged)$", north.Products.Include["dept"]);
        Assert.Empty(north.Products.Exclude);
        Assert.Equal("Another filter here already reads dept: choose the values there, and remove this one.", second.Note);
        second.Values.Single(v => v.Value == "Gone").Chosen = true;
        Assert.Equal("^(?:Bagged)$", north.Products.Include["dept"]);

        design.RemoveFilterCommand.Execute(first);
        Assert.Equal("^(?:Fudge|Gone)$", north.Products.Include["dept"]);
        Assert.Empty(second.Note);

        // The second, removed, leaves the first.
        RowFilter third = AddFilter(design, "Must match", "dept", "Bagged");
        Assert.NotEmpty(third.Note);
        design.RemoveFilterCommand.Execute(third);
        Assert.Equal("^(?:Fudge|Gone)$", north.Products.Include["dept"]);

        // Which products a rule is for, the same.
        design.AddRuleCommand.Execute(RuleStep.Trim);
        RuleCard trim = design.RuleCards[^1];
        foreach (string dept in new[] { "Fudge", "Gone" })
        {
            design.AddRuleWhere(trim);
            trim.Where[^1].Column = "dept";
            trim.Where[^1].Values.Single(v => v.Value == dept).Chosen = true;
        }

        Assert.Equal("^(?:Fudge)$", north.Products.Rules[^1].Where["dept"]);
        Assert.StartsWith("Another filter here already reads dept", trim.Where[1].Note, StringComparison.Ordinal);
        design.RemoveFilterCommand.Execute(trim.Where[0]);
        Assert.Equal("^(?:Gone)$", north.Products.Rules[^1].Where["dept"]);
        Assert.Equal("^(?:Fudge|Gone)$", north.Products.Include["dept"]);
    }

    /// <summary>
    /// A filter marked This or another keeps a row that it, or another so marked, matches, beside those
    /// every row must match and those that leave rows out; and a sentence under the filters
    /// says which rows they read together, and how many.
    /// </summary>
    [Fact]
    public async Task FiltersOnDifferentColumnsKeepARowThatAnyOfThemMatches()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Kinds(temp);
        StationProfile north = design.SelectedStation!;
        Assert.Equal(["Must match", "This or another", "Leave out"], RowFilter.UseNames);
        Assert.Equal("Every row of the list is read: 6 rows.", design.RowsRead);

        RowFilter dept = AddFilter(design, "Must match", "dept", "Bagged");
        Assert.Equal("Reads the rows where dept is Bagged: 2 of 6 rows.", design.RowsRead);
        RowFilter kind = AddFilter(design, "This or another", "kind", "Gift");
        Assert.Equal(
            "Reads the rows where dept is Bagged, and kind is Gift: 1 of 6 rows. Only one filter is marked This or another, so every row must match it: mark each filter it is an alternative to the same.",
            design.RowsRead);

        dept.UseName = "This or another";
        Assert.Empty(north.Products.Include);
        Assert.Equal(["dept", "kind"], north.Products.IncludeAny.Keys);
        Assert.Equal("Reads the rows where dept is Bagged, or kind is Gift: 4 of 6 rows.", design.RowsRead);
        Assert.Equal(["300001", "300002", "300003", "300005"], design.Products.Select(p => p.Code).Order());

        AddFilter(design, "Must match", "state", "On");
        Assert.Equal("Reads the rows where state is On, and either dept is Bagged, or kind is Gift: 3 of 6 rows.", design.RowsRead);
        RowFilter name = AddFilter(design, "Leave out", "name");
        name.PatternText = "^Old";
        AddFilter(design, "Leave out", "kind", "");
        Assert.Equal(
            "Reads the rows where state is On, and either dept is Bagged, or kind is Gift; and of those, not the rows where name matches \"^Old\", or kind is empty: 1 of 6 rows.",
            design.RowsRead);
        Assert.Equal(["300002"], design.Products.Select(p => p.Code));
        Assert.EndsWith(": 1 product read, 5 filters, product facts.", design.Sections[(int)StationSection.List].Summary, StringComparison.Ordinal);
        Assert.Equal(design.RowsRead, design.Part[nameof(StationPart.RowsRead)].Summary);

        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        design.SelectedStation = design.Stations.Single(s => s.Id == "north");
        Assert.Equal(["state: Must match", "dept: This or another", "kind: This or another", "name: Leave out", "kind: Leave out"], design.Filters.Select(f => $"{f.Column}: {f.UseName}"));
        Assert.Equal(["Gift"], design.Filters[2].Values.Where(v => v.Chosen).Select(v => v.Value));
    }

    /// <summary>
    /// A product with no ingredients recorded is held here as its label is refused at the
    /// counter, for the design that is its own: one that prints none stops nothing (D66).
    /// </summary>
    [Fact]
    public void AProductWithNoIngredientsRecordedIsHeldOnItsOwnDesign()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        File.WriteAllLines(Path.Combine(site, "items", "own.csv"),
        [
            "code,name,price,uom,net_wt,template,ingredients",
            "300001,Raw Almonds,9.99,FW,8,A,Almonds.",
            "300002,Snack Mix,9.99,FW,8,A,",
            "300003,Snack Mix Tag,9.99,FW,8,B,", // small-footer, which prints no ingredients
        ]);
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        design.ProductsPath = "items/own.csv";

        Assert.Equal("3 products, each read as the list gives it: the station has no rules or item values.", design.RulesSummary);
        Assert.Equal(["Held (1)", "To check (0)", "All (3)"], design.RuleViews.Select(v => v.ToString()));
        RuleRow held = Assert.Single(design.RuleRows);
        Assert.Equal("300002", held.Code);
        Assert.StartsWith("no ingredients recorded, so the label would read as if the product had none: it has no facts, so give north's code a row", held.Reason, StringComparison.Ordinal);
        Assert.Equal("1 held", design.Sections[(int)StationSection.Review].Note);
        Assert.Equal("1 held and 0 to check, of 3 products.", design.Sections[(int)StationSection.Review].Summary);
    }

    /// <summary>The north station of a site whose list has a department, a kind and a state.</summary>
    private static DesignerViewModel Kinds(TempFolder temp)
    {
        string site = Copy(TwoStores, temp.File("site"));
        File.WriteAllLines(Path.Combine(site, "items", "kinds.csv"),
        [
            "code,name,price,uom,net_wt,template,dept,ingredients,kind,state",
            "300001,Raw Almonds,9.99,FW,8,A,Bagged,Almonds.,,On",
            "300002,Smoked Almonds,9.99,FW,8,A,Bagged,Almonds.,Gift,On",
            "300003,Fudge Box,5.00,FW,8,A,Fudge,Sugar.,Gift,Off",
            "300004,Fudge Vanilla,5.00,FW,8,A,Fudge,Sugar.,Treat,On",
            "300005,Old Gift Tin,1.00,FW,8,A,Gone,Almonds.,Gift,On",
            "300006,Old Stock,1.00,FW,8,A,Gone,Almonds.,Treat,On",
        ]);
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        design.ProductsPath = "items/kinds.csv";
        return design;
    }

    private static RowFilter AddFilter(DesignerViewModel design, string use, string column, params string[] values)
    {
        design.AddFilterCommand.Execute(null);
        RowFilter filter = design.Filters[^1];
        filter.UseName = use;
        filter.Column = column;
        foreach (string value in values)
        {
            filter.Values.Single(v => v.Value == value).Chosen = true;
        }

        return filter;
    }

    /// <summary>
    /// The rules are set on Stations, in the order they run (D17): one added for each step and
    /// opened to set, its problems and what it changed on the list on its card; moved a place
    /// at a time, the weight rule among them; for some products only; and removed. Saved, the
    /// station's file has them as set.
    /// </summary>
    [Fact]
    public async Task TheRulesAreAddedSetMovedAndRemovedOnStationsEachSayingWhatItChanged()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        string configFile = Path.Combine(site, "gumption.jsonc");
        File.WriteAllLines(Path.Combine(site, "items", "bagged.csv"),
        [
            "code,name,price,uom,net_wt,template,dept,ingredients",
            "300001,Raw Almonds 28oz,9.99,FW,,A,BG,Almonds.",
            "300002,Smoked Almonds 12oz,9.99,FW,,A,BG,Almonds.",
            "300003,Fudge Vanilla 8oz,5.00,FW,,A,FD,Sugar.",
        ]);
        DesignerViewModel design = TestStation.Own(temp.File("station"), configFile, new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        StationProfile north = design.SelectedStation!;
        design.ProductsPath = "items/bagged.csv";
        Assert.False(design.HasRuleCards);
        Assert.Equal(["Take fields out of a field", "Replace text in a field", "Trim the spaces off a field", "Look up a value in a table"], RuleCard.Adds.Select(a => a.ToString()));

        // The weight rule is a card in its place, set above.
        design.WeightSource = DesignerViewModel.WeightSources[1];
        design.WeightUnits.Single(u => u.Unit == "oz").Chosen = true;
        RuleCard weight = Assert.Single(design.RuleCards);
        Assert.True(weight.IsWeightRule);
        Assert.False(weight.Editable);
        Assert.StartsWith("Set above", weight.EditedElsewhere, StringComparison.Ordinal);
        Assert.Equal("weight-from-name: reads a weight in oz off the end of name, into fixedWeight.", weight.Summary);
        Assert.Equal("On the list as read, it changes 3 of 3 products, such as 300001's fixedWeight, given as \"28\"; it holds 0.", weight.Preview);
        Assert.False(weight.CanMoveUp || weight.CanMoveDown);

        // A replace rule, opened to set: until it has a pattern, that is its problem.
        design.AddRuleCommand.Execute(RuleStep.Replace);
        RuleCard replace = design.RuleCards[1];
        Assert.True(replace.IsOpen);
        Assert.False(design.RuleCards[0].IsOpen);
        var named = new List<string>();
        replace.PropertyChanged += (_, e) => named.Add(e.PropertyName ?? string.Empty);
        replace.OpenCommand.Execute(null);
        Assert.Equal(("Edit", "Edit rules[1]"), (replace.OpenWords, replace.OpenName));
        Assert.Contains(nameof(RuleCard.OpenName), named);
        replace.OpenCommand.Execute(null);
        Assert.Equal("Done rules[1]", replace.OpenName);
        Assert.Equal((RuleStep.Replace, "name"), (north.Products.Rules[1].Step, north.Products.Rules[1].From));
        Assert.Equal("pattern: names no pattern", replace.Problems);
        Assert.Contains(design.Problems, p => p.Section == StationSection.Rules && p.Text == "rules[1].pattern: names no pattern");
        Assert.Equal((true, true, false, false), (replace.HasPattern, replace.HasWith, replace.HasTable, replace.CanFail));

        replace.Pattern = "^Raw ";
        replace.RuleName = "drop-raw";
        Assert.Equal(("^Raw ", "drop-raw"), (north.Products.Rules[1].Pattern, north.Products.Rules[1].Tag));
        Assert.Empty(replace.Problems);
        Assert.Equal("drop-raw: replaces \"^Raw \" in name with \"\".", replace.Summary);
        Assert.Equal("On the list as read, it changes 1 of 3 products, such as 300001's name, \"Raw Almonds\" made \"Almonds\"; it holds 0.", replace.Preview);
        Assert.Equal("Almonds", design.Products.Single(p => p.Code == "300001").Name);

        // A pattern that cannot run is kept as typed, and its problem said.
        replace.Pattern = "(";
        Assert.StartsWith("pattern: ", replace.Problems, StringComparison.Ordinal);
        Assert.Equal("(", replace.Pattern);
        replace.Pattern = "^Raw ";

        // Moved before the weight rule, it reads the name as the list gives it.
        replace.MoveUpCommand.Execute(null);
        Assert.Equal([RuleStep.Replace, RuleStep.Quantity], north.Products.Rules.Select(r => r.Step));
        RuleCard moved = design.RuleCards[0];
        Assert.True(moved.IsOpen);
        Assert.Equal((false, true), (moved.CanMoveUp, moved.CanMoveDown));
        Assert.Equal("On the list as read, it changes 1 of 3 products, such as 300001's name, \"Raw Almonds 28oz\" made \"Almonds 28oz\"; it holds 0.", moved.Preview);
        Assert.Equal(("Almonds", "28"), (design.Products.Single(p => p.Code == "300001").Name, design.Products.Single(p => p.Code == "300001").Get("fixedWeight")));

        // A lookup, for its table; and an extract, for the fudge only.
        design.AddRuleCommand.Execute(RuleStep.Lookup);
        RuleCard lookup = design.RuleCards[2];
        Assert.True(lookup.CanFail);
        Assert.Contains("table: is empty", lookup.Problems, StringComparison.Ordinal);
        Assert.Contains("into: names no field to write", lookup.Problems, StringComparison.Ordinal);
        lookup.From = "dept";
        lookup.Into = "department";
        lookup.AddEntryCommand.Execute(null);
        lookup.Table[0].Value = "BG";
        lookup.Table[0].StandsFor = "Bagged nuts";
        lookup.AddEntryCommand.Execute(null);
        Assert.Equal("Bagged nuts", Assert.Single(north.Products.Rules[2].Table).Value);

        // A problem with the rule as a whole is said on its card without the rule's place.
        lookup.Into = "itemNumber";
        Assert.Contains(design.Problems, p => p.Text.StartsWith("rules[2]: writes itemNumber", StringComparison.Ordinal));
        Assert.StartsWith("writes itemNumber", lookup.Problems, StringComparison.Ordinal);
        lookup.Into = "department";
        lookup.Failure = RuleCard.Failures[1];
        Assert.Equal(RuleFailure.Keep, north.Products.Rules[2].OnFailure);
        Assert.Equal("On the list as read, it changes 2 of 3 products, such as 300001's department, given as \"Bagged nuts\"; it holds 0, and keeps 1 as they were, to check.", lookup.Preview);
        lookup.Table[1].Value = "FD";
        lookup.Table[1].StandsFor = "Fudge";
        Assert.Equal(new Dictionary<string, string> { ["BG"] = "Bagged nuts", ["FD"] = "Fudge" }, north.Products.Rules[2].Table);
        lookup.RemoveEntryCommand.Execute(lookup.Table[1]);
        Assert.Equal(["BG"], north.Products.Rules[2].Table.Keys);
        Assert.Equal("BG stands for Bagged nuts", lookup.Table[0].ToString());

        design.AddRuleCommand.Execute(RuleStep.Extract);
        RuleCard extract = design.RuleCards[3];
        Assert.Equal([false, false, false, true], design.RuleCards.Select(c => c.IsOpen));
        extract.Pattern = " (?<flavor>\\w+)$";
        Assert.Equal("It gives flavor.", extract.Gives);
        extract.Scope = DesignerViewModel.WeightScopes[1];
        RowFilter fudge = Assert.Single(extract.Where);
        fudge.Column = "dept";
        fudge.Values.Single(v => v.Value == "FD").Chosen = true;
        Assert.Equal("^(?:FD)$", north.Products.Rules[3].Where["dept"]);
        Assert.Empty(north.Products.Rules.Single(r => r.Step == RuleStep.Quantity).Where);
        Assert.Equal("Vanilla", design.Products.Single(p => p.Code == "300003").Get("flavor"));
        Assert.Empty(design.Products.Single(p => p.Code == "300002").Get("flavor"));

        // Writing a statement the law requires, it cannot keep what was there when it fails.
        extract.Pattern = " (?<fixedWeight>\\d+)oz$";
        Assert.Equal("fixedWeight", extract.Regulated);
        Assert.StartsWith("It writes fixedWeight, a statement the law requires", extract.FailureNote, StringComparison.Ordinal);
        extract.Failure = RuleCard.Failures[1];
        Assert.StartsWith("onFailure: writes fixedWeight", extract.Problems, StringComparison.Ordinal);
        extract.Failure = RuleCard.Failures[0];
        extract.Pattern = " (?<flavor>\\w+)$";

        // Saved as set, and read back the same.
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        LoadResult loaded = ConfigLoader.Load(configFile);
        Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));
        List<ItemRule> saved = loaded.Config!.FindStation("north")!.Products.Rules;
        Assert.Equal([RuleStep.Replace, RuleStep.Quantity, RuleStep.Lookup, RuleStep.Extract], saved.Select(r => r.Step));
        Assert.Equal(("drop-raw", "^Raw "), (saved[0].Tag, saved[0].Pattern));
        Assert.Equal(("dept", "department", RuleFailure.Keep), (saved[2].From, saved[2].Into, saved[2].OnFailure));
        Assert.Equal("^(?:FD)$", saved[3].Where["dept"]);

        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        design.SelectedStation = design.Stations.Single(s => s.Id == "north");
        Assert.Equal(4, design.RuleCards.Count);
        Assert.Equal(["dept"], design.RuleCards[3].Where.Select(w => w.Column));
        Assert.Equal(DesignerViewModel.WeightScopes[1], design.RuleCards[3].Scope);

        // Removed, and the next takes its place.
        design.RuleCards[0].RemoveCommand.Execute(null);
        Assert.Equal([RuleStep.Quantity, RuleStep.Lookup, RuleStep.Extract], north.Products.Rules.Select(r => r.Step));
        Assert.Equal("rules[2]: takes flavor out of name, by \" (?<flavor>\\w+)$\", for products whose dept match.", design.RuleCards[2].Summary);
    }

    /// <summary>
    /// The examples are set on Stations (D17): a product kept from Review as the rules read
    /// it, which they then agree with; one the rules come to read otherwise says how, field
    /// by field, and takes what they give only when asked; one added and set by hand; and
    /// none called wrong while the rules have a problem. Saved, the station's file has them.
    /// </summary>
    [Fact]
    public async Task TheExamplesAreKeptFromReviewSetAndCheckedOnStations()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        string configFile = Path.Combine(site, "gumption.jsonc");
        File.WriteAllLines(Path.Combine(site, "items", "bagged.csv"),
        [
            "code,name,price,uom,net_wt,template,dept,ingredients",
            "300001,Raw Almonds 28oz,9.99,FW,,A,BG,Almonds.",
            "300002,Gummy Worms 2/8oz,3.99,FW,,A,BG,Sugar.",
            "300003,Fudge Vanilla 8oz,5.00,FW,,A,FD,Sugar.",
        ]);
        DesignerViewModel design = TestStation.Own(temp.File("station"), configFile, new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        StationProfile north = design.SelectedStation!;
        design.ProductsPath = "items/bagged.csv";
        design.WeightSource = DesignerViewModel.WeightSources[1];
        design.WeightUnits.Single(u => u.Unit == "oz").Chosen = true;
        design.SelectedRuleView = design.RuleViews.Single(v => v.Name == "All");
        Assert.False(design.HasExampleCards);
        Assert.All(design.RuleRows, r => Assert.True(r.CanKeep));
        Assert.Equal("Keep 300001 as an example", design.RuleRows.Single(r => r.Code == "300001").KeepName);

        // A row made again is a new row, though its values are the same: UI Automation gave
        // one equal to a row it had seen the old one's peer, which found nothing on screen.
        RuleRow row = design.RuleRows[0];
        Assert.NotEqual(row, row with { });

        // Kept from Review: the fields the rules read, and what they give them now. Review
        // stays on the view chosen, though its ListBox writes null back as its views are
        // made again, as it does on screen.
        design.SelectedRuleView = null;
        design.KeepExampleCommand.Execute("300001");
        Assert.Equal("All", design.SelectedRuleView?.Name);
        ExampleCard almonds = Assert.Single(design.ExampleCards);
        Assert.Equal(("Example 1", "Given name \"Raw Almonds 28oz\"."), (almonds.Title, almonds.GivenLine));
        Assert.Equal("The rules give fixedWeight \"28\", name \"Raw Almonds\".", almonds.ExpectLine);
        Assert.Equal((true, "The rules agree.", false), (almonds.Agrees, almonds.Verdict, almonds.CanTake));
        Assert.StartsWith("300001 is kept as example 1", design.Status, StringComparison.Ordinal);
        Assert.True(design.RuleRows.Single(r => r.Code == "300001").Kept);
        design.KeepExampleCommand.Execute("300001");
        Assert.Equal("300001 is an example already.", design.Status);
        design.KeepExampleCommand.Execute("300002");
        Assert.Equal("The rules hold the product.", design.ExampleCards[1].ExpectLine);
        Assert.True(design.ExampleCards[1].Agrees);

        // The rules read it otherwise: the card says how, and so does the station's check.
        design.WeightUnits.Single(u => u.Unit == "lb").Chosen = true;
        design.WeightUnits.Single(u => u.Unit == "oz").Chosen = false;
        Assert.False(design.ExampleCards[0].Agrees);
        Assert.StartsWith("The rules disagree: the rules refuse it: weight-from-name: ", design.ExampleCards[0].Verdict, StringComparison.Ordinal);
        Assert.True(design.ExampleCards[0].CanTake);
        Assert.True(design.ExampleCards[1].Agrees);
        Assert.Contains(design.Problems, p => p.Section == StationSection.Rules && p.Text.StartsWith("cases[0]: the rules refuse it", StringComparison.Ordinal));
        design.WeightUnits.Single(u => u.Unit == "oz").Chosen = true;
        Assert.True(design.ExampleCards[0].Agrees);
        Assert.DoesNotContain(design.Problems, p => p.Text.StartsWith("cases[", StringComparison.Ordinal));

        // While a rule has a problem, no example is called wrong, and none is kept.
        design.WeightUnits.Single(u => u.Unit == "oz").Chosen = false;
        design.WeightUnits.Single(u => u.Unit == "lb").Chosen = false;
        Assert.Equal("Checked once the problems with the rules above are put right.", design.ExampleCards[0].Verdict);
        Assert.False(design.ExampleCards[0].CanTake);
        design.KeepExampleCommand.Execute("300003");
        Assert.StartsWith("300003 is not kept as an example: put right the problems with the rules first", design.Status, StringComparison.Ordinal);
        Assert.Equal(2, design.ExampleCards.Count);
        design.WeightUnits.Single(u => u.Unit == "oz").Chosen = true;

        // Set by hand to say otherwise: each field that differs is said; taken, it agrees again.
        almonds = design.ExampleCards[0];
        almonds.OpenCommand.Execute(null);
        Assert.Equal("Done example 1", almonds.OpenName);
        almonds.Expect.Single(f => f.Field == "fixedWeight").Value = "27";
        almonds.Expect.Single(f => f.Field == "name").Value = "Almonds";
        Assert.Equal("The rules disagree: fixedWeight is to be \"27\", and the rules give \"28\"; name is to be \"Almonds\", and the rules give \"Raw Almonds\".", almonds.Verdict);
        Assert.Equal("27", north.Products.Cases[0].Expect["fixedWeight"]);
        almonds.TakeCommand.Execute(null);
        almonds = design.ExampleCards[0];
        Assert.True(almonds.Agrees);
        Assert.True(almonds.IsOpen);
        Assert.Equal(new Dictionary<string, string> { ["fixedWeight"] = "28", ["name"] = "Raw Almonds" }, north.Products.Cases[0].Expect);

        // Added and set by hand: what it gives, then that it holds the product, then removed.
        design.AddExampleCommand.Execute(null);
        ExampleCard cashews = design.ExampleCards[2];
        Assert.True(cashews.IsOpen);
        Assert.Equal(("No fields given yet.", "It says nothing the rules must give yet."), (cashews.GivenLine, cashews.ExpectLine));
        Assert.Equal("The rules disagree: the rules refuse it: weight-from-name: name is empty: give its fixedWeight in the item values.", cashews.Verdict);
        cashews.AddGivenCommand.Execute(null);
        cashews.Given[0].Field = "name";
        cashews.Given[0].Value = "Cashews 16oz";
        cashews.AddGivenCommand.Execute(null);
        cashews.Given[1].Field = "dept";
        Assert.Equal(["name"], north.Products.Cases[2].Given.Keys);
        cashews.RemoveFieldCommand.Execute(cashews.Given[1]);
        cashews.AddExpectCommand.Execute(null);
        cashews.Expect[0].Field = "fixedWeight";
        cashews.Expect[0].Value = "16";
        Assert.True(cashews.Agrees, cashews.Verdict);
        cashews.Outcome = ExampleCard.Outcomes[1];
        Assert.True(north.Products.Cases[2].Refused);
        Assert.False(cashews.GivesValues);
        Assert.StartsWith("The rules disagree: is to be refused, and the rules give ", cashews.Verdict, StringComparison.Ordinal);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Not saved: \"North Store\" has an error the station could not load with, on Rules: cases[2]: is to be refused, and the rules give fixedWeight \"16\", name \"Cashews\"", design.Status);
        cashews.Outcome = ExampleCard.Outcomes[0];
        Assert.True(cashews.Agrees);

        // Saved as set, and read back the same; removed, the next takes its place.
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        LoadResult loaded = ConfigLoader.Load(configFile);
        Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));
        List<RuleCase> saved = loaded.Config!.FindStation("north")!.Products.Cases;
        Assert.Equal(3, saved.Count);
        Assert.Equal(("Raw Almonds 28oz", "28"), (saved[0].Given["name"], saved[0].Expect["fixedWeight"]));
        Assert.True(saved[1].Refused);
        Assert.Equal(("Cashews 16oz", "16"), (saved[2].Given["name"], saved[2].Expect["fixedWeight"]));

        design.ExampleCards[1].RemoveCommand.Execute(null);
        Assert.Equal(["Example 1", "Example 2"], design.ExampleCards.Select(c => c.Title));
        Assert.Equal("Given name \"Cashews 16oz\".", design.ExampleCards[1].GivenLine);
        Assert.False(design.RuleRows.Single(r => r.Code == "300002").Kept);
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
