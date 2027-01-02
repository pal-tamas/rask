namespace Rask;

/// <summary>Base UI's <c>Dialog</c>, a sheet's too: <c>Backdrop</c>, the dimmed page, and <c>Close</c>, what closes it.</summary>
internal static class DialogPrimitive
{
    /// <summary>A press on the dimmed page asks the dialog to close, as Escape does. Neither the keyboard nor a screen reader meets it.</summary>
    internal static HTMLButtonElement Backdrop(HTMLButtonElement backdrop) => Close(AlertDialogPrimitive.Backdrop(backdrop));

    internal static T Close<T>(T button)
        where T : Element => Kit.Asking(button, ModalScope.Here?.Closes ?? []);
}
