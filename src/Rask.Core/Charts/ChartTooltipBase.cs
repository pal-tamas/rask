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
