namespace Rask.Core.Components;

/// <summary>The colour of one row's mark, in the order of the rows: recharts' <c>Cell</c>.</summary>
public sealed partial class ChartCell : ChartPart
{
    /// <summary>Its colour.</summary>
    public string? Fill { get; set; }
}
