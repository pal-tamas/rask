/*
## Sending

`Ship` has raised `OrderShipped` since chapter 3. This is its first listener.
*/

using Rask.WebPush;

namespace Shop.Features.Orders;

public static class ShippedNotice
{
    private static async Task On(OrderShipped e)
    {
        var order = await Order.Where(o => o.Id == e.Order).First();

        if (order.AccountId is { } account)
        {
            await Push.Send(WebPushMessage.Text("Your order shipped", $"Tracking number {order.Tracking}", "/orders")).To(account.Value);
        }
    }
}

/*
A read has the ids of what an aggregate belongs to beside it: `order.AccountId`, `line.ProductId`. The account itself comes with
`Include`.
*/
