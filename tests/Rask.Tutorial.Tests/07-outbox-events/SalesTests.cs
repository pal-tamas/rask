/*
## The test

`Start<RaskAppDbContext>()` is the app's whole database, its queues included. `Outbox.Fake()` keeps the events of a save, and
`Run()` hands them to their listeners.
*/

using Rask.Outbox;
using Shop.Features.Orders;
using Shop.Features.Products;
using Shop.Features.Shared;

namespace Shop.Tests.Features.Orders;

public sealed class SalesTests
{
    [Fact]
    public async Task A_placed_order_takes_its_stock_and_sends_its_receipt()
    {
        await using var database = await TestDatabase.Start<RaskAppDbContext>();
        using var outbox = Outbox.Fake();
        User.SignIn("ann");

        var order = await Arrange.PlacedOrder(quantity: 2);
        await outbox.Run();

        Assert.Equal(3, (await Product.Where(p => p.Name == ProductName.Create("Anvil")).First()).Stock.Value);
        Assert.Equal(order.Id, database.Jobs.Enqueued<SendReceipt>().Only().Job.Order);
    }
}

/*
## The common mistake

Changing the product inside `Order.Create`. One save changes one aggregate; the event is how a change reaches the next one.

Next: [the database in production](https://rask.sh/docs/guides/08-production-sqlite/). More:
[events](https://rask.sh/docs/guides/outbox/).
*/
