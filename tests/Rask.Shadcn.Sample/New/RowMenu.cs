namespace Parcels;

/// <summary>The app's own: the "…" of a row, with the question before a delete. Written once, from shadcn's parts.</summary>
public sealed partial class RowMenu : Component
{
    private bool _asks;

    public required string Row { get; set; }
    public required RouteUrl Edit { get; set; }
    public required Callback Remove { get; set; }

    protected override Component? Render() =>
    [
        Ui.DropdownMenu[
            Ui.DropdownMenuTrigger[Ui.Button.Ghost.IconSm.Aria("label", Words.Actions + ": " + Row)[Lucide.Ellipsis]],
            Ui.DropdownMenuContent.Align(Ui.Align.End)[
                Ui.DropdownMenuItem.Href(Edit)[Lucide.Pencil, Words.Edit],
                Ui.DropdownMenuSeparator,
                Ui.DropdownMenuItem.Destructive.OnClick(() => _asks = true)[Lucide.Trash2, Words.Remove]]],
        !_asks ? null : Ui.AlertDialog.OnClose(() => _asks = false)[
            Ui.AlertDialogHeader[
                Ui.AlertDialogTitle[Words.RemoveHeading],
                Ui.AlertDialogDescription[Row, " – ", Words.RemoveHelp]],
            Ui.AlertDialogFooter[
                Ui.AlertDialogCancel[Words.Cancel],
                Ui.AlertDialogAction.Destructive.OnClick(() => Remove.Invoke().AsTask())[Words.Remove]]]
    ];
}
