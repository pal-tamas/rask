namespace Rask.Core.Components;

/// <summary>A part drawn for each row, with SVG's own words for its colours and its line.</summary>
public abstract partial class ChartMarked : ChartKeyed
{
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

    internal IReadOnlyList<(string, string)> Svg => ChartSvg.Of(FillOpacity, StrokeWidth, StrokeDasharray, StrokeDashoffset);
}
