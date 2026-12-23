using System.Windows.Media;

namespace Gumption.Station.ViewModels;

/// <summary>
/// How the Design screen draws the label's preview, a picture of it in printer dots. Shrunk
/// dot for dot, whole rows and columns of dots are dropped, so a thin stroke can vanish:
/// small text breaks up and a barcode loses bars, at the very zoom that fits the label to
/// the screen. So the preview is smoothed while it is shrunk, as the station's own preview
/// is, and drawn dot for dot only once each dot covers a screen pixel or more, where seeing
/// the dots as they print is the point of zooming in.
/// </summary>
public static class PreviewScaling
{
    /// <param name="zoom">The Design screen's zoom.</param>
    /// <param name="canvasWidth">The label's width on the screen at a zoom of 1, in DIPs.</param>
    /// <param name="dotsWide">The preview's width in printer dots.</param>
    /// <param name="pixelsPerDip">The screen's pixels to a DIP: 1 at 100% scaling, 1.5 at 150%.</param>
    public static BitmapScalingMode For(double zoom, double canvasWidth, int dotsWide, double pixelsPerDip) =>
        dotsWide > 0 && zoom * canvasWidth * pixelsPerDip >= dotsWide
            ? BitmapScalingMode.NearestNeighbor
            : BitmapScalingMode.HighQuality;
}
