namespace Rask;

/// <summary>What the pieces of a question do.</summary>
internal static class AlertDialogPrimitive
{
    /// <summary>A question is not closed by a press beside it.</summary>
    internal static HTMLButtonElement Backdrop(HTMLButtonElement backdrop) => backdrop.Type(Rask.Core.ButtonType.Button).TabIndex(-1).Aria("hidden", "true").Data("open", "");
}
