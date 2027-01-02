namespace Rask;

/// <summary>The window of an overlay, with the dimmed page behind it. Written only to say something of it: its side, its size.</summary>
public abstract partial class UiModalContent : UiBlock
{
    // The dimmed page stands last, so that the dialog's first field is what takes the focus.
    private protected static Component Portal(Component? overlay, Component popup) => Markup.Fragment[popup, overlay];

    private protected static HTMLDivElement Popup(HTMLDivElement popup) => popup.Data("open", "");
}
