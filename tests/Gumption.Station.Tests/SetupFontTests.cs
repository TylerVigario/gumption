using Gumption.Configuration;
using Gumption.Rendering;
using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Gumption.Typography;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// A font added to a setup on the Design screen (D49): asked about first, set in the element,
/// and sent with the designs to every computer that follows the setup.
/// </summary>
public sealed class SetupFontTests
{
    private static string Noto(string style) => Path.Combine(GumptionFonts.Folder.Path, $"NotoSans-{style}.ttf");

    private static ZoneViewModel SelectText(DesignerViewModel design)
    {
        design.SelectedZone = design.Zones.First(z => z.Zone.Type == ZoneType.Text);
        return design.SelectedZone;
    }

    [Fact]
    public void AFontIsAddedOnlyOnceTheQuestionIsAnsweredYes() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        await station.View.LoadAsync();
        DesignerViewModel design = station.Design();
        design.StartAlone();
        FaceViewModel face = SelectText(design).Face;
        string asked = string.Empty;
        design.Confirm = message =>
        {
            asked = message;
            return false;
        };

        design.AddFonts(face, [Noto("Bold")]);
        Assert.StartsWith("Add Noto Sans Bold to this setup? The font file goes with the setup", asked, StringComparison.Ordinal);
        Assert.Contains("The font says it may be installed on other computers with a document, under the same licence.", asked, StringComparison.Ordinal);
        Assert.Contains("Its licence begins: \"This Font Software is licensed under the SIL Open Font License", asked, StringComparison.Ordinal);
        Assert.DoesNotContain("Microsoft", asked, StringComparison.Ordinal);
        Assert.False(Directory.Exists(design.Config!.SiteFonts.Path));
        Assert.False(design.IsDirty);

        design.AddFonts(face, [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "georgia.ttf")]);
        Assert.Contains("Microsoft does not let the fonts that come with Windows be copied to other computers.", asked, StringComparison.Ordinal);

        design.Confirm = _ => true;
        design.AddFonts(face, [Noto("Bold")]);
        Assert.Equal("Added Noto Sans Bold to this setup's fonts.", design.Status);
        Assert.Equal((FontSource.Site, "Noto Sans", "Bold", true), (face.Source, face.Family, face.Weight, face.IsSetupFont));
        Assert.Equal(["Noto Sans"], face.Families);
        Assert.EndsWith(", the setup's own.", face.Resolution, StringComparison.Ordinal);
        Assert.True(design.IsDirty);
        Assert.True(design.SavedAny);

        string junk = temp.File("junk.ttf");
        File.WriteAllText(junk, "not a font");
        design.AddFonts(face, [junk]);
        Assert.StartsWith("No font was added: junk.ttf cannot be read as a font", design.Status, StringComparison.Ordinal);
    });

    [Fact]
    public void AComputerThatFollowsTheSetupPrintsInItsFont() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        TestStation desk = TestStation.Following(temp.File("desk computer"), Sites.Folder(site.Share));
        await desk.View.LoadAsync();
        DesignerViewModel design = desk.Design();
        design.StartAlone();
        ZoneViewModel zone = SelectText(design);
        string template = design.SelectedTemplate!.Id;
        design.AddFonts(zone.Face, [Noto("Bold")]);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);

        TestStation store = TestStation.Following(temp.File("store computer"), Sites.Folder(site.Share));
        await store.View.LoadAsync();
        LabelConfig config = store.Session.Config!;
        Assert.Equal(FontFolder.Sha256(Noto("Bold")), FontFolder.Sha256(Path.Combine(config.SiteFonts.Path, "NotoSans-Bold.ttf")));
        FaceConfig printed = config.FindTemplate(template)!.Zones.Single(z => z.Id == zone.Zone.Id).Face!;
        ResolvedFace resolved = FaceResolver.Resolve(printed, config.SiteFonts, out _)!;
        Assert.Equal(FontSource.Site, resolved.Spec.Source);
        Assert.True(resolved.Measurable);
        Assert.Null(resolved.Mismatch);
    });
}
