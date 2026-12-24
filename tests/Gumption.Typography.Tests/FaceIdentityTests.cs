using System.IO;
using System.Windows;
using Xunit;

namespace Gumption.Typography.Tests;

/// <summary>
/// A face is known by what its font says it is, never by its file's name (D16). These hold
/// the identity check to the ways WPF returns a face other than the one named, and Gumption's
/// own fonts to the files that ship.
/// </summary>
public sealed class FaceIdentityTests
{
    private static FaceSpec Gumption(FontWeight weight, FontStretch stretch, string family = "Noto Sans") =>
        FaceSpec.Explicit($"{family} {weight} {stretch}", family, stretch, weight, string.Empty, GumptionFonts.Folder);

    [Theory]
    [InlineData("Normal", "notosans-regular.ttf")]
    [InlineData("Bold", "notosans-bold.ttf")]
    public void GumptionsOwnFacesAreTheFacesNamedAndMeasureTheSameOnEveryComputer(string weight, string file)
    {
        FaceSpec face = Gumption((FontWeight)new FontWeightConverter().ConvertFromInvariantString(weight)!, FontStretches.Normal);

        Assert.Null(FaceIdentity.Check(face));
        FaceMetrics metrics = FaceMetrics.Read(face);
        Assert.Equal(file, metrics.FontFile);
        Assert.Equal(Path.Combine(GumptionFonts.Folder.Path, Path.GetFileName(metrics.FontPath)), metrics.FontPath, ignoreCase: true);
        Assert.Equal("Version 2.015", metrics.FontVersion);

        // The o, from the outline: what the floor is computed from. Measured 2026-12-16;
        // if it moves, the files are not the ones that shipped.
        Assert.Equal(weight == "Bold" ? 0.566 : 0.556, metrics.OInkHeight, 3);
    }

    [Fact]
    public void AWindowsFontOfTheSameNameDoesNotStandInForGumptions()
    {
        // Looked up in Gumption's folder alone: a family it does not ship is not found
        // there, rather than found in Windows.
        FaceSpec arial = Gumption(FontWeights.Normal, FontStretches.Normal, "Arial");

        Assert.False(arial.Typeface.TryGetGlyphTypeface(out _));
        Assert.Equal("Arial is not installed", FaceIdentity.Check(arial));
    }

    [Theory]
    [InlineData("Black", "Normal", "set weight Bold and stretch Normal")]
    [InlineData("Normal", "Condensed", "set weight Normal and stretch Normal")]
    public void AWeightOrWidthTheFamilyLacksIsNamedWithTheNearestFace(string weight, string stretch, string remedy)
    {
        FaceSpec face = Gumption(
            (FontWeight)new FontWeightConverter().ConvertFromInvariantString(weight)!,
            (FontStretch)new FontStretchConverter().ConvertFromInvariantString(stretch)!);

        string? mismatch = FaceIdentity.Check(face);

        Assert.NotNull(mismatch);
        Assert.Contains($"Noto Sans has no {(stretch == "Normal" ? weight : $"{weight} {stretch}")} face here", mismatch, StringComparison.Ordinal);
        Assert.Contains(remedy, mismatch, StringComparison.Ordinal);
    }

    [Fact]
    public void ABoldDrawnByThickeningTheRegularFaceIsRefused()
    {
        // A folder with only the regular face: WPF asked for bold thickens it, and says so
        // only in StyleSimulations. Its glyph typeface even reports the weight asked for.
        using var folder = new TempFolder();
        File.Copy(Path.Combine(GumptionFonts.Folder.Path, "NotoSans-Regular.ttf"), Path.Combine(folder.Path, "NotoSans-Regular.ttf"));
        var regularOnly = new FontFolder("a test folder", folder.Path, GumptionFonts.Folder.Files);
        FaceSpec bold = FaceSpec.Explicit("bold", "Noto Sans", FontStretches.Normal, FontWeights.Bold, string.Empty, regularOnly);

        string? mismatch = FaceIdentity.Check(bold);

        Assert.NotNull(mismatch);
        Assert.Contains("Noto Sans has no Bold face here", mismatch, StringComparison.Ordinal);
        Assert.Contains("thickened to look bold", mismatch, StringComparison.Ordinal);
    }

    [Fact]
    public void AChangedFileInAFontFolderIsRefused()
    {
        // The bytes of a shipped font are known, so a file that differs is not the face
        // measured. One byte appended still loads, as the same face to look at.
        using var folder = new TempFolder();
        string copy = Path.Combine(folder.Path, "NotoSans-Regular.ttf");
        File.Copy(Path.Combine(GumptionFonts.Folder.Path, "NotoSans-Regular.ttf"), copy);
        File.AppendAllText(copy, "\0");
        var changed = new FontFolder("Gumption's own fonts", folder.Path, GumptionFonts.Folder.Files);

        string? mismatch = FaceIdentity.Check(FaceSpec.Explicit("changed", "Noto Sans", FontStretches.Normal, FontWeights.Normal, string.Empty, changed));

        Assert.Equal("NotoSans-Regular.ttf in Gumption's own fonts has changed: it is not the file that was shipped, so it is not the face that was measured", mismatch);
        Assert.Equal("Unknown.ttf is not one of Gumption's own fonts", changed.Check(Path.Combine(folder.Path, "Unknown.ttf")));
    }

    [Fact]
    public void AFamilyStringWithAStyleInItIsNamedAsTheFamilyWPFFound()
    {
        // "Arial Bold" is no family: WPF reads "Bold" as a style of Arial. What it finds is
        // Arial Bold, but the zone said a regular weight, so it is not what was named.
        string? mismatch = FaceIdentity.Check(FaceSpec.Raw("Arial Bold", "arial.ttf"));

        Assert.NotNull(mismatch);
        Assert.StartsWith("there is no family \"Arial Bold\"; WPF read its last words as a style of \"Arial\"", mismatch, StringComparison.Ordinal);
        Assert.Contains("arialbd.ttf", mismatch, StringComparison.Ordinal);
    }

    [Fact]
    public void WindowsFacesNamedByFamilyWeightAndStretchAreTheFacesNamed()
    {
        foreach (FaceSpec face in WindowsFaces.All)
        {
            Assert.Null(FaceIdentity.Check(face));
        }
    }

    [Fact]
    public void TheWordOrderTrapIsCaughtWithoutAFileName()
    {
        // Each finds a face of Bahnschrift other than the one its words say, in the same file
        // as the right one, so no file's name could tell them apart.
        foreach ((string written, string found) in new[]
        {
            ("Bahnschrift Condensed SemiBold", "(bahnschrift.ttf: Normal, Condensed)"),
            ("Bahnschrift SemiBold Cond", "(bahnschrift.ttf: SemiBold, Normal)"),
        })
        {
            string? mismatch = FaceIdentity.Check(FaceSpec.Raw(written, "bahnschrift.ttf"));

            Assert.NotNull(mismatch);
            Assert.StartsWith($"there is no family \"{written}\"; WPF read its last words as a style of \"Bahnschrift\"", mismatch, StringComparison.Ordinal);
            Assert.Contains(found, mismatch, StringComparison.Ordinal);
        }

        Assert.Null(FaceIdentity.Check(WindowsFaces.BahnschriftSemiBoldCondensed));
    }

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gumption-fonts-" + Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // WPF keeps a font file it read mapped until the process ends; the folder is
                // in the temp folder, and goes with it.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
