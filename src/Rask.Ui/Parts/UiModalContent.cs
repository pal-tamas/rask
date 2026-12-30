namespace Rask;

/// <summary>The panel of an overlay with what is behind it.</summary>
public abstract partial class UiModalContent : Component
{
    /// <summary>Classes for the panel.</summary>
    public string? Class { get; set; }

    private protected Component Panel(string slot, string look, string overlay, string overlayLook, Component? cross, params (string, string?)[] marks) =>
        Markup.Fragment[
            Div.Class(look, Class).Data(Pairs.Of([("slot", slot), ("open", ""), .. marks]))[Children ?? [], cross],
            // The dimmed page: a press on it asks the dialog to close, as Escape does. Neither the keyboard nor a screen reader meets it, and
            // it stands last, so that the dialog's first field is what takes the focus.
            Button.Type(Rask.Core.ButtonType.Button).TabIndex(-1).Aria("hidden", "true").Class(overlayLook).Data(("slot", overlay), ("open", ""))
                .Attributes(string.Equals(slot, "alert-dialog-content", StringComparison.Ordinal) ? [] : ModalScope.Here?.Closes ?? [])
        ];

    private protected static Component Cross(string slot, string look) =>
        Ui.Button.Ghost.IconSm.Drawn(slot, look).Asking(ModalScope.Here?.Closes ?? []).Aria("label", RaskStrings.Get(RaskString.ModalClose, "Close"))[Lucide.X];
}
