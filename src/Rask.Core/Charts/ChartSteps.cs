using System.Runtime.CompilerServices;

namespace Rask.Core.Charts;

/// <summary>The steps of a chart's parts that are typed by its rows, and the ones that take several numbers.</summary>
public static class ChartSteps
{
    /// <summary>The rows it draws, in order.</summary>
    public static T Data<T, TRow>(this T chart, IEnumerable<TRow> rows)
        where T : ChartRoot
    {
        ArgumentNullException.ThrowIfNull(rows);
        return chart.Data(ChartRows.Of(rows));
    }

    /// <summary>The rows it draws, in order.</summary>
    public static ChartPie Data<TRow>(this ChartPie pie, IEnumerable<TRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return pie.Data(ChartRows.Of(rows));
    }

    /// <summary>What it reads of a row. The member's own name is what the config, the tooltip and <c>--color-desktop</c> call it.</summary>
    public static T DataKey<T, TRow, TValue>(this T part, Func<TRow, TValue> key, [CallerArgumentExpression(nameof(key))] string? said = null)
        where T : ChartKeyed => part.DataKey(ChartKey.Of(key, said));

    /// <summary>What names a row.</summary>
    public static ChartPie NameKey<TRow, TValue>(this ChartPie pie, Func<TRow, TValue> key, [CallerArgumentExpression(nameof(key))] string? said = null) => pie.NameKey(ChartKey.Of(key, said));

    /// <summary>The colour of each row, where a row has its own.</summary>
    public static T Fill<T, TRow>(this T series, Func<TRow, string?> colour)
        where T : ChartSeries => series.FillKey(ChartKey.Of(colour, "fill"));

    /// <summary>What it says of a value: <c>.TickFormatter((string month) =&gt; month[..3])</c>.</summary>
    public static T TickFormatter<T, TValue>(this T axis, Func<TValue, string> format)
        where T : ChartAxis => axis.TickFormatter(Format(format));

    /// <summary>What it says of a value.</summary>
    public static ChartLabelList Formatter<TValue>(this ChartLabelList list, Func<TValue, string> format) => list.Formatter(Format(format));

    /// <summary>Whether its names are there.</summary>
    public static T Tick<T>(this T axis, bool shown)
        where T : ChartAxis => axis.Tick(shown ? null : new ChartDrawn<ChartTickProps>(null, isNothing: true));

    /// <summary>What is drawn in place of a name, told where it stands and what it names.</summary>
    public static T Tick<T>(this T axis, Func<ChartTickProps, Component?> drawn)
        where T : ChartAxis => axis.Tick(new ChartDrawn<ChartTickProps>(drawn));

    /// <summary>How many pixels are free around it. A side that isn't said has none.</summary>
    public static T Margin<T>(this T chart, double top = 0, double right = 0, double bottom = 0, double left = 0)
        where T : ChartRoot => chart.Margin(new ChartMargin(top, right, bottom, left));

    /// <summary>How round its corners are: one number for all four, or top left, top right, bottom right, bottom left.</summary>
    public static ChartBar Radius(this ChartBar bar, params double[] corners) => bar.Radius((IReadOnlyList<double>)corners);

    /// <summary>How far from the middle each line lies.</summary>
    public static ChartPolarGrid PolarRadius(this ChartPolarGrid grid, params double[] radii) => grid.PolarRadius((IReadOnlyList<double>)radii);

    /// <summary>Whether it has points.</summary>
    public static ChartLine Dot(this ChartLine line, bool shown) => line.Dot(Look(shown));

    /// <summary>How its points look. What isn't said is as it was.</summary>
    public static ChartLine Dot(this ChartLine line, double? r = null, string? fill = null, double? fillOpacity = null, string? stroke = null, double? strokeWidth = null) => line.Dot(Look(r, fill, fillOpacity, stroke, strokeWidth));

    /// <summary>What is drawn at each point, told where it stands and which row it is.</summary>
    public static ChartLine Dot(this ChartLine line, Func<ChartDotProps, Component?> drawn) => line.Dot(new ChartDotLook { Draw = drawn });

    /// <summary>How the point under the pointer looks. What isn't said is as it was.</summary>
    public static ChartLine ActiveDot(this ChartLine line, double? r = null, string? fill = null, double? fillOpacity = null, string? stroke = null, double? strokeWidth = null) => line.ActiveDot(Look(r, fill, fillOpacity, stroke, strokeWidth));

    /// <summary>Whether it has points.</summary>
    public static ChartArea Dot(this ChartArea area, bool shown) => area.Dot(Look(shown));

    /// <summary>How its points look. What isn't said is as it was.</summary>
    public static ChartArea Dot(this ChartArea area, double? r = null, string? fill = null, double? fillOpacity = null, string? stroke = null, double? strokeWidth = null) => area.Dot(Look(r, fill, fillOpacity, stroke, strokeWidth));

    /// <summary>Whether it has points.</summary>
    public static ChartRadar Dot(this ChartRadar radar, bool shown) => radar.Dot(Look(shown));

    /// <summary>How its points look. What isn't said is as it was.</summary>
    public static ChartRadar Dot(this ChartRadar radar, double? r = null, string? fill = null, double? fillOpacity = null, string? stroke = null, double? strokeWidth = null) => radar.Dot(Look(r, fill, fillOpacity, stroke, strokeWidth));

    /// <summary>What is drawn in place of a bar, told where it stands.</summary>
    public static ChartBar Shape(this ChartBar bar, Func<ChartShapeProps, Component?> drawn) => bar.Shape(new ChartDrawn<ChartShapeProps>(drawn));

    /// <summary>What is drawn in place of a slice, told where it stands.</summary>
    public static ChartPie Shape(this ChartPie pie, Func<ChartShapeProps, Component?> drawn) => pie.Shape(new ChartDrawn<ChartShapeProps>(drawn));

    /// <summary>Whether each slice's number stands outside it.</summary>
    public static ChartPie Label(this ChartPie pie, bool shown) => pie.Label(shown ? new ChartDrawn<ChartLabelProps>(null) : null);

    /// <summary>What stands outside each slice, told where that is.</summary>
    public static ChartPie Label(this ChartPie pie, Func<ChartLabelProps, Component?> drawn) => pie.Label(new ChartDrawn<ChartLabelProps>(drawn));

    /// <summary>Where a slice begins, in pixels from the middle.</summary>
    public static ChartPie InnerRadius(this ChartPie pie, double pixels) => pie.InnerRadius(ChartNode.Number(pixels));

    /// <summary>Where a slice ends, in pixels from the middle.</summary>
    public static ChartPie OuterRadius(this ChartPie pie, double pixels) => pie.OuterRadius(ChartNode.Number(pixels));

    /// <summary>Where the innermost bar begins, in pixels from the middle.</summary>
    public static ChartRadialBarChart InnerRadius(this ChartRadialBarChart chart, double pixels) => chart.InnerRadius(ChartNode.Number(pixels));

    /// <summary>Where the outermost bar ends, in pixels from the middle.</summary>
    public static ChartRadialBarChart OuterRadius(this ChartRadialBarChart chart, double pixels) => chart.OuterRadius(ChartNode.Number(pixels));

    /// <summary>What is drawn, told where the middle is.</summary>
    public static ChartLabel Content(this ChartLabel label, Func<ChartLabelProps, Component?> drawn) => label.Content(new ChartDrawn<ChartLabelProps>(drawn));

    /// <summary>What it shows for a row, told what each series is there.</summary>
    public static T Content<T>(this T tooltip, Func<ChartTooltipProps, Component?> drawn)
        where T : ChartTooltipBase => tooltip.Content(new ChartTooltipDrawn(drawn));

    private static ChartFormat Format<TValue>(Func<TValue, string> format) => new((value, _) => format((TValue)value!));

    private static ChartDotLook Look(bool shown) => new() { IsShown = shown };

    private static ChartDotLook Look(double? r, string? fill, double? fillOpacity, string? stroke, double? strokeWidth) => new() { R = r, Svg = ChartSvg.Of(fillOpacity, strokeWidth, fill: fill, stroke: stroke) };
}
