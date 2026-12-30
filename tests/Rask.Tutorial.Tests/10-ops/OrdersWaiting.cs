/*
<page title="Ch 10 · Watching it run" group="Tutorial" order="11"
      description="See what the background work of a live app does: the operator dashboard at /_rask, and a health check of your own that a monitor can ask."
      search="Tutorial: watch jobs, mail and orders in production" files="OrdersWaiting OrdersWaitingTests" />

The shop now works while nobody looks: jobs, mails, events, pushes. Two places say whether it does.

## The dashboard

Open `/_rask` as the administrator. It is there already, and shows every queue, the cache, the log and the settings nobody has
filled in. **Failed** is the number to watch: a job or a mail that was tried until it gave up stays there with its error, and a
button tries it again.

## A question of your own

`/health` is what a monitor asks, and what `rask deploy` asks before it lets visitors onto a new version. Add what matters to
this shop: that orders do not lie around.
*/

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Shop.Features.Orders;

namespace Shop.Features.Ops;

public sealed class OrdersWaiting : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var yesterday = Moment.At(Clock.Now - 24.Hours);
        var waiting = await Order
            .Where(o => o.Status == OrderStatus.Placed && o.CancelledAt == null && o.CreatedAt < yesterday)
            .Count(cancellationToken);

        return waiting == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded($"{waiting} order(s) wait for more than a day.");
    }
}

/*
In `Program.cs`, beside the schedule of chapter 4:

```csharp
var app = RaskApp.Create(args)
    .Configure(c => c.Jobs.Run<CancelForgottenOrders>().Daily.At(3, 0));
app.Services.AddHealthChecks().AddCheck<OrdersWaiting>("orders");
app.Run<App>();
```
*/
