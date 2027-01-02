/*
## The page

A visitor needs no account to see it.
*/

namespace Shop.Features.Products;

[Route("/catalog")]
public sealed partial class CatalogPage : Component
{
    private Query<List<CatalogItem>> Items => Query(() => Catalog.Items());

    protected override string? PageTitle => "Catalog";

    protected override Component? Render() =>
    [
        H1["Catalog"],
        Ul[
            (Items.Data ?? []).Select(item =>
                Li.Key(item.Name)[$"{item.Name}, {Format.Money(item.Price)}", item.InStock ? null : Em[" sold out"]])
        ]
    ];
}
