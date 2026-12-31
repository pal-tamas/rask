namespace Rask.Core.Components;

/// <summary>An area under each row's value: recharts' <c>Area</c>.</summary>
public sealed partial class ChartArea : ChartSeries
{
    /// <summary>How its line goes from one point to the next. Straight when unset.</summary>
    public Chart.CurveType? Type { get; set; }

    /// <summary>Its points. None when unset.</summary>
    public ChartDotLook? Dot { get; set; }

    /// <summary>The point of the row under the pointer.</summary>
    public ChartDotLook? ActiveDot { get; set; }

    internal override ChartSeriesItem Item(ChartReader inside) =>
        ChartDotLook.On(Item(ChartMark.Area, inside) with { Curve = Type ?? Chart.CurveType.Linear, Fill = Fill ?? "#3182bd", Stroke = Stroke ?? "#3182bd" }, Dot, ActiveDot, isDotted: false);
}
