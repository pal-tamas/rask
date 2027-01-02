namespace Rask.Core.Components;

/// <summary>A bar for each row: recharts' <c>Bar</c>.</summary>
public sealed partial class ChartBar : ChartSeries
{
    /// <summary>How round its corners are: one number for all four, or top left, top right, bottom right, bottom left.</summary>
    public IReadOnlyList<double>? Radius { get; set; }

    /// <summary>What is drawn in place of a bar, told where it stands.</summary>
    public ChartDrawn<ChartShapeProps>? Shape { get; set; }

    internal override ChartSeriesItem Item(ChartReader inside) => Item(ChartMark.Bar, inside) with { Radius = Radius ?? [], Shape = Shape?.Draw };
}
