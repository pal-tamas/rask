/*
<page title="Ch 7 · Events" group="Tutorial" order="8"
      search="Tutorial: domain events that survive a crash in .NET" files="Product.Sales Receipts SalesTests" />

When an order is placed, its products are taken from the stock and the receipt goes out. The order knows nothing of either: it is
saved, and others listen.

## The stock

A listener stands on the aggregate it changes. `OrderCreated` is raised by every new order.
*/

using Shop.Features.Orders;

namespace Shop.Features.Products;

public sealed partial class Product
{
    public void Sell(long count) => Stock = StockLevel.Create(Math.Max(0, Stock.Value - count));

    private static async Task On(OrderCreated e)
    {
        var order = await Order.Where(o => o.Id == e.Id).Include(o => o.Lines).First();
        var sold = order.Lines.Select(l => l.ProductId).ToList();

        await Product
            .Where(p => sold.Contains(p.Id))
            .ForEach(p => p.Sell(order.Lines.Where(l => l.ProductId == p.Id).Sum(l => l.Quantity.Value)));
    }
}

/*
The event is stored in the same transaction as the order, so there is never an order without it. The listener runs after that, in a
transaction of its own, and is tried again until it succeeds, also after a restart. Its writes count once, however often it is tried.
*/
