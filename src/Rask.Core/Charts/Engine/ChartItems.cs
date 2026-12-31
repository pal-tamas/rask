namespace Rask.Core.Charts;

/// <summary>What the parts of a chart say, before anything is laid out: a part hands its own over, and the engine knows no component.</summary>
internal enum ChartMark
{
    Bar,
    Area,
    Line,
    Radar,
    RadialBar,
    Pie,
}

/// <summary>A text at each mark: recharts' <c>LabelList</c>, or the <c>Label</c> of a chart.</summary>
internal sealed record ChartLabelItem
{
    internal ChartKey? Key { get; init; }
    internal Func<object?, string?>? Format { get; init; }
    internal Chart.LabelPosition Position { get; init; }
    internal double Offset { get; init; } = 5;
    internal string? Class { get; init; }
    internal IReadOnlyList<(string, string)> Svg { get; init; } = [];
    internal Func<ChartLabelProps, object?>? Content { get; init; }
}

internal sealed record ChartSeriesItem(ChartMark Mark)
{
    internal ChartKey Key { get; init; } = new("value", static row => row);
    internal ChartKey? NameKey { get; init; }
    internal string? Name { get; init; }
    internal string? Stack { get; init; }
    internal string? Fill { get; init; }
    internal ChartKey? FillKey { get; init; }
    internal IReadOnlyList<string?> Cells { get; init; } = [];
    internal string? Stroke { get; init; }
    internal Chart.CurveType Curve { get; init; }
    internal IReadOnlyList<double> Radius { get; init; } = [];
    internal bool HasDots { get; init; }
    internal double DotRadius { get; init; } = 3;
    internal IReadOnlyList<(string, string)> DotSvg { get; init; } = [];
    internal Func<ChartDotProps, object?>? Dot { get; init; }
    internal double? ActiveRadius { get; init; } = 4;
    internal IReadOnlyList<(string, string)> ActiveSvg { get; init; } = [];
    internal bool Background { get; init; }
    internal string? Inner { get; init; }
    internal string? Outer { get; init; }
    internal double From { get; init; }
    internal double To { get; init; } = 360;
    internal double Padding { get; init; }
    internal double Corner { get; init; }
    internal bool HasLabel { get; init; }
    internal bool HasLabelLine { get; init; } = true;
    internal Func<ChartLabelProps, object?>? Label { get; init; }
    internal Func<ChartShapeProps, object?>? Shape { get; init; }
    internal IReadOnlyList<object?>? Rows { get; init; }
    internal string? Class { get; init; }
    internal IReadOnlyList<(string, string)> Svg { get; init; } = [];
    internal IReadOnlyList<ChartLabelItem> Labels { get; init; } = [];

    /// <summary>What a legend and a tooltip show it in.</summary>
    internal string? Colour => Mark is ChartMark.Area or ChartMark.Line or ChartMark.Radar && Stroke is not (null or "none") ? Stroke : Fill;

    internal string? FillOf(object? row, int index) => (index < Cells.Count ? Cells[index] : null) ?? FillKey?.Read(row) as string ?? Fill;
}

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

internal sealed record ChartGridItem
{
    internal bool Vertical { get; init; } = true;
    internal bool Horizontal { get; init; } = true;
    internal bool IsCircle { get; init; }
    internal bool RadialLines { get; init; } = true;
    internal IReadOnlyList<double>? Radii { get; init; }
    internal string? Stroke { get; init; }
    internal string? Class { get; init; }
    internal IReadOnlyList<(string, string)> Svg { get; init; } = [];
}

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
