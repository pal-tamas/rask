namespace Rask.Core.Components;

/// <summary>What a chart is told of itself. It draws nothing: the chart it stands in reads it.</summary>
public abstract partial class ChartPart : Component
{
    /// <summary>Classes for what it draws.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => null;
}
