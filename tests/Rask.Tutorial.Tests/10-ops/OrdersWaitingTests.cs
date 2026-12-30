using Microsoft.Extensions.Diagnostics.HealthChecks;
using Shop.Features.Ops;
using Shop.Features.Shared;
using Shop.Tests.Features.Orders;

namespace Shop.Tests.Features.Ops;

public sealed class OrdersWaitingTests
{
    [Fact]
    public async Task An_order_that_waits_for_two_days_is_reported()
    {
        await using var database = await TestDatabase.Start();
        User.SignIn("ann");
        using var clock = Clock.Fake(new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero));
        await Arrange.PlacedOrder();
        clock.Advance(2.Days);

        var result = await new OrdersWaiting().CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Degraded, result.Status);
    }
}

/*
## The common mistake

Answering `Unhealthy` for work that waits. `rask deploy` takes that for a broken version and never lets it in. `Degraded` answers
200 and says so in its text.

Next: [the shop goes live](https://rask.sh/docs/guides/11-deploy/). More: [the dashboard](https://rask.sh/docs/guides/dashboard/),
[observability](https://rask.sh/docs/guides/observability/).
*/
