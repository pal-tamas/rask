namespace Rask;

/// <summary>shadcn's <c>DataTablePagination</c>: the steps under a data table, which draws it by itself.</summary>
public sealed partial class UiDataTablePagination : Component
{
    private static readonly int[] Sizes = [10, 20, 25, 30, 40, 50];

    private DataTableScope? _table;
    private int? _asked;

    internal int Size
    {
        get => _table?.Size ?? 0;
        set => _asked = value;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (DataTableScope.Here is not { } table)
        {
            throw new InvalidOperationException("Ui.DataTablePagination has no table: Ui.DataTable draws it by itself.");
        }

        _table = table;
        return Div.Class("ui-data-table-pages").Data("slot", "data-table-pagination")[
            Div.Class("ui-data-table-count")[table.Chosen is { } chosen
                ? RaskStrings.Get(RaskString.DataTableSelected, "{0} of {1} row(s) selected.", chosen, table.Total)
                : RaskStrings.Get(RaskString.PaginationSummary, "Showing {0} to {1} of {2} results", ((table.Page - 1) * table.Size) + 1, Math.Min(table.Page * table.Size, table.Total), table.Total)],
            table.Resize is null ? null : Markup.Label.Class("ui-data-table-size")[
                Span[RaskStrings.Get(RaskString.DataTablePageSize, "Rows per page")],
                Ui.NativeSelect.Bind(() => Size).Sm.AfterBind(new Callback<int>(Resized))[
                    Sizes.Append(table.Size).Distinct().Order().Select(size => Ui.NativeSelectOption.Key(size).Value(size.ToString(CultureInfo.InvariantCulture))[size])]
            ],
            Div.Class("ui-data-table-at")[RaskStrings.Get(RaskString.DataTablePage, "Page {0} of {1}", table.Page, table.Pages)],
            Nav.Class("ui-data-table-steps").Aria("label", RaskStrings.Get(RaskString.PaginationNavigation, "pagination"))[
                Step(table, 1, table.Page > 1, "ui-data-table-far", RaskStrings.Get(RaskString.DataTableFirstPage, "Go to first page"), Lucide.ChevronsLeft),
                Step(table, table.Page - 1, table.Page > 1, null, RaskStrings.Get(RaskString.PaginationPreviousLabel, "Go to previous page"), Lucide.ChevronLeft),
                Step(table, table.Page + 1, table.Page < table.Pages, null, RaskStrings.Get(RaskString.PaginationNextLabel, "Go to next page"), Lucide.ChevronRight),
                Step(table, table.Pages, table.Page < table.Pages, "ui-data-table-far", RaskStrings.Get(RaskString.DataTableLastPage, "Go to last page"), Lucide.ChevronsRight)
            ]
        ];
    }

    private async Task Resized(int _)
    {
        if (_asked is { } size && _table?.Resize is { } resize)
        {
            _asked = null;
            await resize(size);
        }
    }

    // A link where the address keeps the page, so it opens in a tab of its own; a button where the table does. One that leads nowhere is a disabled button.
    private static Component Step(DataTableScope table, int page, bool leads, string? look, string name, LucideIcon icon)
    {
        var button = Ui.Button.Outline.IconSm.Class(look).Aria("label", name);
        if (!leads)
        {
            return button.Disabled()[icon];
        }

        return table.Address is { } address ? button.Href(address(page))[icon] : button.OnClick(() => table.Go(page))[icon];
    }
}
