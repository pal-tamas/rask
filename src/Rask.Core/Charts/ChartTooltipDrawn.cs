namespace Rask.Core.Components;

/// <summary>What the page makes of each row, one beside the other.</summary>
[SkipFactory]
internal sealed class ChartTooltipDrawn(Func<ChartTooltipProps, Component?> drawn) : Component
{
    /// <inheritdoc />
    protected override Component? Render() => ChartTooltipRows.Each(drawn);
}
