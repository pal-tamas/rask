namespace Rask.Core.Components;

/// <summary>A bar for each row: recharts' <c>Bar</c>.</summary>
public sealed partial class ChartBar : ChartSeries
{
    /// <summary>How round its corners are: one number for all four, or top left, top right, bottom right, bottom left.</summary>
    public IReadOnlyList<double>? Radius { get; set; }

    /// <summary>What is drawn in place of a bar, told where it stands.</summary>
    public ChartDrawn<ChartShapeProps>? Shape { get; set; }

    internal override ChartSeriesItem Item(ChartReader inside) => Item(ChartMark.Bar, inside) with { Radius = Radius ?? [], Shape = Shape?.Draw };
}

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

/// <summary>A shape over the rows of a round chart: recharts' <c>Radar</c>.</summary>
public sealed partial class ChartRadar : ChartSeries
{
    /// <summary>Its points. None when unset.</summary>
    public ChartDotLook? Dot { get; set; }

    /// <summary>The point of the row under the pointer.</summary>
    public ChartDotLook? ActiveDot { get; set; }

    internal override ChartSeriesItem Item(ChartReader inside) => ChartDotLook.On(Item(ChartMark.Radar, inside), Dot, ActiveDot, isDotted: false);
}

/// <summary>A bar around the middle for each row: recharts' <c>RadialBar</c>.</summary>
public sealed partial class ChartRadialBar : ChartSeries
{
    /// <summary>Whether the way it could still go is drawn behind it.</summary>
    public bool? Background { get; set; }

    /// <summary>How round its ends are.</summary>
    public double? CornerRadius { get; set; }

    internal override ChartSeriesItem Item(ChartReader inside) => Item(ChartMark.RadialBar, inside) with { Background = Background == true, Corner = CornerRadius ?? 0 };
}

/// <summary>A slice for each row, as large as its share: recharts' <c>Pie</c>.</summary>
public sealed partial class ChartPie : ChartSeries
{
    /// <summary>Its rows, where the chart has none of its own.</summary>
    public ChartRows? Data { get; set; }

    /// <summary>What names a row.</summary>
    public ChartKey? NameKey { get; set; }

    /// <summary>Where a slice begins, from the middle: pixels, or a share of the room, <c>40%</c>.</summary>
    public string? InnerRadius { get; set; }

    /// <summary>Where a slice ends. <c>80%</c> when unset.</summary>
    public string? OuterRadius { get; set; }

    /// <summary>The angle the first slice begins at, in degrees against the clock from the right.</summary>
    public double? StartAngle { get; set; }

    /// <summary>The angle the last slice ends at.</summary>
    public double? EndAngle { get; set; }

    /// <summary>How many degrees are free between two slices.</summary>
    public double? PaddingAngle { get; set; }

    /// <summary>What stands outside each slice: its number, or what the page draws there.</summary>
    public ChartDrawn<ChartLabelProps>? Label { get; set; }

    /// <summary>Whether a line leads from a slice to its label. It does when unset.</summary>
    public bool? LabelLine { get; set; }

    /// <summary>What is drawn in place of a slice, told where it stands.</summary>
    public ChartDrawn<ChartShapeProps>? Shape { get; set; }

    internal override ChartSeriesItem Item(ChartReader inside) => Item(ChartMark.Pie, inside) with
    {
        Fill = Fill ?? "#808080",
        NameKey = NameKey,
        Rows = Data?.All,
        Inner = InnerRadius,
        Outer = OuterRadius,
        From = StartAngle ?? 0,
        To = EndAngle ?? 360,
        Padding = PaddingAngle ?? 0,
        HasLabel = Label is not null,
        Label = Label?.Draw,
        HasLabelLine = LabelLine != false,
        Shape = Shape?.Draw,
    };
}

/// <summary>The colour of one row's mark, in the order of the rows: recharts' <c>Cell</c>.</summary>
public sealed partial class ChartCell : ChartPart
{
    /// <summary>Its colour.</summary>
    public string? Fill { get; set; }
}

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

/// <summary>What the page draws in a chart, or in the middle of a round one: recharts' <c>Label</c>.</summary>
public sealed partial class ChartLabel : ChartPart
{
    /// <summary>What is drawn, told where the middle is.</summary>
    public ChartDrawn<ChartLabelProps>? Content { get; set; }

    internal ChartLabelItem Item => new() { Content = Content?.Draw };
}
