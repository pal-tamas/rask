namespace Rask.Site.Kit;

public sealed partial class DataTableActionsExample : Component
{
    protected override Component? Render() =>
        DataTable.Of(Payments.All)[t => [
            t.Column(p => p.Email),
            t.Actions(p => [
                Ui.DropdownMenuLabel["Actions"],
                Ui.DropdownMenuItem.OnClick(async () => await Navigator.Clipboard.WriteText(p.Id))["Copy payment ID"],
                Ui.DropdownMenuSeparator,
                Ui.DropdownMenuItem["View customer"],
                Ui.DropdownMenuItem["View payment details"]
            ])
        ]];
}
