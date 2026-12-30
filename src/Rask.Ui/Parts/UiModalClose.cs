namespace Rask;

/// <summary>What closes the dialog it stands in: the button written inside, or an outlined one around its words.</summary>
public abstract partial class UiModalClose : Component
{
    private protected abstract string CloseSlot { get; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        Component?[] children = [.. Children ?? []];
        var button = children is [UiButton own] ? own : (UiButton)Ui.Button.Outline[children];
        // Pressed in a form it is the reader's answer: what was typed is let go, and nothing asks about it.
        return button.Drawn(CloseSlot, null).Asking([.. ModalScope.Here?.Closes ?? [], ("data-rask-discard", null)]);
    }
}
