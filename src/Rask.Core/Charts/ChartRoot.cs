using Rask.Core.Components;

namespace Rask.Core.Charts;

/// <summary>A chart: the rows it draws, and in it the parts that say how.</summary>
/// <remarks>
///     It fills the <c>Chart.ResponsiveContainer</c> it stands in, or the <c>Width</c> and <c>Height</c> it is given. It is drawn in C#, where the page is; what
///     follows the pointer and the arrow keys is the browser's, with no word from the server.
/// </remarks>
public abstract partial class ChartRoot : Component
{
    // One line of small words and the room above it, which is what a legend is until a browser has measured it.
    private const double UsualLegend = 28;

    private readonly string _id = ElementRef.New().Id;

    private ChartSize? _legend;

    /// <summary>The rows it draws, in order.</summary>
    public ChartRows? Data { get; set; }

    /// <summary>How many pixels are free around it: 5 at each side when unset, none at a side that isn't said.</summary>
    public ChartMargin? Margin { get; set; }

    /// <summary>How wide it is, where it stands in no container.</summary>
    public double? Width { get; set; }

    /// <summary>How high it is, where it stands in no container.</summary>
    public double? Height { get; set; }

    /// <summary>Whether the keyboard reaches it, and its arrows go from row to row. They do when unset.</summary>
    public bool? AccessibilityLayer { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    // The box it fills comes by the context.
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private protected virtual ChartItem Shaped(ChartItem chart) => chart;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var box = Width is { } wide && Height is { } high ? new ChartSize(wide, high) : Context.Get<ChartSize>() ?? new ChartSize(320, 200);
        var inside = new ChartReader(Children);
        var margin = Margin ?? new(5, 5, 5, 5);
        var chart = Shaped(new()
        {
            Rows = Data?.All ?? [],
            Top = margin.Top,
            Right = margin.Right,
            Bottom = margin.Bottom,
            Left = margin.Left,
            LegendHeight = inside.Legend is null ? 0 : _legend?.Height ?? UsualLegend,
            IsLegendOnTop = inside.Legend?.VerticalAlign == Chart.VerticalAlign.Top,
            X = inside.X?.Item(new(inside.X.Children)),
            Y = inside.Y?.Item(new(inside.Y.Children)),
            Grid = inside.Grid,
            Series = [.. inside.Series.Select(static series => series.Item(new(series.Children)))],
            Labels = inside.Labels,
            Defs = inside.Drawn,
            HasCursor = inside.Tooltip is { Cursor: not false },
        });
        var drawing = new ChartDrawing(chart, box.Width, box.Height, static words => ChartLetters.Measure(words, medium: false), _id);
        var layers = drawing.Write(inside.Tooltip?.DefaultIndex);
        var reaches = AccessibilityLayer != false;
        var svg = new ChartNode("svg", "recharts-surface").With("role", reaches ? "application" : null).With("tabindex", reaches ? "0" : null).With("width", box.Width).With("height", box.Height)
            .With("viewBox", $"0 0 {ChartNode.Number(box.Width)} {ChartNode.Number(box.Height)}").With("style", "width:100%;height:100%;display:block").Add([.. layers]);
        return Div.Class("recharts-wrapper", Class).Style("position:relative;width:100%;height:100%").Data(("rask-chart", drawing.Hover.Said))[
            new ChartElement(svg),
            inside.Legend is { } legend ? Legend(legend, chart, margin) : null,
            inside.Tooltip is { } tooltip ? Tooltip(tooltip, chart) : null
        ];
    }

    private HTMLDivElement Legend(ChartLegendBase legend, ChartItem chart, ChartMargin margin)
    {
        var where = legend.VerticalAlign ?? Chart.VerticalAlign.Bottom;
        var edge = where == Chart.VerticalAlign.Top ? "top:" + ChartNode.Number(margin.Top) : "bottom:" + ChartNode.Number(margin.Bottom);
        return Div.Class("recharts-legend-wrapper").Style($"position:absolute;left:{ChartNode.Number(margin.Left)}px;right:{ChartNode.Number(margin.Right)}px;{edge}px").Data(("rask-measure", ""))[
            ChartResponsiveContainer.Field(_legend, Measured),
            Context.Provide(new ChartLegendProps(ChartTold.Legend(chart), where))[legend.Content]
        ];
    }

    private static HTMLDivElement Tooltip(ChartTooltipBase tooltip, ChartItem chart) =>
        Div.Class("recharts-tooltip-wrapper").TabIndex(-1).Role("status").Aria("live", "assertive").Style("visibility:hidden;pointer-events:none;position:absolute;top:0;left:0").Data(("rask-chart-tips", ""))[
            Context.Provide(new ChartTooltipRows(ChartTold.Tooltip(chart)))[tooltip.Content]
        ];

    private void Measured(string size) => _legend = ChartResponsiveContainer.Size(size) ?? _legend;
}

/// <summary>A chart over two axes.</summary>
public abstract partial class ChartCartesian : ChartRoot
{
    /// <summary>Which way its rows go. Beside each other when unset.</summary>
    public Chart.Layout? Layout { get; set; }

    /// <summary>How the series of one stack stand on each other.</summary>
    public Chart.StackOffset? StackOffset { get; set; }

    private protected override ChartItem Shaped(ChartItem chart) => chart with { IsOnItsSide = Layout == Chart.Layout.Vertical, Expands = StackOffset == Chart.StackOffset.Expand };
}

/// <summary>Bars beside each other: recharts' <c>BarChart</c>.</summary>
public sealed partial class ChartBarChart : ChartCartesian
{
    private protected override ChartItem Shaped(ChartItem chart) => base.Shaped(chart) with { IsBarChart = true };
}

/// <summary>Lines from row to row: recharts' <c>LineChart</c>.</summary>
public sealed partial class ChartLineChart : ChartCartesian;

/// <summary>Areas from row to row: recharts' <c>AreaChart</c>.</summary>
public sealed partial class ChartAreaChart : ChartCartesian;

/// <summary>Slices of a whole: recharts' <c>PieChart</c>.</summary>
public sealed partial class ChartPieChart : ChartRoot;

/// <summary>Rows around a middle: recharts' <c>RadarChart</c>.</summary>
public sealed partial class ChartRadarChart : ChartRoot;

/// <summary>Bars around a middle: recharts' <c>RadialBarChart</c>.</summary>
public sealed partial class ChartRadialBarChart : ChartRoot
{
    /// <summary>Where the innermost bar begins, from the middle: pixels, or a share of the room, <c>40%</c>.</summary>
    public string? InnerRadius { get; set; }

    /// <summary>Where the outermost bar ends. <c>80%</c> when unset.</summary>
    public string? OuterRadius { get; set; }

    /// <summary>The angle its bars begin at, in degrees against the clock from the right.</summary>
    public double? StartAngle { get; set; }

    /// <summary>The angle the longest one ends at.</summary>
    public double? EndAngle { get; set; }

    private protected override ChartItem Shaped(ChartItem chart) => chart with { Inner = InnerRadius, Outer = OuterRadius, From = StartAngle ?? 0, To = EndAngle ?? 360 };
}
