namespace Parcels;

/// <summary>What every <c>.Confirm("…")</c> and <c>Confirm.Ask("…")</c> of the app is asked in. Once, in the app's layout.</summary>
public sealed partial class ConfirmQuestion : Component
{
    protected override Component? Render() =>
        Ui.AlertDialog.Id("question").Open(false)[
            Ui.AlertDialogHeader[
                Ui.AlertDialogTitle.Data(("rask-confirm-dialog", "heading"), ("rask-confirm-default", "Are you sure?"), ("rask-opaque", ""))["Are you sure?"],
                Ui.AlertDialogDescription.Data(("rask-confirm-dialog", "message"), ("rask-opaque", ""))],
            Ui.AlertDialogFooter[
                Ui.AlertDialogCancel.Data(("rask-confirm-dialog", "no"), ("rask-confirm-default", "No"), ("rask-opaque", ""))["No"],
                Ui.AlertDialogAction.Destructive.Data(("rask-confirm-dialog", "go"), ("rask-confirm-default", "Yes"), ("rask-opaque", ""))["Yes"]]];
}
