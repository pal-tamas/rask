namespace Rask.Core.Components;

/// <summary>One line of a tooltip, as what draws it is told.</summary>
/// <param name="Said">The series and its number.</param>
/// <param name="Index">Which line it is.</param>
/// <param name="Row">Which row the tooltip is of.</param>
public sealed record ChartTooltipItem(ChartPayload Said, int Index, int Row)
{
    /// <summary>What the series is called.</summary>
    public string Name => Said.Name;

    /// <summary>Its value.</summary>
    public object? Value => Said.Value;

    /// <summary>The row, as what it is.</summary>
    /// <typeparam name="T">What the chart's rows are.</typeparam>
    public T Payload<T>() => Said.Payload<T>();
}
