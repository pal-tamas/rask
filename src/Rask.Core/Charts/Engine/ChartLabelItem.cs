namespace Rask.Core;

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
