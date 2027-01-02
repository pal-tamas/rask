using System.Globalization;
using Rask.Core.Components;

namespace Rask.Site.Kit;

/// <summary>The steps under the app's table, which draws them by itself.</summary>
public sealed partial class DataTablePagination(RouteState route) : Component
{
    protected override Component? Render()
    {
        var table = Context.Get<IDataTable>()!;
        return Div.Class("flex flex-wrap items-center justify-between gap-x-6 gap-y-2 px-2 py-4")[
            Div.Class("flex-1 text-sm text-muted-foreground")[table.Chosen is { } chosen
                ? DataTableWords.Selected(chosen, table.Total)
                : DataTableWords.Shown(((table.Page - 1) * table.PageSize) + 1, Math.Min(table.Page * table.PageSize, table.Total), table.Total)],
            !table.IsSizable ? null : Div.Class("flex items-center gap-2")[
                Ui.Label.For("rows-per-page").Class("whitespace-nowrap")[DataTableWords.PageSize],
                Ui.Select.Value(table.PageSize).Items([10, 20, 25, 30, 40, 50]).OnChange(size => table.Resize(size)).Id("rows-per-page").Class("w-[70px]")
            ],
            Div.Class("flex items-center justify-center text-sm font-medium")[DataTableWords.Page(table.Page, table.Pages)],
            Ui.Pagination.Class("mx-0 w-auto")[
                Ui.PaginationContent[
                    Step(table, 1, table.Page > 1, "max-lg:hidden", DataTableWords.FirstPage, Lucide.ChevronsLeft),
                    Step(table, table.Page - 1, table.Page > 1, null, DataTableWords.PreviousPage, Lucide.ChevronLeft),
                    Step(table, table.Page + 1, table.Page < table.Pages, null, DataTableWords.NextPage, Lucide.ChevronRight),
                    Step(table, table.Pages, table.Page < table.Pages, "max-lg:hidden", DataTableWords.LastPage, Lucide.ChevronsRight)
                ]
            ]
        ];
    }

    private Component Step(IDataTable table, int page, bool leads, string? look, string name, LucideIcon icon)
    {
        var button = Ui.Button.Outline.IconSm.Aria("label", name).Disabled(!leads);
        return Ui.PaginationItem.Class(look)[leads && table.PageKey is { } key
            ? button.Href(route.With(key, page == 1 ? null : page.ToString(CultureInfo.InvariantCulture)))[icon]
            : button.OnClick(() => table.Turn(page))[icon]];
    }
}
