/*
## The list

A page reads through queries. A query reads once, keeps its rows, and reads again by itself after any save of a `Product`,
in every browser that shows it. The database sorts and pages: the table only draws what `_listing` asks for.
*/

using Microsoft.EntityFrameworkCore;

namespace Shop.Features.Products;

[Route("/products")]
public sealed partial class ProductsPage : Component
{
    private const int PageSize = 20;

    // Which page is on screen and what it is sorted by. The table draws these; it sorts and pages nothing itself.
    private Listing _listing = new(Page: 1, SortBy: "name", Descending: false);

    // Read once and kept, and read again by itself after any Product save, because they read Product. The rows on
    // screen stay while the next page loads, so paging and sorting never flash an empty table.
    private Query<int> Count => Query(() => Product.Count());
    private Query<List<ProductRead>> Rows => Query(ct => Read(_listing, ct));

    protected override string? PageTitle => "Products";

    protected override Component? Render()
    {
        var count = Count;
        var rows = Rows;

        return
        [
            Div.Class("flex flex-wrap items-center gap-3")[
                Ui.Heading.Level(1).Xl[$"Products ({count.Data})"],
                Ui.Spacer,
                Ui.Button.Primary.Href(Routes.ProductCreate())["New product"]
            ],
            Ui.Table.Class("w-full")
                .Paginate(Ui.Pagination
                    .Paginator(new UiPaginator { Page = _listing.Page, PerPage = PageSize, Total = count.Data })
                    .OnPage(page => { _listing = _listing with { Page = page }; }))[
                Ui.TableColumns[
                    Sortable("name", "Name"),
                    Sortable("price", "Price", "w-32"),
                    Ui.TableColumn.Class("w-28")["Stock"],
                    Ui.TableColumn.Class("w-52")["Updated"],
                    Ui.TableColumn.Class("w-16")[""]
                ],
                Ui.TableRows[
                    (rows.Data ?? []).Select(p => Ui.TableRow.Key(p.Id)[
                        Ui.TableCell.Variant(Ui.TableCellVariant.Strong).Class("truncate")[p.Name],
                        Ui.TableCell[Format.Money(p.Price.Value)],
                        Ui.TableCell[p.Stock],
                        Ui.TableCell[p.UpdatedAt],
                        Ui.RowActions.Edit(Routes.ProductUpdate(p.Id)).Remove(() => Product.Delete(p.Id), "Delete product")
                    ])
                ]
            ]
        ];
    }

    // A heading the reader can sort by. A second click on the sorted one turns it round.
    private Component Sortable(string column, string label, string? width = null) =>
        Ui.TableColumn
            .Class(width)
            .Sortable()
            .Sorted(_listing.SortBy == column)
            .Direction(_listing.Descending ? SortDirection.Descending : SortDirection.Ascending)
            .OnSort(() => { _listing = new(1, column, _listing.SortBy == column && !_listing.Descending); })[label];

    private static Task<List<ProductRead>> Read(Listing at, CancellationToken ct)
    {
        var sorted = (at.SortBy, at.Descending) switch
        {
            ("price", false) => Product.OrderBy(p => p.Price),
            ("price", true) => Product.OrderByDescending(p => p.Price),
            (_, false) => Product.OrderBy(p => p.Name),
            (_, true) => Product.OrderByDescending(p => p.Name),
        };

        return sorted.Skip((at.Page - 1) * PageSize).Take(PageSize).AsQueryable().ToListAsync(ct);
    }

    private sealed record Listing(int Page, string SortBy, bool Descending);
}

/*
`Remove` asks before it deletes, and `Product.Delete` is there because the aggregate opens it.
*/
