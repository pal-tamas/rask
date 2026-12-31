#!/usr/bin/env -S dotnet run
#:property PublishAot=false
#:property AllowUnsafeBlocks=true
#:include ../../src/Rask.Core/Charts/Engine/Chart.Words.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartAxisItem.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartDotProps.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartDrawing.Round.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartDrawing.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartGridItem.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartHover.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartItem.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartKey.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartLabelItem.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartLabelProps.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartLetters.Metrics.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartLetters.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartMark.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartNode.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartPaths.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartSeriesItem.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartShapeProps.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartTickProps.cs
#:include ../../src/Rask.Core/Charts/Engine/ChartTicks.cs
// Holds the chart engine of Rask.Core to recharts, mark by mark: each chart here is one of shadcn's registry, and scripts/shadcn/recharts has what
// recharts itself drew of it in a browser (320 by 200, Inter at 12 px, a legend 28 high), with its version in VERSION.
//   dotnet run scripts/shadcn/charts.cs            every chart; exit 1 when a mark is not where recharts has it, to a fiftieth of a pixel
//   dotnet run scripts/shadcn/charts.cs -- <name>  one, with every mark that differs
// It includes the engine's files as they stand and builds nothing else.
using Rask;
using Rask.Core;
using System.Text.RegularExpressions;
using System.Globalization;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
static ChartKey K(string name) => new(name, row => ((Dictionary<string, object?>)row!).GetValueOrDefault(name));
static object?[] Rows(string file) { // const chartData = [ {…}, … ]
    var s = File.ReadAllText($"scripts/shadcn/snapshot/shadcn/charts/{file}.tsx"); if (!s.Contains("chartData = [")) return [];
    var body = s[s.IndexOf("chartData = [")..]; body = Regex.Match(body, @"^[\s\S]*?\n\]|^.*").Value;
    return [.. Regex.Matches(body, @"\{([^}]*)\}").Select(m => (object?)Regex.Matches(m.Groups[1].Value, @"(\w+):\s*(?:""([^""]*)""|(-?[\d.]+))").ToDictionary(p => p.Groups[1].Value, p => p.Groups[2].Success ? (object?)p.Groups[2].Value : double.Parse(p.Groups[3].Value)))];
}
static string V(string n) => $"var(--color-{n})";
var none = new ChartGridItem { Vertical = false };
Func<object?, string> three = v => ((string)v!)[..3];
var month = new ChartAxisItem { Key = K("month"), HasTickLines = false, TickMargin = 10, HasLine = false, Format = three };
var area = new ChartAxisItem { Key = K("month"), HasTickLines = false, TickMargin = 8, HasLine = false, Format = three };
ChartSeriesItem Bar(string k, params double[] r) => new(ChartMark.Bar) { Key = K(k), Fill = V(k), Radius = r };
ChartSeriesItem Area(string k, Chart.CurveType c, string? stack = null) => new(ChartMark.Area) { Key = K(k), Curve = c, Fill = V(k), Stroke = V(k), Stack = stack, Svg = [("fill-opacity", "0.4")] };
ChartSeriesItem Line(string k, Chart.CurveType c) => new(ChartMark.Line) { Key = K(k), Curve = c, Stroke = V(k), Svg = [("stroke-width", "2")] };
ChartItem A(ChartItem c) => c with { Left = c.Left == 5 ? 12 : c.Left, Right = 12, Top = c.Top == 5 ? 0 : c.Top, Bottom = 0 };
var fillKey = K("fill");
ChartSeriesItem Pie(string k = "visitors") => new(ChartMark.Pie) { Key = K(k), NameKey = K("browser"), FillKey = fillKey, Fill = "#808080" };
ChartSeriesItem Radar(string k) => new(ChartMark.Radar) { Key = K(k), Fill = V(k), Svg = [("fill-opacity", "0.6")] };
var angle = new ChartAxisItem { Key = K("month") };
var web = new ChartGridItem();
var radialBar = new ChartSeriesItem(ChartMark.RadialBar) { Key = K("visitors"), FillKey = fillKey, Background = true };
var all = new Dictionary<string, ChartItem>
{
    ["chart-bar-default"] = new() { IsBarChart = true, Grid = none, X = month, Series = [Bar("desktop", 8)] },
    ["chart-bar-multiple"] = new() { IsBarChart = true, Grid = none, X = month, Series = [Bar("desktop", 4), Bar("mobile", 4)] },
    ["chart-bar-horizontal"] = new() { IsBarChart = true, IsOnItsSide = true, Left = -20, Top = 0, Right = 0, Bottom = 0, X = new() { Hide = true }, Y = month, Series = [Bar("desktop", 5)] },
    ["chart-bar-negative"] = new() { IsBarChart = true, Grid = none, Series = [new(ChartMark.Bar) { Key = K("visitors"), FillKey = new("fill", r => (double)((Dictionary<string, object?>)r!)["visitors"]! > 0 ? "var(--chart-1)" : "var(--chart-2)"), Labels = [new() { Position = Chart.LabelPosition.Top, Key = K("month") }] }] },
    ["chart-bar-label"] = new() { IsBarChart = true, Top = 20, Left = 0, Right = 0, Bottom = 0, Grid = none, X = month, Series = [Bar("desktop", 8) with { Labels = [new() { Position = Chart.LabelPosition.Top, Offset = 12, Class = "fill-foreground", Svg = [("font-size", "12")] }] }] },
    ["chart-bar-stacked"] = new() { IsBarChart = true, Grid = none, X = month, LegendHeight = 0, Series = [Bar("desktop", 0, 0, 4, 4) with { Stack = "a" }, Bar("mobile", 4, 4, 0, 0) with { Stack = "a" }] },
    ["chart-area-default"] = A(new() { Grid = none, X = area, Series = [Area("desktop", Chart.CurveType.Natural)] }),
    ["chart-area-linear"] = A(new() { Grid = none, X = area, Series = [Area("desktop", Chart.CurveType.Linear)] }),
    ["chart-area-step"] = A(new() { Grid = none, X = area, Series = [Area("desktop", Chart.CurveType.Step)] }),
    ["chart-area-stacked"] = A(new() { Grid = none, X = area, Series = [Area("mobile", Chart.CurveType.Natural, "a"), Area("desktop", Chart.CurveType.Natural, "a")] }),
    ["chart-area-stacked-expand"] = A(new() { Expands = true, Top = 12, Grid = none, X = area, Series = [Area("other", Chart.CurveType.Natural, "a") with { Svg = [("fill-opacity", "0.1")] }, Area("mobile", Chart.CurveType.Natural, "a"), Area("desktop", Chart.CurveType.Natural, "a")] }),
    ["chart-area-axes"] = A(new() { Left = -20, Grid = none, X = area, Y = new() { HasLine = false, HasTickLines = false, TickMargin = 8, TickCount = 3 }, Series = [Area("mobile", Chart.CurveType.Natural, "a"), Area("desktop", Chart.CurveType.Natural, "a")] }),
    ["chart-line-multiple"] = A(new() { Grid = none, X = area, Series = [Line("desktop", Chart.CurveType.Monotone), Line("mobile", Chart.CurveType.Monotone)] }),
    ["chart-line-dots"] = A(new() { Grid = none, X = area, Series = [Line("desktop", Chart.CurveType.Natural) with { HasDots = true, DotSvg = [("fill", V("desktop"))], ActiveRadius = 6 }] }),
    ["chart-line-label"] = A(new() { Top = 20, Grid = none, X = area, Series = [Line("desktop", Chart.CurveType.Natural) with { HasDots = true, DotSvg = [("fill", V("desktop"))], Labels = [new() { Position = Chart.LabelPosition.Top, Offset = 12, Class = "fill-foreground", Svg = [("font-size", "12")] }] }] }),
    ["chart-pie-simple"] = new() { Series = [Pie()] }, ["chart-pie-donut"] = new() { Series = [Pie() with { Inner = "60" }] }, ["chart-pie-label"] = new() { Series = [Pie() with { HasLabel = true }] },
    ["chart-pie-label-list"] = new() { Series = [Pie() with { Labels = [new() { Key = K("browser"), Format = v => char.ToUpper(((string)v!)[0]) + ((string)v)[1..], Class = "fill-background", Svg = [("stroke", "none"), ("font-size", "12")] }] }] },
    ["chart-radar-default"] = new() { X = angle, Grid = web, Series = [Radar("desktop")] },
    ["chart-radar-dots"] = new() { X = angle, Grid = web, Series = [Radar("desktop") with { HasDots = true, DotRadius = 4, DotSvg = [("fill-opacity", "1")] }] },
    ["chart-radar-grid-circle"] = new() { X = angle, Grid = web with { IsCircle = true }, Series = [Radar("desktop") with { HasDots = true, DotRadius = 4, DotSvg = [("fill-opacity", "1")] }] },
    ["chart-radar-radius"] = new() { Grid = web, Y = new() { Angle = 60, Stroke = "var(--foreground)", Side = Chart.Orientation.Middle, HasLine = false }, Series = [Radar("desktop"), Radar("mobile") with { Svg = [] }] },
    ["chart-radial-simple"] = new() { Inner = "30", Outer = "110", Series = [radialBar] },
    ["chart-radial-grid"] = new() { Inner = "30", Outer = "100", Grid = web with { IsCircle = true }, Series = [radialBar with { Background = false }] },
    ["chart-radial-label"] = new() { From = -90, To = 380, Inner = "30", Outer = "110", Series = [radialBar with { Labels = [new() { Position = Chart.LabelPosition.InsideStart, Key = K("browser"), Class = "fill-white capitalize mix-blend-luminosity", Svg = [("font-size", "11")] }] }] },
    ["chart-radial-stacked"] = new() { To = 180, Inner = "80", Outer = "110", Series = [new(ChartMark.RadialBar) { Key = K("mobile"), Stack = "a", Corner = 5, Fill = V("mobile") }, new(ChartMark.RadialBar) { Key = K("desktop"), Stack = "a", Corner = 5, Fill = V("desktop") }] },
};
var only = args.FirstOrDefault(); var bad = 0;
foreach (var (name, chart) in all.Where(c => only is null || c.Key == only))
{
    var theirs = File.ReadAllText($"scripts/shadcn/recharts/{name}.svg");
    var drawing = new ChartDrawing(chart with { Rows = Rows(name), LegendHeight = name is "chart-bar-stacked" ? 28 : 0 }, 320, 200, t => ChartLetters.Measure(t, false), "c");
    var ours = string.Concat(drawing.Write().Select(o => Text((ChartNode)o)));
    string[] a = [.. Shapes(theirs)], b = [.. Shapes(ours)];
    var missing = Less(a, b); var more = Less(b, a);
    if (missing.Count + more.Count > 0) { bad++; Console.WriteLine($"== {name}: {a.Length} theirs, {b.Length} ours; not ours {missing.Count}, not theirs {more.Count}"); foreach (var l in missing.Take(only is null ? 2 : 12)) Console.WriteLine("  -" + l[..Math.Min(l.Length, 260)]); foreach (var l in more.Take(only is null ? 2 : 12)) Console.WriteLine("  +" + l[..Math.Min(l.Length, 260)]); }
    else Console.WriteLine($"ok {name} ({a.Length})");
}
Console.WriteLine($"{all.Count - bad} of {all.Count} as recharts {File.ReadAllText("scripts/shadcn/recharts/VERSION").Trim()} draws them");
return bad == 0 ? 0 : 1;
// each mark as tag, colours and its numbers to two places
static List<string> Less(string[] a, string[] b)
{
    var left = b.ToList();
    return [.. a.Where(x => left.FindIndex(y => Same(x, y)) is var at && (at < 0 || !Taken(at)))];
    bool Taken(int at) { left.RemoveAt(at); return true; }
}
static bool Same(string x, string y)
{
    const string Number = @"-?\d+(?:\.\d+)?";
    if (Regex.Replace(x, Number, "#") != Regex.Replace(y, Number, "#")) return false;
    var (a, b) = (Regex.Matches(x, Number), Regex.Matches(y, Number));
    return a.Count == b.Count && a.Zip(b).All(p => Math.Abs(double.Parse(p.First.Value) - double.Parse(p.Second.Value)) < 0.02);
}
static IEnumerable<string> Shapes(string svg)
{
    svg = Regex.Replace(svg, @"<text x=""[\d.]+"" y=""[\d.]+"" text-anchor=""middle"">[\s\S]*?</text>|<(clipPath)[\s\S]*?</\1>|<path[^>]*recharts-polar-angle-axis-line[^>]*>|<line[^>]*recharts-polar-angle-axis-tick-line[^>]*>", "");
    foreach (Match m in Regex.Matches(svg, @"<(path|line|circle|rect|text|tspan)\b([^>]*)>([^<]*)"))
    {
        var at = Regex.Matches(m.Groups[2].Value, @"([\w-]+)=""([^""]*)""").ToDictionary(x => x.Groups[1].Value, x => x.Groups[2].Value);
        if (at.GetValueOrDefault("visibility") == "hidden" || at.GetValueOrDefault("d") == "") continue;
        string[] names = m.Groups[1].Value switch { "line" => ["x1", "y1", "x2", "y2", "stroke"], "circle" => ["cx", "cy", "r", "fill", "stroke", "fill-opacity"], "text" => ["fill", "text-anchor", "transform", "font-size"], "tspan" => ["x", "dy"], _ => ["d", "fill", "stroke", "fill-opacity", "stroke-width"] };
        yield return m.Groups[1].Value + " " + string.Join(" ", names.Where(at.ContainsKey).Select(n => $"{n}={Round(at[n])}")) + (m.Groups[1].Value == "tspan" ? " " + m.Groups[3].Value : "");
    }
    static string Round(string v) => Regex.Replace(Regex.Replace(v, @"-?\d+(\.\d+)?(e-?\d+)?", x => Math.Floor(double.Parse(x.Value) * 100 + 0.5) / 100 is var n && n == 0 ? "0" : n.ToString("0.##")), @"(?<=[A-Za-z,])\s+|\s+(?=[A-Za-z])|^\s+", "");
}
static string Text(ChartNode n) => $"<{n.Tag} class=\"{n.Class}\" {string.Join(" ", n.Attributes.Select(a => $"{a.Name}=\"{a.Value}\""))}>{string.Concat(n.Children.Select(c => c is ChartNode k ? Text(k) : c.ToString()))}</{n.Tag}>";
