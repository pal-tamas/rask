/*
## The test

A test runs the handler as the worker would, and moves the clock instead of waiting.
*/

using Shop.Features.Orders;
using Shop.Features.Shared;

namespace Shop.Tests.Features.Orders;

public sealed class CancelForgottenOrdersTests
{
    [Fact]
    public async Task An_order_is_cancelled_after_two_weeks_and_not_before()
    {
        await using var database = await TestDatabase.Start();
        User.SignIn("ann");
        using var clock = Clock.Fake(new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var order = await Arrange.PlacedOrder();

        await new CancelForgottenOrdersHandler().Handle(new CancelForgottenOrders());
        var early = await Order.Find(order.Id);
        clock.Advance(15.Days);
        await new CancelForgottenOrdersHandler().Handle(new CancelForgottenOrders());
        var late = await Order.Find(order.Id);

        Assert.Null(early.CancelledAt);
        Assert.NotNull(late.CancelledAt);
    }
}

/*
## The common mistake

Counting on one run. A job runs at least once, and again when the app stops in the middle. This one asks only for orders that are
not cancelled yet, so a second run finds nothing to do.

Next: [a mail to the customer](https://rask.sh/docs/guides/05-email/). More on jobs: [background jobs](https://rask.sh/docs/guides/jobs/),
[schedules](https://rask.sh/docs/guides/schedules/).
*/
