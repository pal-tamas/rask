namespace Rask;

/// <summary>shadcn's <c>AlertDialogCancel</c>: no. Outlined, and it closes the question.</summary>
public sealed partial class UiAlertDialogCancel : Component
{
    /// <summary>What it adds to its button, for a question the runtime asks.</summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Button.Outline.Drawn("alert-dialog-cancel", UiLook.AlertDialogCancel).Asking(ModalScope.Here?.Closes ?? []).Attributes(Attributes)[Children ?? []];
}
