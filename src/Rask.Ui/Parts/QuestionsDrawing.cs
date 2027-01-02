using System.Runtime.CompilerServices;
using Rask.Core.Live;

namespace Rask;

/// <summary>
///     The dialogs the runtime asks its two questions in: <c>.Confirm("…")</c> on a button or <c>Confirm.Ask("…")</c> from code, and leaving a form unsaved. In every
///     page the host draws, after the app; an app that draws its own is asked in that one.
/// </summary>
internal sealed partial class QuestionsDrawing : Component
{
    // What the runtime finds the parts by: rask-hooks/confirm-dialog.ts and rask-hooks/leave.ts.
    private const string Confirms = "rask-confirm-dialog", Leaves = "rask-leave";

    private const string ConfirmId = "ui-confirm", LeaveId = "ui-confirm-leave";

#pragma warning disable CA2255 // the kit tells Core what it draws, before any of it is drawn
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Say() => KitParts.Questions = (typeof(QuestionsDrawing), static _ => Made());

#pragma warning disable RASK014 // the host keeps it in the page itself, as it keeps its toasts
    private static QuestionsDrawing Made() => new();
#pragma warning restore RASK014

    /// <inheritdoc />
    protected override Component? Render() =>
    [
        Ui.AlertDialog.Id(ConfirmId).Open(false)[
            Ui.AlertDialogHeader[
                Ui.AlertDialogTitle.Data(Worded("heading", ConfirmHeading))[ConfirmHeading],
                Ui.AlertDialogDescription.Data((Confirms, "message"), ("rask-opaque", ""))],
            // Seen only for `expect:`, and nothing of it is sent.
            Markup.Div.Hidden(true).Data(Confirms, "field")[
                Ui.Input.Of<string>().Id(ConfirmId + "-answer").Autocomplete("off").Data("rask-unguarded", "").Aria("labelledby", ConfirmId + "-description")],
            Ui.AlertDialogFooter[
                Ui.AlertDialogCancel.Data(Worded("no", No))[No],
                Ui.AlertDialogAction.Destructive.Data(Worded("go", Yes))[Yes]]],
        Ui.AlertDialog.Id(LeaveId).Open(false)[
            Ui.AlertDialogHeader[
                Ui.AlertDialogTitle[RaskStrings.Get(RaskString.ConfirmLeaveHeading, "Unsaved changes")],
                Ui.AlertDialogDescription.Data((Leaves, "message"), ("rask-opaque", ""))],
            Ui.AlertDialogFooter[
                Ui.AlertDialogCancel[RaskStrings.Get(RaskString.ConfirmLeaveStay, "Stay")],
                Ui.AlertDialogAction.Data(Leaves, "go")[RaskStrings.Get(RaskString.ConfirmLeaveLeave, "Leave")]]]
    ];

    private static string ConfirmHeading => RaskStrings.Get(RaskString.ConfirmHeading, "Confirm");

    private static string Yes => RaskStrings.Get(RaskString.ConfirmYes, "Yes");

    private static string No => RaskStrings.Get(RaskString.ConfirmNo, "No");

    // A question's own words stand in the part while it is asked, and these after: a render meanwhile leaves them alone.
    private static (string, string?)[] Worded(string part, string words) => [(Confirms, part), ("rask-confirm-default", words), ("rask-opaque", "")];
}
