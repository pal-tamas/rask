using Rask.Core.Components;

namespace Rask.Core.Tests.Charts;

/// <summary>A step said once for all parts of a kind reaches each of them. A new part belongs in these lists and in <see cref="ChartSteps" />'s own.</summary>
public sealed class ChartStepsTests
{
    private static readonly int[] Rows = [3, 1, 2];

#pragma warning disable RASK014 // Parts with no page around them: what is asked is the steps alone.
    private static readonly ChartRoot[] Roots = [new ChartBarChart(), new ChartLineChart(), new ChartAreaChart(), new ChartPieChart(), new ChartRadarChart(), new ChartRadialBarChart()];

    private static readonly ChartSeries[] Series = [new ChartBar(), new ChartArea(), new ChartLine(), new ChartRadar(), new ChartRadialBar(), new ChartPie()];

    private static readonly ChartAxis[] Axes = [new ChartXAxis(), new ChartYAxis(), new ChartPolarAngleAxis(), new ChartPolarRadiusAxis()];
#pragma warning restore RASK014

    [Fact]
    public void Every_chart_takes_its_rows_and_the_room_around_it()
    {
        AssertAll<ChartRoot>(Roots);
        Assert.All(Roots, static chart =>
        {
            Assert.Same(chart, chart.Data(Rows).Margin(top: 4, left: 2));
            Assert.Equal(3, chart.Data!.All.Count);
            Assert.Equal(new ChartMargin(4, 0, 0, 2), chart.Margin);
        });
    }

    [Fact]
    public void Every_series_reads_its_number_and_its_colour_of_a_row()
    {
        AssertAll<ChartSeries>(Series);
        Assert.All(Series, static series =>
        {
            Assert.Same(series, series.DataKey((int row) => row * 2).Fill((int row) => row > 2 ? "red" : null));
            Assert.Equal(6, series.DataKey!.Read(3));
            Assert.Equal("red", series.FillKey!.Read(3));
        });
    }

    [Fact]
    public void Every_axis_names_its_rows_its_own_way()
    {
        AssertAll<ChartAxis>(Axes);
        Assert.All(Axes, static axis =>
        {
            Assert.Same(axis, axis.DataKey((int row) => row).TickFormatter((int row) => $"#{row}").Tick(false));
            Assert.NotNull(axis.TickFormatter);
            Assert.NotNull(axis.Tick);
            Assert.Null(axis.Tick(true).Tick);
        });
    }

    // Each kind there is in Rask.Core stands in the list.
    private static void AssertAll<T>(IEnumerable<T> listed) =>
        Assert.Equal(typeof(T).Assembly.GetTypes().Where(static type => !type.IsAbstract && type.IsAssignableTo(typeof(T))).Select(static type => type.Name).Order(StringComparer.Ordinal),
            listed.Select(static part => part!.GetType().Name).Order(StringComparer.Ordinal));
}
