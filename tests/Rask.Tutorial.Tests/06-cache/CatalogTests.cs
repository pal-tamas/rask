/*
## The test

`Cache.Fake()` counts what was loaded and forgotten.
*/

using Shop.Features.Products;

namespace Shop.Tests.Features.Products;

public sealed class CatalogTests
{
    [Fact]
    public async Task The_catalog_is_read_once_until_a_product_changes()
    {
        await using var database = await TestDatabase.Start();
        using var cache = Cache.Fake();
        var product = await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(3));
        await Catalog.Items();
        await Catalog.Items();

        cache.Loaded().Once();
        await Product.Discontinue(product.Id);

        Assert.Empty(await Catalog.Items());
    }
}

/*
## The common mistake

Caching what a page could simply ask for. A [query](https://rask.sh/docs/guides/query/) already keeps its rows and reads them again
after a save. Cache what is slow and the same for everyone.

Next: [what follows from an order](https://rask.sh/docs/guides/07-outbox-events/). More: [cache](https://rask.sh/docs/guides/cache/).
*/
