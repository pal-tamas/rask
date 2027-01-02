using System.Text;

namespace Rask.Core;

/// <summary>The outlines of a chart's marks: recharts 3.8's <c>Rectangle</c> and <c>Sector</c>, and the curves of d3-shape (MIT and ISC, see THIRD-PARTY-NOTICES.txt).</summary>
internal static class ChartPaths
{
    internal static (double X, double Y) Polar(double cx, double cy, double radius, double angle) =>
        (cx + (Math.Cos(-Math.PI / 180 * angle) * radius), cy + (Math.Sin(-Math.PI / 180 * angle) * radius));

    // recharts rounds what it writes into an outline to four places, d3 to three.
    private static string N(double value, int places = 4) => ChartNode.Number(Math.Floor((value * Math.Pow(10, places)) + 0.5) / Math.Pow(10, places));

    /// <summary>A rectangle with four corners, from the upper left on around. A negative height or width is one that goes the other way.</summary>
    internal static string Rectangle(double x, double y, double width, double height, IReadOnlyList<double> radius)
    {
        var most = Math.Min(Math.Abs(width) / 2, Math.Abs(height) / 2);
        double[] r = [.. Enumerable.Range(0, 4).Select(i => Math.Min(radius is [var all] ? all : radius.ElementAtOrDefault(i), most))];
        if (r.All(static one => one <= 0))
        {
            return $"M {N(x)},{N(y)} h {N(width)} v {N(height)} h {N(-width)} Z";
        }

        var (across, down) = (width >= 0 ? 1 : -1, height >= 0 ? 1 : -1);
        var turn = across == down ? 1 : 0;
        var path = $"M {N(x)},{N(y + (down * r[0]))}";
        Corner(r[0], x + (across * r[0]), y);
        Line(x + width - (across * r[1]), y);
        Corner(r[1], x + width, y + (down * r[1]));
        Line(x + width, y + height - (down * r[2]));
        Corner(r[2], x + width - (across * r[2]), y + height);
        Line(x + (across * r[3]), y + height);
        Corner(r[3], x, y + height - (down * r[3]));
        return path + " Z";

        void Line(double toX, double toY) => path += $" L {N(toX)},{N(toY)}";

        void Corner(double by, double toX, double toY) => path += by > 0 ? $" A {N(by)},{N(by)},0,0,{turn},{N(toX)},{N(toY)}" : "";
    }

    /// <summary>A slice of a ring, or of a disc where the inner radius is 0, with corners of <paramref name="corner" />.</summary>
    internal static string Sector(double cx, double cy, double inner, double outer, double from, double to, double corner = 0)
    {
        corner = Math.Min(corner, Math.Abs(outer - inner) / 2);
        if (corner > 0 && Math.Abs(from - to) < 360 && Rounded(cx, cy, inner, outer, from, to, corner) is { } rounded)
        {
            return rounded;
        }

        var angle = Math.Sign(to - from) * Math.Min(Math.Abs(to - from), 359.999);
        var end = from + angle;
        var (large, turn) = (Math.Abs(angle) > 180 ? 1 : 0, from > end ? 1 : 0);
        var path = $"M {P(outer, from)} A {N(outer)},{N(outer)},0,{large},{turn},{P(outer, end)}";
        return inner > 0 ? $"{path} L {P(inner, end)} A {N(inner)},{N(inner)},0,{large},{1 - turn},{P(inner, from)} Z" : $"{path} L {N(cx)},{N(cy)} Z";

        string P(double radius, double at) => Polar(cx, cy, radius, at) is var (x, y) ? $"{N(x)},{N(y)}" : "";
    }

    private static string? Rounded(double cx, double cy, double inner, double outer, double from, double to, double corner)
    {
        var sign = Math.Sign(to - from);
        var (start, end) = (Tangent(outer, from, sign, false), Tangent(outer, to, -sign, false));
        var arc = Math.Abs(from - to) - start.Theta - end.Theta;
        if (arc < 0)
        {
            return null;
        }

        var turn = sign < 0 ? 1 : 0;
        var path = $"M {start.Line} A{N(corner)},{N(corner)},0,0,{turn},{start.Circle} A{N(outer)},{N(outer)},0,{(arc > 180 ? 1 : 0)},{turn},{end.Circle} A{N(corner)},{N(corner)},0,0,{turn},{end.Line}";
        if (inner <= 0)
        {
            return $"{path} L{N(cx)},{N(cy)}Z";
        }

        var (first, last) = (Tangent(inner, from, sign, true), Tangent(inner, to, -sign, true));
        var within = Math.Abs(from - to) - first.Theta - last.Theta;
        return $"{path} L{last.Line} A{N(corner)},{N(corner)},0,0,{turn},{last.Circle} A{N(inner)},{N(inner)},0,{(within > 180 ? 1 : 0)},{1 - turn},{first.Circle} A{N(corner)},{N(corner)},0,0,{turn},{first.Line}Z";

        // Where a corner's circle touches the arc, and where the straight side.
        (string Circle, string Line, double Theta) Tangent(double radius, double angle, int way, bool outside)
        {
            var centre = radius + (outside ? corner : -corner);
            var theta = Math.Asin(corner / centre) * 180 / Math.PI;
            var (x, y) = Polar(cx, cy, radius, angle + (way * theta));
            var (lx, ly) = Polar(cx, cy, centre * Math.Cos(theta * Math.PI / 180), angle);
            return ($"{N(x)},{N(y)}", $"{N(lx)},{N(ly)}", theta);
        }
    }

    /// <summary>A curve through <paramref name="points" />, and, given <paramref name="under" />, the area between the two.</summary>
    internal static string Curve(IReadOnlyList<(double X, double Y)> points, Chart.CurveType curve, IReadOnlyList<(double X, double Y)>? under = null)
    {
        if (points.Count == 0)
        {
            return "";
        }

        var path = new StringBuilder("M").Append(Point(points[0]));
        Along(points, 1);
        if (under is not null)
        {
            // d3 goes back along the under side, a step's risers where they were.
            _ = path.Append('L').Append(Point(under[^1]));
            Along([.. under.Reverse()], -1);
            _ = path.Append('Z');
        }

        return path.ToString();

        void Along(IReadOnlyList<(double X, double Y)> on, int way)
        {
            if (on.Count == 2 && curve is not (Chart.CurveType.Step or Chart.CurveType.StepBefore or Chart.CurveType.StepAfter))
            {
                _ = path.Append('L').Append(Point(on[1]));
                return;
            }

            switch (curve)
            {
                case Chart.CurveType.Step or Chart.CurveType.StepBefore or Chart.CurveType.StepAfter:
                    Stairs(path, on, curve == Chart.CurveType.Step ? 0.5 : Convert.ToDouble((curve == Chart.CurveType.StepAfter) == (way > 0)));
                    break;
                case Chart.CurveType.Natural:
                    var (one, two) = (Controls([.. on.Select(static p => p.X)]), Controls([.. on.Select(static p => p.Y)]));
                    for (var i = 1; i < on.Count; i++)
                    {
                        Bend((one.First[i - 1], two.First[i - 1]), (one.Second[i - 1], two.Second[i - 1]), on[i]);
                    }

                    break;
                case Chart.CurveType.Monotone:
                    var slopes = Slopes(on);
                    for (var i = 1; i < on.Count; i++)
                    {
                        var third = (on[i].X - on[i - 1].X) / 3;
                        Bend((on[i - 1].X + third, on[i - 1].Y + (third * slopes[i - 1])), (on[i].X - third, on[i].Y - (third * slopes[i])), on[i]);
                    }

                    break;
                default:
                    foreach (var p in on.Skip(1))
                    {
                        _ = path.Append('L').Append(Point(p));
                    }

                    break;
            }
        }

        void Bend((double X, double Y) first, (double X, double Y) second, (double X, double Y) to) => path.Append('C').Append(Point(first)).Append(',').Append(Point(second)).Append(',').Append(Point(to));
    }

    private static string Point((double X, double Y) p) => $"{N(p.X, 3)},{N(p.Y, 3)}";

    // Up or down at this share of the way to the next.
    private static void Stairs(StringBuilder path, IReadOnlyList<(double X, double Y)> on, double share)
    {
        for (var i = 1; i < on.Count; i++)
        {
            var x = (on[i - 1].X * (1 - share)) + (on[i].X * share);
            _ = path.Append('L').Append(Point((x, on[i - 1].Y))).Append('L').Append(Point((x, on[i].Y)));
        }

        _ = path.Append('L').Append(Point(on[^1]));
    }

    // d3's natural spline: no bend at either end.
    private static (double[] First, double[] Second) Controls(double[] x)
    {
        var n = x.Length - 1;
        double[] a = new double[n], b = new double[n], r = new double[n];
        (a[0], b[0], r[0]) = (0, 2, x[0] + (2 * x[1]));
        for (var i = 1; i < n - 1; i++)
        {
            (a[i], b[i], r[i]) = (1, 4, (4 * x[i]) + (2 * x[i + 1]));
        }

        (a[n - 1], b[n - 1], r[n - 1]) = (2, 7, (8 * x[n - 1]) + x[n]);
        for (var i = 1; i < n; i++)
        {
            var m = a[i] / b[i - 1];
            b[i] -= m;
            r[i] -= m * r[i - 1];
        }

        a[n - 1] = r[n - 1] / b[n - 1];
        for (var i = n - 2; i >= 0; i--)
        {
            a[i] = (r[i] - a[i + 1]) / b[i];
        }

        b[n - 1] = (x[n] + a[n - 1]) / 2;
        for (var i = 0; i < n - 1; i++)
        {
            b[i] = (2 * x[i + 1]) - a[i + 1];
        }

        return (a, b);
    }

    // d3's monotone one: it never passes a point's height between two of them.
    private static double[] Slopes(IReadOnlyList<(double X, double Y)> p)
    {
        var last = p.Count - 1;
        var slopes = new double[p.Count];
        for (var i = 1; i < last; i++)
        {
            var (h0, h1) = (p[i].X - p[i - 1].X, p[i + 1].X - p[i].X);
            var (s0, s1) = (h0 == 0 ? 0 : (p[i].Y - p[i - 1].Y) / h0, h1 == 0 ? 0 : (p[i + 1].Y - p[i].Y) / h1);
            var mean = h0 + h1 == 0 ? 0 : ((s0 * h1) + (s1 * h0)) / (h0 + h1);
            slopes[i] = (Way(s0) + Way(s1)) * Math.Min(Math.Min(Math.Abs(s0), Math.Abs(s1)), 0.5 * Math.Abs(mean));
        }

        slopes[0] = End(p[0], p[1], slopes[1]);
        slopes[last] = End(p[last - 1], p[last], slopes[last - 1]);
        return slopes;

        static int Way(double slope) => slope < 0 ? -1 : 1;

        static double End((double X, double Y) from, (double X, double Y) to, double next) => Math.Abs(to.X - from.X) < 1e-9 ? next : ((3 * (to.Y - from.Y) / (to.X - from.X)) - next) / 2;
    }
}
