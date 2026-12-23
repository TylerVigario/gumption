using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Typography;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The Design screen's bold face (D21): shown for text with a bold run, set only when the
/// designer asks, and edited by the same fields as the face, apart from it.
/// </summary>
public sealed class BoldFaceScreenTests
{
    private static ZoneViewModel Warning(string text) => new(new ZoneSpec
    {
        Id = "warning",
        X = Length.Zero,
        Y = Length.Zero,
        Width = Length.FromInches(2),
        Height = Length.FromInches(0.5),
        Text = text,
        Face = new FaceConfig { Family = "Arial", ExpectFile = "arial.ttf" },
    });

    [Fact]
    public void ARunWithNoBoldFaceShowsTheSectionAndSaysWhatIsMissing()
    {
        ZoneViewModel zone = Warning("WARNING: {warning}");
        Assert.False(zone.ShowsBoldFace);
        Assert.Equal(string.Empty, zone.BoldFaceNote);

        var raised = new List<string?>();
        zone.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        zone.Text = "<b>WARNING:</b> {warning}";

        Assert.True(zone.ShowsBoldFace);
        Assert.True(zone.LacksBoldFace);
        Assert.Contains("refused", zone.BoldFaceNote, StringComparison.Ordinal);
        Assert.Contains(nameof(ZoneViewModel.ShowsBoldFace), raised);
        Assert.Null(zone.Zone.BoldFace);
    }

    [Fact]
    public void SettingTheBoldFaceTakesTheFaceAtWeightBoldAndNotItsFile()
    {
        ZoneViewModel zone = Warning("<b>WARNING:</b> {warning}");
        int changed = 0;
        zone.Changed += (_, _) => changed++;

        zone.UseBoldFaceCommand.Execute(null);

        Assert.Equal(1, changed);
        Assert.True(zone.HasBoldFace);
        Assert.Equal(string.Empty, zone.BoldFaceNote);
        Assert.Equal(("Arial", "Bold", FontSource.Windows, (string?)null), (zone.Zone.BoldFace!.Family, zone.Zone.BoldFace.Weight, zone.Zone.BoldFace.Source, zone.Zone.BoldFace.ExpectFile));
        Assert.StartsWith("Resolves to arialbd.ttf", zone.BoldFace.Resolution, StringComparison.Ordinal);

        zone.BoldFace.PinFile();
        Assert.Equal("arialbd.ttf", zone.Zone.BoldFace.ExpectFile);
        Assert.Equal("arial.ttf", zone.Zone.Face!.ExpectFile);
    }

    [Fact]
    public void TheBoldFacesFieldsChangeItAloneAndRemovingItLeavesTheFace()
    {
        ZoneViewModel zone = Warning("<b>WARNING:</b> {warning}");
        zone.UseBoldFace();

        zone.BoldFace.Source = FontSource.Gumption;
        Assert.Equal(("Noto Sans", FontSource.Gumption), (zone.Zone.BoldFace!.Family, zone.Zone.BoldFace.Source));
        Assert.Equal(("Arial", FontSource.Windows), (zone.Zone.Face!.Family, zone.Zone.Face.Source));
        Assert.Equal("Resolves to notosans-bold.ttf, Version 2.015, Gumption's own.", zone.BoldFace.Resolution);

        zone.Text = "WARNING: {warning}";
        Assert.True(zone.ShowsBoldFace);
        Assert.Contains("not used", zone.BoldFaceNote, StringComparison.Ordinal);

        zone.RemoveBoldFace();
        Assert.Null(zone.Zone.BoldFace);
        Assert.False(zone.ShowsBoldFace);
        Assert.Equal(string.Empty, zone.BoldFace.Resolution);
        Assert.Equal("Arial", zone.Zone.Face.Family);
    }

    [Fact]
    public void EachFaceNamesItsFieldsSoTheyReadAlone()
    {
        ZoneViewModel zone = Warning("<b>WARNING:</b> {warning}");
        string[] Labels(FaceViewModel f) => [f.SourceLabel, f.FamilyLabel, f.WeightLabel, f.StretchLabel, f.FileLabel, f.VersionLabel, f.PinName];

        Assert.Empty(Labels(zone.Face).Intersect(Labels(zone.BoldFace)));
        Assert.All(Labels(zone.Face).Concat(Labels(zone.BoldFace)), label =>
            Assert.DoesNotMatch(@"\bits\b", label));
        Assert.True(zone.Face.OffersFallback);
        Assert.False(zone.BoldFace.OffersFallback);
    }
}
