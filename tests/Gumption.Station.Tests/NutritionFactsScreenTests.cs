using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Gumption.Typography;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The Design screen's Nutrition Facts element (D22): added with the field a facts table's
/// panel is read from and a face and its bold, which a panel always needs; never with its
/// graphics, whose thickness the law leaves to the design; and drawn in the preview from the
/// product's own panel.
/// </summary>
public sealed class NutritionFactsScreenTests
{
    private static string ZoneAt(TemplateSpec t, ZoneViewModel z) => $"templates[{t.Id}].zones[{z.Id}]";

    [Fact]
    public void AddingAPanelGivesItTheFactsFieldAndBothFacesAndNoGraphics()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        TemplateSpec t = design.Templates.Single(t => t.Id == "product-4x6");
        design.SelectedTemplate = t;

        design.AddElementCommand.Execute("NutritionFacts");

        ZoneViewModel panel = design.SelectedZone!;
        Assert.Equal(ZoneType.NutritionFacts, panel.Type);
        Assert.True(panel.IsNutritionFacts);
        Assert.False(panel.IsText);
        Assert.Equal("nutrition [Nutrition Facts]", panel.ToString());
        Assert.Equal("facts.panel", panel.Panel);
        Assert.Equal(("Noto Sans", "Normal", FontSource.Gumption), (panel.Zone.Face!.Family, panel.Zone.Face.Weight, panel.Zone.Face.Source));
        Assert.Equal(("Noto Sans", "Bold", FontSource.Gumption), (panel.Zone.BoldFace!.Family, panel.Zone.BoldFace.Weight, panel.Zone.BoldFace.Source));
        Assert.Equal(string.Empty, panel.BoldFaceNote);
        Assert.False(panel.ShowsBoldFace, "the text's own bold face section stays hidden");
        Assert.True(design.IsDirty);

        // About as large as a vertical panel in Gumption's own face needs, and on the label.
        Assert.Equal((288, 528), (panel.W, panel.H));
        Assert.True(panel.X + panel.W <= t.Stock.Width.ToDiu().Value && panel.Y + panel.H <= t.Stock.Height.ToDiu().Value);

        // The graphics are the design's to name: none, and the configuration says what a label with it meets.
        Assert.Null(panel.PanelGraphics);
        Assert.True(panel.HasPanelGraphicsNote);
        Assert.Contains("refused", panel.PanelGraphicsNote, StringComparison.Ordinal);
        List<ConfigIssue> issues = [.. ConfigLoader.Validate(design.Config!).Where(i => i.Where.StartsWith(ZoneAt(t, panel), StringComparison.Ordinal))];
        ConfigIssue graphics = Assert.Single(issues);
        Assert.Equal((IssueSeverity.Warning, $"{ZoneAt(t, panel)}.panelGraphics"), (graphics.Severity, graphics.Where));

        var raised = new List<string?>();
        panel.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        panel.PanelGraphics = DesignerViewModel.PanelGraphicsChoices.Single().Value;

        Assert.Equal(PanelGraphicsNames.AppendixB, panel.Zone.PanelGraphics);
        Assert.False(panel.HasPanelGraphicsNote);
        Assert.Contains(nameof(ZoneViewModel.HasPanelGraphicsNote), raised);
        Assert.DoesNotContain(ConfigLoader.Validate(design.Config!), i => i.Where.StartsWith(ZoneAt(t, panel), StringComparison.Ordinal));

        string written = DesignStore.Serialize(t);
        Assert.Contains("\"nutritionFacts\"", written, StringComparison.Ordinal);
        Assert.Contains("\"facts.panel\"", written, StringComparison.Ordinal);
        Assert.Contains("\"fda-appendix-b\"", written, StringComparison.Ordinal);
    }

    [Fact]
    public void ATextMadeAPanelKeepsItsFaceAndTakesItsBold()
    {
        var zone = new ZoneViewModel(new ZoneSpec
        {
            Id = "facts",
            X = Length.Zero,
            Y = Length.Zero,
            Width = Length.FromInches(3),
            Height = Length.FromInches(5.5),
            Text = "{name}",
            Face = new FaceConfig { Family = "Arial", ExpectFile = "arial.ttf" },
        });
        var raised = new List<string?>();
        zone.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        zone.Type = ZoneType.NutritionFacts;

        Assert.Equal(("Arial", "arial.ttf"), (zone.Zone.Face!.Family, zone.Zone.Face.ExpectFile));
        Assert.Equal(("Arial", "Bold", (string?)null), (zone.Zone.BoldFace!.Family, zone.Zone.BoldFace.Weight, zone.Zone.BoldFace.ExpectFile));
        Assert.StartsWith("Resolves to arialbd.ttf", zone.BoldFace.Resolution, StringComparison.Ordinal);
        Assert.Equal("facts.panel", zone.Panel);
        Assert.Null(zone.PanelGraphics);
        foreach (string p in new[] { nameof(ZoneViewModel.IsNutritionFacts), nameof(ZoneViewModel.IsText), nameof(ZoneViewModel.Label), nameof(ZoneViewModel.HasBoldFace), nameof(ZoneViewModel.Panel) })
        {
            Assert.Contains(p, raised);
        }

        // A field is read from where the designer says, trimmed; none is none, and the renderer says so.
        zone.Panel = "  panel ";
        Assert.Equal("panel", zone.Zone.Panel);
        zone.Panel = " ";
        Assert.Null(zone.Zone.Panel);
    }

    [Fact]
    public void APanelWrittenWithoutABoldFaceSaysWhyAndSetsOneWhenAsked()
    {
        var zone = new ZoneViewModel(new ZoneSpec
        {
            Id = "nutrition",
            Type = ZoneType.NutritionFacts,
            X = Length.Zero,
            Y = Length.Zero,
            Width = Length.FromInches(3),
            Height = Length.FromInches(5.5),
            Panel = "facts.panel",
            Face = new FaceConfig { Family = "Arial", ExpectFile = "arial.ttf" },
        });

        Assert.True(zone.LacksBoldFace);
        Assert.Contains("21 CFR 101.9(d)(1)(iv)", zone.BoldFaceNote, StringComparison.Ordinal);
        Assert.Contains("refused", zone.BoldFaceNote, StringComparison.Ordinal);

        zone.UseBoldFaceCommand.Execute(null);

        Assert.Equal(("Arial", "Bold"), (zone.Zone.BoldFace!.Family, zone.Zone.BoldFace.Weight));
        Assert.Equal(string.Empty, zone.BoldFaceNote);
        Assert.False(zone.HasBoldFaceNote);
    }

    /// <summary>
    /// The preview draws the panel in the product's field: the starter's made-up sample has
    /// one for each food and none for its gift box. The stand-in drawn while no product is
    /// chosen has none, so a test print never carries figures no one wrote.
    /// </summary>
    [Fact]
    public void ThePreviewDrawsTheProductsOwnPanel()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        TemplateSpec t = design.Templates.Single(t => t.Id == "product-4x6");
        design.SelectedTemplate = t;
        design.AddElementCommand.Execute("NutritionFacts");
        design.SelectedZone!.Panel = "panel";
        design.SelectedZone.PanelGraphics = PanelGraphicsNames.AppendixB;
        string? Drawn(string? code)
        {
            design.SelectedProduct = code is null ? null : design.Products.Single(p => p.Code == code);

            // Drawn now, rather than on the screen's timer.
            design.SelectedTemplate = null;
            design.SelectedTemplate = t;
            return design.Zones.Single(z => z.Id == "nutrition").Problem;
        }

        Assert.Null(Drawn("100002"));
        Assert.Contains("has no Nutrition Facts panel in panel", Drawn("100004"), StringComparison.Ordinal);
        Assert.Contains("has no Nutrition Facts panel in panel", Drawn(null), StringComparison.Ordinal);
    }
}
