namespace Rask;

/// <summary>shadcn's <c>DialogContent</c>. Written only to say something of it.</summary>
public sealed partial class UiDialogContent : UiModalContent
{
    /// <summary>False leaves the cross out.</summary>
    public bool? ShowCloseButton { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => Panel(
        "dialog-content", UiLook.DialogContent, "dialog-overlay", UiLook.DialogOverlay, ShowCloseButton == false ? null : Cross("dialog-close", UiLook.DialogClose));
}
