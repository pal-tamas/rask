namespace Rask;

public static partial class Ui
{
    /// <summary>Which messages are seen, as <c>OnVisibilityChange</c> hears it.</summary>
    /// <param name="CurrentAnchorId">The <c>MessageId</c> of the anchor being read: the last one that has reached the top of the box.</param>
    /// <param name="VisibleMessageIds">Every message in sight, from the top down.</param>
    public sealed record MessageScrollerVisibility(string? CurrentAnchorId, IReadOnlyList<string> VisibleMessageIds);
}
