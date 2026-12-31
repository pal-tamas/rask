namespace Rask.Core.Components;

/// <summary>What the page draws in a chart, or in the middle of a round one: recharts' <c>Label</c>.</summary>
public sealed partial class ChartLabel : ChartPart
{
    /// <summary>What is drawn, told where the middle is.</summary>
    public ChartDrawn<ChartLabelProps>? Content { get; set; }

    internal ChartLabelItem Item => new() { Content = Content?.Draw };
}
