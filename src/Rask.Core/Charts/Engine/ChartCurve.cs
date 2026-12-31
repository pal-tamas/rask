namespace Rask.Core.Charts;

/// <summary>How a line goes from one point to the next: recharts' <c>type</c>.</summary>
public enum ChartCurve
{
    /// <summary>Straight.</summary>
    Linear,

    /// <summary>In a curve that never passes a point's height between two of them.</summary>
    Monotone,

    /// <summary>In a natural spline.</summary>
    Natural,

    /// <summary>In steps, half way between two points.</summary>
    Step,

    /// <summary>In steps, at the first of two points.</summary>
    StepBefore,

    /// <summary>In steps, at the second of two points.</summary>
    StepAfter,
}
