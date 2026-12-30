using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Gumption.Typography;

/// <summary>The outcome of fitting a run of regulated text into a fixed box.</summary>
public abstract record FitResult
{
    /// <summary>The text fits at a compliant size.</summary>
    /// <param name="HeightAtFloor">How tall it would be at the floor: the least room it could print in.</param>
    public sealed record Fitted(Points Size, Diu MeasuredHeight, Points Floor, Diu HeightAtFloor) : FitResult;

    /// <summary>
    /// The text does not fit at the compliant floor. The caller must surface this; it
    /// must never be resolved by shrinking further.
    /// </summary>
    public sealed record Refused(
        Points Floor,
        Diu RequiredHeight,
        Diu AvailableHeight,
        string Reason) : FitResult
    {
        public double Overflow => RequiredHeight.Value / AvailableHeight.Value;
    }

    /// <summary>The face itself cannot carry regulated text, whatever the size.</summary>
    public sealed record FaceRejected(string Reason) : FitResult;
}

/// <summary>
/// Measure-and-shrink-to-a-floor-with-a-failure-path.
/// </summary>
/// <remarks>
/// <para>
/// This is deliberately <b>not</b> the usual auto-fit text control, which shrinks
/// text until it fits -- down to 4 pt if need be. On regulated text that silently
/// produces a non-compliant label that looks correct on screen.
/// </para>
/// <para>
/// A refusal is only workable if it is rare and seen early, so the same fit runs at
/// import in the preflight report, per design, rather than first at the counter --
/// and a design whose box refuses too many products is a design to change.
/// </para>
/// </remarks>
public sealed class TextFitter
{
    /// <summary>
    /// Measuring in DIU means pixelsPerDip is 1.0 by definition. Changing this would
    /// scale every measurement.
    /// </summary>
    private const double PixelsPerDip = 1.0;

    private static readonly CultureInfo MeasurementCulture = CultureInfo.InvariantCulture;

    /// <summary>Granularity of the size search, in points.</summary>
    public Points Granularity { get; init; } = new(0.1);

    /// <summary>Largest size the search will consider.</summary>
    public Points MaximumSize { get; init; } = new(72.0);

    /// <summary>
    /// Height of <paramref name="text"/> wrapped to <paramref name="columnWidth"/> at
    /// <paramref name="size"/>, in DIU, with any runs of it in <paramref name="emphasis"/>'s face.
    /// </summary>
    public static Diu Measure(string text, FaceSpec face, Points size, Diu columnWidth, Emphasis? emphasis = null)
    {
        var formatted = new FormattedText(
            text,
            MeasurementCulture,
            FlowDirection.LeftToRight,
            face.Typeface,
            size.ToDiu().Value,
            Brushes.Black,
            PixelsPerDip)
        {
            MaxTextWidth = columnWidth.Value,
            Trimming = TextTrimming.None,
        };

        emphasis?.ApplyTo(formatted);
        return new Diu(formatted.Height);
    }

    /// <summary>
    /// Find the largest compliant size at which <paramref name="text"/> fits the box,
    /// or refuse.
    /// </summary>
    public FitResult Fit(
        string text,
        FaceMetrics metrics,
        LetterCase letterCase,
        Diu columnWidth,
        Diu boxHeight) =>
        Fit(text, metrics, letterCase, columnWidth, boxHeight, ComplianceRule.MinimumLetterHeight);

    /// <summary>
    /// As <see cref="Fit(string, FaceMetrics, LetterCase, Diu, Diu)"/>, against a letter
    /// height other than the general 1/16" -- never lower than it; see
    /// <see cref="ComplianceRule.MinimumPointSize(FaceMetrics, LetterCase, Points)"/>.
    /// </summary>
    public FitResult Fit(
        string text,
        FaceMetrics metrics,
        LetterCase letterCase,
        Diu columnWidth,
        Diu boxHeight,
        Points minimumLetterHeight)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(metrics);

        if (Rejects(metrics) is { } rejected)
        {
            return rejected;
        }

        Points floor = ComplianceRule.MinimumPointSize(metrics, letterCase, minimumLetterHeight);
        return FitFrom(text, metrics.Face, null, columnWidth, boxHeight, floor);
    }

    /// <summary>Why no size makes regulated text in this face compliant, or null when one can.</summary>
    public static FitResult.FaceRejected? Rejects(FaceMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        return ComplianceRule.SatisfiesAspectRule(metrics)
            ? null
            : new FitResult.FaceRejected(
                $"'{metrics.Face.Label}' has a height-to-width ratio of " +
                $"{metrics.HeightToWidthRatio:0.00}, over FDA's 3.0 cap. No point size " +
                "makes regulated text in this face compliant.");
    }

    /// <summary>
    /// Find the largest size from <paramref name="floor"/> up at which <paramref name="text"/>,
    /// with any runs of it in <paramref name="emphasis"/>'s face, fits the box, or refuse.
    /// </summary>
    /// <remarks>
    /// The caller computes the floor and holds each face to the aspect rule: where text is
    /// set in two faces, the floor is the higher of theirs, each for the case of its own
    /// letters, so that every letter on the label reaches its minimum height.
    /// </remarks>
    public FitResult FitFrom(string text, FaceSpec face, Emphasis? emphasis, Diu columnWidth, Diu boxHeight, Points floor)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(face);

        Diu atFloor = Measure(text, face, floor, columnWidth, emphasis);
        if (atFloor.Value > boxHeight.Value)
        {
            return new FitResult.Refused(
                floor,
                atFloor,
                boxHeight,
                $"does not fit; {text.Length} characters need {atFloor.ToInches():0.000}\" at the " +
                $"compliant floor of {floor}, but the box is " +
                $"{boxHeight.ToInches():0.000}\". Shrinking further would breach " +
                "21 CFR 101.2(c).");
        }

        // Largest size that still fits. Binary search on the granularity grid.
        double lo = floor.Value;
        double hi = MaximumSize.Value;
        double best = floor.Value;

        while (hi - lo > Granularity.Value)
        {
            double mid = (lo + hi) / 2.0;
            if (Measure(text, face, new Points(mid), columnWidth, emphasis).Value <= boxHeight.Value)
            {
                best = mid;
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        // Report on the grid rather than at full double precision.
        best = Math.Floor(best / Granularity.Value) * Granularity.Value;
        best = Math.Max(best, floor.Value);

        return new FitResult.Fitted(
            new Points(best),
            Measure(text, face, new Points(best), columnWidth, emphasis),
            floor,
            atFloor);
    }

    /// <summary>
    /// How many characters of <paramref name="corpus"/> fit the box at the compliant
    /// floor. Cuts on word boundaries, so the figure is a whole number of words and is
    /// corpus-dependent -- see <see cref="SampleText"/> for why that matters.
    /// </summary>
    public int CapacityAtFloor(
        string corpus,
        FaceMetrics metrics,
        LetterCase letterCase,
        Diu columnWidth,
        Diu boxHeight)
    {
        Points floor = ComplianceRule.MinimumPointSize(metrics, letterCase);

        int lo = 0;
        int hi = corpus.Length;

        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            string candidate = SampleText.TruncateOnWord(corpus, mid);
            if (Measure(candidate, metrics.Face, floor, columnWidth).Value <= boxHeight.Value)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return SampleText.TruncateOnWord(corpus, lo).Length;
    }
}
