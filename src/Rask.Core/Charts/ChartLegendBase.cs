namespace Rask.Core.Components;

/// <summary>What says which colour is which series.</summary>
public abstract partial class ChartLegendBase : ChartPart
{
    /// <summary>What it shows: a component that reads <see cref="ChartLegendProps" />.</summary>
    public Component? Content { get; set; }

    /// <summary>Where it stands. Under the chart when unset.</summary>
    public Chart.VerticalAlign? VerticalAlign { get; set; }
}
