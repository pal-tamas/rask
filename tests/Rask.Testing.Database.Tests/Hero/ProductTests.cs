// The rask.sh hero's third file, compiled and run here (see Product.cs).
// The front page shows the test as an app writes it, with no token passed: Rask.Testing's hook makes the test's own
// the ambient one, which every call here uses — a strict app's test project has xUnit1051 off for that reason.
#pragma warning disable xUnit1051
namespace Rask.Testing.Database.Tests.Hero;

// SQLite in memory: a database per test, run side by side.
public sealed class ProductTests
{
    [Fact]
    public async Task A_discontinued_product_keeps_its_price()
    {
        await using var db = await TestDatabase.Start();
        var product = await Product.Create(ProductName.Create("Tea"),
            UnitPrice.Create(9.90m));
        product.Discontinue();
        await product.Save();

        var cheaper = UnitPrice.Create(5m);
        var refusal = await Assert.ThrowsAnyAsync<Conflict>(() =>
            Product.Reprice(product, cheaper));

        Assert.Equal(Product.KeepsItsPrice, refusal.Sentence);
    }
}
