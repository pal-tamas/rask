namespace Rask.Core.Components;

/// <summary>The axis at the side: recharts' <c>YAxis</c>.</summary>
public sealed partial class ChartYAxis : ChartAxis
{
    /// <summary>How much room it takes, in pixels. 60 when unset.</summary>
    public double? Width { get; set; }

    internal override ChartAxisItem Item(ChartReader inside) => base.Item(inside) with { Size = Width };
}
