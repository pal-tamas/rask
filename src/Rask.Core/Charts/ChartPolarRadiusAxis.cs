namespace Rask.Core.Components;

/// <summary>The scale from the middle of a round chart outwards: recharts' <c>PolarRadiusAxis</c>.</summary>
public sealed partial class ChartPolarRadiusAxis : ChartAxis
{
    /// <summary>The angle it stands at, in degrees against the clock from the right.</summary>
    public double? Angle { get; set; }

    /// <summary>Which side of it its numbers stand on.</summary>
    public Chart.Orientation? Orientation { get; set; }

    internal override ChartAxisItem Item(ChartReader inside) => base.Item(inside) with { Angle = Angle ?? 0, Side = Orientation ?? Chart.Orientation.Right };
}
