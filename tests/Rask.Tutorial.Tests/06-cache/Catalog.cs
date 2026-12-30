/*
<page title="Ch 6 · Cache" group="Tutorial" order="7"
      search="Tutorial: cache a database query in C#" files="Catalog CatalogPage CatalogTests" />

Everyone who opens the shop sees the same catalog. It is read once, kept, and read again when a product changes.

## What is kept, and until when

One class owns the cached value: its key, how it is read and what makes it old.
*/

namespace Shop.Features.Products;

public sealed record CatalogItem(string Name, decimal Price, bool InStock);

public static class Catalog
{
    private const string Key = "catalog";

    public static async Task<List<CatalogItem>> Items() => await Cache.Remember(Key, Load).For(1.Hour);

    private static async Task<List<CatalogItem>> Load() =>
        await Product
            .Where(p => !p.Discontinued)
            .OrderBy(p => p.Name)
            .Select(p => new CatalogItem(p.Name.Value, p.Price.Value, p.Stock.Value > 0));

    [Immediate] private static Task On(ProductCreated e) => Cache.Forget(Key);

    [Immediate] private static Task On(ProductUpdated e) => Cache.Forget(Key);

    [Immediate] private static Task On(ProductDeleted e) => Cache.Forget(Key);
}

/*
Every aggregate tells the app when one of it was created, updated or deleted. A `static Task On(…)` listens; the build finds it.
`[Immediate]` runs it right after the save, in memory, which is enough for a cache. The next chapter has the other kind.

A cached value is kept as JSON, so keep a small record and never an aggregate.
*/
