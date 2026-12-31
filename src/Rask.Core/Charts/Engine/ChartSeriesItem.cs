namespace Rask.Core;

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
