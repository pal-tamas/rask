/*
## The test

`Push.Fake()` stands in for the browsers.
*/

using Rask.Outbox;
using Rask.WebPush;
using Shop.Features.Orders;
using Shop.Features.Shared;

namespace Shop.Tests.Features.Orders;

public sealed class ShippedNoticeTests
{
    [Fact]
    public async Task Shipping_an_order_tells_whoever_placed_it()
    {
        await using var database = await TestDatabase.Start<RaskAppDbContext>();
        using var outbox = Outbox.Fake();
        using var push = Push.Fake();
        var customer = User.SignIn("ann");
        var order = await Arrange.PlacedOrder();
        User.SignIn("admin", Role.Admin);

        await Order.Ship(order.Id, TrackingNumber.Create("1Z999"));
        await outbox.Run();

        push.Sent().To(customer.Id.Value).WithTitle("Your order shipped").Once();
    }
}

/*
## The keys

`rask new` wrote a pair for development into `appsettings.Development.json`, which stays out of the repository. Production gets a
pair of its own, made once with `VapidKeys.Generate()` and given to the [deploy](https://rask.sh/docs/guides/11-deploy/):

```bash
rask deploy --env Rask:Push:VapidKeys:PublicKey=... --env Rask:Push:VapidKeys:PrivateKey=...
```

## The common mistake

Asking for the permission as the page opens. A browser refuses that, and a reader who says no is not asked again.

Next: [is it all running?](https://rask.sh/docs/guides/10-ops/) More: [push notifications](https://rask.sh/docs/guides/webpush/).
*/
