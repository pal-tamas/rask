namespace Rask.Core;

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
