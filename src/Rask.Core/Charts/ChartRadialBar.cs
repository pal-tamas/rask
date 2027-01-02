namespace Rask.Core.Components;

/// <summary>A bar around the middle for each row: recharts' <c>RadialBar</c>.</summary>
public sealed partial class ChartRadialBar : ChartSeries
{
    /// <summary>Whether the way it could still go is drawn behind it.</summary>
    public bool? Background { get; set; }

    /// <summary>How round its ends are.</summary>
    public double? CornerRadius { get; set; }

    internal override ChartSeriesItem Item(ChartReader inside) => Item(ChartMark.RadialBar, inside) with { Background = Background == true, Corner = CornerRadius ?? 0 };
}
