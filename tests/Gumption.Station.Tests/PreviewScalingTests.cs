using System.Windows.Media;
using System.Xml.Linq;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>How the Design screen draws the label's preview, shrunk and zoomed in.</summary>
public sealed class PreviewScalingTests
{
    /// <summary>
    /// A 3 inch label at 203 dpi is 609 dots across and 288 DIPs at a zoom of 1. Until each
    /// dot covers a screen pixel the preview is smoothed, so thin strokes do not vanish.
    /// </summary>
    [Theory]
    [InlineData(0.5, 1.0)]
    [InlineData(1.0, 1.0)]
    [InlineData(2.0, 1.0)]
    [InlineData(1.4, 1.5)]
    public void AShrunkPreviewIsSmoothed(double zoom, double pixelsPerDip) =>
        Assert.Equal(BitmapScalingMode.HighQuality, PreviewScaling.For(zoom, 288, 609, pixelsPerDip));

    /// <summary>Zoomed in until each dot is a pixel or more, the dots are drawn as they print.</summary>
    [Theory]
    [InlineData(2.2, 1.0)]
    [InlineData(6.0, 1.0)]
    [InlineData(1.5, 1.5)]
    public void AMagnifiedPreviewShowsEachDot(double zoom, double pixelsPerDip) =>
        Assert.Equal(BitmapScalingMode.NearestNeighbor, PreviewScaling.For(zoom, 288, 609, pixelsPerDip));

    [Fact]
    public void ExactlyOnePixelADotShowsEachDot() =>
        Assert.Equal(BitmapScalingMode.NearestNeighbor, PreviewScaling.For(2.0, 304.5, 609, 1.0));

    [Fact]
    public void NoPreviewIsSmoothed() =>
        Assert.Equal(BitmapScalingMode.HighQuality, PreviewScaling.For(6, 288, 0, 1.0));

    /// <summary>
    /// The window sets the preview's scaling as the zoom changes, so its XAML names the
    /// preview and fixes no scaling of its own, which would hold it at one mode.
    /// </summary>
    [Fact]
    public void TheDesignScreenLeavesThePreviewsScalingToTheZoom()
    {
        XDocument design = XDocument.Load(Path.Combine(Repo.Root, "src", "Gumption.Station", "DesignWindow.xaml"));
        XName name = XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml");
        XElement preview = design.Descendants().Single(e => (string?)e.Attribute(name) == "PreviewImage");
        Assert.Null(preview.Attribute("RenderOptions.BitmapScalingMode"));
        Assert.Contains("PreviewScaling.For(", File.ReadAllText(Path.Combine(Repo.Root, "src", "Gumption.Station", "DesignWindow.xaml.cs")));
    }
}
