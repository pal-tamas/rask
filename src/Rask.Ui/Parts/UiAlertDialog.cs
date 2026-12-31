namespace Rask;

/// <summary>shadcn's <c>AlertDialog</c>: a question that has to be answered. A press outside doesn't close it.</summary>
public sealed partial class UiAlertDialog : UiModal
{
    private protected override string Dismissed => "escape";

    private protected override string? ModalRole => "alertdialog";

    private protected override bool IsThePage => false;

    private protected override bool IsContent(Component? child) => child is UiAlertDialogContent;

    private protected override Component Content(IEnumerable<Component?> children) => Ui.AlertDialogContent[children];
}
