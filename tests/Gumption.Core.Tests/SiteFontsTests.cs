using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Gumption.Typography;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A site's own fonts (D49): found in its folder alone, seen when they are added, and never
/// held, so the files can be replaced and the folder removed. Noto Sans and Windows' own
/// fonts stand for a font a site brought.
/// </summary>
public sealed class SiteFontsTests
{
    private static string Noto(string style) => Path.Combine(GumptionFonts.Folder.Path, $"NotoSans-{style}.ttf");

    private static string Windows(string file) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), file);

    private static FaceConfig Face(string family, string weight = "Normal") => new() { Family = family, Weight = weight, Source = FontSource.Site };

    private static ResolvedFace Resolve(FaceConfig face, SiteFonts fonts) => FaceResolver.Resolve(face, fonts, out _)!;

    [Fact]
    public void AFontAddedAfterItWasFirstLookedForIsFound()
    {
        using var temp = new TempFolder();
        var fonts = new SiteFonts(temp.Path);
        ResolvedFace none = Resolve(Face("Noto Sans"), fonts);
        Assert.False(none.Installed);
        Assert.Equal("'Noto Sans' is not one of this setup's fonts: it has none. Add the font on the Design screen", none.Note);
        Assert.Empty(fonts.Families());

        Assert.True(fonts.Add(Noto("Regular")));
        ResolvedFace regular = Resolve(Face("Noto Sans"), fonts);
        Assert.True(regular.Measurable);
        Assert.Null(regular.Mismatch);
        Assert.Contains("thickened to look bold", Resolve(Face("Noto Sans", "Bold"), fonts).Mismatch, StringComparison.Ordinal);

        Assert.True(fonts.Add(Noto("Bold")));
        Assert.Null(Resolve(Face("Noto Sans", "Bold"), fonts).Mismatch);
        Assert.Equal(["Noto Sans"], fonts.Families());
        Assert.Equal("'Arial' is not one of this setup's fonts (Noto Sans). Add it on the Design screen", Resolve(Face("Arial"), fonts).Note);
    }

    [Fact]
    public void AFontInUseCanBeReplacedAndItsFolderRemoved()
    {
        using var temp = new TempFolder();
        var fonts = new SiteFonts(Path.Combine(temp.Path, "a site (1) #2"));
        fonts.Add(Noto("Regular"));
        double before = Resolve(Face("Noto Sans"), fonts).Metrics!.HeightToWidthRatio;

        string file = Path.Combine(fonts.Path, "NotoSans-Regular.ttf");
        File.Copy(Windows("georgia.ttf"), file, overwrite: true);
        Assert.Equal(["Georgia"], fonts.Families());
        Assert.NotEqual(before, Resolve(Face("Georgia"), fonts).Metrics!.HeightToWidthRatio);

        Directory.Delete(Path.GetDirectoryName(fonts.Path)!, recursive: true);
        Assert.False(Resolve(Face("Georgia"), fonts).Installed);
    }

    [Fact]
    public void ACopyClearedAwayIsMadeAgain()
    {
        using var temp = new TempFolder();
        var fonts = new SiteFonts(temp.Path);

        // A font of this test's own: a byte more loads the same, and no other test has the copy open.
        string own = temp.File("Own.ttf");
        File.Copy(Noto("Regular"), own);
        File.AppendAllText(own, Guid.NewGuid().ToString());
        fonts.Add(own);
        FontFolder folder = fonts.Folder(out string? problem);
        Assert.Null(problem);
        File.Delete(Path.Combine(folder.Path, "Own.ttf"));

        Assert.Null(Resolve(Face("Noto Sans"), fonts).Mismatch);
        Assert.True(File.Exists(Path.Combine(folder.Path, "Own.ttf")));
    }

    [Fact]
    public void AddingNeverWritesOverAnotherFont()
    {
        using var temp = new TempFolder();
        var fonts = new SiteFonts(temp.File("site"));
        fonts.Add(Noto("Regular"));
        Assert.False(fonts.Add(Noto("Regular")));

        string other = temp.File("NotoSans-Regular.ttf");
        File.Copy(Noto("Bold"), other);
        IOException refused = Assert.Throws<IOException>(() => fonts.Add(other));
        Assert.Contains("the setup has another font file named NotoSans-Regular.ttf", refused.Message, StringComparison.Ordinal);
        Assert.Equal(FontFolder.Sha256(Noto("Regular")), FontFolder.Sha256(Path.Combine(fonts.Path, "NotoSans-Regular.ttf")));
        Assert.Single(Directory.GetFiles(fonts.Path));
    }

    [Fact]
    public void AFileThatIsNoFontIsSaidAndTheOthersStillWork()
    {
        using var temp = new TempFolder();
        var fonts = new SiteFonts(temp.Path);
        fonts.Add(Noto("Regular"));
        string junk = Path.Combine(fonts.Path, "junk.ttf");
        File.WriteAllText(junk, "not a font");

        Assert.Null(Resolve(Face("Noto Sans"), fonts).Mismatch);
        Assert.Null(FontFile.Read(junk, out string? problem));
        Assert.StartsWith("junk.ttf cannot be read as a font: ", problem, StringComparison.Ordinal);
        Assert.Null(FontFile.Read(temp.File("menu.docx"), out problem));
        Assert.Equal("menu.docx is not a TrueType or OpenType font file (.ttf, .otf, .ttc)", problem);
    }

    [Fact]
    public void AFontSaysWhatItLetsBeDoneWithIt()
    {
        FontFile noto = FontFile.Read(Noto("Bold"), out _)!;
        Assert.Equal(("Noto Sans Bold", "Noto Sans", "Bold", "Normal", false), (noto.Name, noto.Families[0], noto.Weight, noto.Stretch, noto.IsFromWindows));
        Assert.Contains("SIL Open Font License", noto.License, StringComparison.Ordinal);
        Assert.StartsWith("may be installed on other computers", noto.Rights, StringComparison.Ordinal);

        FontFile georgia = FontFile.Read(Windows("georgia.ttf"), out _)!;
        Assert.True(georgia.IsFromWindows);
        Assert.StartsWith("may go to other computers only inside a document", georgia.Rights, StringComparison.Ordinal);
    }

    /// <summary>Regulated text prints in a site's font as in any other: measured, and refused when it is not there.</summary>
    [Fact]
    public void RegulatedTextPrintsInASitesFont()
    {
        using var temp = new TempFolder();
        LabelConfig config = Fixture.Load();
        config.BaseDirectory = temp.Path;
        TemplateSpec template = config.FindTemplate("standard")!;
        ZoneSpec list = template.Zones.Single(z => z.Id == "ingredients");
        Assert.True(list.Regulated);
        list.Face = Face("Noto Sans");
        LabelRender Printed() => new LabelRenderer(config).Render(
                config.FindStation("north")!,
                template,
                Product.FromFields("1", new Dictionary<string, string> { ["name"] = "Oats", ["ingredients"] = "Oats.", ["price"] = "1.00" }),
                new DateTime(2026, 12, 27));
        ZoneStatus Ingredients(LabelRender label) => label.Zones.Single(z => z.ZoneId == "ingredients").Status;

        LabelRender without = Printed();
        Assert.Equal((ZoneStatus.Missing, false), (Ingredients(without), without.Printable));
        config.SiteFonts.Add(Noto("Regular"));
        Assert.Equal(ZoneStatus.Drawn, Ingredients(Printed()));
    }
}
