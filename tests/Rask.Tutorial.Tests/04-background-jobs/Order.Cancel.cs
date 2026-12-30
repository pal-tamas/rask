/*
<page title="Ch 4 · Background jobs" group="Tutorial" order="5"
      description="Add a job that runs every night and cancels forgotten orders: the record, its handler, the schedule in Program.cs, and a test that moves the clock."
      search="Tutorial: a nightly background job in C#" files="Order.Cancel CancelForgottenOrders CancelForgottenOrdersTests" />

Some orders are never shipped. Every night a job cancels those that are two weeks old. Jobs are rows in the app's own database:
nothing to install, and a restart loses none.

## What happens to the order

The order's class is `partial`, so what this chapter adds stands in a file of its own.
*/

namespace Shop.Features.Orders;

public sealed partial class Order
{
    public Moment? CancelledAt { get; private set; }

    public void Cancel()
    {
        Conflict.When(Status == OrderStatus.Shipped, AlreadyShipped);
        CancelledAt ??= Moment.At(Clock.Now);
    }
}

/*
```bash
rask db add AddOrderCancelled
```
*/
