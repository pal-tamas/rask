namespace Rask.Core.Components;

/// <summary>The lines behind a chart: recharts' <c>CartesianGrid</c>.</summary>
public sealed partial class ChartCartesianGrid : ChartPart
{
    /// <summary>Whether a line stands at each row. It does when unset.</summary>
    public bool? Vertical { get; set; }

    /// <summary>Whether a line lies at each number. It does when unset.</summary>
    public bool? Horizontal { get; set; }

    /// <summary>The colour of its lines.</summary>
    public string? Stroke { get; set; }

    /// <summary>The dashes of its lines: <c>4 4</c>.</summary>
    public string? StrokeDasharray { get; set; }

    internal ChartGridItem Item => new() { Vertical = Vertical != false, Horizontal = Horizontal != false, Stroke = Stroke, Class = Class, Svg = ChartSvg.Of(null, null, StrokeDasharray) };
}
