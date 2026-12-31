namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>ChartContainer</c>: the box a chart fills, and the config that says what its series are called and which colours they have.</para>
/// </remarks>
public sealed partial class UiChartContainer : UiBlock
{
    private readonly string _own = ElementRef.New().Id;

    /// <summary>What the series are called and drawn in.</summary>
    public Ui.ChartConfig? Config { get; set; }

    /// <summary>What the chart is drawn for before a browser has measured the box. 320 by 200 when unset.</summary>
    public ChartSize? InitialDimension { get; set; }

    private string ChartId => "chart-" + (Id ?? _own);

    private Component Scoped(Component drawn) => Context.Provide(new ChartScope(Config ?? []))[drawn];
}
