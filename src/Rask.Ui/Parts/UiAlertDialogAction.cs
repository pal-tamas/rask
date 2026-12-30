namespace Rask;

/// <summary>shadcn's <c>AlertDialogAction</c>: yes. It runs its handler and closes the question.</summary>
public sealed partial class UiAlertDialogAction : Component
{
    /// <summary>How it is drawn: <c>.Destructive</c> for what can't be undone.</summary>
    public Ui.ButtonVariant? Variant { get; set; }

    /// <summary>What yes does.</summary>
    public Callback OnClick { get; set; }

    /// <summary>What it adds to its button, for a question the runtime asks.</summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Button.Variant(Variant).Drawn("alert-dialog-action", UiLook.AlertDialogAction).Asking(ModalScope.Here?.Closes ?? []).Attributes(Attributes)
            .OnClick(() => OnClick.Invoke().AsTask())[Children ?? []];
}
