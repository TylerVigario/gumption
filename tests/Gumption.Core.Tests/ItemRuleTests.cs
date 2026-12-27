using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// Item rules (D17): a station's changes to its products' fields, as data, run the same on a
/// file or a database. A rule that cannot give a value refuses the product rather than guess.
/// </summary>
public sealed class ItemRuleTests
{
    private static ItemRule WeightFromName(params string[] units) => new()
    {
        Step = RuleStep.Quantity,
        Tag = "weight-from-name",
        From = "name",
        Rest = "name",
        Units = [.. units.Length == 0 ? ["oz", "lb"] : units],
    };

    private static (Dictionary<string, string> Fields, RuleOutcome Outcome) Run(ItemRule rule, string name)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["name"] = name };
        RuleOutcome outcome = ItemRuleSet.Compile([rule]).Apply(fields, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        return (fields, outcome);
    }

    [Theory]
    [InlineData("Raw Almonds 28oz", "28", "Raw Almonds")]
    [InlineData("Raw Almonds 28 OZ", "28", "Raw Almonds")]
    [InlineData("Raw Almonds 28oz.", "28", "Raw Almonds")]
    [InlineData("Cashews 1.5lb", "24", "Cashews")]
    [InlineData("Cashews 1 lb.", "16", "Cashews")]
    [InlineData("Cashews 2LBS", "32", "Cashews")]
    [InlineData("Pecans .5lb", "8", "Pecans")]
    [InlineData("Pecans - 12oz", "12", "Pecans")]
    [InlineData("8oz", "8", "")]
    [InlineData("Almonds28oz", "28", "Almonds")]
    [InlineData("Dark Chocolate SeaSaltCara6oz", "6", "Dark Chocolate SeaSaltCara")]
    [InlineData("Cashews1.5lb", "24", "Cashews")]
    public void AWeightAtTheEndOfTheNameIsReadInOuncesAndTakenOff(string name, string ounces, string rest)
    {
        (Dictionary<string, string> fields, RuleOutcome outcome) = Run(WeightFromName("oz", "lb", "lbs"), name);

        Assert.Empty(outcome.Misses);
        Assert.Equal(ounces, fields["fixedWeight"]);
        Assert.Equal(rest, fields["name"]);
        Assert.Equal(name, outcome.Before["name"]);
    }

    /// <summary>Whatever the rule cannot read without guessing, it refuses, and says why.</summary>
    [Theory]
    [InlineData("Dry Roasted No Salt Almonds 14", "has no weight in oz or lb at the end")]
    [InlineData("Dry Roasted No Salt Almonds 7o", "has no weight in oz or lb at the end")]
    [InlineData("Rock Candy", "has no weight in oz or lb at the end")]
    [InlineData("Gumballs Box8oz", "has no weight in oz or lb at the end")]
    [InlineData("Pecans.5lb", "has no weight in oz or lb at the end")]
    [InlineData("Mixed Nuts 1 lb 8 oz", "ends in two weights")]
    [InlineData("Mixed Nuts 1lb8oz", "ends in two weights")]
    [InlineData("Party Mix 8oz 2pk", "has no weight in oz or lb at the end")]
    [InlineData("Gummy Worms 2/8oz", "ends in a pack or a fraction")]
    [InlineData("Gummy Worms 2x8oz", "ends in a pack or a fraction")]
    [InlineData("Trail Mix 2 x 8oz", "ends in a pack or a fraction")]
    [InlineData("Pistachios 1 1/2 lb", "ends in a pack or a fraction")]
    [InlineData("Peanuts 1,000oz", "ends in a number with a comma")]
    [InlineData("Lemonade 12 fl oz", "a measure of volume, not of weight")]
    [InlineData("Fudge 1#", "ends in a weight in #, and this rule reads oz or lb")]
    [InlineData("Almonds 0oz", "ends in a weight of 0")]
    // .NET's \d is a digit in any script. Read, these threw, and the list loaded no product.
    [InlineData("Honey \uFF11\uFF12 oz", "ends in \uFF11\uFF12, written in digits other than 0 to 9")]
    [InlineData("Lot 123456789012345678901234567890 oz", "ends in a weight of 123456789012345678901234567890 oz, too large to read")]
    [InlineData("Sack 9999999999999999999999999999 lb", "ends in a weight of 9999999999999999999999999999 lb, too large to read")]
    [InlineData("", "name is empty")]
    public void WhatTheRuleCannotReadWithoutGuessingIsRefused(string name, string why)
    {
        (Dictionary<string, string> fields, RuleOutcome outcome) = Run(WeightFromName(), name);

        RuleMiss miss = Assert.Single(outcome.Misses);
        Assert.Equal("weight-from-name", miss.Rule);
        Assert.Equal(["fixedWeight"], miss.Fields);
        Assert.Contains(why, miss.Reason, StringComparison.Ordinal);
        Assert.EndsWith("give its fixedWeight in the item values", miss.Reason, StringComparison.Ordinal);
        Assert.False(fields.ContainsKey("fixedWeight"));
        Assert.Equal(name, fields["name"]);
    }

    [Fact]
    public void APoundSignIsReadOnlyWhereTheRuleSaysTheNamesUseIt()
    {
        (Dictionary<string, string> fields, RuleOutcome outcome) = Run(WeightFromName("oz", "#"), "Fudge 1#");
        Assert.Empty(outcome.Misses);
        Assert.Equal("16", fields["fixedWeight"]);
    }

    /// <summary>
    /// A name as long as its source keeps may have lost its end: a weight read from one is
    /// flagged to check, and a refusal says the end may have been cut.
    /// </summary>
    [Fact]
    public void ANameAtItsSourcesLimitIsFlaggedOrSaidToBeCut()
    {
        ItemRule rule = WeightFromName();
        rule.CutAt = 30;

        (Dictionary<string, string> whole, RuleOutcome read) = Run(rule, "Roasted Salted Pistachios 28oz");
        Assert.Empty(read.Misses);
        Assert.Equal("28", whole["fixedWeight"]);
        Assert.Equal(["weight-from-name: name \"Roasted Salted Pistachios 28oz\" is 30 characters, the most its source keeps; check its weight, 28 oz, is the whole of it"], read.Notes);

        (_, RuleOutcome cut) = Run(rule, "Dry Roasted No Salt Almonds 14");
        Assert.Contains("it is 30 characters, the most its source keeps, so its end may have been cut off", Assert.Single(cut.Misses).Reason, StringComparison.Ordinal);

        (_, RuleOutcome shorter) = Run(rule, "Raw Almonds 28oz");
        Assert.Empty(shorter.Notes);
    }

    /// <summary>
    /// A weight run into the word before it, as a register short of room writes one, is read
    /// and listed to check: where the word ends and the number starts is read, not given.
    /// </summary>
    [Fact]
    public void AWeightRunIntoTheWordBeforeItIsReadAndListedToCheck()
    {
        (Dictionary<string, string> fields, RuleOutcome read) = Run(WeightFromName(), "Almonds28oz");
        Assert.Empty(read.Misses);
        Assert.Equal("28", fields["fixedWeight"]);
        Assert.Equal(["weight-from-name: name \"Almonds28oz\" runs its weight into the word before it; check its weight, 28 oz, is the whole of it"], read.Notes);

        ItemRule limited = WeightFromName();
        limited.CutAt = 30;
        (Dictionary<string, string> both, RuleOutcome atLimit) = Run(limited, "Roasted No Salt Pistachios14oz");
        Assert.Equal("14", both["fixedWeight"]);
        Assert.Equal("Roasted No Salt Pistachios", both["name"]);
        Assert.Equal(["weight-from-name: name \"Roasted No Salt Pistachios14oz\" is 30 characters, the most its source keeps and runs its weight into the word before it; check its weight, 14 oz, is the whole of it"], atLimit.Notes);
    }

    /// <summary>
    /// A count at the end of the name is read where the rule's units name its word: into
    /// count, the number of pieces, and taken off the name, as a weight is.
    /// </summary>
    [Theory]
    [InlineData("Peppermint Sticks 6Ct", "6", "Peppermint Sticks")]
    [InlineData("Caramel Chews 12 Count", "12", "Caramel Chews")]
    [InlineData("Truffles 4 pcs", "4", "Truffles")]
    [InlineData("Truffles 1 pc.", "1", "Truffles")]
    [InlineData("Licorice Twists 24cnt", "24", "Licorice Twists")]
    public void ACountAtTheEndOfTheNameIsReadAndTakenOff(string name, string count, string rest)
    {
        (Dictionary<string, string> fields, RuleOutcome outcome) = Run(WeightFromName("oz", "lb", "ct", "cnt", "count", "pc", "pcs"), name);

        Assert.Empty(outcome.Misses);
        Assert.Equal(count, fields["count"]);
        Assert.False(fields.ContainsKey("fixedWeight"));
        Assert.Equal(rest, fields["name"]);
        Assert.Equal("weight-from-name", outcome.Written["count"]);
    }

    [Theory]
    [InlineData("Caramel Chews 2.5ct", "ends in a count of 2.5, not a whole number of pieces")]
    [InlineData("Caramel Chews 0ct", "ends in a count of 0, not a whole number of pieces")]
    [InlineData("Caramel Chews \u0666ct", "ends in \u0666, written in digits other than 0 to 9")]
    [InlineData("Fudge 8oz 4ct", "ends in two quantities")]
    [InlineData("Fudge 4ct 8oz", "ends in two quantities")]
    [InlineData("Taffy", "has no weight or count in oz or ct at the end")]
    [InlineData("Taffy 6 pk", "has no weight or count in oz or ct at the end")]
    public void ACountTheRuleCannotReadIsRefusedAndTheItemValuesMayGiveItsCount(string name, string why)
    {
        (Dictionary<string, string> fields, RuleOutcome outcome) = Run(WeightFromName("oz", "ct"), name);

        RuleMiss miss = Assert.Single(outcome.Misses);
        Assert.Contains(why, miss.Reason, StringComparison.Ordinal);
        Assert.EndsWith("give its fixedWeight or count in the item values", miss.Reason, StringComparison.Ordinal);
        Assert.Equal(["fixedWeight"], miss.Fields);
        Assert.Equal(["count"], miss.Instead);
        Assert.False(fields.ContainsKey("count"));
    }

    [Fact]
    public void ARuleThatReadsNoCountsSaysSoAndLeavesACountBeforeAWeightInTheName()
    {
        (_, RuleOutcome counted) = Run(WeightFromName(), "Peppermint Sticks 6Ct");
        RuleMiss miss = Assert.Single(counted.Misses);
        Assert.Equal("weight-from-name: name \"Peppermint Sticks 6Ct\" ends in a count in Ct, and this rule reads oz or lb: give its fixedWeight in the item values",
            $"{miss.Rule}: {miss.Reason}");
        Assert.Null(miss.Instead);

        (Dictionary<string, string> both, RuleOutcome read) = Run(WeightFromName(), "Fudge 4ct 8oz");
        Assert.Empty(read.Misses);
        Assert.Equal("8", both["fixedWeight"]);
        Assert.Equal("Fudge 4ct", both["name"]);
    }

    [Fact]
    public void ACountRunIntoTheWordOrAtTheLimitIsListedToCheck()
    {
        ItemRule rule = WeightFromName("oz", "ct");
        rule.CutAt = 30;
        (Dictionary<string, string> fields, RuleOutcome read) = Run(rule, "Assorted Chocolate Truffles6Ct");

        Assert.Equal("6", fields["count"]);
        Assert.Equal(["weight-from-name: name \"Assorted Chocolate Truffles6Ct\" is 30 characters, the most its source keeps and runs its count into the word before it; check its count, 6 Ct, is the whole of it"], read.Notes);
    }

    [Fact]
    public void TheItemValuesReleaseAProductWithAWeightOrACountAndARuleCannotKeepACount()
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"),
            "code,description\r\n" +
            "201,Taffy\r\n" +
            "202,Brittle\r\n" +
            "203,Nougat\r\n" +
            "204,Caramel Chews 6ct\r\n");
        File.WriteAllText(dir.File("values.csv"),
            "itemNumber,fixedWeight,count,countAlone\r\n" +
            "201,,12,yes\r\n" +
            "202,8,,\r\n" +
            "204,,8,\r\n");
        var config = new LabelConfig { BaseDirectory = dir.Path };
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code", ["name"] = "description" },
                Rules = [WeightFromName("oz", "ct")],
                ItemValues = "values.csv",
            },
        };

        Dictionary<string, Product> by = ProductLoader.Load(config, station).Products.ToDictionary(p => p.Code);

        // A count in the item values releases it, as a weight does.
        Assert.Empty(by["201"].Holds);
        Assert.Equal(("12", "yes"), (by["201"].Get("count"), by["201"].Get("countAlone")));
        Assert.Empty(by["202"].Holds);
        Assert.Equal("8", by["202"].Get("fixedWeight"));

        // Neither: held, naming both.
        Assert.Equal(["weight-from-name: name \"Nougat\" has no weight or count in oz or ct at the end: give its fixedWeight or count in the item values"], by["203"].Holds);

        // A count the rule read and the item values contradict: held, naming both.
        Assert.Equal(["the item values give count 8, and rule weight-from-name found 6: correct the one that is wrong, or take the item out of the rule's where"], by["204"].Holds);

        // A count is a statement the law requires, so a rule writing one cannot keep what was there.
        var keep = new ItemRule { Step = RuleStep.Extract, From = "name", Pattern = @"(?<count>\d+)ct$", OnFailure = RuleFailure.Keep };
        Assert.Contains("count", ItemRule.Regulated);
        Assert.Contains("count", ItemRuleSet.Writes(keep));
    }

    [Fact]
    public void ExtractReplaceTrimAndLookupChangeTheFieldsTheyName()
    {
        ItemRule[] rules =
        [
            new() { Step = RuleStep.Extract, From = "name", Pattern = @"^(?<name>.*?)\s+(?<count>\d+)ct$" },
            new() { Step = RuleStep.Replace, From = "name", Pattern = @"\s+", With = " " },
            new() { Step = RuleStep.Trim, From = "name" },
            new() { Step = RuleStep.Lookup, From = "dept", Into = "template", Table = new(StringComparer.OrdinalIgnoreCase) { ["12"] = "bagged", ["14"] = "fudge" } },
        ];
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["name"] = "Mint   Patties 24ct", ["dept"] = "14" };
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        RuleOutcome outcome = ItemRuleSet.Compile(rules).Apply(fields, sources);

        Assert.Empty(outcome.Misses);
        Assert.Equal("Mint Patties", fields["name"]);
        Assert.Equal("24", fields["count"]);
        Assert.Equal("fudge", fields["template"]);
        Assert.Equal("rule rules[3]", sources["template"]);
        Assert.Equal("Mint   Patties 24ct", outcome.Before["name"]);
    }

    [Fact]
    public void ARuleIsOnlyForTheProductsItsWhereMatches()
    {
        ItemRule rule = WeightFromName();
        rule.Where["dept"] = "^Bagged$";
        var fudge = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["name"] = "Fudge Vanilla", ["dept"] = "Fudge" };

        RuleOutcome outcome = ItemRuleSet.Compile([rule]).Apply(fudge, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

        Assert.Empty(outcome.Misses);
        Assert.False(fudge.ContainsKey("fixedWeight"));
    }

    [Fact]
    public void ALookupThatKeepsOnFailureFlagsTheProductAndLeavesTheField()
    {
        var rule = new ItemRule { Step = RuleStep.Lookup, Tag = "kind", From = "dept", Into = "template", OnFailure = RuleFailure.Keep, Table = new(StringComparer.OrdinalIgnoreCase) { ["12"] = "bagged" } };
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["dept"] = "99", ["template"] = "A" };

        RuleOutcome outcome = ItemRuleSet.Compile([rule]).Apply(fields, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

        Assert.Empty(outcome.Misses);
        Assert.Equal(["kind: dept \"99\" is not in its table; kept as it was"], outcome.Notes);
        Assert.Equal("A", fields["template"]);
    }
}

/// <summary>Rules, the item values and the exclude filter, as a station's list is read (D17).</summary>
public sealed class ItemRuleLoadTests
{
    /// <summary>
    /// The weight comes from the name where it is there, from the item values where it is
    /// not, and a product with neither is held, naming the rule and the name. A weight the
    /// item values give that differs from the name's holds the product until they agree.
    /// </summary>
    [Fact]
    public void TheNameTheItemValuesAndAHoldGiveEachProductItsWeight()
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"),
            "code,description,dept\r\n" +
            "101,Raw Almonds 28oz,Bagged\r\n" +
            "102,Dry Roasted No Salt Almonds 14,Bagged\r\n" +
            "103,Yogurt Covered Pretzels,Bagged\r\n" +
            "104,Smoked Almonds 7oz,Bagged\r\n" +
            "105,Rock Candy,Bagged\r\n" +
            "106,Old Stock 8oz,Discontinued\r\n");
        File.WriteAllText(dir.File("values.csv"),
            "itemNumber,fixedWeight,name\r\n" +
            "102,14,Dry Roasted No Salt Almonds\r\n" +
            "103,10,\r\n" +
            "104,8,\r\n");
        var config = new LabelConfig { BaseDirectory = dir.Path };
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code", ["name"] = "description" },
                Exclude = new(StringComparer.OrdinalIgnoreCase) { ["dept"] = "^Discontinued$" },
                Rules = [new ItemRule { Step = RuleStep.Quantity, Tag = "weight-from-name", From = "name", Rest = "name", Units = ["oz", "lb"], CutAt = 30 }],
                ItemValues = "values.csv",
            },
        };

        ProductLoadResult result = ProductLoader.Load(config, station);
        Dictionary<string, Product> by = result.Products.ToDictionary(p => p.Code);

        Assert.Equal(["101", "102", "103", "104", "105"], by.Keys);
        Assert.Contains(result.Problems, p => p.Contains("1 row left out by the exclude filter", StringComparison.Ordinal));

        // From the name.
        Assert.Empty(by["101"].Holds);
        Assert.Equal("28", by["101"].Get("fixedWeight"));
        Assert.Equal("Raw Almonds", by["101"].Name);
        Assert.Equal("rule weight-from-name", by["101"].Sources["fixedWeight"]);
        Assert.Equal("Raw Almonds 28oz", by["101"].Before["name"]);
        Assert.Equal("793", by["101"].Get("fixedWeightGrams")); // worked out after the rules

        // Cut off by the register: the item values give the weight and the whole name.
        Assert.Empty(by["102"].Holds);
        Assert.Equal("14", by["102"].Get("fixedWeight"));
        Assert.Equal("Dry Roasted No Salt Almonds", by["102"].Name);
        Assert.Equal("item values (values.csv)", by["102"].Sources["fixedWeight"]);

        // No weight in the name: the item values give it.
        Assert.Empty(by["103"].Holds);
        Assert.Equal("10", by["103"].Get("fixedWeight"));

        // The two disagree: held, naming both.
        Assert.Equal(["the item values give fixedWeight 8, and rule weight-from-name found 7: correct the one that is wrong, or take the item out of the rule's where"], by["104"].Holds);

        // Neither: held, naming the rule and the name.
        Assert.Equal(["weight-from-name: name \"Rock Candy\" has no weight in oz or lb at the end: give its fixedWeight in the item values"], by["105"].Holds);
    }

    /// <summary>
    /// An example made from a product holds the fields the rules read as the list gave them,
    /// not as the item values corrected them, and what the rules give them now: the rules
    /// agree with it as made. Rules that cannot run make none.
    /// </summary>
    [Fact]
    public void AnExampleMadeFromAProductIsTheListsFieldsAndWhatTheRulesGiveThem()
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"),
            "code,description,dept,price\r\n" +
            "101,Raw Almonds 28oz,Bagged,9.99\r\n" +
            "102,Dry Roasted No Salt Almonds 14,Bagged,9.99\r\n" +
            "103,Fudge Vanilla 8oz,Fudge,5.00\r\n");
        File.WriteAllText(dir.File("values.csv"),
            "itemNumber,fixedWeight,name\r\n" +
            "102,14,Dry Roasted No Salt Almonds\r\n");
        List<ItemRule> rules =
        [
            new ItemRule { Step = RuleStep.Quantity, Tag = "weight-from-name", From = "name", Rest = "name", Units = ["oz"], CutAt = 30, Where = new(StringComparer.OrdinalIgnoreCase) { ["dept"] = "^Bagged$" } },
            new ItemRule { Step = RuleStep.Lookup, From = "dept", Into = "shelf", Table = new(StringComparer.OrdinalIgnoreCase) { ["Bagged"] = "Nuts", ["Fudge"] = "Sweets" } },
        ];
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code", ["name"] = "description" },
                Rules = rules,
                ItemValues = "values.csv",
            },
        };
        Dictionary<string, Product> by = ProductLoader.Load(new LabelConfig { BaseDirectory = dir.Path }, station).Products.ToDictionary(p => p.Code);
        ItemRuleSet set = ItemRuleSet.Compile(rules);

        RuleCase read = ItemRuleCheck.ExampleOf(rules, by["101"])!;
        Assert.Equal(new Dictionary<string, string> { ["name"] = "Raw Almonds 28oz", ["dept"] = "Bagged" }, read.Given);
        Assert.Equal(new Dictionary<string, string> { ["fixedWeight"] = "28", ["name"] = "Raw Almonds", ["shelf"] = "Nuts" }, read.Expect);
        Assert.False(read.Refused);
        Assert.Null(ItemRuleCheck.Case(set, read));

        // The item values give its weight and name; the rules, from the list, refuse it.
        Assert.Empty(by["102"].Holds);
        RuleCase cut = ItemRuleCheck.ExampleOf(rules, by["102"])!;
        Assert.Equal("Dry Roasted No Salt Almonds 14", cut.Given["name"]);
        Assert.True(cut.Refused);
        Assert.Empty(cut.Expect);
        Assert.Null(ItemRuleCheck.Case(set, cut));

        // Outside the weight rule's where: it says the rules give it no weight.
        RuleCase fudge = ItemRuleCheck.ExampleOf(rules, by["103"])!;
        Assert.Equal(new Dictionary<string, string> { ["fixedWeight"] = string.Empty, ["name"] = "Fudge Vanilla 8oz", ["shelf"] = "Sweets" }, fudge.Expect);
        Assert.Null(ItemRuleCheck.Case(set, fudge));

        Assert.Null(ItemRuleCheck.ExampleOf([.. rules, new ItemRule { Step = RuleStep.Replace, From = "name", Pattern = "(" }], by["101"]));

        // Every field the rules give otherwise is said, not only the first; and a refusal.
        Assert.Empty(ItemRuleCheck.Differences(set, read));
        read.Expect["fixedWeight"] = "27";
        read.Expect["shelf"] = "Bins";
        Assert.Equal(["fixedWeight is to be \"27\", and the rules give \"28\"", "shelf is to be \"Bins\", and the rules give \"Nuts\""], ItemRuleCheck.Differences(set, read));
        cut.Refused = false;
        cut.Expect["name"] = "Dry Roasted No Salt Almonds";
        Assert.Equal([ItemRuleCheck.Case(set, cut)!], ItemRuleCheck.Differences(set, cut));
        Assert.StartsWith("the rules refuse it: weight-from-name: ", ItemRuleCheck.Differences(set, cut)[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ItemValuesThatCannotBeReadHoldEveryProductAndSaySo()
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"), "code,name\r\n1,Rock Candy\r\n");
        var config = new LabelConfig { BaseDirectory = dir.Path };
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code" },
                Rules = [new ItemRule { Step = RuleStep.Quantity, From = "name", Units = ["oz"] }],
                ItemValues = "missing.csv",
            },
        };

        ProductLoadResult result = ProductLoader.Load(config, station);

        Assert.Contains(result.Problems, p => p.StartsWith("missing.csv: the item values could not be read", StringComparison.Ordinal));
        IReadOnlyList<string> holds = Assert.Single(result.Products).Holds;
        Assert.StartsWith("the item values could not be read, so what they correct is not known: ", holds[0], StringComparison.Ordinal);
        Assert.Equal("rules[0]: name \"Rock Candy\" has no weight in oz at the end: give its fixedWeight in the item values", holds[1]);
    }

    /// <summary>
    /// A row is read when it matches every <c>include</c>, at least one <c>includeAny</c>, and
    /// no <c>exclude</c>; how many each left out is said, each row counted once.
    /// </summary>
    [Theory]
    [InlineData("", "", "", "1 2 3 4 5 6", "")]
    [InlineData("", "dept=^Bagged$ kind=^Gift$", "", "1 2 3 5", "2 rows left out by the includeAny filter")]
    [InlineData("state=^On$", "dept=^Bagged$ kind=^Gift$", "", "1 2 5", "1 row left out by the include filter|2 rows left out by the includeAny filter")]
    [InlineData("state=^On$", "dept=^Bagged$ kind=^Gift$", "name=^Old", "1 2", "1 row left out by the include filter|2 rows left out by the includeAny filter|1 row left out by the exclude filter")]
    [InlineData("", "", "dept=^Gone$ kind=^Gift$", "1 4", "4 rows left out by the exclude filter")]
    [InlineData("", "dept=^Bagged$", "", "1 2", "4 rows left out by the includeAny filter")]
    [InlineData("", "DEPT=^None$ kind=^None$", "", "", "6 rows left out by the includeAny filter")]
    public void ARowIsReadWhenItMatchesEveryIncludeOneOfIncludeAnyAndNoExclude(string include, string any, string exclude, string read, string said)
    {
        var items = new ItemList("items.csv", ["code", "name", "dept", "kind", "state"],
        [
            ["1", "Raw Almonds", "Bagged", "", "On"],
            ["2", "Smoked Almonds", "Bagged", "Gift", "On"],
            ["3", "Fudge Box", "Fudge", "Gift", "Off"],
            ["4", "Fudge Vanilla", "Fudge", "Treat", "On"],
            ["5", "Old Gift Tin", "Gone", "Gift", "On"],
            ["6", "Old Stock", "Gone", "Treat", "On"],
        ], []);
        var spec = new ProductSourceSpec
        {
            Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code" },
            Include = Filters(include),
            IncludeAny = Filters(any),
            Exclude = Filters(exclude),
        };

        ProductLoadResult result = ProductLoader.Load(spec, ItemsLoad.Read(items), null);

        Assert.Equal(read, string.Join(' ', result.Products.Select(p => p.Code)));
        Assert.Equal(said, string.Join('|', result.Problems.Select(p => p.Replace("items.csv: ", string.Empty, StringComparison.Ordinal))));

        static Dictionary<string, string> Filters(string text) =>
            text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(f => f.Split('=')).ToDictionary(f => f[0], f => f[1], StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void ARuleReadingAFieldTheListLacksIsAColumnFault()
    {
        var items = new ItemList("items.csv", ["code", "name"], [["1", "A"]], []);
        var spec = new ProductSourceSpec
        {
            Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code" },
            Rules = [new ItemRule { Step = RuleStep.Lookup, From = "dept", Into = "template", Table = new() { ["1"] = "a" } }],
            IncludeAny = new(StringComparer.OrdinalIgnoreCase) { ["category"] = "^gifts$" },
            Exclude = new(StringComparer.OrdinalIgnoreCase) { ["status"] = "^gone$" },
        };

        IReadOnlyList<string> faults = ProductLoader.ColumnFaults(items, spec);

        Assert.Contains(faults, f => f.Contains("\"category\", which the includeAny filter names", StringComparison.Ordinal));
        Assert.Contains(faults, f => f.Contains("\"status\", which the exclude filter names", StringComparison.Ordinal));
        Assert.Contains(faults, f => f.Contains("\"dept\", which rule rules[0] reads", StringComparison.Ordinal));
    }
}

/// <summary>The configuration's check of rules and their examples (D17).</summary>
public sealed class ItemRuleCheckTests
{
    private static List<ConfigIssue> Check(ProductSourceSpec spec)
    {
        var issues = new List<ConfigIssue>();
        ItemRuleCheck.Validate(spec, "products", (w, m) => issues.Add(new ConfigIssue(IssueSeverity.Error, w, m)));
        return issues;
    }

    [Fact]
    public void ARuleWritingTheWeightCannotKeepAGuessWhenItFails()
    {
        var spec = new ProductSourceSpec { Rules = [new ItemRule { Step = RuleStep.Quantity, From = "name", Units = ["oz"], OnFailure = RuleFailure.Keep }] };

        ConfigIssue issue = Assert.Single(Check(spec));
        Assert.Equal("products.rules[0].onFailure", issue.Where);
        Assert.StartsWith("writes fixedWeight, a statement the law requires", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EachStepNeedsWhatItReadsAndWrites()
    {
        var spec = new ProductSourceSpec
        {
            Rules =
            [
                new ItemRule { Step = RuleStep.Quantity, Tag = "a", From = "name" },
                new ItemRule { Step = RuleStep.Quantity, Tag = "a", From = "name", Units = ["kg"] },
                new ItemRule { Step = RuleStep.Extract, From = "name", Pattern = @"(\d+)oz$" },
                new ItemRule { Step = RuleStep.Replace, From = "", Pattern = "^(?!x)" },
                new ItemRule { Step = RuleStep.Lookup, From = "dept" },
                new ItemRule { Step = RuleStep.Extract, From = "name", Pattern = "^(?<itemNumber>\\d+)" },
            ],
        };

        List<ConfigIssue> issues = Check(spec);

        Assert.Contains(issues, i => i.Where == "products.rules[0].units" && i.Message.StartsWith("names no unit", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Where == "products.rules[1].tag");
        Assert.Contains(issues, i => i.Where == "products.rules[1].units" && i.Message.StartsWith("\"kg\" is not a weight", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Where == "products.rules[2].pattern" && i.Message.StartsWith("names no group", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Where == "products.rules[3].from");
        Assert.Contains(issues, i => i.Where == "products.rules[3].pattern" && i.Message.Contains("negative lookahead", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Where == "products.rules[4].table");
        Assert.Contains(issues, i => i.Where == "products.rules[4].into");
        Assert.Contains(issues, i => i.Where == "products.rules[5]" && i.Message.StartsWith("writes itemNumber", StringComparison.Ordinal));
    }

    /// <summary>The examples run when the configuration loads: one the rules read otherwise is an error, saying how.</summary>
    [Fact]
    public void AnExampleTheRulesDoNotAgreeWithIsAnError()
    {
        var spec = new ProductSourceSpec
        {
            Rules = [new ItemRule { Step = RuleStep.Quantity, Tag = "weight-from-name", From = "name", Rest = "name", Units = ["oz", "lb"] }],
            Cases =
            [
                new RuleCase { Given = new() { ["name"] = "Smoked Almonds 7oz" }, Expect = new() { ["name"] = "Smoked Almonds", ["fixedWeight"] = "7" } },
                new RuleCase { Given = new() { ["name"] = "Smoked Almonds 7o" }, Refused = true },
                new RuleCase { Given = new() { ["name"] = "Cashews 1.5lb" }, Expect = new() { ["fixedWeight"] = "24.0" } },
                new RuleCase { Given = new() { ["name"] = "Cashews 1lb" }, Expect = new() { ["fixedWeight"] = "1" } },
                new RuleCase { Given = new() { ["name"] = "Cashews 1lb" }, Refused = true },
                new RuleCase { Given = new() { ["name"] = "Rock Candy" }, Expect = new() { ["name"] = "Rock Candy" } },
                new RuleCase { Given = new() { ["name"] = "Rock Candy" } },
            ],
        };

        List<ConfigIssue> issues = Check(spec);

        Assert.Equal(["products.cases[3]", "products.cases[4]", "products.cases[5]", "products.cases[6]"], issues.Select(i => i.Where));
        Assert.Equal("fixedWeight is to be \"1\", and the rules give \"16\"", issues[0].Message);
        Assert.Equal("is to be refused, and the rules give fixedWeight \"16\", name \"Cashews\"", issues[1].Message);
        Assert.Equal("the rules refuse it: weight-from-name: name \"Rock Candy\" has no weight in oz or lb at the end: give its fixedWeight in the item values", issues[2].Message);
        Assert.Equal("the rules refuse it: weight-from-name: name \"Rock Candy\" has no weight in oz or lb at the end: give its fixedWeight in the item values", issues[3].Message);
    }

    /// <summary>
    /// The example of rules and their cases in docs/product-data.md, as written there, loads
    /// clean in a station's products; and with an example the rules read otherwise, it is
    /// refused.
    /// </summary>
    [Fact]
    public void TheDocumentedExampleLoadsAndAWrongCaseIsRefused()
    {
        string guide = File.ReadAllText(Path.Combine(Repo.Root, "docs", "product-data.md")).ReplaceLineEndings("\n");
        int section = guide.IndexOf("\n## Rules and item values\n", StringComparison.Ordinal);
        Assert.True(section >= 0, "docs/product-data.md has no section \"Rules and item values\"");
        int start = guide.IndexOf("```jsonc\n", section, StringComparison.Ordinal) + "```jsonc\n".Length;
        string example = guide[start..guide.IndexOf("```", start, StringComparison.Ordinal)];
        Assert.StartsWith("\"rules\": [", example, StringComparison.Ordinal);

        using TempFolder dir = Fixture.Temp();
        foreach (string file in Directory.EnumerateFiles(Fixture.Folder, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(dir.Path, Path.GetRelativePath(Fixture.Folder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        string config = dir.File("gumption.jsonc");
        string text = File.ReadAllText(config);
        text = text.Replace("\"path\": \"items/north.csv\",", "\"path\": \"items/north.csv\",\n" + example + ",", StringComparison.Ordinal);
        File.WriteAllText(config, text);
        LoadResult loaded = ConfigLoader.Load(config);
        Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));
        StationProfile north = loaded.Config!.FindStation("north")!;
        Assert.Equal(["weight-from-name"], north.Products.Rules.Select(r => r.Tag));
        Assert.Equal(2, north.Products.Cases.Count);

        File.WriteAllText(config, text.Replace("\"fixedWeight\": \"28\"", "\"fixedWeight\": \"27\"", StringComparison.Ordinal));
        ConfigIssue wrong = Assert.Single(ConfigLoader.Load(config).Issues, i => i.Severity == IssueSeverity.Error);
        Assert.EndsWith("products.cases[0]", wrong.Where, StringComparison.Ordinal);
        Assert.Equal("fixedWeight is to be \"27\", and the rules give \"28\"", wrong.Message);
    }

    /// <summary>A station's file names a rule's step always, and leaves out what is not set.</summary>
    [Fact]
    public void ARuleIsWrittenWithItsStepAndWhatIsSetOnly()
    {
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Rules = [new ItemRule { Step = RuleStep.Quantity, From = "name", Units = ["oz"] }],
            },
        };

        string json = StationStore.Serialize(station);

        Assert.Contains("\"rules\": [", json, StringComparison.Ordinal);
        Assert.Contains("\"step\": \"quantity\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("onFailure", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"where\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"cases\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"includeAny\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"exclude\"", json, StringComparison.Ordinal);
    }
}
