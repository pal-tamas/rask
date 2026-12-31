namespace Rask.Core.Components;

/// <summary>A line through each row's value: recharts' <c>Line</c>.</summary>
public sealed partial class ChartLine : ChartSeries
{
    /// <summary>How it goes from one point to the next. Straight when unset.</summary>
    public Chart.CurveType? Type { get; set; }

    /// <summary>Its points. There when unset: <c>.Dot(false)</c> leaves them out.</summary>
    public ChartDotLook? Dot { get; set; }

    /// <summary>The point of the row under the pointer.</summary>
    public ChartDotLook? ActiveDot { get; set; }

    internal override ChartSeriesItem Item(ChartReader inside) =>
        ChartDotLook.On(Item(ChartMark.Line, inside) with { Curve = Type ?? Chart.CurveType.Linear, Stroke = Stroke ?? "#3182bd" }, Dot, ActiveDot, isDotted: true);
}
