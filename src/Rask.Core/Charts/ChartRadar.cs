namespace Rask.Core.Components;

/// <summary>A shape over the rows of a round chart: recharts' <c>Radar</c>.</summary>
public sealed partial class ChartRadar : ChartSeries
{
    /// <summary>Its points. None when unset.</summary>
    public ChartDotLook? Dot { get; set; }

    /// <summary>The point of the row under the pointer.</summary>
    public ChartDotLook? ActiveDot { get; set; }

    internal override ChartSeriesItem Item(ChartReader inside) => ChartDotLook.On(Item(ChartMark.Radar, inside), Dot, ActiveDot, isDotted: false);
}
