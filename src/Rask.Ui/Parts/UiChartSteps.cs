using System.Runtime.CompilerServices;

namespace Rask;

/// <summary>The steps of a chart's tooltip and legend that are typed by its rows.</summary>
public static class UiChartSteps
{
    /// <summary>The member whose word the config names a series by: <c>.NameKey((Visit v) =&gt; v.Browser)</c>.</summary>
    public static UiChartTooltipContent NameKey<TRow, TValue>(this UiChartTooltipContent content, Func<TRow, TValue> key, [CallerArgumentExpression(nameof(key))] string? said = null) => content.NameKey(ChartKey.Of(key, said));

    /// <summary>The word of the config each series is named by.</summary>
    public static UiChartTooltipContent NameKey(this UiChartTooltipContent content, string key) => content.NameKey(ChartKey.Word(key));

    /// <summary>The member whose word the config names a series by.</summary>
    public static UiChartLegendContent NameKey<TRow, TValue>(this UiChartLegendContent content, Func<TRow, TValue> key, [CallerArgumentExpression(nameof(key))] string? said = null) => content.NameKey(ChartKey.Of(key, said));

    /// <summary>The word of the config each series is named by.</summary>
    public static UiChartLegendContent NameKey(this UiChartLegendContent content, string key) => content.NameKey(ChartKey.Word(key));

    /// <summary>The member whose word the config has the heading under.</summary>
    public static UiChartTooltipContent LabelKey<TRow, TValue>(this UiChartTooltipContent content, Func<TRow, TValue> key, [CallerArgumentExpression(nameof(key))] string? said = null) => content.LabelKey(ChartKey.Of(key, said));

    /// <summary>The word of the config that is the heading.</summary>
    public static UiChartTooltipContent LabelKey(this UiChartTooltipContent content, string key) => content.LabelKey(ChartKey.Word(key));

    /// <summary>What the heading says, of what the axis calls the row.</summary>
    public static UiChartTooltipContent LabelFormatter<TValue>(this UiChartTooltipContent content, Func<TValue, string> format) =>
        content.LabelFormatter(new ChartFormat((row, _) => ((ChartTooltipProps)row!).Label is TValue value ? format(value) : ""));

    /// <summary>What the heading says, of the row and its numbers.</summary>
    public static UiChartTooltipContent LabelFormatter(this UiChartTooltipContent content, Func<ChartTooltipProps, string> format) =>
        content.LabelFormatter(new ChartFormat((row, _) => format((ChartTooltipProps)row!)));

    /// <summary>What stands in a line: <c>.Formatter(item =&gt; Span[$"{item.Value} kcal"])</c>.</summary>
    public static UiChartTooltipContent Formatter(this UiChartTooltipContent content, Func<ChartTooltipItem, Component?> drawn) => content.Formatter(new ChartDrawn<ChartTooltipItem>(drawn));
}
