using System.Text.RegularExpressions;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// What somebody must approve before a label prints it (D80, D81): what counts as approved, which
/// labels it stops, whose approval each statement needs, and that nothing gets round it.
/// </summary>
public sealed class ApprovalTests
{
    private const string Header = "product,status,ingredients,allergens,size,organic,approval,approval_note\n";

    [Theory]
    [InlineData("approved", "", null)]
    [InlineData("  Approved ", "checked against the sheet", null)]
    [InlineData("", "", "its facts are not approved: \"approval\" is blank (almonds)")]
    [InlineData("", "waiting for the maker's sheet", "its facts are not approved: \"approval\" is blank (almonds: waiting for the maker's sheet)")]
    [InlineData("rejected", "sesame is missing", "its facts are not approved: \"approval\" is \"rejected\" (almonds: sesame is missing)")]
    [InlineData("not approved", "", "its facts are not approved: \"approval\" is \"not approved\" (almonds)")]
    [InlineData("approv\uFFFDd", "", "its facts are not approved: \"approval\" cannot be read (almonds)")]
    public void OnlyFactsSaidToBeApprovedPrint(string approval, string note, string? refusal)
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read($"almonds,current,Almonds.,Contains: Almonds.,8,,{approval},{note}\n");
        Product product = products[0];

        LabelRender label = Render(config, station, config.FindTemplate("standard")!, product);

        Assert.Equal(refusal, label.WhyNotPrintable);
        PreflightRow row = Assert.Single(Preflight.Run(config, station, [product]));
        Assert.Equal(refusal is null, row.Status != PreflightStatus.Blocked);
        Assert.Equal(refusal is null ? [] : [refusal], row.Stops);
    }

    [Fact]
    public void AStationThatDoesNotAskPrintsThem()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read("almonds,current,Almonds.,Contains: Almonds.,8,,rejected,wrong\n", p => p.Columns.Remove("approval"));

        Assert.True(Render(config, station, config.FindTemplate("standard")!, products[0]).Printable);
    }

    /// <summary>
    /// A new recipe waits as a row that is not current while the approved one prints. A
    /// correction takes its place at once, and the label stops until that is approved.
    /// </summary>
    [Theory]
    [InlineData("current", "upcoming", "Almonds.", true)]
    [InlineData("superseded", "current", "Almonds, salt.", false)]
    public void AnApprovedVersionPrintsWhileANewOneWaits(string old, string @new, string ingredients, bool prints)
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            $"almonds,{old},Almonds.,Contains: Almonds.,8,,approved,\nalmonds,{@new},\"Almonds, salt.\",Contains: Almonds.,8,,,\n");

        Assert.Equal(ingredients, products[0].Get("ingredients"));
        Assert.Equal(prints, Render(config, station, config.FindTemplate("standard")!, products[0]).Printable);
    }

    /// <summary>That somebody approved the words answers nothing the checks ask of them (D48).</summary>
    [Fact]
    public void AnApprovalQuietsNoOtherCheck()
    {
        const string facts = "almonds,current,\"Almonds, peanuts, wheat flour.\",Contains: Almonds.,8,,approved,\n";
        (StationProfile asks, LabelConfig config, IReadOnlyList<Product> approved) = Read(facts);
        (StationProfile silent, LabelConfig without, IReadOnlyList<Product> plain) = Read(facts, p => p.Columns.Remove("approval"));

        IReadOnlyList<string> findings = Assert.Single(Preflight.Run(config, asks, [approved[0]])).Findings;

        Assert.Contains(findings, f => f.Contains("peanut", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(Assert.Single(Preflight.Run(without, silent, [plain[0]])).Findings, findings);
    }

    /// <summary>A shelf tag that prints what the register gives says nothing that was to be approved.</summary>
    [Fact]
    public void ALabelThatPrintsNoFactsStillPrints()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read("almonds,current,Almonds.,Contains: Almonds.,8,,,\n");

        TemplateSpec tag = config.FindTemplate("small-footer")!;
        tag.Zones.RemoveAll(z => z.Regulated); // the footer that does not fit

        Assert.NotNull(products[0].Approvals!.Why("ingredients"));
        Assert.Null(Render(config, station, tag, products[0]).WhyNotPrintable);
    }

    /// <summary>Which elements make a label one that prints facts, one added at a time to a design that prints none.</summary>
    [Theory]
    [InlineData("{ingredients}", null, true)]
    [InlineData("{allergens}", null, true)]
    [InlineData("{facts.organic}", null, true)] // blank: that there is nothing to say is for approving too
    [InlineData("Organic", "{facts.organic}", true)]
    [InlineData("{ingredients}", "{allergens}", true)]
    [InlineData("{weight}", null, true)] // a format that prints a fact
    [InlineData("{netQuantity:upper}", null, true)] // a weight a rule reads from one
    [InlineData("{fixedWeight} oz", null, true)]
    [InlineData("{ingredients}", "{station.nothing}", false)] // left off, whatever the facts say
    [InlineData("{name} {price}", null, false)]
    [InlineData("{ingredients}", "{price:D5}", true)] // a condition that cannot be read, 4.99 being no whole number, leaves nothing off
    public void ALabelIsAskedAboutWhereItPrintsAFactOrTurnsOnOne(string text, string? when, bool asked)
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            "almonds,current,Almonds.,Contains: Almonds.,8 oz,,,\n",
            rules: [new ItemRule { Step = RuleStep.Quantity, From = "facts.size", Units = ["oz"], Into = "fixedWeight" }]);
        TemplateSpec template = config.FindTemplate("small-footer")!;
        template.WeightFormats["FW"] = "{facts.size}";
        template.Zones.Add(new ZoneSpec { Id = "more", Type = ZoneType.Text, Text = text, When = when, X = Length.Zero, Y = Length.Zero, Width = Length.Parse("2in"), Height = Length.Parse("1in") });

        string? refusal = Approval.Refusal(new FieldContext(products[0], station, template, DateTime.Today));

        Assert.Equal(asked, refusal is not null);
    }

    /// <summary>A net quantity may be a count, and a weight is written as its unit says.</summary>
    [Theory]
    [InlineData("count", "{netQuantity:upper}", true)]
    [InlineData("uom", "{weight}", true)]
    [InlineData("uom", "{netQuantity:upper}", false)]
    [InlineData("count", "{weight}", false)]
    public void ACountOrAUnitFromTheFactsIsAskedAbout(string field, string text, bool asked)
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read("almonds,current,Almonds.,,8,,,\n", p => p.Columns[field] = "facts.size");
        TemplateSpec template = config.FindTemplate("small-footer")!;
        template.WeightFormats.Clear();
        template.Zones.Add(new ZoneSpec { Id = "more", Type = ZoneType.Text, Text = text, X = Length.Zero, Y = Length.Zero, Width = Length.Parse("2in"), Height = Length.Parse("1in") });

        Assert.Equal(asked, Approval.Refusal(new FieldContext(products[0], station, template, DateTime.Today)) is not null);
    }

    /// <summary>
    /// What approved looks like is the site's to say: a word, people's initials, a date, a ticked
    /// box, or anything at all. It is the whole of what is written, so "not approved" is no approval.
    /// </summary>
    [Theory]
    [InlineData("approved", "Not approved", false)]
    [InlineData("approved", "approved, but ask about sesame", false)]
    [InlineData("yes", " Yes ", true)]
    [InlineData("yes|approved", "approved", true)]
    [InlineData("true", "TRUE", true)] // a ticked box, as a spreadsheet saves one
    [InlineData("true", "FALSE", false)]
    [InlineData("AB|CD", "cd", true)]
    [InlineData("AB|CD", "EF", false)]
    [InlineData(@"\d{4}-\d\d-\d\d", "2026-12-30", true)]
    [InlineData(@"\d{4}-\d\d-\d\d", "waiting", false)]
    [InlineData(".+", "Ann Baker", true)]
    [InlineData(".+", "  ", false)]
    [InlineData(".*", "", false)] // blank is never approved, whatever the pattern takes
    [InlineData(".+", "Ann \uFFFD", false)]
    public void WhatCountsAsApprovedIsTheSitesToSay(string approved, string said, bool prints)
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            $"almonds,current,Almonds.,Contains: Almonds.,8,,\"{said}\",\n", p => p.Approved = approved);

        Assert.Equal(prints, Render(config, station, config.FindTemplate("standard")!, products[0]).Printable);
    }

    /// <summary>The line breaks of a cell are somebody's writing too.</summary>
    [Fact]
    public void AnythingWrittenMayBeOnTwoLines()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            "almonds,current,Almonds.,Contains: Almonds.,8,,\"Ann\n2026-12-30\",\n", p => p.Approved = ".+");

        Assert.True(Render(config, station, config.FindTemplate("standard")!, products[0]).Printable);
    }

    [Fact]
    public void ANutritionPanelFromTheFactsIsAskedAbout()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read("almonds,current,Almonds.,,8,,,\n");
        TemplateSpec template = config.FindTemplate("small-footer")!;
        template.Zones.Add(new ZoneSpec { Id = "panel", Type = ZoneType.NutritionFacts, Panel = "facts.panel", X = Length.Zero, Y = Length.Zero, Width = Length.Parse("2in"), Height = Length.Parse("3in") });

        Assert.NotNull(Approval.Refusal(new FieldContext(products[0], station, template, DateTime.Today)));
    }

    /// <summary>
    /// An approval is of the row it is in (D81). Words given in the item values, or in the list,
    /// need the approval of their own row, whatever the facts' says, and that row's is enough.
    /// </summary>
    [Theory]
    [InlineData("approved", "", "its row in the item values is not approved: \"approval\" is blank")]
    [InlineData("approved", "rejected", "its row in the item values is not approved: \"approval\" is \"rejected\"")]
    [InlineData("", "approved", null)]
    [InlineData("", "", "its row in the item values is not approved: \"approval\" is blank")]
    public void WhatTheItemValuesGiveNeedsTheApprovalOfItsOwnRow(string facts, string values, string? refusal)
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            $"almonds,current,Almonds.,Contains: Almonds.,8,,{facts},\n", values: $"itemNumber,ingredients,allergens,approval\n1,\"Almonds, salt.\",Contains: Almonds.,{values}\n");

        Assert.Equal("Almonds, salt.", products[0].Get("ingredients"));
        Assert.Equal(refusal, Render(config, station, config.FindTemplate("standard")!, products[0]).WhyNotPrintable);
    }

    /// <summary>A file of item values with no approvals has none, and a column that names itself the facts' is not the facts'.</summary>
    [Theory]
    [InlineData("itemNumber,ingredients,allergens", "")]
    [InlineData("itemNumber,ingredients,allergens,facts.approval", ",approved")]
    public void ItemValuesThatSayNothingOfApprovalHaveNone(string header, string more)
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            "almonds,current,Almonds.,Contains: Almonds.,8,,approved,\n", values: $"{header}\n1,Almonds.,Contains: Almonds.{more}\n");

        Assert.Equal("its row in the item values is not approved: there is no column \"approval\"", Render(config, station, config.FindTemplate("standard")!, products[0]).WhyNotPrintable);
    }

    /// <summary>Nor has one where only the columns chosen are read, and the approval's is not among them, or is gone.</summary>
    [Theory]
    [InlineData(null, "no column there is mapped to approval")]
    [InlineData("Approved by", "there is no column \"Approved by\"")]
    [InlineData("Ok|Also ok", "\"Ok\" or \"Also ok\" is blank")]
    public void ItemValuesColumnsThatLeaveItOutGiveNone(string? column, string why)
    {
        (_, _, IReadOnlyList<Product> products) = Read("almonds,current,Almonds.,Contains: Almonds.,8,,approved,\n", p =>
        {
            p.ItemValuesColumns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "PLU", ["ingredients"] = "Made of" };
            if (column is not null)
            {
                p.ItemValuesColumns["approval"] = column;
            }
        }, values: "PLU,Made of,approval,Ok\n1,Almonds.,approved,\n");

        Assert.Equal($"its row in the item values is not approved: {why}", products[0].Approvals!.Why("ingredients"));
    }

    /// <summary>What the item values give that is no statement, such as a weight, makes nothing of theirs for approving.</summary>
    [Fact]
    public void AWeightInTheItemValuesNeedsNoApproval()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            "almonds,current,Almonds.,Contains: Almonds.,8,,approved,\n", values: "itemNumber,fixedWeight,ingredients,noIngredientList,approval\n1,7,,,\n");

        Assert.Equal("7", products[0].Get("fixedWeight"));
        Assert.Null(Render(config, station, config.FindTemplate("standard")!, products[0]).WhyNotPrintable);
    }

    /// <summary>
    /// Ingredients the facts do not have may come from the list. The facts' approval does not vouch
    /// for them, and the list's own does, for a product with no facts as well.
    /// </summary>
    [Theory]
    [InlineData("facts.approval", "approved", "its row in the product list is not approved: no column there is mapped to approval")]
    [InlineData("facts.approval|Checked by", "approved", null)]
    [InlineData("facts.approval|checked", "approved", "its row in the product list is not approved: there is no column \"checked\"")]
    [InlineData("facts.approval|Note|Comment", "approved", "its row in the product list is not approved: \"Note\" or \"Comment\" is blank")]
    public void IngredientsFromTheListNeedTheApprovalOfTheirRowThere(string approval, string facts, string? refusal)
    {
        const string items = "code,name,price,uom,Ingredients,Allergens,Checked by,Note,Comment\n1,Almonds,4.99,FW,Almonds.,Contains: Almonds.,approved,,\n2,Cashews,5.99,FW,Cashews.,Contains: Cashews.,approved,,\n";
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read($"almonds,current,,,8,,{facts},\n", p =>
        {
            p.Columns["approval"] = approval;
            p.Columns["allergens"] = "facts.allergens|allergens";
        }, items: items);
        TemplateSpec standard = config.FindTemplate("standard")!;

        Assert.Equal(("Almonds.", refusal), (products[0].Get("ingredients"), Render(config, station, standard, products[0]).WhyNotPrintable));
        Assert.Equal(("Cashews.", refusal), (products[1].Get("ingredients"), Render(config, station, standard, products[1]).WhyNotPrintable));
    }

    /// <summary>A label with words from two rows that are not approved says both, so that one is not mended for the other to stop it.</summary>
    [Fact]
    public void ALabelWithWordsFromTwoRowsSaysWhatIsWrongWithEach()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            "almonds,current,Almonds.,Contains: Almonds.,8,,rejected,\n", values: "itemNumber,ingredients,approval\n1,Almonds.,\n");

        Assert.Equal(
            "its row in the item values is not approved: \"approval\" is blank; its facts are not approved: \"approval\" is \"rejected\" (almonds)",
            Render(config, station, config.FindTemplate("standard")!, products[0]).WhyNotPrintable);
    }

    /// <summary>A product with no facts, where the facts give the statement, has had nobody look at it.</summary>
    [Fact]
    public void AProductWithNoFactsHasNoneApproved()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            "almonds,current,Almonds.,Contains: Almonds.,8,,approved,\n", values: "itemNumber,ingredients,approval\n2,Cashews.,approved\n");

        // Somebody approved the ingredients, and nobody that it has no allergens: the item values have no column for them.
        Assert.Equal("Cashews.", products[1].Get("ingredients"));
        Assert.Equal("it has no facts to approve (no facts mapping for this code)", Render(config, station, config.FindTemplate("standard")!, products[1]).WhyNotPrintable);
    }

    /// <summary>A blank is approved by a row that could have said otherwise.</summary>
    [Fact]
    public void ABlankIsApprovedByAnyRowThatCouldHaveFilledIt()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            "almonds,current,Almonds.,Contains: Almonds.,8,,approved,\n", values: "itemNumber,ingredients,allergens,approval\n2,Sugar.,,approved\n");

        Assert.Null(Render(config, station, config.FindTemplate("standard")!, products[1]).WhyNotPrintable);
    }

    /// <summary>One spreadsheet with everything in it asks as a facts table does, in the words of its own columns (D81).</summary>
    [Theory]
    [InlineData("Ann", "", null)]
    [InlineData("", "", "its row in the product list is not approved: \"Approved by\" is blank")]
    [InlineData("", "waiting for the maker", "its row in the product list is not approved: \"Approved by\" is blank (waiting for the maker)")]
    public void OneSpreadsheetCanAskToo(string by, string why, string? refusal)
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Alone(
            $"code,name,price,uom,What is in it,Allergens,Approved by,Why not\n1,Almonds,4.99,FW,Almonds.,Contains: Almonds.,{by},{why}\n");
        TemplateSpec tag = config.FindTemplate("small-footer")!;
        tag.Zones.RemoveAll(z => z.Regulated);

        Assert.Equal(refusal, Render(config, station, config.FindTemplate("standard")!, products[0]).WhyNotPrintable);
        Assert.Null(Render(config, station, tag, products[0]).WhyNotPrintable);
    }

    /// <summary>Of a list, what is for approving is its statements: a name, a price or a weight is the register's.</summary>
    [Theory]
    [InlineData("{ingredients}", true)]
    [InlineData("{allergens}", true)] // blank
    [InlineData("{warnings}", false)] // no column has any
    [InlineData("{organic}", false)]
    [InlineData("{name} {price} {weight}", false)]
    [InlineData("{mayContain}", true)] // read off the ingredients by a rule
    [InlineData("{style}", false)] // and off the name
    public void WhatIsForApprovingInAListIsItsStatements(string text, bool asked)
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Alone(
            "code,name,price,uom,What is in it,Allergens,Approved by,Why not,organic\n1,Salted Almonds,4.99,FW,Almonds. May contain peanuts.,,,,yes\n",
            new ItemRule { Step = RuleStep.Extract, From = "ingredients", Pattern = "(?<mayContain>May contain .*)$" },
            new ItemRule { Step = RuleStep.Extract, From = "name", Pattern = "^(?<style>Salted)" });
        TemplateSpec template = config.FindTemplate("small-footer")!;
        template.Zones.Add(new ZoneSpec { Id = "more", Type = ZoneType.Text, Text = text, X = Length.Zero, Y = Length.Zero, Width = Length.Parse("2in"), Height = Length.Parse("1in") });

        Assert.Equal(asked, Approval.Refusal(new FieldContext(products[0], station, template, DateTime.Today)) is not null);
    }

    /// <summary>Which rows a statement a rule wrote is of: those its words were read from, and those it turned on.</summary>
    [Theory]
    [InlineData("name", "ingredients", null, "", "approved", false)] // the facts' words, replaced by the list's
    [InlineData("name", "warnings", null, "", "approved", false)]
    [InlineData("facts.size", "warnings", null, "approved", "", false)] // the facts' words, in place of nothing
    [InlineData("name", "warnings", "facts.size", "approved", "", true)] // the list's, given where the facts say so
    [InlineData("name", "warnings", "facts.size", "approved", "approved", false)]
    [InlineData("ingredients", "ingredients", null, "", "approved", false)] // tidied where they are
    [InlineData("ingredients", "ingredients", null, "approved", "", true)]
    public void AStatementARuleWritesIsOfTheRowsItReads(string from, string into, string? where, string list, string facts, bool factsSaid)
    {
        var rule = new ItemRule { Step = RuleStep.Replace, From = from, Into = into, Pattern = "a", With = "a" };
        if (where is not null)
        {
            rule.Where[where] = "8";
        }

        (_, _, IReadOnlyList<Product> products) = Read($"almonds,current,Almonds.,Contains: Almonds.,8 a,,{facts},\n", p => p.Columns["approval"] = "facts.approval|ok",
            rules: [rule], items: $"code,name,price,uom,ok\n1,Almonds,4.99,FW,{list}\n");

        string? why = products[0].Approvals!.Why(into);
        bool fromList = from == "name";
        string? expected = factsSaid ? "its facts are not approved: \"approval\" is blank (almonds)"
            : fromList && list.Length == 0 ? "its row in the product list is not approved: \"ok\" is blank"
            : facts.Length == 0 ? "its facts are not approved: \"approval\" is blank (almonds)" : null;
        Assert.Equal(expected, why);
    }

    /// <summary>
    /// What a rule leaves blank, or fills where there was nothing. The list has allergens and warnings
    /// columns with nothing in them, as the facts do.
    /// </summary>
    [Theory]
    [InlineData("allergens", "allergens", null, "approved", "", false, null)] // tidied: blank in both, and the list's row vouches for that
    [InlineData("name", "warnings", "facts.size", "approved", "", false, "facts")] // given only where the facts say so, and they do not
    [InlineData("name", "warnings", "itemNumber", "", "approved", false, null)] // never given, so nothing of the list's name is in it
    [InlineData("facts.size", "warnings", "", "", "approved", true, null)] // the facts' words, where there were none
    [InlineData("name", "organic", "allergens", "", "approved", false, null)] // given where there are no allergens, as the facts say
    [InlineData("name", "organic", "allergens", "approved", "", false, "facts")]
    public void AStatementWithNothingInItIsOfTheRowsThatCouldHaveFilledIt(string from, string into, string? where, string list, string facts, bool written, string? whose)
    {
        var rule = new ItemRule { Step = RuleStep.Replace, From = from, Into = into, Pattern = "a", With = "a" };
        if (where is { Length: > 0 })
        {
            rule.Where[where] = "^never$";
        }

        (_, _, IReadOnlyList<Product> products) = Read($"almonds,current,Almonds.,,8 a,,{facts},\n", p =>
        {
            p.Columns["approval"] = "facts.approval|ok";
            p.Columns["allergens"] = "facts.allergens|allergens";
            p.Columns["warnings"] = "facts.organic|warnings";
        }, rules: [rule], items: $"code,name,price,uom,ok,allergens,warnings\n1,Almonds,4.99,FW,{list},,\n");

        Assert.Equal(written, products[0].Get(into).Length > 0);
        Assert.Equal(whose is null ? null : "its facts are not approved: \"approval\" is blank (almonds)", products[0].Approvals!.Why(into));
    }

    /// <summary>Of two rules that may write a statement, the words may be either's, so both rows are asked about.</summary>
    [Fact]
    public void WordsOneOfTwoRulesWroteAreOfEithersRow()
    {
        (_, _, IReadOnlyList<Product> products) = Read("almonds,current,Almonds.,,8,,approved,\n", p =>
        {
            p.Columns["approval"] = "facts.approval|ok";
            p.Columns["warnings"] = "facts.organic|warnings";
        }, rules:
        [
            new ItemRule { Step = RuleStep.Replace, From = "name", Into = "warnings", Pattern = "a", With = "a" },
            new ItemRule { Step = RuleStep.Replace, From = "facts.size", Into = "warnings", Pattern = "a", With = "a", Where = new() { ["itemNumber"] = "^never$" } },
        ], items: "code,name,price,uom,ok,warnings\n1,Almonds,4.99,FW,,\n");

        Assert.Equal("Almonds", products[0].Get("warnings"));
        Assert.Equal("its row in the product list is not approved: \"ok\" is blank", products[0].Approvals!.Why("warnings"));
    }

    /// <summary>A column with something in it and none of it readable is no column, unless another the field may come from is.</summary>
    [Theory]
    [InlineData("\uFFFD", "Contains: Almonds.", null)]
    [InlineData("\uFFFD", "\uFFFD", "nothing in column \"allergens\" can be read, which this station reads for allergens")]
    public void AColumnThatCannotBeReadIsAFaultToo(string allergens, string contains, string? fault)
    {
        using TempFolder dir = Fixture.Temp();
        string facts = dir.File("facts.csv");
        File.WriteAllText(facts, $"product,status,allergens,contains\nalmonds,current,{allergens},{contains}\n");

        FactsCopy copy = new FactsTableSource(new FactsSpec { Table = facts }, facts, null, columns: new Dictionary<string, string> { ["allergens"] = "facts.allergens|facts.contains" }).Read();

        Assert.Equal(fault is null ? [] : [$"{facts}: {fault}"], copy.Faults!);
    }

    /// <summary>That a product needs no ingredient list is somebody's word too; saying nothing of it claims nothing.</summary>
    [Theory]
    [InlineData("yes", "", "approved", "its row in the item values is not approved: \"approval\" is blank")]
    [InlineData("yes", "approved", "", null)]
    [InlineData("", "", "", null)]
    public void ThatNoIngredientListIsNeededIsForApprovingToo(string none, string values, string facts, string? refusal)
    {
        (_, _, IReadOnlyList<Product> products) = Read($"almonds,current,Almonds.,,8,,{facts},\n", p => p.Columns["noIngredientList"] = "facts.none|none",
            values: $"itemNumber,noIngredientList,approval\n1,{none},{values}\n");

        Assert.Equal(refusal, products[0].Approvals!.Why("noIngredientList"));
    }

    /// <summary>A panel is a statement by whatever name a design reads it, and of the row it came from.</summary>
    [Theory]
    [InlineData("", "its row in the product list is not approved: \"Approved by\" is blank")]
    [InlineData("Ann", null)]
    public void APanelFromTheListIsAskedAboutToo(string by, string? refusal)
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Alone(
            $"code,name,price,uom,What is in it,Allergens,Approved by,Why not,nutrition\n1,Almonds,4.99,FW,Almonds.,,{by},,{{}}\n");
        TemplateSpec template = config.FindTemplate("small-footer")!;
        template.Zones.Add(new ZoneSpec { Id = "panel", Type = ZoneType.NutritionFacts, Panel = "nutrition", X = Length.Zero, Y = Length.Zero, Width = Length.Parse("2in"), Height = Length.Parse("3in") });

        Assert.Equal(refusal, Approval.Refusal(new FieldContext(products[0], station, template, DateTime.Today)));
    }

    /// <summary>Any other field the station takes from the facts is the facts', though a product's came from somewhere else, as a name does.</summary>
    [Theory]
    [InlineData("", "its facts are not approved: \"approval\" is blank (almonds)")]
    [InlineData("approved", null)]
    public void AnythingElseTheFactsGiveIsTheFacts(string facts, string? refusal)
    {
        (_, _, IReadOnlyList<Product> products) = Read($"almonds,current,Almonds.,,,,{facts},\n", p => p.Columns["name"] = "facts.size|name");

        Assert.Equal("Almonds", products[0].Name);
        Assert.Equal(refusal, products[0].Approvals!.Why("name"));
    }

    /// <summary>Item values can be where the approval is, beside a register's list that has none.</summary>
    [Fact]
    public void TheItemValuesCanBeWhereItIsAsked()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Alone(
            "code,name,price,uom\n1,Almonds,4.99,FW\n2,Cashews,5.99,FW\n",
            p =>
            {
                p.Columns.Clear();
                p.Columns["itemNumber"] = "code";
                p.ItemValuesColumns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "PLU", ["ingredients"] = "Made of", ["allergens"] = "Has", ["approval"] = "Approved by", ["approvalNote"] = "Why not" };
            },
            "PLU,Made of,Has,Approved by,Why not\n1,Almonds.,Contains: Almonds.,Ann,\n2,Cashews.,Contains: Cashews.,,ask the maker\n");
        TemplateSpec standard = config.FindTemplate("standard")!;

        Assert.Null(Render(config, station, standard, products[0]).WhyNotPrintable);
        Assert.Equal("its row in the item values is not approved: \"Approved by\" is blank (ask the maker)", Render(config, station, standard, products[1]).WhyNotPrintable);
    }

    /// <summary>A register's list may have an approval column that means something else, so one is asked about only where it is mapped.</summary>
    [Fact]
    public void AColumnThatOnlyHasTheNameAsksNothing()
    {
        (_, _, IReadOnlyList<Product> products) = Alone("code,name,ingredients,approval\n1,Almonds,Almonds.,checks over $50\n", p => p.Columns.Remove("approval"));

        Assert.Null(products[0].Approvals);
        Assert.Equal("checks over $50", products[0].Get("approval"));
    }

    /// <summary>A station that is cut off prints from its copy of the facts, which may have been made before it asked.</summary>
    [Fact]
    public void ACopyMadeBeforeTheStationAskedIsAskedAboutToo()
    {
        using TempFolder dir = Fixture.Temp();
        string facts = dir.File("facts.csv");
        File.WriteAllText(facts, $"{Header}almonds,current,Almonds.,,8,,,\ncashews,current,Cashews.,,8,,approved,\n");
        FactsCopy copy = FactsCopy.FromJson(new FactsTableSource(new FactsSpec { Table = facts }, facts, null).Read().ToJson());
        File.WriteAllText(dir.File("items.csv"), "code,name,product\n1,Almonds,almonds\n2,Cashews,cashews\n");
        var spec = new ProductSourceSpec
        {
            Path = "items.csv",
            Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code", ["ingredients"] = "facts.ingredients", ["approval"] = "facts.approval" },
            Facts = new FactsSpec { Table = facts },
        };

        IReadOnlyList<Product> products = ProductLoader.Load(spec, ProductSources.Items(new LabelConfig { BaseDirectory = dir.Path }, spec), new Copy(copy)).Products;

        Assert.Equal("its facts are not approved: \"approval\" is blank (almonds)", products[0].Approvals!.Why("ingredients"));
        Assert.Null(products[1].Approvals!.Why("ingredients"));
    }

    /// <summary>
    /// A table without a column the station reads is not a whole one, so it does not take the place of
    /// a copy that has it: for the approval as for any other (D81). Without its allergens a label
    /// would print and say nothing of them.
    /// </summary>
    [Fact]
    public void ATableWithoutAColumnTheStationReadsIsAFault()
    {
        using TempFolder dir = Fixture.Temp();
        string facts = dir.File("facts.csv");
        File.WriteAllText(facts, "product,status,ingredients,old_warnings\nalmonds,current,Almonds.,\n");
        File.WriteAllText(dir.File("items.csv"), "code,name,product\n1,Almonds,almonds\n");
        var spec = new ProductSourceSpec
        {
            Path = "items.csv",
            Columns = new(StringComparer.OrdinalIgnoreCase)
            {
                ["itemNumber"] = "code",
                ["ingredients"] = "facts.ingredients",
                ["allergens"] = "facts.allergens|facts.contains|name",
                ["warnings"] = "facts.warnings|facts.old_warnings",
                ["approval"] = "facts.approval",
                ["id"] = "facts.key",
            },
            Facts = new FactsSpec { Table = facts },
        };
        var config = new LabelConfig { BaseDirectory = dir.Path };

        FactsCopy copy = ProductSources.Facts(config, spec)!.Load().Copy;
        IReadOnlyList<Product> products = ProductLoader.Load(spec, ProductSources.Items(config, spec), new Copy(copy)).Products;

        Assert.Equal(
            [$"{facts}: there is no column \"allergens\" or \"contains\", which this station reads for allergens", $"{facts}: there is no column \"approval\", which this station reads for approval"],
            copy.Faults!);
        Assert.Equal("its facts are not approved: there is no column \"approval\" (almonds)", products[0].Approvals!.Why("ingredients"));
    }

    /// <summary>In Checks they are one reason with all its products, which is the list of what is left to approve.</summary>
    [Fact]
    public void ChecksGathersThemAsOneReason()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            "almonds,current,Almonds.,Contains: Almonds.,8,,,\ncashews,current,Cashews.,Contains: Cashews.,8,,,ask the maker (again)\n",
            keys: "site,code,product\nsouth,1,almonds\nsouth,2,cashews\n");

        PreflightReason reason = Preflight.ByReason(Preflight.Run(config, station, products)).First();

        Assert.Equal(("its facts are not approved: \"approval\" is blank", 2), (reason.Brief, reason.Products.Count));
    }

    [Theory]
    [InlineData(" ", "approved", null, "error columns[approval] names no column, so nothing would be asked; name the one that says which rows are approved, or take it out")]
    [InlineData("|", "approved", null, "error columns[approval] names no column, so nothing would be asked; name the one that says which rows are approved, or take it out")]
    [InlineData("facts.approval", " ", null, "error approved is blank; say what a row's approval says when it is approved, such as \"approved\", or \".+\" for anything written")]
    [InlineData("facts.approval", "yes)|(no", null, "error approved \"yes)|(no\" is not a valid regular expression")]
    [InlineData("facts.approval", "(?x)yes #", null, "error approved \"(?is)\\A(?:(?x)yes #)\\z\" is not a valid regular expression")]
    [InlineData(null, "yes", null, "warning approved does nothing until the \"approval\" field is mapped to the column that says which rows are approved")]
    [InlineData(null, "approved", "facts.why", "warning columns[approvalNote] does nothing until the \"approval\" field is mapped to the column that says which rows are approved")]
    [InlineData("facts.approval", "yes", "facts.why", null)]
    [InlineData("Approved by", ".+", null, null)]
    [InlineData(null, "approved", null, null)]
    public void SettingsThatWouldNotDoWhatTheySayAreSaid(string? column, string approved, string? note, string? said)
    {
        LabelConfig config = Fixture.Load();
        ProductSourceSpec south = config.FindStation("south")!.Products;
        south.Approved = approved;
        foreach ((string field, string? from) in new[] { ("approval", column), ("approvalNote", note) })
        {
            if (from is not null)
            {
                south.Columns[field] = from;
            }
        }

        string issue = string.Join('\n', Issues(config));

        Assert.True(said is null ? issue.Length == 0 : issue.StartsWith(said, StringComparison.Ordinal) && !issue.Contains('\n', StringComparison.Ordinal), issue);
    }

    [Fact]
    public void AnApprovalFromFactsTheStationDoesNotHaveIsSaid()
    {
        LabelConfig config = Fixture.Load();
        ProductSourceSpec south = config.FindStation("south")!.Products;
        south.Facts = null;
        south.Columns["approval"] = "facts.approval";

        Assert.Equal(["warning columns[approval] names a column of the facts table (\"facts.approval\"), and the station has none"], Issues(config));
    }

    /// <summary>A rule that could write the approval could give one nobody gave.</summary>
    [Fact]
    public void NoRuleWritesAnApproval()
    {
        LabelConfig config = Fixture.Load();
        config.FindStation("south")!.Products.Rules.Add(new ItemRule { Step = RuleStep.Lookup, From = "name", Into = "approval", Table = new() { ["Almonds"] = "approved" } });

        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Error && i.Message.StartsWith("writes approval, which is read from its row", StringComparison.Ordinal));
    }

    /// <summary>It is a field as the others are, so the Stations screen offers it beside them, and asks nothing until it is mapped.</summary>
    [Fact]
    public void StationsOffersItWhereADesignPrintsAStatement()
    {
        LabelConfig config = Fixture.Load();
        StationProfile south = config.FindStation("south")!;
        south.Products.Columns.Clear();

        Assert.Contains("approval", DesignFields.ProductFields(config, south));
        Assert.DoesNotContain("approvalNote", DesignFields.ProductFields(config, south));
        Assert.False(ProductApprovals.AreAsked(south.Products));

        south.Products.Columns["approval"] = "ok";
        Assert.Contains("approvalNote", DesignFields.ProductFields(config, south));

        south.Products.Columns.Clear();
        config.Templates.RemoveAll(t => t.Id != "small-footer");
        config.Templates[0].Zones.RemoveAll(z => z.Regulated);
        Assert.DoesNotContain("approval", DesignFields.ProductFields(config, south));
    }

    [Fact]
    public void TheStationsFileKeepsThem()
    {
        StationProfile south = Fixture.Load().FindStation("south")!;
        Assert.DoesNotContain("appro", StationStore.Serialize(south), StringComparison.Ordinal);
        Assert.DoesNotContain("keysColumns", StationStore.Serialize(south), StringComparison.Ordinal);

        south.Products.Columns["approval"] = "facts.approved_by";
        south.Products.Approved = ".+";
        south.Products.Facts!.KeysColumns["code"] = "PLU";
        string written = StationStore.Serialize(south);

        Assert.Contains("\"approval\": \"facts.approved_by\"", written, StringComparison.Ordinal);
        Assert.Contains("\"approved\": \".+\"", written, StringComparison.Ordinal);
        Assert.Contains("\"keysColumns\": {", written, StringComparison.Ordinal);
    }

    private static string[] Issues(LabelConfig config) =>
        [.. ConfigLoader.Validate(config).Where(i => i.Where.Contains("appro", StringComparison.Ordinal))
            .Select(i => $"{(i.Severity == IssueSeverity.Error ? "error" : "warning")} {i.Where[(i.Where.LastIndexOf('.') + 1)..]} {i.Message}")];

    private static LabelRender Render(LabelConfig config, StationProfile station, TemplateSpec template, Product product) =>
        new LabelRenderer(config).Render(station, template, product, DateTime.Today, rasterize: false);

    private static (StationProfile Station, LabelConfig Config, IReadOnlyList<Product> Products) Read(
        string facts, Action<ProductSourceSpec>? change = null, List<ItemRule>? rules = null, string? values = null, string keys = "site,code,product\nsouth,1,almonds\n",
        string items = "code,name,price,uom\n1,Almonds,4.99,FW\n2,Cashews,5.99,FW\n")
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"), items);
        File.WriteAllText(dir.File("keys.csv"), keys);
        File.WriteAllText(dir.File("facts.csv"), Header + facts);
        LabelConfig config = Fixture.Load();
        StationProfile south = config.FindStation("south")!;
        south.TemplateCodes.Clear();
        south.Template = "standard";
        south.Products = new ProductSourceSpec
        {
            Path = "items.csv",
            Columns = new(StringComparer.OrdinalIgnoreCase)
            {
                ["itemNumber"] = "code",
                ["ingredients"] = "facts.ingredients|ingredients",
                ["allergens"] = "facts.allergens",
                ["approval"] = "facts.approval",
                ["approvalNote"] = "facts.approval_note",
            },
            Facts = new FactsSpec { Table = "facts.csv", Keys = "keys.csv", Site = "south" },
            Rules = rules ?? [],
        };
        change?.Invoke(south.Products);
        if (values is not null)
        {
            File.WriteAllText(dir.File("values.csv"), values);
            south.Products.ItemValues = "values.csv";
        }

        return (south, config, ProductLoader.Load(new LabelConfig { BaseDirectory = dir.Path }, south).Products);
    }

    /// <summary>A station with one spreadsheet and no facts table, which asks for a name in "Approved by".</summary>
    private static (StationProfile Station, LabelConfig Config, IReadOnlyList<Product> Products) Alone(string items, params ItemRule[] rules) =>
        Alone(items, p => p.Rules = [.. rules]);

    private static (StationProfile Station, LabelConfig Config, IReadOnlyList<Product> Products) Alone(string items, Action<ProductSourceSpec> change, string? values = null) =>
        Read(string.Empty, p =>
        {
            p.Facts = null;
            p.Approved = ".+";
            p.Columns = new(StringComparer.OrdinalIgnoreCase)
            {
                ["itemNumber"] = "code",
                ["ingredients"] = "What is in it",
                ["approval"] = "Approved by",
                ["approvalNote"] = "Why not",
            };
            change(p);
        }, values: values, items: items);

    /// <summary>A station's kept copy, as it is read when the table cannot be.</summary>
    private sealed class Copy(FactsCopy copy) : IFactsSource
    {
        public string Source => copy.Source;

        public FactsLoad Load() => new(copy, copy.Problems, CopyConfirmed: DateTimeOffset.UtcNow);
    }

    /// <summary>Words a person types are kept as a pattern for just them, and read back as they were typed.</summary>
    [Theory]
    [InlineData("yes", "yes")]
    [InlineData("AB|CD", "AB", "CD")]
    [InlineData(@"Ann B\.|C\|D|\(ok\)|#1|a\\b|50%]", "Ann B.", "C|D", "(ok)", "#1", @"a\b", "50%]")]
    public void WordsAreAPatternForJustThem(string pattern, params string[] words)
    {
        Assert.Equal(pattern, SitePattern.AnyOf(words));
        Assert.Equal(words, SitePattern.Words(pattern));
        Assert.All(words, w => Assert.Matches(SitePattern.Create(ProductApprovals.Whole(pattern)), w));
        Assert.Equal(words, SitePattern.Words(string.Join('|', words.Select(Regex.Escape))));
    }

    [Fact]
    public void AWordWithATabInItIsReadBackToo() => Assert.Equal(["a\tb\nc\rd\fe"], SitePattern.Words(Regex.Escape("a\tb\nc\rd\fe"))!);

    /// <summary>A pattern that says more than words is never shown as if it were some.</summary>
    [Theory]
    [InlineData(".+")]
    [InlineData(@"\d")]
    [InlineData(@"a\b")]
    [InlineData(@"\_")]
    [InlineData("a*")]
    [InlineData("a?")]
    [InlineData("(a|b)")]
    [InlineData("[ab]")]
    [InlineData("a{2}")]
    [InlineData("^a")]
    [InlineData("a$")]
    [InlineData("a\\")]
    public void APatternIsNotWords(string pattern) => Assert.Null(SitePattern.Words(pattern));
}
