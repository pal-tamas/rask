namespace Rask.Core.Components;

/// <summary>What the page draws in place of a mark or a name. The chart asks it once for each.</summary>
/// <typeparam name="TProps">What it is told.</typeparam>
public sealed class ChartDrawn<TProps>
{
    internal ChartDrawn(Func<TProps, object?>? draw, bool isNothing = false) => (Draw, IsNothing) = (draw, isNothing);

    internal Func<TProps, object?>? Draw { get; }

    internal bool IsNothing { get; }
}
