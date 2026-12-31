namespace Rask.Core.Components;

/// <summary>What a chart tells its tooltip and its legend: recharts' <c>payload</c>.</summary>
internal static class ChartTold
{
    /// <summary>One for each row, or, in a pie, for each slice.</summary>
    internal static IReadOnlyList<ChartTooltipProps> Tooltip(ChartItem chart)
    {
        if (chart.Series.Any(static s => s.Mark == ChartMark.Pie))
        {
            return [.. chart.Series.SelectMany(pie => (pie.Rows ?? chart.Rows).Select((row, i) => Of(pie, row, i))).Select(static (slice, i) => new ChartTooltipProps(i, null, [slice]))];
        }

        var axis = chart.IsOnItsSide || chart.Series.Any(static s => s.Mark == ChartMark.RadialBar) ? chart.Y : chart.X;
        return [.. chart.Rows.Select((row, i) => new ChartTooltipProps(i, axis?.Key is { } key ? key.Read(row) : i, [.. chart.Series.Where(s => s.Key.Read(row) is not null).Select(s => Of(s, row, i))]))];
    }

    /// <summary>One for each series, or, where a row is a mark of its own, for each row; by their names.</summary>
    internal static IReadOnlyList<ChartPayload> Legend(ChartItem chart) =>
        [.. chart.Series.SelectMany(series => series.Mark is ChartMark.Pie or ChartMark.RadialBar && series.FillKey is not null
            ? (series.Rows ?? chart.Rows).Select((row, i) => Of(series, row, i))
            : [new ChartPayload(series.Name ?? series.Key.Name, series.Key.Name, null, series.Colour, null)]).OrderBy(static p => p.Name, StringComparer.Ordinal)];

    private static ChartPayload Of(ChartSeriesItem series, object? row, int index) =>
        new(series.NameKey?.Read(row)?.ToString() ?? series.Name ?? series.Key.Name, series.Key.Name, series.Key.Read(row), series.Mark is ChartMark.Pie or ChartMark.RadialBar ? series.FillOf(row, index) : series.Colour, row)
        {
            RowColor = series.FillKey?.Read(row) as string,
        };
}
