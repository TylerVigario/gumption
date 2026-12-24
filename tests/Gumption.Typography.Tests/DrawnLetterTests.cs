using System.Windows;
using System.Windows.Media;
using Xunit;

namespace Gumption.Typography.Tests;

/// <summary>
/// The legal floor in the dots sent, not only in the outline: a face's hinting can draw the
/// measured letter a row short of the height its outline gives, and the floor is raised
/// until it is not (<see cref="DrawnLetter"/>).
/// </summary>
public sealed class DrawnLetterTests
{
    /// <summary>Gumption's own faces and Windows' own, on every computer.</summary>
    private static readonly string[] Everywhere =
        ["Noto Sans", "Noto Sans Bold", "Arial", "Times New Roman", "Georgia", "Tahoma", "Bahnschrift Condensed", "Bahnschrift SemiBold Condensed"];

    /// <summary>Faces labels are often set in that come with Office: tried as well where they are installed.</summary>
    private static readonly string[] WithOffice = ["Arial Narrow", "Franklin Gothic SemiBold Condensed"];

    public static TheoryData<string, int> Faces()
    {
        var data = new TheoryData<string, int>();
        foreach (string face in Everywhere.Concat(WithOffice.Where(f => FaceIdentity.Check(Face(f)) is null)))
        {
            foreach (int dpi in new[] { 203, 300, 305, 600 })
            {
                data.Add(face, dpi);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Faces))]
    public void TheFloorIsDrawnAtLeastAsTallAsItIsAtEveryPositionAndEveryLargerSize(string label, int dpi)
    {
        // The face named, not the nearest to it, which WPF gives without a word.
        FaceSpec face = Face(label);
        Assert.Null(FaceIdentity.Check(face));
        FaceMetrics metrics = FaceMetrics.Read(face);

        foreach (LetterCase letterCase in new[] { LetterCase.Mixed, LetterCase.AllCaps })
        {
            int rows = (int)Math.Round(ComplianceRule.LetterHeightAtResolution(ComplianceRule.MinimumLetterHeight, dpi).Value / 72.0 * dpi);
            Points floor = ComplianceRule.MinimumPointSize(metrics, letterCase, ComplianceRule.LetterHeightAsDrawn(metrics, letterCase, ComplianceRule.MinimumLetterHeight, dpi));
            char letter = DrawnLetter.For(letterCase);
            foreach (double larger in new[] { 1.0, 1.003, 1.01, 1.03, 1.1, 1.3 })
            {
                for (int y = 0; y < 4; y++)
                {
                    int drawn = DrawnLetter.Rows(face.Typeface, letter, new Points(floor.Value * larger), dpi, 0.25, y / 4.0 + 0.1);
                    Assert.True(drawn >= rows, $"{label} {letter} at {floor.Value * larger:0.000} pt, {dpi} dpi: {drawn} rows, under the floor's {rows}");
                }
            }
        }
    }

    [Theory]
    [InlineData(203)]
    [InlineData(300)]
    [InlineData(305)]
    [InlineData(600)]
    public void GumptionsOwnFontsNeedNoRaise(int dpi)
    {
        // Unhinted, its o is drawn from the outline alone, so whole dots of outline are
        // whole rows of dots wherever it falls (D16).
        foreach (FaceSpec face in new[] { Face("Noto Sans"), Face("Noto Sans Bold") })
        {
            FaceMetrics metrics = FaceMetrics.Read(face);
            foreach (LetterCase letterCase in new[] { LetterCase.Mixed, LetterCase.AllCaps })
            {
                Assert.Equal(
                    ComplianceRule.LetterHeightAtResolution(ComplianceRule.MinimumLetterHeight, dpi).Value,
                    ComplianceRule.LetterHeightAsDrawn(metrics, letterCase, ComplianceRule.MinimumLetterHeight, dpi).Value,
                    9);
            }
        }
    }

    [Fact]
    public void ArialsHintingDrawsItsOARowShortAt300DpiSoItsFloorIsRaised()
    {
        // Windows' Arial, measured 2026-12-16: at the size whose outline o is 19 dots, its
        // hinting draws the o in 18 rows, 0.060 in, wherever it falls. Should a Windows
        // update change Arial's hinting, this fails and says so; the floor itself is held
        // by the test above, whatever the font does.
        FaceSpec arial = Face("Arial");
        FaceMetrics metrics = FaceMetrics.Read(arial);
        Points atDots = ComplianceRule.LetterHeightAtResolution(ComplianceRule.MinimumLetterHeight, 300);
        Points outlineFloor = ComplianceRule.MinimumPointSize(metrics, LetterCase.Mixed, atDots);

        Assert.Equal(18, DrawnLetter.Rows(arial.Typeface, 'o', outlineFloor, 300));
        Assert.True(ComplianceRule.LetterHeightAsDrawn(metrics, LetterCase.Mixed, ComplianceRule.MinimumLetterHeight, 300).Value > atDots.Value);
    }

    private static FaceSpec Face(string label) => label switch
    {
        "Noto Sans" => FaceSpec.Explicit(label, "Noto Sans", FontStretches.Normal, FontWeights.Normal, string.Empty, GumptionFonts.Folder),
        "Noto Sans Bold" => FaceSpec.Explicit(label, "Noto Sans", FontStretches.Normal, FontWeights.Bold, string.Empty, GumptionFonts.Folder),
        "Arial Narrow" => FaceSpec.Explicit(label, "Arial", FontStretches.Condensed, FontWeights.Normal, string.Empty),
        "Bahnschrift Condensed" => FaceSpec.Explicit(label, "Bahnschrift", FontStretches.Condensed, FontWeights.Normal, string.Empty),
        "Bahnschrift SemiBold Condensed" => WindowsFaces.BahnschriftSemiBoldCondensed,
        "Franklin Gothic SemiBold Condensed" => FaceSpec.Explicit(label, "Franklin Gothic", FontStretches.Condensed, FontWeights.SemiBold, string.Empty),
        _ => FaceSpec.Explicit(label, label, FontStretches.Normal, FontWeights.Normal, string.Empty),
    };
}
