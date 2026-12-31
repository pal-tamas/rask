namespace Rask;

/// <summary>shadcn's <c>Dialog</c>: a window over the page.</summary>
public sealed partial class UiDialog : UiModal
{
    private protected override bool IsContent(Component? child) => child is UiDialogContent or DialogPrimitive.PopupProps;

    private protected override Component Content(IEnumerable<Component?> children) => Ui.DialogContent[children];
}
