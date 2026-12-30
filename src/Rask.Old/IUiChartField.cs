namespace Rask.Old;

/// <summary>A chart part that reads one member of a row: what <c>Field(row =&gt; …)</c> can be called on.</summary>
internal interface IUiChartField
{
    /// <summary>What the part reads from a row.</summary>
    UiChartField? Field { get; set; }
}
