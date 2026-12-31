namespace Rask.Core.Components;

/// <summary>What an axis is, whichever way it goes.</summary>
public abstract partial class ChartAxis : ChartKeyed
{
    /// <summary>Whether it names the rows or measures them.</summary>
    public Chart.AxisType? Type { get; set; }

    /// <summary>Whether it is there only for its scale, and not drawn.</summary>
    public bool? Hide { get; set; }

    /// <summary>Whether its line is drawn. It is when unset.</summary>
    public bool? AxisLine { get; set; }

    /// <summary>Whether a short line stands at each name. It does when unset.</summary>
    public bool? TickLine { get; set; }

    /// <summary>How far the names stand from the axis, in pixels.</summary>
    public double? TickMargin { get; set; }

    /// <summary>How many numbers there are, about.</summary>
    public int? TickCount { get; set; }

    /// <summary>The least room between two names, in pixels: where there is less, one is left out.</summary>
    public double? MinTickGap { get; set; }

    /// <summary>What it says of a value.</summary>
    public ChartFormat? TickFormatter { get; set; }

    /// <summary>What is drawn in place of a name; <c>.Tick(false)</c> leaves them all out.</summary>
    public ChartDrawn<ChartTickProps>? Tick { get; set; }

    /// <summary>The colour of its names and lines.</summary>
    public string? Stroke { get; set; }

    internal virtual ChartAxisItem Item(ChartReader inside) => new()
    {
        Key = DataKey,
        IsNumber = Type is { } type ? type == Chart.AxisType.Number : null,
        Hide = Hide == true,
        HasLine = AxisLine != false,
        HasTickLines = TickLine != false,
        HasTicks = Tick?.IsNothing != true,
        Tick = Tick?.Draw,
        TickMargin = TickMargin ?? 2,
        TickCount = TickCount ?? 5,
        Gap = MinTickGap ?? 5,
        Format = TickFormatter is { } said ? value => said.Say(value, 0) : null,
        Stroke = Stroke,
        Labels = inside.Labels,
    };
}

/// <summary>The axis along the bottom: recharts' <c>XAxis</c>.</summary>
public sealed partial class ChartXAxis : ChartAxis
{
    /// <summary>How much room it takes, in pixels. 30 when unset.</summary>
    public double? Height { get; set; }

    internal override ChartAxisItem Item(ChartReader inside) => base.Item(inside) with { Size = Height };
}

/// <summary>The axis at the side: recharts' <c>YAxis</c>.</summary>
public sealed partial class ChartYAxis : ChartAxis
{
    /// <summary>How much room it takes, in pixels. 60 when unset.</summary>
    public double? Width { get; set; }

    internal override ChartAxisItem Item(ChartReader inside) => base.Item(inside) with { Size = Width };
}

/// <summary>The names around a round chart: recharts' <c>PolarAngleAxis</c>.</summary>
public sealed partial class ChartPolarAngleAxis : ChartAxis;

/// <summary>The scale from the middle of a round chart outwards: recharts' <c>PolarRadiusAxis</c>.</summary>
public sealed partial class ChartPolarRadiusAxis : ChartAxis
{
    /// <summary>The angle it stands at, in degrees against the clock from the right.</summary>
    public double? Angle { get; set; }

    /// <summary>Which side of it its numbers stand on.</summary>
    public Chart.Orientation? Orientation { get; set; }

    internal override ChartAxisItem Item(ChartReader inside) => base.Item(inside) with { Angle = Angle ?? 0, Side = Orientation ?? Chart.Orientation.Right };
}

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
