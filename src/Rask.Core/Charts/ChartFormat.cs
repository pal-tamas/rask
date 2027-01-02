namespace Rask.Core.Components;

/// <summary>How a chart writes a value.</summary>
public sealed class ChartFormat
{
    internal ChartFormat(Func<object?, int, string> say) => Say = say;

    internal Func<object?, int, string> Say { get; }
}
