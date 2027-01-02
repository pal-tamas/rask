namespace Rask.Core;

/// <summary>What a bar or a slice drawn by the page is handed: where it stands, and which row it is of. What it does not say again is as it was.</summary>
/// <param name="Index">Which row it is of.</param>
/// <param name="Row">That row.</param>
/// <param name="Fill">Its colour.</param>
public sealed record ChartShapeProps(int Index, object? Row, string? Fill)
{
    /// <summary>The row it is of, as what it is: <c>Payload&lt;Visit&gt;().Browser</c>.</summary>
    /// <typeparam name="T">What the chart's rows are.</typeparam>
    public T Payload<T>() => (T)Row!;

    /// <summary>The left of a bar.</summary>
    public double X { get; init; }

    /// <summary>The top of a bar.</summary>
    public double Y { get; init; }

    /// <summary>How wide a bar is.</summary>
    public double Width { get; init; }

    /// <summary>How high a bar is.</summary>
    public double Height { get; init; }

    /// <summary>The corners of a bar.</summary>
    public IReadOnlyList<double> Radius { get; init; } = [];

    /// <summary>The middle of a round chart.</summary>
    public double Cx { get; init; }

    /// <summary>The middle of a round chart.</summary>
    public double Cy { get; init; }

    /// <summary>Where a slice begins, from the middle.</summary>
    public double InnerRadius { get; init; }

    /// <summary>Where a slice ends, from the middle.</summary>
    public double OuterRadius { get; init; }

    /// <summary>The angle a slice begins at, in degrees against the clock from the right.</summary>
    public double StartAngle { get; init; }

    /// <summary>The angle a slice ends at.</summary>
    public double EndAngle { get; init; }

    internal IReadOnlyList<(string, string)> Svg { get; init; } = [];

    internal string? Stroke { get; init; }

    internal double Corner { get; init; }
}
