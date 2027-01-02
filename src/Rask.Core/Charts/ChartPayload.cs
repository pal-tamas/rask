namespace Rask.Core.Components;

/// <summary>One series, as a tooltip or a legend tells of it.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="DataKey">The member it is read of.</param>
/// <param name="Value">Its value for the row; null in a legend.</param>
/// <param name="Color">Its colour.</param>
/// <param name="Row">The row; null in the legend of a chart whose series are its members.</param>
public sealed record ChartPayload(string Name, string DataKey, object? Value, string? Color, object? Row)
{
    /// <summary>The colour the row says of itself.</summary>
    internal string? RowColor { get; init; }

    /// <summary>The row, as what it is: <c>Payload&lt;Visit&gt;().Browser</c>.</summary>
    /// <typeparam name="T">What the chart's rows are.</typeparam>
    public T Payload<T>() => (T)Row!;
}
