using System.Globalization;

namespace Rask.Core;

// Round charts: slices, radars and radial bars.
internal sealed partial class ChartDrawing
{
    // Which end of a word stands at a point right of the middle, left of it, or above.
    private static string Beside(int side) => side switch { > 0 => "start", < 0 => "end", _ => "middle" };

    private static double Outside(double sin) => sin > 0 ? Below : Above;

    // `80%` of the most, or pixels.
    private static double Share(string? said, double most, double otherwise) =>
        said switch
        {
            null => otherwise,
            [.. var share, '%'] => double.Parse(share, CultureInfo.InvariantCulture) / 100 * most,
            _ => double.Parse(said, CultureInfo.InvariantCulture),
        };

    private void Round()
    {
        var plot = Plot;
        var (cx, cy) = (plot.X + (plot.Width / 2), plot.Y + (plot.Height / 2));
        var most = Math.Min(plot.Width, plot.Height) / 2;
        if (chart.Series.All(static s => s.Mark == ChartMark.Pie))
        {
            var first = 0;
            foreach (var pie in chart.Series)
            {
                Slices(pie, first, cx, cy, most);
                first += (pie.Rows ?? chart.Rows).Count;
            }
        }
        else
        {
            // A chart with axes stands in the middle of its box, whatever its legend takes.
            (cx, cy) = (width / 2, height / 2);
            var (inner, outer) = (Share(chart.Inner, most, 0), Share(chart.Outer, most, most * 0.8));
            if (chart.Series[0].Mark == ChartMark.Radar)
            {
                Radars(cx, cy, inner, outer);
            }
            else
            {
                RadialBars(cx, cy, inner, outer);
            }
        }

        foreach (var label in chart.Labels)
        {
            Put(Areas, label.Content?.Invoke(new(cx, cy, "middle", null, null, 0, cx, cy)));
        }
    }

    private void Slices(ChartSeriesItem pie, int first, double cx, double cy, double most)
    {
        var rows = pie.Rows ?? chart.Rows;
        double[] values = [.. rows.Select(row => pie.Key.Number(row) ?? 0)];
        var sum = values.Sum();
        if (sum <= 0)
        {
            return;
        }

        var (inner, outer) = (Share(pie.Inner, most, 0), Share(pie.Outer, most, most * 0.8));
        var sweep = Math.Sign(pie.To - pie.From) * Math.Min(Math.Abs(pie.To - pie.From), 360);
        var there = values.Count(static v => v != 0);
        var padding = rows.Count <= 1 ? 0 : pie.Padding;
        var whole = Math.Abs(sweep) - ((Math.Abs(sweep) >= 360 ? there : there - 1) * padding);
        var at = pie.From;
        var slices = new List<ChartShapeProps>();
        for (var i = 0; i < rows.Count; i++)
        {
            at += i > 0 && values[i] != 0 ? Math.Sign(sweep) * padding : 0;
            var end = at + (Math.Sign(sweep) * values[i] / sum * whole);
            slices.Add(new(i, rows[i], pie.FillOf(rows[i], i)) { Cx = cx, Cy = cy, InnerRadius = inner, OuterRadius = outer, StartAngle = at, EndAngle = end });
            at = end;
        }

        Put(Areas, Group("recharts-layer recharts-pie" + (pie.Class is null ? "" : " " + pie.Class), [.. slices.Select(s => Math.Abs(s.EndAngle - s.StartAngle) < 1e-9 && slices.Count > 1 ? null
            : Group("recharts-layer recharts-pie-sector", Shape(pie with { Stroke = pie.Stroke ?? "#fff" }, s)).With("data-rask-chart-row", first + s.Index)),
            .. pie.Labels.Where(static l => l.Content is not null && l.Key is null).Select(l => l.Content!(new(cx, cy, "middle", null, null, 0, cx, cy)))]));
        if (pie.HasLabel)
        {
            Put(Labels, Group("recharts-layer recharts-pie-labels", [.. slices.Select(s =>
            {
                var middle = (s.StartAngle + s.EndAngle) / 2;
                var (from, to) = (ChartPaths.Polar(cx, cy, outer, middle), ChartPaths.Polar(cx, cy, outer + 20, middle));
                var anchor = Beside(to.X.CompareTo(cx));
                return Group("recharts-layer", pie.HasLabelLine ? new ChartNode("path", "recharts-curve recharts-pie-label-line").With("fill", "none").With("stroke", s.Fill).With("d", ChartPaths.Curve([from, to], Chart.CurveType.Linear)) : null,
                    pie.Label is { } drawn ? drawn(new(to.X, to.Y, anchor, s.Row, values[s.Index], s.Index, cx, cy))
                        : Words(Said(values[s.Index]), to.X, to.Y, anchor, Above, "recharts-pie-label-text").With("fill", s.Fill).With("stroke", "none").With("alignment-baseline", "middle"));
            })]));
        }

        foreach (var list in pie.Labels.Where(static l => l.Key is not null || l.Content is null))
        {
            Put(Labels, Group("recharts-layer recharts-label-list", [.. slices.Select(s =>
            {
                var (x, y) = ChartPaths.Polar(cx, cy, (inner + outer) / 2, (s.StartAngle + s.EndAngle) / 2);
                return Written(list, s.Index, s.Row, pie, x, y, "middle", Middle, s.Fill, cx, cy);
            })]));
        }

        Hover.Tips(slices.Select(s => ChartPaths.Polar(cx, cy, (inner + outer) / 2, (s.StartAngle + s.EndAngle) / 2)));
    }

    private void Radars(double cx, double cy, double inner, double outer)
    {
        var count = chart.Rows.Count;
        double[] angles = [.. Enumerable.Range(0, count).Select(i => 90 - (360d * i / count))];
        var values = chart.Series.SelectMany(s => chart.Rows.Select(s.Key.Number)).OfType<double>().Append(0).ToList();
        var ticks = ChartTicks.Nice(values.Min(), values.Max(), chart.Y?.TickCount ?? 5);
        double Out(double value) => inner + ((value - ticks[0]) / (ticks[^1] - ticks[0]) * (outer - inner));
        double[] radii = [.. ticks.Select(Out)];
        Web(cx, cy, inner, outer, angles, radii);

        for (var n = 0; n < chart.Series.Count; n++)
        {
            var radar = chart.Series[n];
            (double X, double Y)[] points = [.. chart.Rows.Select((row, i) => ChartPaths.Polar(cx, cy, Out(radar.Key.Number(row) ?? 0), angles[i]))];
            Put(Areas, Group("recharts-layer recharts-radar", Group("recharts-layer recharts-radar-polygon",
                new ChartNode("path", "recharts-polygon").With("fill", radar.Fill).With("stroke", radar.Stroke).With(radar.Svg).With("d", ChartPaths.Curve([.. points, points[0]], Chart.CurveType.Linear) + "Z"),
                radar.HasDots ? Group("recharts-layer recharts-radar-dots", [.. points.Select(p => new ChartNode("circle", "recharts-dot recharts-radar-dot").With("r", radar.DotRadius).With("fill", radar.Fill).With(radar.Svg).With(radar.DotSvg).With("cx", p.X).With("cy", p.Y))]) : null)));
            if (radar.ActiveRadius is { } active)
            {
                var dot = new ChartNode("circle", "recharts-dot").With("r", active).With("fill", radar.Colour).With("stroke-width", 2).With("stroke", "#fff").With(radar.ActiveSvg);
                Put(ActiveDots, Hover.Moves("dot" + n.ToString(CultureInfo.InvariantCulture), dot, "cx", points.Select(static p => ChartNode.Number(p.X)), "cy", points.Select(static p => ChartNode.Number(p.Y))));
            }
        }

        if (chart.X is { Hide: false } axis)
        {
            Put(Axes, Group("recharts-layer recharts-polar-angle-axis angleAxis",
                axis.HasTicks ? Group("recharts-layer recharts-polar-angle-axis-ticks", [.. angles.Select((angle, i) =>
                {
                    var (x, y) = ChartPaths.Polar(cx, cy, outer + 8, angle);
                    var (cos, sin) = (Math.Cos(-angle * Math.PI / 180), Math.Sin(-angle * Math.PI / 180));
                    var anchor = Beside(Math.Abs(cos) > 1e-5 ? Math.Sign(cos) : 0);
                    var rise = Math.Abs(cos) > Math.Sqrt(0.5) ? Middle : Outside(sin);
                    var value = axis.Key is { } key ? key.Read(chart.Rows[i]) : i;
                    return Group("recharts-layer recharts-polar-angle-axis-tick", axis.Tick is { } drawn ? drawn(new(x, y, anchor, value, i))
                        : Words(Said(axis.Format, value), x, y, anchor, rise, "recharts-polar-angle-axis-tick-value").With("fill", axis.Stroke ?? "#808080"));
                })]) : null));
        }

        RadiusAxis(cx, cy, inner, outer, radii, [.. ticks.Cast<object?>()]);
        Hover.Round(angles, isRadial: false, cx, cy, inner, outer, angles.Select(angle => ChartPaths.Polar(cx, cy, outer, angle)));
        if (!chart.HasCursor)
        {
            return;
        }

        Put(CursorLine, Hover.Moves("cursor", new ChartNode("path", "recharts-curve recharts-tooltip-cursor").With("stroke", "#ccc").With("fill", "none").With("pointer-events", "none"), "d",
            angles.Select(angle => ChartPaths.Curve([ChartPaths.Polar(cx, cy, inner, angle), ChartPaths.Polar(cx, cy, outer, angle)], Chart.CurveType.Linear))));
    }

    private void Web(double cx, double cy, double inner, double outer, double[] angles, double[] radii)
    {
        if (chart.Grid is not { } grid || outer <= 0)
        {
            return;
        }

        ChartNode Look(ChartNode node) => node.Called(grid.Class).With("stroke", grid.Stroke ?? "#ccc").With(grid.Svg);
        Put(Grid, Group("recharts-polar-grid",
            Group("recharts-polar-grid-concentric", [.. (grid.Radii ?? radii).Select(radius => Look(grid.IsCircle
                ? new ChartNode("circle", "recharts-polar-grid-concentric-circle").With("fill", "none").With("cx", cx).With("cy", cy).With("r", radius)
                : new ChartNode("path", "recharts-polar-grid-concentric-polygon").With("fill", "none").With("d", ChartPaths.Curve([.. angles.Select(angle => ChartPaths.Polar(cx, cy, radius, angle))], Chart.CurveType.Linear) + "Z")))]),
            grid.RadialLines ? Group("recharts-polar-grid-angle", [.. angles.Select(angle =>
            {
                var (from, to) = (ChartPaths.Polar(cx, cy, inner, angle), ChartPaths.Polar(cx, cy, outer, angle));
                return Look(new ChartNode("line").With("x1", from.X).With("y1", from.Y).With("x2", to.X).With("y2", to.Y));
            })]) : null));
    }

    private void RadiusAxis(double cx, double cy, double inner, double outer, double[] radii, object?[] values)
    {
        if (chart.Y is not { Hide: false } axis)
        {
            return;
        }

        var (from, to) = (ChartPaths.Polar(cx, cy, inner, axis.Angle), ChartPaths.Polar(cx, cy, outer, axis.Angle));
        Put(Axes, Group("recharts-layer recharts-polar-radius-axis radiusAxis",
            axis.HasLine ? new ChartNode("line", "recharts-polar-radius-axis-line").With("stroke", "#ccc").With("fill", "none").With("x1", from.X).With("y1", from.Y).With("x2", to.X).With("y2", to.Y) : null,
            axis.HasTicks ? Group("recharts-layer recharts-polar-radius-axis-ticks", [.. radii.Select((radius, i) =>
            {
                var (x, y) = ChartPaths.Polar(cx, cy, radius, axis.Angle);
                return Group("recharts-layer recharts-polar-radius-axis-tick", Words(axis.Format is { } format ? format(values[i]) : Said(values[i]), x, y, axis.Side switch { Chart.Orientation.Right => "start", Chart.Orientation.Left => "end", _ => "middle" }, Above, "recharts-polar-radius-axis-tick-value")
                    .With("fill", axis.Stroke ?? "#808080").With("transform", $"rotate({ChartNode.Number(90 - axis.Angle)}, {ChartNode.Number(x)}, {ChartNode.Number(y)})"));
            })]) : null,
            axis.Labels.Count == 0 ? null : axis.Labels[0].Content?.Invoke(new(cx, cy, "middle", null, null, 0, cx, cy))));
    }

    private void RadialBars(double cx, double cy, double inner, double outer)
    {
        var count = Math.Max(chart.Rows.Count, 1);
        var band = (outer - inner) / count;
        var values = Stacked();
        // recharts turns whole at the largest value of one series, stacked or not, and cuts a stack that goes past it.
        var most = chart.Series.SelectMany(s => chart.Rows.Select(s.Key.Number)).OfType<double>().Append(0).Max();
        double Turn(double value) => most == 0 ? chart.From : chart.From + (Math.Min(value, most) / most * (chart.To - chart.From));
        double[] rings = [.. Enumerable.Range(0, count).Select(i => inner + ((i + 0.5) * band))];
        Web(cx, cy, inner, outer, [.. Round10(most).Select(Turn)], rings);
        var bars = chart.Series.Select(static (s, i) => (s, i)).ToList();
        var boxes = Beside([.. bars.Where(static b => b.s.Stack is not null).GroupBy(static b => b.s.Stack!, StringComparer.Ordinal).Select(static g => g.Select(static b => b.i).ToList()), .. bars.Where(static b => b.s.Stack is null).Select(static b => new List<int> { b.i })], band);
        foreach (var (series, n) in bars)
        {
            var slices = values[n].Select((v, i) => (Value: v, Index: i)).Where(static v => v.Value is not null).Select(v =>
            {
                var from = inner + (v.Index * band) + boxes[n].Offset;
                return new ChartShapeProps(v.Index, chart.Rows[v.Index], series.FillOf(chart.Rows[v.Index], v.Index)) { Cx = cx, Cy = cy, InnerRadius = from, OuterRadius = from + boxes[n].Size, StartAngle = Turn(v.Value!.Value.From), EndAngle = Turn(v.Value.Value.To) };
            }).ToList();
            if (series.Background)
            {
                Put(Backgrounds, Group("recharts-layer recharts-radial-bar-background", [.. slices.Select(s => Usual(s with { StartAngle = chart.From, EndAngle = chart.To, Fill = "#eee" }, [], null, series.Corner).Called("recharts-radial-bar-background-sector"))]));
            }

            Put(Bars, Group("recharts-layer recharts-area" + (series.Class is null ? "" : " " + series.Class), Group("recharts-layer recharts-radial-bar-sectors",
                [.. slices.Select(s => (Shape(series, s) is var drawn && drawn is ChartNode node ? node.Called("recharts-radial-bar-sector").With("data-rask-chart-row", s.Index) : drawn))])));
            foreach (var list in series.Labels)
            {
                Put(Labels, Group("recharts-layer recharts-label-list", [.. slices.Select(s => Along(list, s, series, n))]));
            }
        }

        RadiusAxis(cx, cy, inner, outer, rings, [.. chart.Rows.Select((row, i) => chart.Y?.Key is { } key ? key.Read(row) : i)]);
        Hover.Round(rings, isRadial: true, cx, cy, inner, outer, rings.Select(ring => ChartPaths.Polar(cx, cy, ring, (chart.From + chart.To) / 2)));
    }

    // Words along a bar's own arc.
    private ChartNode Along(ChartLabelItem list, ChartShapeProps slice, ChartSeriesItem series, int number)
    {
        var sign = slice.EndAngle >= slice.StartAngle ? 1 : -1;
        var radius = (slice.InnerRadius + slice.OuterRadius) / 2;
        var (angle, isBack) = list.Position switch
        {
            Chart.LabelPosition.InsideEnd => (slice.EndAngle - (sign * list.Offset), true),
            Chart.LabelPosition.End => (slice.EndAngle + (sign * list.Offset), false),
            _ => (slice.StartAngle + (sign * list.Offset), false),
        };
        var turns = sign <= 0 ? isBack : !isBack;
        var (from, to) = (ChartPaths.Polar(slice.Cx, slice.Cy, radius, angle), ChartPaths.Polar(slice.Cx, slice.Cy, radius, angle + ((turns ? 1 : -1) * 359)));
        var path = $"{id}-arc-{number.ToString(CultureInfo.InvariantCulture)}-{slice.Index.ToString(CultureInfo.InvariantCulture)}";
        static string N(double value) => ChartNode.Number(value);
        var value = (list.Key ?? series.Key).Read(slice.Row);
        return new ChartNode("text", "recharts-radial-bar-label" + (list.Class is null ? "" : " " + list.Class)).With("dominant-baseline", "central").With("fill", slice.Fill).With(list.Svg)
            .Add(new ChartNode("defs").Add(new ChartNode("path").With("id", path).With("d", $"M{N(from.X)},{N(from.Y)} A{N(radius)},{N(radius)},0,1,{(turns ? 0 : 1)}, {N(to.X)},{N(to.Y)}")),
                new ChartNode("textPath").With("href", "#" + path).Add(list.Format is { } format ? format(value) : Said(value)));
    }

    // d3's ten or so round numbers from 0.
    private static IEnumerable<double> Round10(double most)
    {
        if (most <= 0)
        {
            return [0];
        }

        var power = Math.Pow(10, Math.Floor(Math.Log10(most / 10)));
        var error = most / 10 / power;
        var step = power * error switch
        {
            >= 7.0710678118654755 => 10, // the roots of 50, 10 and 2
            >= 3.1622776601683795 => 5,
            >= 1.4142135623730951 => 2,
            _ => 1,
        };
        return Enumerable.Range(0, (int)Math.Floor(most / step) + 1).Select(i => i * step);
    }
}
