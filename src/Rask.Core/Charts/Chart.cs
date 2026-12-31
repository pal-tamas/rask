using Rask.Core;

[assembly: RaskChainGroup(typeof(global::Rask.Chart))]

namespace Rask;

/// <summary>The parts a chart is drawn with, under recharts' names: <c>Chart.BarChart</c>, <c>Chart.Bar</c>, <c>Chart.XAxis</c>.</summary>
/// <example>
///     <code><![CDATA[
/// Chart.BarChart.Data(_visits)[
///     Chart.CartesianGrid.Vertical(false),
///     Chart.XAxis.DataKey((Visit v) => v.Month).TickLine(false).AxisLine(false),
///     Chart.Bar.DataKey((Visit v) => v.Desktop).Fill("var(--chart-1)").Radius(4)
/// ]
///     ]]></code>
/// </example>
public static partial class Chart;
