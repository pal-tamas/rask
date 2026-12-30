namespace Rask.Old;

/// <summary>
///     Flux's <c>flux:modal.close</c>: makes the button inside it close the <see cref="UiDialog" /> it is in.
/// </summary>
/// <remarks>
///     A close, not a dismissal: <see cref="UiDialog.OnClose" /> runs and <see cref="UiDialog.OnCancel" /> does
///     not. The button becomes a <c>command="close"</c> invoker, so the browser closes the dialog and a
///     handler of the button's own still runs.
/// </remarks>
public sealed partial class UiDialogClose : Component
{
    private static readonly UiPartMarker Marker = new("ui-modal-close");

    /// <inheritdoc />
    protected override Component? Render()
    {
        // Once: an enumerable that builds its components as it is read would hand the page unwired ones.
        Component?[] children = [.. Children ?? []];

        if (Context.Get<UiDialogScope>() is { } modal)
        {
            UiDialogInvoker.Wire(children, UiDialogInvoker.Closes(modal.Id));
        }

        return Div.Class("inline").Data(Marker.With(null))[children];
    }
}
