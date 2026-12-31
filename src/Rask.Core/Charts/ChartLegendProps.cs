namespace Rask.Core.Components;

/// <summary>What a legend is told.</summary>
/// <param name="Payload">Each series, or each row of a pie.</param>
/// <param name="VerticalAlign">Where it stands.</param>
public sealed record ChartLegendProps(IReadOnlyList<ChartPayload> Payload, Chart.VerticalAlign VerticalAlign);
