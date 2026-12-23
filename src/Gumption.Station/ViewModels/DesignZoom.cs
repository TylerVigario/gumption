namespace Gumption.Station.ViewModels;

/// <summary>
/// The Design screen's zoom. Fit puts the whole label in view, with a margin round it and
/// room below it for the tools that float over it; + and - step by a quarter. A fitted
/// label is fitted again when the window changes size, as when its screen is turned on
/// its side or the window is maximized, so it does not stay the size it was in a window
/// it is no longer in. Once zoomed by hand, the zoom is the person's, and a resize keeps
/// it until Fit is tapped again.
/// </summary>
public sealed class DesignZoom
{
    public const double Least = 0.5;
    public const double Most = 6;
    private const double Step = 1.25;

    /// <summary>The margin round the label, side to side and top to bottom with the tools.</summary>
    private const double MarginWide = 120;
    private const double MarginHigh = 170;

    /// <summary>Whether the zoom is still the one Fit chose, so a resize fits the label again.</summary>
    public bool Fitted { get; private set; }

    public double In(double zoom)
    {
        Fitted = false;
        return Math.Min(Most, zoom * Step);
    }

    public double Out(double zoom)
    {
        Fitted = false;
        return Math.Max(Least, zoom / Step);
    }

    /// <summary>The zoom that puts the whole label in the room, within the least and the most; null with no label yet.</summary>
    /// <param name="roomWidth">The space the label is shown in, in DIPs.</param>
    /// <param name="labelWidth">The label at a zoom of 1, in DIPs.</param>
    public double? Fit(double roomWidth, double roomHeight, double labelWidth, double labelHeight)
    {
        if (labelWidth <= 0 || labelHeight <= 0)
        {
            return null;
        }

        Fitted = true;
        return Math.Clamp(Math.Min((roomWidth - MarginWide) / labelWidth, (roomHeight - MarginHigh) / labelHeight), Least, Most);
    }

    /// <summary>After the window changes size: the label fitted again, or null to keep a zoom chosen by hand.</summary>
    public double? Resized(double roomWidth, double roomHeight, double labelWidth, double labelHeight) =>
        Fitted ? Fit(roomWidth, roomHeight, labelWidth, labelHeight) : null;
}
