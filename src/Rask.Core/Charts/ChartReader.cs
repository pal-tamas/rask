namespace Rask.Core.Components;

/// <summary>What stands in a chart, or in one of its parts, sorted by what it is.</summary>
internal sealed class ChartReader
{
    private readonly List<string?> _cells = [];

    internal ChartReader(IEnumerable<Component?>? children) => Read(children);

    internal List<ChartSeries> Series { get; } = [];

    internal List<ChartLabelItem> Labels { get; } = [];

    internal List<object> Drawn { get; } = [];

    internal ChartAxis? X { get; private set; }

    internal ChartAxis? Y { get; private set; }

    internal ChartGridItem? Grid { get; private set; }

    internal ChartTooltipBase? Tooltip { get; private set; }

    internal ChartLegendBase? Legend { get; private set; }

    /// <summary>The colours its cells say, by the order of the rows.</summary>
    internal IReadOnlyList<string?> Cells => _cells;

    private void Read(IEnumerable<Component?>? children)
    {
        foreach (var child in children ?? [])
        {
            switch (child)
            {
                case null: break;
                case ChartSeries series: Series.Add(series); break;
                case ChartXAxis or ChartPolarAngleAxis: X = (ChartAxis)child; break;
                case ChartYAxis or ChartPolarRadiusAxis: Y = (ChartAxis)child; break;
                case ChartCartesianGrid grid: Grid = grid.Item; break;
                case ChartPolarGrid grid: Grid = grid.Item; break;
                case ChartLabelList list: Labels.Add(list.Item); break;
                case ChartLabel label: Labels.Add(label.Item); break;
                case ChartTooltipBase tooltip: Tooltip = tooltip; break;
                case ChartLegendBase legend: Legend = legend; break;
                case ChartCell cell: _cells.Add(cell.Fill); break;
                case Components.Fragment several: Read(several.Children); break;
                default: Drawn.Add(child); break;
            }
        }
    }
}
