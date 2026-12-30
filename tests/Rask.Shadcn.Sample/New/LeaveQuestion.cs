namespace Parcels;

/// <summary>Asked before a form with unsaved changes is left. Once, in the app's layout.</summary>
public sealed partial class LeaveQuestion : Component
{
    protected override Component? Render() =>
        Ui.AlertDialog.Open(false)[
            Ui.AlertDialogHeader[
                Ui.AlertDialogTitle[Words.LeaveHeading],
                Ui.AlertDialogDescription.Data("rask-leave", "message")[Words.LeaveHelp]],
            Ui.AlertDialogFooter[
                Ui.AlertDialogCancel[Words.Stay],
                Ui.AlertDialogAction.Attributes(("data-rask-leave", "go"))[Words.Leave]]];
}
