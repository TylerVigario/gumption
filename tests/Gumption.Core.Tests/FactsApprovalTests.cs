using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// Facts somebody must approve before a label prints them (D80): what counts as approved, which
/// labels it stops, and that nothing gets round it.
/// </summary>
public sealed class FactsApprovalTests
{
    private const string Header = "product,status,ingredients,allergens,size,organic,approval,approval_note\n";

    [Theory]
    [InlineData("approved", "", null)]
    [InlineData("  Approved ", "checked against the sheet", null)]
    [InlineData("", "", "its facts are not approved: approval is blank (almonds)")]
    [InlineData("", "waiting for the maker's sheet", "its facts are not approved: approval is blank (almonds: waiting for the maker's sheet)")]
    [InlineData("rejected", "sesame is missing", "its facts are not approved: approval is \"rejected\" (almonds: sesame is missing)")]
    [InlineData("not approved", "", "its facts are not approved: approval is \"not approved\" (almonds)")]
    [InlineData("approv\uFFFDd", "", "its facts are not approved: approval cannot be read (almonds)")]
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
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read("almonds,current,Almonds.,Contains: Almonds.,8,,rejected,wrong\n", f => f.ApprovalColumn = null);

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
        (StationProfile silent, LabelConfig without, IReadOnlyList<Product> plain) = Read(facts, f => f.ApprovalColumn = f.ApprovalNoteColumn = null);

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

        Assert.NotNull(products[0].FactsNotApproved);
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

        string? refusal = FactsApproval.Refusal(new FieldContext(products[0], station, template, DateTime.Today));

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
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read("almonds,current,Almonds.,,8,,,\n");
        station.Products.Columns[field] = "facts.size";
        TemplateSpec template = config.FindTemplate("small-footer")!;
        template.WeightFormats.Clear();
        template.Zones.Add(new ZoneSpec { Id = "more", Type = ZoneType.Text, Text = text, X = Length.Zero, Y = Length.Zero, Width = Length.Parse("2in"), Height = Length.Parse("1in") });

        Assert.Equal(asked, FactsApproval.Refusal(new FieldContext(products[0], station, template, DateTime.Today)) is not null);
    }

    /// <summary>Spaces round either word are nobody's rejection.</summary>
    [Fact]
    public void SpacesRoundTheWordDoNotMatter()
    {
        var spec = new FactsSpec { Table = "facts.csv", ApprovalColumn = "approval", ApprovedValue = "yes " };

        Assert.Null(FactsApproval.NotApproved(spec, new FactsMatch("almonds", new Dictionary<string, string> { ["approval"] = " Yes" }, [])));
    }

    [Fact]
    public void ANutritionPanelFromTheFactsIsAskedAbout()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read("almonds,current,Almonds.,,8,,,\n");
        TemplateSpec template = config.FindTemplate("small-footer")!;
        template.Zones.Add(new ZoneSpec { Id = "panel", Type = ZoneType.NutritionFacts, Panel = "facts.panel", X = Length.Zero, Y = Length.Zero, Width = Length.Parse("2in"), Height = Length.Parse("3in") });

        Assert.NotNull(FactsApproval.Refusal(new FieldContext(products[0], station, template, DateTime.Today)));
    }

    /// <summary>No other place the values may come from stands in for the approval.</summary>
    [Fact]
    public void NothingGetsRoundIt()
    {
        const string values = "itemNumber,ingredients,allergens,facts.approval\n1,Almonds.,Contains: Almonds.,approved\n2,Cashews.,Contains: Cashews.,approved\n";
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read("almonds,current,Almonds.,Contains: Almonds.,8,,,\n", values: values);
        TemplateSpec standard = config.FindTemplate("standard")!;

        Assert.StartsWith("its facts are not approved: approval is blank", Render(config, station, standard, products[0]).WhyNotPrintable, StringComparison.Ordinal);

        // One with no facts, and ingredients from elsewhere, has had nobody look at them.
        Assert.Equal("Cashews.", products[1].Get("ingredients"));
        Assert.Equal("it has no facts to approve (no facts mapping for this code)", Render(config, station, standard, products[1]).WhyNotPrintable);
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
            Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code", ["ingredients"] = "facts.ingredients" },
            Facts = new FactsSpec { Table = facts, ApprovalColumn = "approval" },
        };

        IReadOnlyList<Product> products = ProductLoader.Load(spec, ProductSources.Items(new LabelConfig { BaseDirectory = dir.Path }, spec), new Copy(copy)).Products;

        Assert.Equal("its facts are not approved: approval is blank (almonds)", products[0].FactsNotApproved);
        Assert.Null(products[1].FactsNotApproved);
    }

    /// <summary>A table without the column is not a whole one, so it does not take the place of a copy that has it.</summary>
    [Fact]
    public void ATableWithoutTheColumnIsAFault()
    {
        using TempFolder dir = Fixture.Temp();
        string facts = dir.File("facts.csv");
        File.WriteAllText(facts, "product,status,ingredients\nalmonds,current,Almonds.\n");
        var spec = new FactsSpec { Table = facts, ApprovalColumn = "approval", ApprovalNoteColumn = "why" };

        FactsCopy copy = new FactsTableSource(spec, facts, null).Read();

        Assert.Equal([$"{facts}: there is no column \"approval\", which says which facts are approved"], copy.Faults!);
        Assert.Contains($"{facts}: there is no column \"why\", which says why facts are not approved", copy.Problems);
        Assert.Equal("its facts are not approved: they have no column \"approval\" (almonds)", FactsApproval.NotApproved(spec, copy.Find("1", "almonds")));
    }

    /// <summary>In Checks they are one reason with all its products, which is the list of what is left to approve.</summary>
    [Fact]
    public void ChecksGathersThemAsOneReason()
    {
        (StationProfile station, LabelConfig config, IReadOnlyList<Product> products) = Read(
            "almonds,current,Almonds.,Contains: Almonds.,8,,,\ncashews,current,Cashews.,Contains: Cashews.,8,,,ask the maker (again)\n",
            keys: "site,code,product\nsouth,1,almonds\nsouth,2,cashews\n");

        PreflightReason reason = Preflight.ByReason(Preflight.Run(config, station, products)).First();

        Assert.Equal(("its facts are not approved: approval is blank", 2), (reason.Brief, reason.Products.Count));
    }

    [Theory]
    [InlineData(" ", "approved", null, "error approvalColumn names no column; name one of the facts table's, or take the setting out")]
    [InlineData("approval", "", null, "error approvedValue is blank, so facts nobody has looked at would count as approved; say what the column holds for facts that are, such as \"approved\"")]
    [InlineData("approval", "approved", "", "error approvalNoteColumn names no column; name one of the facts table's, or take the setting out")]
    [InlineData(null, "yes", null, "warning approvedValue does nothing until approvalColumn names the column that says which facts are approved")]
    [InlineData(null, "approved", "why", "warning approvalNoteColumn does nothing until approvalColumn names the column that says which facts are approved")]
    [InlineData("approval", "yes", "why", null)]
    [InlineData(null, "approved", null, null)]
    public void SettingsThatWouldNotDoWhatTheySayAreSaid(string? column, string value, string? note, string? said)
    {
        LabelConfig config = Fixture.Load();
        FactsSpec facts = config.FindStation("south")!.Products.Facts!;
        (facts.ApprovalColumn, facts.ApprovedValue, facts.ApprovalNoteColumn) = (column, value, note);

        string[] issues = [.. ConfigLoader.Validate(config).Where(i => i.Where.Contains(".facts.appro", StringComparison.Ordinal))
            .Select(i => $"{(i.Severity == IssueSeverity.Error ? "error" : "warning")} {i.Where[(i.Where.LastIndexOf('.') + 1)..]} {i.Message}")];

        Assert.Equal(said is null ? [] : [said], issues);
    }

    [Fact]
    public void TheStationsFileKeepsThem()
    {
        StationProfile south = Fixture.Load().FindStation("south")!;
        Assert.DoesNotContain("appro", StationStore.Serialize(south), StringComparison.Ordinal);

        south.Products.Facts!.ApprovalColumn = "approval";
        south.Products.Facts.ApprovalNoteColumn = "approval_note";
        string written = StationStore.Serialize(south);

        Assert.Contains("\"approvalColumn\": \"approval\"", written, StringComparison.Ordinal);
        Assert.Contains("\"approvalNoteColumn\": \"approval_note\"", written, StringComparison.Ordinal);
        Assert.DoesNotContain("approvedValue", written, StringComparison.Ordinal);
    }

    private static LabelRender Render(LabelConfig config, StationProfile station, TemplateSpec template, Product product) =>
        new LabelRenderer(config).Render(station, template, product, DateTime.Today, rasterize: false);

    private static (StationProfile Station, LabelConfig Config, IReadOnlyList<Product> Products) Read(
        string facts, Action<FactsSpec>? change = null, List<ItemRule>? rules = null, string? values = null, string keys = "site,code,product\nsouth,1,almonds\n")
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"), "code,name,price,uom\n1,Almonds,4.99,FW\n2,Cashews,5.99,FW\n");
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
            },
            Facts = new FactsSpec { Table = "facts.csv", Keys = "keys.csv", Site = "south", ApprovalColumn = "approval", ApprovalNoteColumn = "approval_note" },
            Rules = rules ?? [],
        };
        change?.Invoke(south.Products.Facts);
        if (values is not null)
        {
            File.WriteAllText(dir.File("values.csv"), values);
            south.Products.ItemValues = "values.csv";
        }

        return (south, config, ProductLoader.Load(new LabelConfig { BaseDirectory = dir.Path }, south).Products);
    }

    /// <summary>A station's kept copy, as it is read when the table cannot be.</summary>
    private sealed class Copy(FactsCopy copy) : IFactsSource
    {
        public string Source => copy.Source;

        public FactsLoad Load() => new(copy, copy.Problems, CopyConfirmed: DateTimeOffset.UtcNow);
    }
}
