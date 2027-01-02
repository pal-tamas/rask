using Rask.Core.Messaging;

namespace Rask;

/// <summary>
///     One toast of the toaster, a component of its own and keyed by the toast: a press on the page reaches its own toast or, when that has gone
///     meanwhile, nothing, and a close pressed on what has left says nothing.
/// </summary>
internal sealed partial class ToastCard : Component
{
    /// <summary>What <c>Toast.Show</c> said.</summary>
    public required ToastMessage Said { get; set; }

    /// <summary>Its place in the stack, the newest first.</summary>
    public required int Index { get; set; }

    /// <summary>The toaster's close, which lives as long as the page does.</summary>
    public required Callback<int> Dismiss { get; set; }

    /// <summary>How long it is shown when it does not say so itself.</summary>
    public required TimeSpan Shows { get; set; }

    // One delegate for the card's life, over the toaster's close as it is now.
    private Action<int>? _closing;

    private Action<int> Closing => _closing ??= id => _ = Dismiss.Invoke(id).AsTask();

    protected override Component? Render() => new ToastDrawing(Said, Index, Closing, Shows).Drawn();
}
