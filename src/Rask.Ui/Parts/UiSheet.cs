namespace Rask;

/// <summary>shadcn's <c>Sheet</c>: a panel that comes in from the side of the screen.</summary>
public sealed partial class UiSheet : UiModal
{
    private protected override bool IsContent(Component? child) => child is UiSheetContent;

    private protected override Component Content(IEnumerable<Component?> children) => Ui.SheetContent[children];
}
