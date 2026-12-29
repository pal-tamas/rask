/*
## The job that sends it

The order remembers that its receipt went, so a job that runs twice sends one.
*/

namespace Shop.Features.Orders;

public sealed partial class Order
{
    public bool ReceiptSent { get; private set; }

    public void MarkReceiptSent() => ReceiptSent = true;
}

public sealed record SendReceipt(OrderId Order) : IJob;

public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
{
    public async Task Handle(SendReceipt job)
    {
        var order = await Order.Where(o => o.Id == job.Order).Include(o => o.Lines).FirstOrDefault();
        if (order is null || order.ReceiptSent)
        {
            return;
        }

        await Mail.To(order.Customer.Value).Send(new ReceiptMail(order));
        await Order.MarkReceiptSent(job.Order);
    }
}

/*
The job carries the order's id and reads the order when it runs. `Include` brings its lines along, which a read leaves out until
you ask.
*/
