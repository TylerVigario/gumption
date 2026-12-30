using System.Windows;
using System.Windows.Media;
using Gumption.Typography;
using Xunit;

namespace Gumption.Typography.Tests;

/// <summary>
/// Faces that ship with every Windows 10 and 11 install, so these tests run anywhere.
/// </summary>
internal static class WindowsFaces
{
    public static FaceSpec Arial { get; } = Face("Arial", FontWeights.Normal, "arial.ttf");

    public static FaceSpec ArialBold { get; } = Face("Arial", FontWeights.Bold, "arialbd.ttf");

    public static FaceSpec SegoeUI { get; } = Face("Segoe UI", FontWeights.Normal, "segoeui.ttf");

    public static FaceSpec SegoeUISemibold { get; } = Face("Segoe UI", FontWeights.SemiBold, "seguisb.ttf");

    public static FaceSpec TimesNewRoman { get; } = Face("Times New Roman", FontWeights.Normal, "times.ttf");

    public static FaceSpec Verdana { get; } = Face("Verdana", FontWeights.Normal, "verdana.ttf");

    public static FaceSpec Tahoma { get; } = Face("Tahoma", FontWeights.Normal, "tahoma.ttf");

    public static FaceSpec CourierNew { get; } = Face("Courier New", FontWeights.Normal, "cour.ttf");

    /// <summary>One face of a family with many weights and widths, all in one variable font.</summary>
    public static FaceSpec BahnschriftSemiBoldCondensed { get; } =
        FaceSpec.Explicit("Bahnschrift SemiBold Condensed", "Bahnschrift", FontStretches.Condensed, FontWeights.SemiBold, "bahnschrift.ttf");

    /// <summary>A spread of shapes: sans, bold, serif, wide, monospaced.</summary>
    public static IReadOnlyList<FaceSpec> All { get; } =
        [Arial, ArialBold, SegoeUI, SegoeUISemibold, TimesNewRoman, Verdana, Tahoma, CourierNew];

    private static FaceSpec Face(string family, FontWeight weight, string file) =>
        FaceSpec.Explicit($"{family} {weight}", family, FontStretches.Normal, weight, file);
}

/// <summary>
/// WPF reads the trailing words of a family string as style names. These pin that, and
/// that a face named explicitly lands on the file it says.
/// </summary>
/// <remarks>
/// Regression guards, not arithmetic: the results come from font files and WPF's font
/// matching, so a Windows update or a face substitution can move them -- and each feeds
/// a compliance claim. If one fails, find out what changed before changing the test.
/// </remarks>
public sealed class FaceResolutionTests
{
    [Fact]
    public void EveryTestFaceIsInstalledAndResolvesAsExpected()
    {
        foreach (FaceSpec face in WindowsFaces.All)
        {
            Assert.True(
                face.ResolvesAsExpected,
                $"{face.Label} resolved to '{face.ResolvedFile ?? "<not installed>"}', expected '{face.ExpectedFile}'");
        }
    }

    [Theory]
    [InlineData("Arial Bold", "arialbd.ttf")]
    [InlineData("Arial Black", "ariblk.ttf")]
    [InlineData("Segoe UI Semibold", "seguisb.ttf")]
    [InlineData("Segoe UI Light", "segoeuil.ttf")]
    public void TrailingWordsOfAFamilyStringAreReadAsStyles(string familyString, string file)
    {
        // A template that names "Arial Bold" gets the bold file whatever weight it sets
        // separately. Bold has different metrics, so a different legal floor.
        Assert.Equal(file, FaceSpec.Raw(familyString, file).ResolvedFile);
    }

    [Fact]
    public void TheExplicitFormAgreesWithTheFamilyString()
    {
        Assert.Equal(FaceSpec.Raw("Arial Bold", "arialbd.ttf").ResolvedFile, WindowsFaces.ArialBold.ResolvedFile);
        Assert.Equal(FaceSpec.Raw("Segoe UI Semibold", "seguisb.ttf").ResolvedFile, WindowsFaces.SegoeUISemibold.ResolvedFile);
    }

    [Fact]
    public void WithTwoStyleWordsTheOrderPicksTheFace()
    {
        // The sharp case of the trap needs a family with both condensed and semibold faces.
        // Bahnschrift has them, all in the one file, so the face found is told by its own
        // weight and width.
        FaceSpec asDisplayed = FaceSpec.Raw("Bahnschrift SemiBold Condensed", string.Empty);
        FaceSpec turnedRound = FaceSpec.Raw("Bahnschrift Condensed SemiBold", string.Empty);
        FaceSpec shortened = FaceSpec.Raw("Bahnschrift SemiBold Cond", string.Empty);

        Assert.Equal((FontWeights.SemiBold, FontStretches.Condensed), Found(asDisplayed));
        Assert.Equal((FontWeights.Normal, FontStretches.Condensed), Found(turnedRound));
        Assert.Equal((FontWeights.SemiBold, FontStretches.Normal), Found(shortened));

        // The width lost, every line set in it is wider than the one measured.
        Assert.Equal((FontWeights.SemiBold, FontStretches.Condensed), Found(WindowsFaces.BahnschriftSemiBoldCondensed));
        Assert.True(FaceMetrics.Read(shortened).OInkWidth > FaceMetrics.Read(WindowsFaces.BahnschriftSemiBoldCondensed).OInkWidth);
    }

    private static (FontWeight Weight, FontStretch Stretch) Found(FaceSpec face)
    {
        Assert.True(face.Typeface.TryGetGlyphTypeface(out GlyphTypeface found), $"{face.Label} is not installed");
        Assert.Equal("bahnschrift.ttf", face.ResolvedFile);
        return (found.Weight, found.Stretch);
    }
}

public sealed class FaceMetricsTests
{
    // Read independently on Windows 10 1809 and Windows 11; they agreed to four places.
    private const double Tolerance = 0.0002;

    [Fact]
    public void ArialMatchesTheRecordedRead()
    {
        FaceMetrics m = FaceMetrics.Read(WindowsFaces.Arial);

        Assert.Equal(0.5186, m.XHeight, Tolerance);
        Assert.Equal(0.7163, m.CapsHeight, Tolerance);
        Assert.Equal(0.5562, m.OAdvanceWidth, Tolerance);
        Assert.Equal(0.4858, m.OInkWidth, Tolerance);
        Assert.Equal(0.5420, m.OInkHeight, Tolerance);
    }

    [Fact]
    public void NoTestFaceComesNearThe3To1Cap()
    {
        // A guard in case a narrow face is ever swapped in.
        foreach (FaceSpec face in WindowsFaces.All)
        {
            FaceMetrics m = FaceMetrics.Read(face);
            Assert.True(
                ComplianceRule.SatisfiesAspectRule(m),
                $"{face.Label} has h/w {m.HeightToWidthRatio:0.000}, over the 3.0 cap");
        }
    }

    [Fact]
    public void AFaceThatIsNotInstalledIsReportedNotSubstituted()
    {
        FaceSpec missing = FaceSpec.Explicit("missing", "Gumption No Such Face", FontStretches.Normal, FontWeights.Normal, "nosuchface.ttf");
        Assert.False(missing.ResolvesAsExpected);
    }
}

public sealed class ComplianceRuleTests
{
    [Fact]
    public void OneSixteenthOfAnInchIsFourAndAHalfPointsExactly()
    {
        Assert.Equal(4.5, ComplianceRule.MinimumLetterHeight.Value, 1e-9);
        Assert.Equal(0.0625, ComplianceRule.MinimumLetterHeight.ToInches(), 1e-9);
    }

    [Fact]
    public void TheFloorForArialIsEightPointThree()
    {
        // 4.5 pt over the "o"'s inked height of 0.5420 em.
        Points floor = ComplianceRule.MinimumPointSize(FaceMetrics.Read(WindowsFaces.Arial), LetterCase.Mixed);
        Assert.Equal(8.30, floor.Value, 0.01);
    }

    [Fact]
    public void AllCapsTextHasALowerFloorBecauseCapitalsAreTaller()
    {
        FaceMetrics m = FaceMetrics.Read(WindowsFaces.Arial);

        Points mixed = ComplianceRule.MinimumPointSize(m, LetterCase.Mixed);
        Points caps = ComplianceRule.MinimumPointSize(m, LetterCase.AllCaps);

        Assert.Equal(6.28, caps.Value, 0.01);
        Assert.True(caps.Value < mixed.Value);
    }

    [Fact]
    public void AnEightPointCeilingIsBelowTheFloor()
    {
        // Auto-fit text controls commonly range ingredient lists over 4-8 pt. Raising
        // the minimum would not make that legal in Arial: the ceiling itself is under
        // the floor, and its "o" inks at 0.060" against the 0.0625" minimum.
        FaceMetrics m = FaceMetrics.Read(WindowsFaces.Arial);
        Points floor = ComplianceRule.MinimumPointSize(m, LetterCase.Mixed);

        const double ceiling = 8.0;
        Assert.True(ceiling < floor.Value, $"8 pt should be under the {floor} floor");

        double inkedInches = ceiling * m.OInkHeight / 72.0;
        Assert.Equal(0.060, inkedInches, 0.001);
        Assert.True(inkedInches < ComplianceRule.MinimumLetterHeight.ToInches());
    }
}

public sealed class UnitTests
{
    [Fact]
    public void PointsAndDiuAreNotInterchangeable()
    {
        // The silent 1.333x. WPF's FontSize and FormattedText's emSize are in DIU, so a
        // size recorded as a bare "8" is 8 pt or 6 pt depending on who reads it.
        Assert.Equal(96.0 / 72.0, new Points(1).ToDiu().Value, 1e-9);
        Assert.Equal(72.0 / 96.0, new Diu(1).ToPoints().Value, 1e-9);
        Assert.Equal(6.0, new Diu(8).ToPoints().Value, 1e-9);
    }

    [Fact]
    public void RoundTripsAreLossless()
    {
        Assert.Equal(8.8, new Points(8.8).ToDiu().ToPoints().Value, 1e-9);
        Assert.Equal(264, Diu.FromInches(2.75).Value, 1e-9);
        Assert.Equal(2.75, new Diu(264).ToInches(), 1e-9);
    }
}

public sealed class TextFitterTests
{
    private static readonly TextFitter Fitter = new();

    // An ingredient box of 2.75" x 1.25", the same as the core tests' standard design.
    private static readonly Diu Column = Diu.FromInches(2.75);
    private static readonly Diu Box = Diu.FromInches(1.25);

    private static FaceMetrics Arial => FaceMetrics.Read(WindowsFaces.Arial);

    private static string Statement(int length) =>
        SampleText.TruncateOnWord(SampleText.Extend(SampleText.IngredientStyle, length + 200), length);

    [Fact]
    public void ShortTextFitsAndIsSizedUpToFillTheBox()
    {
        FitResult result = Fitter.Fit("Peanuts, salt.", Arial, LetterCase.Mixed, Column, Box);

        var fitted = Assert.IsType<FitResult.Fitted>(result);
        Assert.True(fitted.Size.Value > fitted.Floor.Value);
        Assert.True(fitted.MeasuredHeight.Value <= Box.Value);
        Assert.True(fitted.HeightAtFloor.Value < fitted.MeasuredHeight.Value);
    }

    [Fact]
    public void AnOverlongStatementIsRefusedRatherThanShrunk()
    {
        FitResult result = Fitter.Fit(Statement(1600), Arial, LetterCase.Mixed, Column, Box);

        var refused = Assert.IsType<FitResult.Refused>(result);
        Assert.True(refused.Overflow > 1.0);
        Assert.Contains("101.2(c)", refused.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void AFitIsNeverReturnedBelowTheComplianceFloor()
    {
        // Across faces and lengths the fitter either clears the floor or refuses.
        // There is no third outcome.
        foreach (FaceSpec face in WindowsFaces.All)
        {
            FaceMetrics m = FaceMetrics.Read(face);
            Points floor = ComplianceRule.MinimumPointSize(m, LetterCase.Mixed);

            for (int length = 20; length <= 1600; length += 140)
            {
                FitResult result = Fitter.Fit(Statement(length), m, LetterCase.Mixed, Column, Box);

                if (result is FitResult.Fitted fitted)
                {
                    Assert.True(
                        fitted.Size.Value >= floor.Value - 1e-9,
                        $"{face.Label} at {length} chars returned {fitted.Size} under floor {floor}");
                }
                else
                {
                    Assert.IsType<FitResult.Refused>(result);
                }
            }
        }
    }

    [Fact]
    public void TheCapacityIsWhereFittingStopsAndRefusingStarts()
    {
        int capacity = Fitter.CapacityAtFloor(SampleText.Extend(SampleText.IngredientStyle, 4000), Arial, LetterCase.Mixed, Column, Box);
        Assert.InRange(capacity, 100, 1000);

        Assert.IsType<FitResult.Fitted>(Fitter.Fit(Statement(capacity - 60), Arial, LetterCase.Mixed, Column, Box));
        Assert.IsType<FitResult.Refused>(Fitter.Fit(Statement(capacity + 60), Arial, LetterCase.Mixed, Column, Box));
    }

    [Fact]
    public void ABiggerBoxTakesWhatTheSmallerRefused()
    {
        int capacity = Fitter.CapacityAtFloor(SampleText.Extend(SampleText.IngredientStyle, 4000), Arial, LetterCase.Mixed, Column, Box);
        string over = Statement(capacity + 60);

        Assert.IsType<FitResult.Refused>(Fitter.Fit(over, Arial, LetterCase.Mixed, Column, Box));
        Assert.IsType<FitResult.Fitted>(Fitter.Fit(over, Arial, LetterCase.Mixed, Column, new Diu(Box.Value * 1.5)));
    }

    [Fact]
    public void CapacityMeasuredWithTwoCorporaAgreesWithinOneLine()
    {
        // Character capacity is corpus-dependent, and heights quantise to whole lines,
        // so this method has a precision limit. Pinning it stops a later reader
        // treating a capacity figure as exact.
        int longWords = Fitter.CapacityAtFloor(
            SampleText.Extend(SampleText.IngredientStyle, 4000), Arial, LetterCase.Mixed, Column, Box);

        int shortWords = Fitter.CapacityAtFloor(
            SampleText.Extend(SampleText.ShortWordStyle, 4000), Arial, LetterCase.Mixed, Column, Box);

        double spread = (double)Math.Max(longWords, shortWords) / Math.Min(longWords, shortWords);
        Assert.True(spread < 1.15, $"corpus spread {spread:0.00}x is wider than expected");
    }
}
