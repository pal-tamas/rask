namespace Rask;

/// <summary>shadcn's <c>AlertDialogContent</c>. Written only to say something of it.</summary>
public sealed partial class UiAlertDialogContent : UiModalContent
{
    /// <summary>How large it is.</summary>
    public Ui.AlertDialogContentSize? Size { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => Panel(
        "alert-dialog-content", UiLook.AlertDialogContent, "alert-dialog-overlay", UiLook.AlertDialogOverlay, null,
        ("size", Size == Ui.AlertDialogContentSize.Sm ? "sm" : "default"));
}
