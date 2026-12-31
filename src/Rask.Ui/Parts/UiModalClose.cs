namespace Rask;

/// <summary>What closes the dialog it stands in: the button written inside, or a plain one around its words.</summary>
public abstract partial class UiModalClose : UiBlock
{
    private protected Component Close(Element button, string slot) => Opener(button, slot, null, null, [.. ModalScope.Here?.Closes ?? []]);
}
