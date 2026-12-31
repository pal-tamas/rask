namespace Rask.Core.Charts;

/// <summary>What a label drawn by the page is handed.</summary>
/// <param name="X">Where it stands.</param>
/// <param name="Y">Where it stands.</param>
/// <param name="TextAnchor">Which end of its words stands there: <c>start</c>, <c>middle</c> or <c>end</c>.</param>
/// <param name="Row">The row it is of; null for a chart's own label.</param>
/// <param name="Value">What it says.</param>
/// <param name="Index">Which row that is.</param>
/// <param name="Cx">The middle of a round chart.</param>
/// <param name="Cy">The middle of a round chart.</param>
public sealed record ChartLabelProps(double X, double Y, string TextAnchor, object? Row, object? Value, int Index, double Cx, double Cy)
{
    /// <summary>The row it is of, as what it is: <c>Payload&lt;Visit&gt;().Browser</c>.</summary>
    /// <typeparam name="T">What the chart's rows are.</typeparam>
    public T Payload<T>() => (T)Row!;
}

/// <summary>What a dot drawn by the page is handed.</summary>
/// <param name="Cx">Its middle.</param>
/// <param name="Cy">Its middle.</param>
/// <param name="Row">The row it is of.</param>
/// <param name="Value">What it stands for.</param>
/// <param name="Index">Which row that is.</param>
public sealed record ChartDotProps(double Cx, double Cy, object? Row, object? Value, int Index)
{
    /// <summary>The row it is of, as what it is: <c>Payload&lt;Visit&gt;().Browser</c>.</summary>
    /// <typeparam name="T">What the chart's rows are.</typeparam>
    public T Payload<T>() => (T)Row!;
}

/// <summary>What the name of a tick drawn by the page is handed.</summary>
/// <param name="X">Where it stands.</param>
/// <param name="Y">Where it stands.</param>
/// <param name="TextAnchor">Which end of its words stands there.</param>
/// <param name="Value">What it names.</param>
/// <param name="Index">Which row that is.</param>
public sealed record ChartTickProps(double X, double Y, string TextAnchor, object? Value, int Index);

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
