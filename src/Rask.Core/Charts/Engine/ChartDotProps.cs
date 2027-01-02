namespace Rask.Core;

/// <summary>What a dot drawn by the page is handed.</summary>
/// <param name="Cx">Its middle.</param>
/// <param name="Cy">Its middle.</param>
/// <param name="Row">The row it is of.</param>
/// <param name="Value">What it stands for.</param>
/// <param name="Index">Which row that is.</param>
public sealed record ChartDotProps(double Cx, double Cy, object? Row, object? Value, int Index)
{
    /// <summary>The row it is of, as what it is: <c>Payload&lt;Visit&gt;().Browser</c>.</summary>
    /// <typeparam name="T">What the chart's rows are.</typeparam>
    public T Payload<T>() => (T)Row!;
}
