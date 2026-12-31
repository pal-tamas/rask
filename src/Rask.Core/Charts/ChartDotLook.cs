namespace Rask.Core.Components;

/// <summary>How the points of a line look, and whether there are any.</summary>
public sealed record ChartDotLook
{
    internal bool IsShown { get; init; } = true;

    internal double? R { get; init; }

    internal IReadOnlyList<(string, string)> Svg { get; init; } = [];

    internal Func<ChartDotProps, object?>? Draw { get; init; }

    internal static ChartSeriesItem On(ChartSeriesItem series, ChartDotLook? dot, ChartDotLook? active, bool isDotted) => series with
    {
        HasDots = dot?.IsShown ?? isDotted,
        DotRadius = dot?.R ?? 3,
        DotSvg = dot?.Svg ?? [],
        Dot = dot?.Draw,
        ActiveRadius = active?.IsShown == false ? null : active?.R ?? 4,
        ActiveSvg = active?.Svg ?? [],
    };
}
