namespace Rask.Core.Components;

/// <summary>A part that reads something of each row.</summary>
public abstract partial class ChartKeyed : ChartPart
{
    /// <summary>What it reads of a row: <c>.DataKey((Visit v) =&gt; v.Desktop)</c>.</summary>
    public ChartKey? DataKey { get; set; }
}
