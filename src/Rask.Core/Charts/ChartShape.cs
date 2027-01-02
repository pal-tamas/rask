namespace Rask.Core.Components;

/// <summary>A bar or a slice the page draws itself, as the chart would have: <c>.Shape(bar =&gt; Chart.Rectangle.Props(bar).FillOpacity(0.8))</c>.</summary>
public abstract partial class ChartShape : Component
{
    /// <summary>Where it stands and how it looks, as the chart says it. What is said here wins.</summary>
    public ChartShapeProps? Props { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <summary>Its colour.</summary>
    public string? Fill { get; set; }

    /// <summary>How much of its colour is seen, 0 to 1.</summary>
    public double? FillOpacity { get; set; }

    /// <summary>The colour of its line.</summary>
    public string? Stroke { get; set; }

    /// <summary>How wide its line is.</summary>
    public double? StrokeWidth { get; set; }

    /// <summary>The dashes of its line: <c>4 4</c>.</summary>
    public string? StrokeDasharray { get; set; }

    /// <summary>Where the dashes begin.</summary>
    public double? StrokeDashoffset { get; set; }

    private protected virtual ChartShapeProps Said(ChartShapeProps props) => props;

    /// <inheritdoc />
    protected override Component? Render() => Props is not { } props ? null
        : new ChartElement(ChartDrawing.Usual(Said(props) with { Fill = Fill ?? props.Fill }, [.. props.Svg, .. ChartSvg.Of(FillOpacity, StrokeWidth, StrokeDasharray, StrokeDashoffset)], Stroke ?? props.Stroke, props.Corner).Called(Class));
}
