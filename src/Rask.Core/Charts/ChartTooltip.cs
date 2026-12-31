namespace Rask.Core.Components;

/// <summary>What follows the pointer and the arrow keys over a chart, and says the numbers of the row that is meant.</summary>
public abstract partial class ChartTooltipBase : ChartPart
{
    /// <summary>What it shows: a component that reads <see cref="ChartTooltipRows" />, or what the page makes of a row's numbers.</summary>
    public Component? Content { get; set; }

    /// <summary>Whether the row that is meant is marked in the chart. It is when unset.</summary>
    public bool? Cursor { get; set; }

    /// <summary>The row it shows until the pointer comes.</summary>
    public int? DefaultIndex { get; set; }
}

/// <summary>recharts' <c>Tooltip</c>.</summary>
public sealed partial class ChartTooltip : ChartTooltipBase;

/// <summary>What the page makes of each row, one beside the other.</summary>
[SkipFactory]
internal sealed class ChartTooltipDrawn(Func<ChartTooltipProps, Component?> drawn) : Component
{
    /// <inheritdoc />
    protected override Component? Render() => ChartTooltipRows.Each(drawn);
}

/// <summary>What says which colour is which series.</summary>
public abstract partial class ChartLegendBase : ChartPart
{
    /// <summary>What it shows: a component that reads <see cref="ChartLegendProps" />.</summary>
    public Component? Content { get; set; }

    /// <summary>Where it stands. Under the chart when unset.</summary>
    public Chart.VerticalAlign? VerticalAlign { get; set; }
}

/// <summary>recharts' <c>Legend</c>.</summary>
public sealed partial class ChartLegend : ChartLegendBase;
