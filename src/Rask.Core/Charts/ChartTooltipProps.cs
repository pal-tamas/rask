namespace Rask.Core.Components;

/// <summary>What a tooltip is told: the row under the pointer.</summary>
/// <param name="Index">Which row that is.</param>
/// <param name="Label">What the axis calls it; null for a slice.</param>
/// <param name="Payload">Each series, with its value there.</param>
public sealed record ChartTooltipProps(int Index, object? Label, IReadOnlyList<ChartPayload> Payload);
