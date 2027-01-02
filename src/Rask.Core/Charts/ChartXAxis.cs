namespace Rask.Core.Components;

/// <summary>The axis along the bottom: recharts' <c>XAxis</c>.</summary>
public sealed partial class ChartXAxis : ChartAxis
{
    /// <summary>How much room it takes, in pixels. 30 when unset.</summary>
    public double? Height { get; set; }

    internal override ChartAxisItem Item(ChartReader inside) => base.Item(inside) with { Size = Height };
}
