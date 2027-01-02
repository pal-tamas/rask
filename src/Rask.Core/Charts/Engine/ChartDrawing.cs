using System.Globalization;

namespace Rask.Core;

/// <summary>A chart drawn for a box of its size, as recharts 3.8 lays one out (MIT, see THIRD-PARTY-NOTICES.txt): its elements layer by layer, and where each row is found under the pointer.</summary>
/// <param name="chart">What the parts say.</param>
/// <param name="width">How wide the box is.</param>
/// <param name="height">How high the box is.</param>
/// <param name="measure">How wide a text is in the chart's letters.</param>
/// <param name="id">What the chart's own ids begin with.</param>
internal sealed partial class ChartDrawing(ChartItem chart, double width, double height, Func<string, double> measure, string id)
{
    // recharts' zIndex: what is drawn over what, whoever comes first on the page.
    private const int Grid = -100, Backgrounds = -50, Defs = 0, Areas = 100, CursorBox = 200, Bars = 300, Lines = 400, Axes = 500, Dots = 600, CursorLine = 1100, ActiveDots = 1200, Labels = 2000;

    private const double LineHeight = 15;

    private readonly SortedDictionary<int, List<object>> _layers = [];

    // Around a middle an axis takes no room at the edges.
    private bool IsRound => chart.Series.Any(static s => s.Mark is ChartMark.Pie or ChartMark.Radar or ChartMark.RadialBar);

    private double Left => chart.Left + (chart.Y is { Hide: false } y && !IsRound ? y.Size ?? 60 : 0);

    private double Top => chart.Top + (chart.IsLegendOnTop ? chart.LegendHeight : 0);

    private double Right => width - chart.Right;

    private double Bottom => height - chart.Bottom - (chart.X is { Hide: false } x && !IsRound ? x.Size ?? 30 : 0) - (chart.IsLegendOnTop ? 0 : chart.LegendHeight);

    /// <summary>Where the marks stand.</summary>
    internal (double X, double Y, double Width, double Height) Plot => (Left, Top, Math.Max(Right - Left, 0), Math.Max(Bottom - Top, 0));

    /// <summary>Where each row's tooltip stands, and what of the drawing goes to it.</summary>
    internal ChartHover Hover { get; } = new();

    /// <summary>The layers, the lowest first. <paramref name="start" /> is the row that is meant until the pointer comes.</summary>
    internal IReadOnlyList<object> Write(int? start = null)
    {
        Hover.Frame(width, height, Plot, start);
        if (chart.Defs.Count > 0)
        {
            _layers[Defs] = [.. chart.Defs];
        }

        if (IsRound)
        {
            Round();
        }
        else
        {
            Straight();
        }

        return [.. _layers.Values.SelectMany(static layer => layer)];
    }

    private void Put(int layer, object? drawn)
    {
        if (drawn is not null)
        {
            if (!_layers.TryGetValue(layer, out var there))
            {
                _layers[layer] = there = [];
            }

            there.Add(drawn);
        }
    }

    private static ChartNode Group(string? look, params ReadOnlySpan<object?> children) => new ChartNode("g", look).Add(children);

    // recharts' <Text>: a line of words whose top, middle or bottom stands at y.
    private static ChartNode Words(string words, double x, double y, string anchor, double rise, string look) =>
        new ChartNode("text", "recharts-text " + look).With("x", x).With("y", y).With("text-anchor", anchor).Add(new ChartNode("tspan").With("x", x).With("dy", ChartNode.Number(rise) + "em").Add(words));

    private const double Above = 0, Middle = 0.355, Below = 0.71;

    private static string Said(Func<object?, string?>? format, object? value) => format is null ? Said(value) : format(value) ?? "";

    private static string Said(object? value) => value switch
    {
        null => "",
        DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable number => number.ToString(null, CultureInfo.CurrentCulture),
        _ => value.ToString() ?? "",
    };

    // ---- Straight charts: bars, lines and areas over two axes ---------------------------------------------------------------------

    private void Straight()
    {
        var plot = Plot;
        var (along, across) = chart.IsOnItsSide ? (chart.Y, chart.X) : (chart.X, chart.Y);
        var isBanded = chart.Series.Any(static s => s.Mark == ChartMark.Bar);
        var (start, length) = chart.IsOnItsSide ? (plot.Y, plot.Height) : (plot.X, plot.Width);
        var count = chart.Rows.Count;
        var band = isBanded && count > 0 ? length / count : 0;
        double[] places = [.. Enumerable.Range(0, count).Select(i => start + (isBanded, count) switch
        {
            (true, _) => (i + 0.5) * band,
            (_, 1) => length / 2,
            _ => length * i / (count - 1),
        })];
        var values = Stacked();
        var numbers = values.SelectMany(static v => v).OfType<(double From, double To)>().SelectMany(static v => new[] { v.From, v.To }).Append(0).ToList();
        var ticks = chart.Expands ? ChartTicks.Nice(0, 1, across?.TickCount ?? 5) : ChartTicks.Nice(numbers.Min(), numbers.Max(), across?.TickCount ?? 5);
        double At(double value) => (value - ticks[0]) / (ticks[^1] - ticks[0]) is var share && chart.IsOnItsSide ? plot.X + (share * plot.Width) : plot.Y + plot.Height - (share * plot.Height);
        double[] marks = [.. ticks.Select(At)];

        Lattice(plot, chart.IsOnItsSide ? marks : places, chart.IsOnItsSide ? places : marks);
        object?[] names = [.. chart.Rows.Select((row, i) => along?.Key is { } key ? key.Read(row) : i)];
        object?[] steps = [.. ticks.Cast<object?>()];
        Axis(chart.X, isY: false, chart.IsOnItsSide ? marks : places, chart.IsOnItsSide ? steps : names);
        Axis(chart.Y, isY: true, chart.IsOnItsSide ? places : marks, chart.IsOnItsSide ? names : steps);

        var boxes = BarPlaces(band);
        for (var i = 0; i < chart.Series.Count; i++)
        {
            if (chart.Series[i].Mark == ChartMark.Bar)
            {
                BarsOf(chart.Series[i], values[i], places, band, boxes[i], At);
            }
            else
            {
                CurveOf(chart.Series[i], i, values[i], places, At);
            }
        }

        Hover.Straight(places, chart.IsOnItsSide);
        if (!chart.HasCursor)
        {
            return;
        }

        var drawn = isBanded && chart.IsBarChart;
        var box = drawn ? new ChartNode("path", "recharts-rectangle recharts-tooltip-cursor").With("stroke", "#ccc") : new ChartNode("path", "recharts-curve recharts-tooltip-cursor").With("stroke", "#ccc").With("fill", "none");
        Put(drawn ? CursorBox : CursorLine, Hover.Moves("cursor", box.With("pointer-events", "none"), "d", places.Select(at => (drawn, chart.IsOnItsSide) switch
        {
            (true, false) => ChartPaths.Rectangle(at - (band / 2), plot.Y, band, plot.Height, []),
            (true, true) => ChartPaths.Rectangle(plot.X, at - (band / 2), plot.Width, band, []),
            (false, false) => ChartPaths.Curve([(at, plot.Y), (at, plot.Y + plot.Height)], Chart.CurveType.Linear),
            _ => ChartPaths.Curve([(plot.X, at), (plot.X + plot.Width, at)], Chart.CurveType.Linear),
        })));
    }

    // Each series as a from and a to for each row: from 0, or from where the one under it in its stack ends.
    private List<(double From, double To)?[]> Stacked()
    {
        var totals = chart.Rows.Select(row => chart.Series.GroupBy(static s => s.Stack, StringComparer.Ordinal).Where(static g => g.Key is not null).ToDictionary(static g => g.Key!, g => g.Sum(s => s.Key.Number(row) ?? 0), StringComparer.Ordinal)).ToList();
        var reached = new Dictionary<(string, int), double>();
        return [.. chart.Series.Select(series => chart.Rows.Select((row, i) =>
        {
            if (series.Key.Number(row) is not { } value)
            {
                return ((double From, double To)?)null;
            }

            if (series.Stack is not { } stack)
            {
                return (0, value);
            }

            var from = reached.GetValueOrDefault((stack, i));
            reached[(stack, i)] = from + (chart.Expands && totals[i][stack] != 0 ? value / totals[i][stack] : value);
            return (from, reached[(stack, i)]);
        }).ToArray())];
    }

    private void Lattice((double X, double Y, double Width, double Height) plot, double[] upright, double[] level)
    {
        if (chart.Grid is not { } grid)
        {
            return;
        }

        ChartNode Line(double x1, double y1, double x2, double y2) => new ChartNode("line", grid.Class).With("stroke", grid.Stroke ?? "#ccc").With("fill", "none").With("x1", x1).With("y1", y1).With("x2", x2).With("y2", y2).With(grid.Svg);
        Put(Grid, Group("recharts-cartesian-grid",
            grid.Horizontal ? Group("recharts-cartesian-grid-horizontal", [.. level.Select(y => Line(plot.X, y, plot.X + plot.Width, y))]) : null,
            grid.Vertical ? Group("recharts-cartesian-grid-vertical", [.. upright.Select(x => Line(x, plot.Y, x, plot.Y + plot.Height))]) : null));
    }

    private void Axis(ChartAxisItem? axis, bool isY, double[] places, object?[] values)
    {
        if (axis is not { Hide: false })
        {
            return;
        }

        var plot = Plot;
        var edge = isY ? plot.X : plot.Y + plot.Height;
        var stroke = axis.Stroke ?? "#666";
        string Name(int i) => Said(axis.Format, values[i]);
        double Length(int i) => isY ? LineHeight : measure(Name(i));
        var room = isY ? height : width;
        var shown = axis.HasTicks ? ChartTicks.Shown(places, Length, 0, room, axis.Gap) : [];
        var name = isY ? "yAxis" : "xAxis";
        ChartNode Line(string look, double x1, double y1, double x2, double y2) => new ChartNode("line", look).With("stroke", stroke).With("fill", "none").With("x1", x1).With("y1", y1).With("x2", x2).With("y2", y2);
        ChartNode Whole() => isY ? Line("recharts-cartesian-axis-line", edge, plot.Y, edge, plot.Y + plot.Height) : Line("recharts-cartesian-axis-line", plot.X, edge, plot.X + plot.Width, edge);
        ChartNode Mark(double at) => isY ? Line("recharts-cartesian-axis-tick-line", edge - 6, at, edge, at) : Line("recharts-cartesian-axis-tick-line", at, edge + 6, at, edge);
        var (anchor, rise) = isY ? ("end", Middle) : ("middle", Below);
        Put(Axes, Group($"recharts-layer recharts-cartesian-axis recharts-{name} {name}",
            axis.HasLine ? Whole() : null,
            axis.HasTickLines && shown.Count > 0 ? Group($"recharts-cartesian-axis-tick-lines recharts-{name}-tick-lines", [.. shown.Select(tick => Mark(places[tick.Index]))]) : null));
        Put(Labels, Group($"recharts-cartesian-axis-tick-labels recharts-{name}-tick-labels", [.. shown.Select(tick =>
        {
            var (x, y) = isY ? (edge - 6 - axis.TickMargin, tick.At) : (tick.At, edge + 6 + axis.TickMargin);
            return Group("recharts-layer recharts-cartesian-axis-tick recharts-cartesian-axis-tick-label", axis.Tick is { } drawn ? drawn(new(x, y, anchor, values[tick.Index], tick.Index))
                : Words(Name(tick.Index), x, y, anchor, rise, "recharts-cartesian-axis-tick-value").With("fill", stroke));
        })]));
    }

    // Beside each other in a row's band, a stack in one place: a tenth of the band free at either side, four pixels between two, whole pixels each.
    private Dictionary<int, (double Offset, double Size)> BarPlaces(double band)
    {
        var bars = chart.Series.Select(static (s, i) => (Series: s, Index: i)).Where(static s => s.Series.Mark == ChartMark.Bar).ToList();
        var groups = bars.Where(static b => b.Series.Stack is not null).GroupBy(static b => b.Series.Stack!, StringComparer.Ordinal).Select(static g => g.Select(static b => b.Index).ToList())
            .Concat(bars.Where(static b => b.Series.Stack is null).Select(static b => new List<int> { b.Index })).ToList();
        return Beside(groups, band);
    }

    private static Dictionary<int, (double Offset, double Size)> Beside(List<List<int>> groups, double band)
    {
        var free = band * 0.1;
        var gap = band - (2 * free) - ((groups.Count - 1) * 4) <= 0 ? 0 : 4;
        var size = groups.Count == 0 ? 0 : (band - (2 * free) - ((groups.Count - 1) * gap)) / groups.Count;
        size = size > 1 ? Math.Truncate(size) : size;
        return groups.SelectMany((g, at) => g.Select(i => (Index: i, Place: (free + ((size + gap) * at), size)))).ToDictionary(static p => p.Index, static p => p.Place);
    }

    private void BarsOf(ChartSeriesItem series, (double From, double To)?[] values, double[] places, double band, (double Offset, double Size) box, Func<double, double> at)
    {
        var bars = new List<object?>();
        var labels = new List<(int, (double X, double Y, double Width, double Height))>();
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] is not var (from, to))
            {
                continue;
            }

            var across = places[i] - (band / 2) + box.Offset;
            var (x, y, wide, high) = chart.IsOnItsSide ? (at(from), across, at(to) - at(from), box.Size) : (across, at(to), box.Size, at(from) - at(to));
            labels.Add((i, (x, y, wide, high)));
            if (series.Shape is null && (wide == 0 || high == 0))
            {
                continue;
            }

            var row = chart.Rows[i];
            bars.Add(Group("recharts-layer recharts-bar-rectangle", Shape(series, new(i, row, series.FillOf(row, i)) { X = x, Y = y, Width = wide, Height = high, Radius = series.Radius })));
        }

        Put(Bars, Group("recharts-layer recharts-bar" + (series.Class is null ? "" : " " + series.Class), Group("recharts-layer recharts-bar-rectangles", [.. bars])));
        foreach (var list in series.Labels)
        {
            Put(Labels, Group("recharts-layer recharts-label-list", [.. labels.Select(l => Label(list, l.Item1, chart.Rows[l.Item1], series, l.Item2))]));
        }
    }

    // A bar or a slice as it is, or as the page draws it: told where it stands, it may say that another way.
    private static object? Shape(ChartSeriesItem series, ChartShapeProps props) =>
        series.Shape is { } drawn ? drawn(props with { Svg = series.Svg, Stroke = series.Stroke, Corner = series.Corner }) : Usual(props, series.Svg, series.Stroke, series.Corner);

    /// <summary>A bar, or a slice where it has a radius.</summary>
    internal static ChartNode Usual(ChartShapeProps props, IReadOnlyList<(string, string)> svg, string? stroke, double corner) =>
        new ChartNode("path", props.OuterRadius > 0 ? "recharts-sector" : "recharts-rectangle").With("fill", props.Fill).With("stroke", stroke).With(svg)
            .With("d", props.OuterRadius > 0 ? ChartPaths.Sector(props.Cx, props.Cy, props.InnerRadius, props.OuterRadius, props.StartAngle, props.EndAngle, corner) : ChartPaths.Rectangle(props.X, props.Y, props.Width, props.Height, props.Radius));

    private void CurveOf(ChartSeriesItem series, int number, (double From, double To)?[] values, double[] places, Func<double, double> at)
    {
        var there = values.Select(static (v, i) => (Value: v, Index: i)).Where(static v => v.Value is not null).Select(static v => (v.Value!.Value.From, v.Value.Value.To, v.Index)).ToList();
        (double X, double Y) Point(double value, int i) => chart.IsOnItsSide ? (at(value), places[i]) : (places[i], at(value));
        List<(double X, double Y)> points = [.. there.Select(v => Point(v.To, v.Index))];
        var isArea = series.Mark == ChartMark.Area;
        var line = new ChartNode("path", isArea ? "recharts-curve recharts-area-curve" : "recharts-curve recharts-line-curve").With("stroke-width", 1).With("stroke", series.Stroke).With("fill", "none").With("fill-opacity", isArea ? "0.6" : null).With(series.Svg).With("d", ChartPaths.Curve(points, series.Curve));
        Put(isArea ? Areas : Lines, Group(isArea ? "recharts-layer recharts-area" : "recharts-layer recharts-line",
            isArea ? new ChartNode("path", "recharts-curve recharts-area-area").With("fill", series.Fill).With("fill-opacity", 0.6).With("stroke-width", 1).With("stroke", "none").With(series.Svg).With("d", ChartPaths.Curve(points, series.Curve, [.. there.Select(v => Point(v.From, v.Index))])) : null,
            isArea && series.Stroke is null or "none" ? null : line));
        if (series.HasDots)
        {
            Put(Dots, Group($"recharts-layer recharts-{(isArea ? "area" : "line")}-dots", [.. there.Select((v, n) => series.Dot is { } drawn
                ? drawn(new(points[n].X, points[n].Y, chart.Rows[v.Index], series.Key.Read(chart.Rows[v.Index]), v.Index))
                : new ChartNode("circle", "recharts-dot recharts-line-dot").With("r", series.DotRadius).With("stroke", series.Stroke).With("fill", "#fff").With(series.Svg).With(series.DotSvg).With("cx", points[n].X).With("cy", points[n].Y))]));
        }

        if (series.ActiveRadius is { } active)
        {
            var dot = new ChartNode("circle", "recharts-dot").With("r", active).With("fill", series.Colour).With("stroke-width", 2).With("stroke", "#fff").With(series.ActiveSvg);
            Put(ActiveDots, Hover.Moves("dot" + number.ToString(CultureInfo.InvariantCulture), dot, "cx", Each(static p => p.X), "cy", Each(static p => p.Y)));
        }

        foreach (var list in series.Labels)
        {
            Put(Labels, Group("recharts-layer recharts-label-list", [.. there.Select((v, n) => Label(list, v.Index, chart.Rows[v.Index], series, (points[n].X, points[n].Y, 0, 0)))]));
        }

        IEnumerable<string?> Each(Func<(double X, double Y), double> of) => values.Select((v, i) => v is null ? null : ChartNode.Number(of(Point(v.Value.To, i))));
    }

    private static object? Label(ChartLabelItem list, int index, object? row, ChartSeriesItem series, (double X, double Y, double Width, double Height) box)
    {
        var (down, right) = (box.Height >= 0 ? 1 : -1, box.Width >= 0 ? 1 : -1);
        var (middleX, middleY) = (box.X + (box.Width / 2), box.Y + (box.Height / 2));
        var (before, after) = right > 0 ? ("start", "end") : ("end", "start");
        var (above, below) = down > 0 ? (Above, Below) : (Below, Above);
        var (x, y, anchor, rise) = list.Position switch
        {
            Chart.LabelPosition.Top => (middleX, box.Y - (down * list.Offset), "middle", above),
            Chart.LabelPosition.Bottom => (middleX, box.Y + box.Height + (down * list.Offset), "middle", below),
            Chart.LabelPosition.Left => (box.X - (right * list.Offset), middleY, after, Middle),
            Chart.LabelPosition.Right => (box.X + box.Width + (right * list.Offset), middleY, before, Middle),
            Chart.LabelPosition.InsideLeft => (box.X + (right * list.Offset), middleY, before, Middle),
            Chart.LabelPosition.InsideRight => (box.X + box.Width - (right * list.Offset), middleY, after, Middle),
            Chart.LabelPosition.InsideTop => (middleX, box.Y + (down * list.Offset), "middle", below),
            Chart.LabelPosition.InsideBottom => (middleX, box.Y + box.Height - (down * list.Offset), "middle", above),
            _ => (middleX, middleY, "middle", Middle),
        };
        return Written(list, index, row, series, x, y, anchor, rise, (index < series.Cells.Count ? series.Cells[index] : null) ?? series.FillKey?.Read(row) as string ?? "#808080", 0, 0);
    }

    private static object? Written(ChartLabelItem list, int index, object? row, ChartSeriesItem series, double x, double y, string anchor, double rise, string? fill, double cx, double cy)
    {
        var value = (list.Key ?? series.Key).Read(row);
        if (list.Content is { } drawn)
        {
            return drawn(new(x, y, anchor, row, value, index, cx, cy));
        }

        return Said(list.Format, value) is { Length: > 0 } words ? Words(words, x, y, anchor, rise, list.Class ?? "").With("fill", fill).With(list.Svg) : null;
    }
}
