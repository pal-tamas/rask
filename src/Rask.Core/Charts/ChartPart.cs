namespace Rask.Core.Components;

/// <summary>What a chart is told of itself. It draws nothing: the chart it stands in reads it.</summary>
public abstract partial class ChartPart : Component
{
    /// <summary>Classes for what it draws.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => null;
}

/// <summary>A part that reads something of each row.</summary>
public abstract partial class ChartKeyed : ChartPart
{
    /// <summary>What it reads of a row: <c>.DataKey((Visit v) =&gt; v.Desktop)</c>.</summary>
    public ChartKey? DataKey { get; set; }
}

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

/// <summary>The numbers of one kind that a chart draws.</summary>
public abstract partial class ChartSeries : ChartMarked
{
    /// <summary>What it is called, where the member's own name doesn't say it.</summary>
    public string? Name { get; set; }

    /// <summary>The series of one name stand on each other.</summary>
    public string? StackId { get; set; }

    /// <summary>The colour of each row, where a row has its own: <c>.Fill((Visit v) =&gt; v.Fill)</c>.</summary>
    public ChartKey? FillKey { get; set; }

    internal abstract ChartSeriesItem Item(ChartReader inside);

    private protected ChartSeriesItem Item(ChartMark mark, ChartReader inside) => new(mark)
    {
        Key = DataKey ?? ChartKey.Row,
        Name = Name,
        Stack = StackId,
        Fill = Fill,
        FillKey = FillKey,
        Cells = inside.Cells,
        Stroke = Stroke,
        Class = Class,
        Svg = Svg,
        Labels = inside.Labels,
    };
}

/// <summary>The words SVG has for a line and a colour, as attributes.</summary>
internal static class ChartSvg
{
    internal static IReadOnlyList<(string, string)> Of(double? fillOpacity, double? strokeWidth, string? dashes = null, double? dashoffset = null, string? fill = null, string? stroke = null, double? fontSize = null)
    {
        var said = new List<(string, string)>();
        Say("fill", fill);
        Say("fill-opacity", Number(fillOpacity));
        Say("stroke", stroke);
        Say("stroke-width", Number(strokeWidth));
        Say("stroke-dasharray", dashes);
        Say("stroke-dashoffset", Number(dashoffset));
        Say("font-size", Number(fontSize));
        return said;

        void Say(string name, string? value)
        {
            if (value is not null)
            {
                said.Add((name, value));
            }
        }

        static string? Number(double? value) => value is { } number ? ChartNode.Number(number) : null;
    }
}
