/*
## The job

A record says what to do, and one handler does it. The build finds both.
*/

namespace Shop.Features.Orders;

public sealed record CancelForgottenOrders : IJob;

public sealed class CancelForgottenOrdersHandler : IJobHandler<CancelForgottenOrders>
{
    public async Task Handle(CancelForgottenOrders job)
    {
        var twoWeeksAgo = Moment.At(Clock.Now - 14.Days);

        await Order
            .Where(o => o.Status == OrderStatus.Placed && o.CancelledAt == null && o.CreatedAt < twoWeeksAgo)
            .ForEach(o => o.Cancel());
    }
}

/*
`ForEach` loads every order the filter names, cancels it and saves it, with its rules, as a page would.

When it runs is said in `Program.cs`:

```csharp
RaskApp.Create(args)
    .Configure(c => c.Jobs.Run<CancelForgottenOrders>().Daily.At(3, 0))
    .Run<App>();
```

Or anywhere, by hand:

```csharp
await Jobs.Enqueue(new CancelForgottenOrders());
await Jobs.Enqueue(new CancelForgottenOrders()).In(1.Hour);
```
*/
