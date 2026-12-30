namespace Rask;

/// <summary>shadcn's <c>SheetContent</c>. Written only to say something of it: its side, its width.</summary>
public sealed partial class UiSheetContent : UiModalContent
{
    /// <summary>The side it comes from; the right when unset.</summary>
    public Ui.SheetContentSide? Side { get; set; }

    /// <summary>False leaves the cross out.</summary>
    public bool? ShowCloseButton { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => Panel(
        "sheet-content", UiLook.SheetContent, "sheet-overlay", UiLook.SheetOverlay,
        ShowCloseButton == false ? null : Cross("sheet-close", UiLook.SheetClose),
        ("side", Side switch { Ui.SheetContentSide.Left => "left", Ui.SheetContentSide.Top => "top", Ui.SheetContentSide.Bottom => "bottom", _ => "right" }));
}
