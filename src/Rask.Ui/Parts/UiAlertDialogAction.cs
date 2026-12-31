namespace Rask;

/// <summary>shadcn's <c>AlertDialogAction</c>: yes. It runs its handler and closes the question.</summary>
public sealed partial class UiAlertDialogAction : UiButtonBase
{
    private protected override (string Name, string? Value)[] Asks => ModalScope.Here?.Closes ?? [];

    // The yes of the app's one question (data-rask-confirm-dialog="go"): a question from code may ask in the other look, Confirm.Primary(), so the
    // runtime is told which one this is and how the other is drawn (rask-hooks/confirm-dialog.ts).
    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        base.Say(data, aria);
        if (Data is not { } said || !said.TryGetValue("rask-confirm-dialog", out var part) || part is not "go")
        {
            return;
        }

        const string Danger = "ui-button-variant-destructive", Plain = "ui-button-variant-default";
        var dangerous = VariantDrawn == Ui.ButtonVariant.Destructive;
        data["rask-confirm-tone"] = dangerous ? "danger" : "primary";
        data["rask-confirm-other"] = ResolveClass()?.Replace(dangerous ? Danger : Plain, dangerous ? Plain : Danger, StringComparison.Ordinal);
    }
}
