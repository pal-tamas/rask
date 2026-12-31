namespace Rask.Core.Components;

/// <summary>A text at each mark: recharts' <c>LabelList</c>, written in the series it is of.</summary>
public sealed partial class ChartLabelList : ChartKeyed
{
    /// <summary>Where it stands at its mark. In the middle when unset.</summary>
    public Chart.LabelPosition? Position { get; set; }

    /// <summary>How far it is from the edge, in pixels. 5 when unset.</summary>
    public double? Offset { get; set; }

    /// <summary>What it says of a value.</summary>
    public ChartFormat? Formatter { get; set; }

    /// <summary>The size of its letters.</summary>
    public double? FontSize { get; set; }

    /// <summary>The colour of its letters.</summary>
    public string? Fill { get; set; }

    /// <summary>How much of its colour is seen, 0 to 1.</summary>
    public double? FillOpacity { get; set; }

    /// <summary>The colour around its letters.</summary>
    public string? Stroke { get; set; }

    internal ChartLabelItem Item => new()
    {
        Key = DataKey,
        Position = Position ?? Chart.LabelPosition.Center,
        Offset = Offset ?? 5,
        Format = Formatter is { } said ? value => said.Say(value, 0) : null,
        Class = Class,
        Svg = ChartSvg.Of(FillOpacity, strokeWidth: null, fill: Fill, stroke: Stroke, fontSize: FontSize),
    };
}
