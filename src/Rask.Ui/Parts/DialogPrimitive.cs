namespace Rask;

/// <summary>What the pieces of a dialog do, a sheet's among them.</summary>
internal static class DialogPrimitive
{
    /// <summary>A press on the dimmed page asks the dialog to close, as Escape does. Neither the keyboard nor a screen reader meets it.</summary>
    internal static HTMLButtonElement Backdrop(HTMLButtonElement backdrop) => Close(AlertDialogPrimitive.Backdrop(backdrop));

    internal static T Close<T>(T button)
        where T : Element => Kit.Asking(button, ModalScope.Here?.Closes ?? []);
}
