using System.Globalization;
using Rask.Core.Components;

namespace Rask.Core;

/// <summary>The rows a chart draws, whatever they are.</summary>
public sealed class ChartRows
{
    internal ChartRows(IReadOnlyList<object?> all) => All = all;

    internal IReadOnlyList<object?> All { get; }

    internal static ChartRows Of<TRow>(IEnumerable<TRow> rows) => new([.. rows.Select(static row => (object?)row)]);
}

/// <summary>How a chart writes a value.</summary>
public sealed class ChartFormat
{
    internal ChartFormat(Func<object?, int, string> say) => Say = say;

    internal Func<object?, int, string> Say { get; }
}

/// <summary>What the page draws in place of a mark or a name. The chart asks it once for each.</summary>
/// <typeparam name="TProps">What it is told.</typeparam>
public sealed class ChartDrawn<TProps>
{
    internal ChartDrawn(Func<TProps, object?>? draw, bool isNothing = false) => (Draw, IsNothing) = (draw, isNothing);

    internal Func<TProps, object?>? Draw { get; }

    internal bool IsNothing { get; }
}

/// <summary>How the points of a line look, and whether there are any.</summary>
public sealed record ChartDotLook
{
    internal bool IsShown { get; init; } = true;

    internal double? R { get; init; }

    internal IReadOnlyList<(string, string)> Svg { get; init; } = [];

    internal Func<ChartDotProps, object?>? Draw { get; init; }

    internal static ChartSeriesItem On(ChartSeriesItem series, ChartDotLook? dot, ChartDotLook? active, bool isDotted) => series with
    {
        HasDots = dot?.IsShown ?? isDotted,
        DotRadius = dot?.R ?? 3,
        DotSvg = dot?.Svg ?? [],
        Dot = dot?.Draw,
        ActiveRadius = active?.IsShown == false ? null : active?.R ?? 4,
        ActiveSvg = active?.Svg ?? [],
    };
}

/// <summary>How many pixels are free around a chart.</summary>
/// <param name="Top">Over it.</param>
/// <param name="Right">After it.</param>
/// <param name="Bottom">Under it.</param>
/// <param name="Left">Before it. Less than nothing where an axis has more room than its names need.</param>
public sealed record ChartMargin(double Top, double Right, double Bottom, double Left);

/// <summary>How large the box is that a chart fills.</summary>
/// <param name="Width">In pixels.</param>
/// <param name="Height">In pixels.</param>
public sealed record ChartSize(double Width, double Height);

/// <summary>One series, as a tooltip or a legend tells of it.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="DataKey">The member it is read of.</param>
/// <param name="Value">Its value for the row; null in a legend.</param>
/// <param name="Color">Its colour.</param>
/// <param name="Row">The row; null in the legend of a chart whose series are its members.</param>
public sealed record ChartPayload(string Name, string DataKey, object? Value, string? Color, object? Row)
{
    /// <summary>The colour the row says of itself.</summary>
    internal string? RowColor { get; init; }

    /// <summary>The row, as what it is: <c>Payload&lt;Visit&gt;().Browser</c>.</summary>
    /// <typeparam name="T">What the chart's rows are.</typeparam>
    public T Payload<T>() => (T)Row!;
}

/// <summary>What a tooltip is told: the row under the pointer.</summary>
/// <param name="Index">Which row that is.</param>
/// <param name="Label">What the axis calls it; null for a slice.</param>
/// <param name="Payload">Each series, with its value there.</param>
public sealed record ChartTooltipProps(int Index, object? Label, IReadOnlyList<ChartPayload> Payload);

/// <summary>One line of a tooltip, as what draws it is told.</summary>
/// <param name="Said">The series and its number.</param>
/// <param name="Index">Which line it is.</param>
/// <param name="Row">Which row the tooltip is of.</param>
public sealed record ChartTooltipItem(ChartPayload Said, int Index, int Row)
{
    /// <summary>What the series is called.</summary>
    public string Name => Said.Name;

    /// <summary>Its value.</summary>
    public object? Value => Said.Value;

    /// <summary>The row, as what it is.</summary>
    /// <typeparam name="T">What the chart's rows are.</typeparam>
    public T Payload<T>() => Said.Payload<T>();
}

/// <summary>Every row's tooltip. What draws one reads it with <c>Context.Get</c> and draws one for each; the browser shows the one that is meant.</summary>
/// <param name="Rows">One for each row.</param>
public sealed record ChartTooltipRows(IReadOnlyList<ChartTooltipProps> Rows)
{
    /// <summary>What a tooltip draws, once for each row of the chart it stands in.</summary>
    /// <param name="drawn">What it draws for one.</param>
    public static Component Each(Func<ChartTooltipProps, Component?> drawn)
    {
        ArgumentNullException.ThrowIfNull(drawn);
        return new Fragment([.. (Context.Get<ChartTooltipRows>()?.Rows ?? []).Select(row => (Component)Markup.Div.Data(("rask-chart-tip", row.Index.ToString(CultureInfo.InvariantCulture))).Hidden(true)[drawn(row)])]);
    }
}

/// <summary>What a legend is told.</summary>
/// <param name="Payload">Each series, or each row of a pie.</param>
/// <param name="VerticalAlign">Where it stands.</param>
public sealed record ChartLegendProps(IReadOnlyList<ChartPayload> Payload, Chart.VerticalAlign VerticalAlign);
