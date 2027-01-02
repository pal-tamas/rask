namespace Rask.Core;

internal sealed record ChartAxisItem
{
    internal ChartKey? Key { get; init; }
    internal bool? IsNumber { get; init; }
    internal bool Hide { get; init; }
    internal bool HasLine { get; init; } = true;
    internal bool HasTickLines { get; init; } = true;
    internal bool HasTicks { get; init; } = true;
    internal double TickMargin { get; init; } = 2;
    internal double Gap { get; init; } = 5;
    internal int TickCount { get; init; } = 5;
    internal Func<object?, string>? Format { get; init; }
    internal double Angle { get; init; }
    internal Chart.Orientation Side { get; init; }
    internal string? Stroke { get; init; }
    internal double? Size { get; init; }
    internal Func<ChartTickProps, object?>? Tick { get; init; }
    internal IReadOnlyList<ChartLabelItem> Labels { get; init; } = [];
}
