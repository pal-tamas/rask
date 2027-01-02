namespace Rask.Core.Components;

/// <summary>Bars beside each other: recharts' <c>BarChart</c>.</summary>
public sealed partial class ChartBarChart : ChartCartesian
{
    private protected override ChartItem Shaped(ChartItem chart) => base.Shaped(chart) with { IsBarChart = true };
}
