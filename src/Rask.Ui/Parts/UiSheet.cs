namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Sheet</c>: a panel that comes in from the side of the screen.</para>
/// </remarks>
public sealed partial class UiSheet : UiModal
{
    private protected override bool IsContent(Component? child) => child is UiSheetContent;

    private protected override Component Content(IEnumerable<Component?> children) => Ui.SheetContent[children];
}
