namespace Rask.Core.Components;

/// <summary>A chart over two axes.</summary>
public abstract partial class ChartCartesian : ChartRoot
{
    /// <summary>Which way its rows go. Beside each other when unset.</summary>
    public Chart.Layout? Layout { get; set; }

    /// <summary>How the series of one stack stand on each other.</summary>
    public Chart.StackOffset? StackOffset { get; set; }

    private protected override ChartItem Shaped(ChartItem chart) => chart with { IsOnItsSide = Layout == Chart.Layout.Vertical, Expands = StackOffset == Chart.StackOffset.Expand };
}
