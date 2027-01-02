namespace Rask;

/// <summary>What a chart's container tells the tooltip and the legend in it.</summary>
internal sealed record ChartScope(Ui.ChartConfig Config)
{
    internal static ChartScope Here => Context.Get<ChartScope>() ?? throw new InvalidOperationException("Ui.ChartTooltipContent and Ui.ChartLegendContent are written in a chart of Ui.ChartContainer, which knows what the series are called.");
}
