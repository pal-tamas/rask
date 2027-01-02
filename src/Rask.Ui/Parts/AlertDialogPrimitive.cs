namespace Rask;

/// <summary>Base UI's <c>AlertDialog.Backdrop</c>: the page behind a question, which a press on it does not close.</summary>
internal static class AlertDialogPrimitive
{
    /// <summary>A question is not closed by a press beside it.</summary>
    internal static HTMLButtonElement Backdrop(HTMLButtonElement backdrop) => backdrop.Type(Rask.Core.ButtonType.Button).TabIndex(-1).Aria("hidden", "true").Data("open", "");
}
