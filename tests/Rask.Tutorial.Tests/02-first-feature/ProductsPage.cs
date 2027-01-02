/*
## The list

A page reads through queries. A query reads once, keeps its rows, and reads again by itself after any save of a `Product`,
in every browser that shows it.
*/

namespace Shop.Features.Products;

[Route("/products")]
public sealed partial class ProductsPage : Component
{
    private Query<List<ProductRead>> Products => Query(() => Product.OrderBy(p => p.Name).Take(100));

    protected override string? PageTitle => "Products";

    protected override Component? Render() =>
    [
        H1["Products"],
        Ui.Button.Href(Routes.ProductCreate())["New product"],
        Ui.Table[
            Ui.TableHeader[Ui.TableRow[
                Ui.TableHead["Name"],
                Ui.TableHead["Price"],
                Ui.TableHead["In stock"],
                Ui.TableHead
            ]],
            Ui.TableBody[
                (Products.Data ?? []).Select(p => Ui.TableRow.Key(p.Id)[
                    Ui.TableCell[p.Name],
                    Ui.TableCell[Format.Money(p.Price.Value)],
                    Ui.TableCell[p.Stock],
                    Ui.TableCell[Ui.Button.Outline.Sm.Href(Routes.ProductUpdate(p.Id))["Edit"]]
                ])
            ]
        ]
    ];
}

/*
`Product.OrderBy(…)` is one statement in the database. `Routes.ProductCreate()` is the address of the page below, checked by the
compiler: a page that is renamed breaks no link.
*/
