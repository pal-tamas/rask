namespace Rask.Core.Components;

/// <summary>The lines behind a round chart: recharts' <c>PolarGrid</c>.</summary>
public sealed partial class ChartPolarGrid : ChartPart
{
    /// <summary>Whether its lines are straight from row to row, or round.</summary>
    public Chart.GridType? GridType { get; set; }

    /// <summary>Whether a line leads from the middle to each row. It does when unset.</summary>
    public bool? RadialLines { get; set; }

    /// <summary>How far from the middle each line lies, where they aren't at the numbers.</summary>
    public IReadOnlyList<double>? PolarRadius { get; set; }

    /// <summary>The colour of its lines.</summary>
    public string? Stroke { get; set; }

    /// <summary>How wide its lines are.</summary>
    public double? StrokeWidth { get; set; }

    internal ChartGridItem Item => new() { IsCircle = GridType == Chart.GridType.Circle, RadialLines = RadialLines != false, Radii = PolarRadius, Stroke = Stroke, Class = Class, Svg = ChartSvg.Of(null, StrokeWidth) };
}
