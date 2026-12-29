/*
## The tests

`TestDatabase.Start()` is a database in memory for one test, made from the app's own aggregates. A test saves the way a page
does, so it meets the same rules.
*/

using Shop.Features.Products;

namespace Shop.Tests.Features.Products;

public sealed class ProductTests
{
    [Fact]
    public async Task A_new_product_is_stored_with_what_it_was_given()
    {
        await using var database = await TestDatabase.Start();

        var made = await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(3));

        var stored = await Product.Where(p => p.Id == made.Id).First();
        Assert.Equal("Anvil", stored.Name.Value);
        Assert.Equal(9.90m, stored.Price.Value);
    }

    [Fact]
    public async Task A_discontinued_product_keeps_its_price()
    {
        await using var database = await TestDatabase.Start();
        var product = await Anvil();
        await Product.Discontinue(product.Id, product.Version);

        var refusal = await Assert.ThrowsAnyAsync<Conflict>(
            () => Product.Update(product.Id, product.Version with { Value = product.Version.Value + 1 }, product.Name, UnitPrice.Create(5m), product.Stock));

        Assert.Equal(Product.KeepsItsPrice, refusal.Sentence);
    }

    [Fact]
    public void A_price_below_zero_is_refused()
    {
        var refusal = Test.Refuses(() => UnitPrice.Create(-1m, "Price"));

        refusal.Only("Price");
    }

    [Fact]
    public Task The_new_product_form_says_a_name_is_too_long() =>
        Test.FormShows<Product.CreateRequest>(m => m.Name, new string('x', 201), "Enter at most 200 characters.");

    [Fact]
    public async Task Two_edits_of_one_version_keep_one_and_refuse_the_other()
    {
        await using var database = await TestDatabase.Start();
        var product = await Anvil();

        var refusal = await Test.Concurrently(
            () => Product.Update(product.Id, product.Version, ProductName.Create("Sledge"), product.Price, product.Stock),
            () => Product.Update(product.Id, product.Version, ProductName.Create("Hammer"), product.Price, product.Stock));

        refusal.Whole();
    }

    // An anvil, made as the app makes one: through its generated entry, the values written out.
    private static Task<Product> Anvil() =>
        Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(3));
}

/*
## Run it

```bash
dotnet test
rask dev
```

Open `/products`, add a product and load the page again: it is still there, in `app.db`. Discontinue it, then type another price:
the refusal shows as you leave the field.

## The common mistake

`no such table` means the migration is missing, or the app was running when you added it. Run `rask db add AddProduct`
and start the app again.

Next: [orders, and who may see them](https://rask.sh/docs/guides/03-orders-and-auth/).
*/
