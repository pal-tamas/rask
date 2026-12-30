namespace Rask;

/// <summary>shadcn's <c>DataTableViewOptions</c>: the menu that hides and shows the table's columns. It stands in the table's toolbar.</summary>
public sealed partial class UiDataTableViewOptions : Component
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        if (DataTableScope.Here is not { } table)
        {
            throw new InvalidOperationException("Ui.DataTableViewOptions has no table: write it in one, Ui.DataTable.Of(rows).Toolbar(Ui.DataTableViewOptions).");
        }

        return Ui.DropdownMenu[
            Ui.DropdownMenuTrigger[Ui.Button.Outline.Sm.Class("ui-data-table-view")[Lucide.Settings2, RaskStrings.Get(RaskString.DataTableView, "View")]],
            Ui.DropdownMenuContent.Align(Ui.Align.End)[
                Ui.DropdownMenuLabel[RaskStrings.Get(RaskString.DataTableToggleColumns, "Toggle columns")],
                Ui.DropdownMenuSeparator,
                table.Columns.Select(column => Ui.DropdownMenuCheckboxItem.Key(column.Key).Checked(column.Shown).OnCheckedChange(on => table.Show(column.Key, on))[column.Name])
            ]
        ];
    }
}
