using Rask.Core.Components;

namespace Rask.Site.Kit;

/// <summary>The menu that hides and shows the table's columns. It stands in the table's toolbar.</summary>
public sealed partial class DataTableViewOptions : Component
{
    protected override Component? Render()
    {
        var table = Context.Get<IDataTable>()!;
        return Ui.DropdownMenu[
            Ui.DropdownMenuTrigger[Ui.Button.Outline.Sm.Class("ms-auto")[Lucide.Settings2, DataTableWords.View]],
            Ui.DropdownMenuContent.Align(Ui.Align.End)[
                Ui.DropdownMenuLabel[DataTableWords.Columns],
                Ui.DropdownMenuSeparator,
                table.Columns.Select(column => Ui.DropdownMenuCheckboxItem.Key(column.Key).Checked(column.Shown).OnCheckedChange(on => table.Show(column.Key, on))[column.Name])
            ]
        ];
    }
}
