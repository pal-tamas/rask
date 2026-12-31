namespace Rask.Core.Components;

/// <summary>A slice: recharts' <c>Sector</c>.</summary>
public sealed partial class ChartSector : ChartShape
{
    /// <summary>Where it begins, from the middle.</summary>
    public double? InnerRadius { get; set; }

    /// <summary>Where it ends, from the middle.</summary>
    public double? OuterRadius { get; set; }

    private protected override ChartShapeProps Said(ChartShapeProps props) => props with { InnerRadius = InnerRadius ?? props.InnerRadius, OuterRadius = OuterRadius ?? props.OuterRadius };
}
