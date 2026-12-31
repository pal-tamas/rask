namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Dialog</c>: a window over the page.</para>
/// </remarks>
public sealed partial class UiDialog : UiModal
{
    private protected override bool IsContent(Component? child) => child is UiDialogContent;

    private protected override Component Content(IEnumerable<Component?> children) => Ui.DialogContent[children];
}
