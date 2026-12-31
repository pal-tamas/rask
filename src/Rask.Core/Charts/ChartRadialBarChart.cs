namespace Rask.Core.Components;

/// <summary>Bars around a middle: recharts' <c>RadialBarChart</c>.</summary>
public sealed partial class ChartRadialBarChart : ChartRoot
{
    /// <summary>Where the innermost bar begins, from the middle: pixels, or a share of the room, <c>40%</c>.</summary>
    public string? InnerRadius { get; set; }

    /// <summary>Where the outermost bar ends. <c>80%</c> when unset.</summary>
    public string? OuterRadius { get; set; }

    /// <summary>The angle its bars begin at, in degrees against the clock from the right.</summary>
    public double? StartAngle { get; set; }

    /// <summary>The angle the longest one ends at.</summary>
    public double? EndAngle { get; set; }

    private protected override ChartItem Shaped(ChartItem chart) => chart with { Inner = InnerRadius, Outer = OuterRadius, From = StartAngle ?? 0, To = EndAngle ?? 360 };
}
