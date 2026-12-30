/*
## The tests

`User.SignIn` signs a user in for the rest of the test and makes the account when there is none. The test then meets the same
rules as a page.
*/

using Shop.Features.Orders;
using Shop.Features.Products;
using Shop.Features.Shared;

namespace Shop.Tests.Features.Orders;

public sealed class OrderTests
{
    [Fact]
    public async Task An_order_ships_once()
    {
        await using var database = await TestDatabase.Start();
        User.SignIn("ann");
        var order = await Arrange.PlacedOrder();
        User.SignIn("admin", Role.Admin);
        await Order.Ship(order.Id, TrackingNumber.Create("1Z999"));

        var refusal = await Assert.ThrowsAnyAsync<Conflict>(() => Order.Ship(order.Id, TrackingNumber.Create("1Z999")));

        Assert.Equal(Order.AlreadyShipped, refusal.Sentence);
    }

    [Fact]
    public async Task Only_an_administrator_ships_an_order()
    {
        await using var database = await TestDatabase.Start();
        User.SignIn("ann");
        var order = await Arrange.PlacedOrder();

        await Assert.ThrowsAnyAsync<Forbidden>(() => Order.Ship(order.Id, TrackingNumber.Create("1Z999")));

        Assert.Equal(OrderStatus.Placed, (await Order.Single(order.Id)).Status);
    }

    [Fact]
    public async Task A_short_post_code_is_refused_on_the_form()
    {
        await using var database = await TestDatabase.Start();
        User.SignIn("ann");

        await Test.FormShows<Order.CreateRequest>(m => m.ShipTo.PostCode, "1", "A post code is 3 to 10 characters.");
    }
}

// An order of one product, for the tests of this chapter and the next ones.
internal static class Arrange
{
    public static async Task<Order> PlacedOrder(long quantity = 1)
    {
        var anvil = await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(5));

        return await Order.Create(
            CustomerEmail.Create("ada@example.com"),
            ShippingAddress.Create("1 Main Street", "Springfield", "12345"),
            [new OrderItem(anvil.Id, Quantity.Create(quantity))]);
    }
}

/*
## Run it

As the administrator, the account you registered in chapter 1, place an order and ship it. Register a second account in another browser:
it can place an order, and the button to ship one is not there.

## The common mistake

Writing the rule into the page. A page is one way to an order; an endpoint and a job are others. Say who may do something, and
when, on the aggregate's own method.

Next: [work that happens later](https://rask.sh/docs/guides/04-background-jobs/).
*/
