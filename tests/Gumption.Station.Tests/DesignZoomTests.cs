using Gumption.Station.ViewModels;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>The Design screen's zoom: Fit, + and -, and what a resize of the window does to it.</summary>
public sealed class DesignZoomTests
{
    // A 4 x 6 inch label is 384 x 576 DIPs at a zoom of 1.
    private const double LabelWidth = 384;
    private const double LabelHeight = 576;

    [Fact]
    public void FitPutsTheWholeLabelInViewWithItsMargin()
    {
        var zoom = new DesignZoom();
        double fit = zoom.Fit(752, 746, LabelWidth, LabelHeight)!.Value;
        Assert.Equal(1.0, fit, 3);
        Assert.True(zoom.Fitted);
    }

    [Fact]
    public void FitIsHeldBetweenTheLeastAndTheMost()
    {
        var zoom = new DesignZoom();
        Assert.Equal(DesignZoom.Least, zoom.Fit(784, 300, LabelWidth, LabelHeight));
        Assert.Equal(DesignZoom.Most, zoom.Fit(20000, 20000, 96, 96));
    }

    [Fact]
    public void ThereIsNoFitWithoutALabel() =>
        Assert.Null(new DesignZoom().Fit(1000, 800, 0, 0));

    /// <summary>A fitted label fits again in a window of a new size, such as a screen turned on its side.</summary>
    [Fact]
    public void AFittedLabelFitsTheWindowAgainWhenItsSizeChanges()
    {
        var zoom = new DesignZoom();
        double landscape = zoom.Fit(1008, 530, LabelWidth, LabelHeight)!.Value;
        double? portrait = zoom.Resized(752, 746, LabelWidth, LabelHeight);
        Assert.NotNull(portrait);
        Assert.True(portrait > landscape);
    }

    /// <summary>A zoom chosen with + or - is the person's: a resize keeps it, until Fit is tapped.</summary>
    [Fact]
    public void AZoomChosenByHandSurvivesAResize()
    {
        var zoom = new DesignZoom();
        double fit = zoom.Fit(1008, 530, LabelWidth, LabelHeight)!.Value;

        zoom.In(fit);
        Assert.False(zoom.Fitted);
        Assert.Null(zoom.Resized(752, 746, LabelWidth, LabelHeight));

        zoom.Fit(752, 746, LabelWidth, LabelHeight);
        zoom.Out(1.0);
        Assert.Null(zoom.Resized(1008, 530, LabelWidth, LabelHeight));
    }

    [Fact]
    public void PlusAndMinusStepByAQuarterWithinTheLeastAndTheMost()
    {
        var zoom = new DesignZoom();
        Assert.Equal(1.25, zoom.In(1.0));
        Assert.Equal(0.8, zoom.Out(1.0));
        Assert.Equal(DesignZoom.Most, zoom.In(5.5));
        Assert.Equal(DesignZoom.Least, zoom.Out(0.55));
    }

    /// <summary>A zoom that has never been fitted, as before the label is first drawn, is not refitted.</summary>
    [Fact]
    public void ANewZoomIsNotFitted() =>
        Assert.Null(new DesignZoom().Resized(1000, 800, LabelWidth, LabelHeight));
}
