namespace Rask.Core;

/// <summary>A chart, said whole.</summary>
internal sealed record ChartItem
{
    internal IReadOnlyList<object?> Rows { get; init; } = [];
    internal bool IsOnItsSide { get; init; }
    internal bool Expands { get; init; }
    internal double Top { get; init; } = 5;
    internal double Right { get; init; } = 5;
    internal double Bottom { get; init; } = 5;
    internal double Left { get; init; } = 5;
    internal double LegendHeight { get; init; }
    internal bool IsLegendOnTop { get; init; }
    internal ChartAxisItem? X { get; init; }
    internal ChartAxisItem? Y { get; init; }
    internal ChartGridItem? Grid { get; init; }
    internal IReadOnlyList<ChartSeriesItem> Series { get; init; } = [];
    internal IReadOnlyList<ChartLabelItem> Labels { get; init; } = [];
    internal IReadOnlyList<object> Defs { get; init; } = [];
    internal string? Inner { get; init; }
    internal string? Outer { get; init; }
    internal double From { get; init; }
    internal double To { get; init; } = 360;
    internal bool IsBarChart { get; init; }
    internal bool HasCursor { get; init; } = true;
}
