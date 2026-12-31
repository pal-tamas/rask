namespace Rask.Core;

/// <summary>What a label drawn by the page is handed.</summary>
/// <param name="X">Where it stands.</param>
/// <param name="Y">Where it stands.</param>
/// <param name="TextAnchor">Which end of its words stands there: <c>start</c>, <c>middle</c> or <c>end</c>.</param>
/// <param name="Row">The row it is of; null for a chart's own label.</param>
/// <param name="Value">What it says.</param>
/// <param name="Index">Which row that is.</param>
/// <param name="Cx">The middle of a round chart.</param>
/// <param name="Cy">The middle of a round chart.</param>
public sealed record ChartLabelProps(double X, double Y, string TextAnchor, object? Row, object? Value, int Index, double Cx, double Cy)
{
    /// <summary>The row it is of, as what it is: <c>Payload&lt;Visit&gt;().Browser</c>.</summary>
    /// <typeparam name="T">What the chart's rows are.</typeparam>
    public T Payload<T>() => (T)Row!;
}
