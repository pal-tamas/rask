/*
## The receipt

A listener that changes no aggregate stands on a static class. What it asks for after the event is a service.
*/

namespace Shop.Features.Orders;

public static partial class Receipts
{
    private static async Task On(OrderCreated e, ILogger<Order> logger)
    {
        await Jobs.Enqueue(new SendReceipt(e.Id));
        Placed(logger, e.Id.Value);
    }

    [LoggerMessage(LogLevel.Information, "Order {Order} placed")]
    private static partial void Placed(ILogger logger, Guid order);
}

/*
Now nobody has to press the button of chapter 5.
*/
