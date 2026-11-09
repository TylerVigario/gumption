namespace Gumption.Typography;

/// <summary>
/// Typographic points. 1 pt = 1/72 inch.
/// </summary>
/// <remarks>
/// This exists as a type rather than a bare <see cref="double"/> on purpose.
/// WPF's <c>FontSize</c> and <c>FormattedText.emSize</c> are in <b>device-independent
/// units</b> (1/96"), not points, so a point value passed straight into WPF renders
/// 25% too small and a DIU value read out of XAML and reported as "pt" is 33% too
/// large. Both are silent, and a template that records a size as a bare "8" leaves
/// it unknowable which was meant -- a 1.333x difference on a measurement that decides
/// legal compliance.
/// </remarks>
public readonly record struct Points(double Value)
{
    public static Points FromInches(double inches) => new(inches * 72.0);

    public double ToInches() => Value / 72.0;

    /// <summary>Device-independent units, which is what WPF actually wants.</summary>
    public Diu ToDiu() => new(Value * 96.0 / 72.0);

    public override string ToString() => $"{Value:0.##} pt";
}

/// <summary>
/// WPF device-independent units. 1 DIU = 1/96 inch. This is the unit the label XAML
/// expresses all of its geometry in.
/// </summary>
public readonly record struct Diu(double Value)
{
    public static Diu FromInches(double inches) => new(inches * 96.0);

    public double ToInches() => Value / 96.0;

    public Points ToPoints() => new(Value * 72.0 / 96.0);

    public override string ToString() => $"{Value:0.##} DIU";
}
