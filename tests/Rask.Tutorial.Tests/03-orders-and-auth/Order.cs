/*
<page title="Ch 3 · Orders &amp; auth" group="Tutorial" order="4"
      search="Tutorial: an order with lines, and who may ship it" files="Order OrdersPage OrderCreate OrderShip OrderTests" />

A second feature in the same database: an order with an address and lines. Signed-in staff take orders, and only an
administrator ships one.

## An aggregate with parts

An order is bigger than a product. Its address is one value made of three, its lines are parts that live and die with it, and
the product of a line is another aggregate, which it names and never holds.
*/

using Microsoft.AspNetCore.Authorization;
using Shop.Features.Products;
using Shop.Features.Shared;

namespace Shop.Features.Orders;

public sealed partial record CustomerEmail(string Value) : Email(Value);

public sealed partial record TrackingNumber(string Value) : Text(Value, MaxLength: 40, Upper: true);

public sealed partial record Quantity(long Value) : Integer(Value, Min: 1, Max: 100);

public sealed partial record ShippingAddress(string Street, string City, string PostCode) : Value
{
    protected override IEnumerable<Problem> Rules()
    {
        if (PostCode.Trim().Length is < 3 or > 10)
        {
            yield return Problem.At(PostCode, "A post code is 3 to 10 characters.");
        }
    }
}

public enum OrderStatus
{
    Placed,
    Shipped,
}

public sealed record OrderShipped(OrderId Order) : IEvent;

public sealed partial class Order : Aggregate<OrderId>
{
    public const string AlreadyShipped = "This order has already shipped.";

    public Moment CreatedAt { get; }

    public CustomerEmail Customer { get; private set; }

    public ShippingAddress ShipTo { get; private set; }

    public OrderStatus Status { get; private set; }

    public TrackingNumber? Tracking { get; private set; }

    // Who placed it: their account, or nobody.
    public BelongsTo<User>? Account { get; private set; }

    public HasMany<OrderLine> Lines { get; } = [];

    [Authorize]
    public static Task<Order> Create(CustomerEmail customer, ShippingAddress shipTo, IReadOnlyList<OrderItem> lines) =>
        Create<Order>(() =>
        {
            var order = new Order { Customer = customer, ShipTo = shipTo, Account = User.Current?.Id };
            order.Lines.Add(lines.Select(OrderLine.For));
            return order;
        });

    [Authorize(Roles = "admin")]
    public void Ship(TrackingNumber tracking)
    {
        Conflict.When(Status == OrderStatus.Shipped, AlreadyShipped);
        (Status, Tracking) = (OrderStatus.Shipped, tracking);
        Raise(new OrderShipped(Id));
    }
}

public sealed record OrderItem(ProductId Product, Quantity Quantity);

public sealed class OrderLine : Entity<OrderLineId>
{
    public BelongsTo<Product> Product { get; private set; }

    public Quantity Quantity { get; private set; }

    internal static OrderLine For(OrderItem item) => new() { Product = item.Product, Quantity = item.Quantity };
}

/*
| In the class | What it does |
|---|---|
| `ShippingAddress : Value` | three columns of the order's row; `Rules()` says what a valid address is |
| `HasMany<OrderLine>` | the lines, saved and deleted with the order; only the order adds one |
| `BelongsTo<Product>` | the product's id, and no more: a product is changed by itself |
| `[Authorize(Roles = "admin")]` | asked by every caller of `Ship`, a page, an endpoint or a job of somebody's |
| `Raise(new OrderShipped(Id))` | tells the rest of the app; chapter 7 listens, and nothing has to |
*/
