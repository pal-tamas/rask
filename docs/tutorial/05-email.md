# Chapter 5 — Transactional email

> **Goal:** email the customer an order receipt — with the email body written as a Rask component.
> **You'll write:** an email component, the mail that carries it, and the send in chapter 4's job.

`Rask.Mail` is the same story as jobs: durable rows in your `app.db`, a background sender that delivers them over
SMTP and retries on failure. The nice part is the body — it's a **Rask component**, so you write your email in C#
with the same `Div`/`H1` chain you already know, no templating language.

## 1. Write an email

`Features/Orders/OrderReceipt.cs` — a component whose `Render()` is the email body:

```csharp
namespace Shop.Features.Orders;

public sealed partial class OrderReceipt : Component
{
    public OrderId Order { get; set; }

    public int Lines { get; set; }

    protected override Component? Render() =>
        Div[
            H1["Thanks for your order!"],
            P[$"Order {Order} — ", Strong[$"{Lines} line(s)"], "."],
            P["We'll email again when it ships."]
        ];
}
```

A component carries data on **public properties**, and each is a step of its chain:
`OrderReceipt.Order(id).Lines(2)`. This is the one component in the tutorial written with plain tags rather than the
Rask.Ui kit, and on purpose: a mail client never loads the kit's stylesheet, so kit components would arrive unstyled.

## 2. It's already wired

The mail battery is on, its queue table is mapped by `RaskAppDbContext`, and the first migration created it. All
that's left is your sender address and, for production, an SMTP server — settings, not code, in the `Rask:Mail`
section `rask new` wrote into `appsettings.json`:

```jsonc
"Rask": {
  "Mail": {
    "From": "shop@example.com",
    // Dev: with no Smtp section, each message is written to this directory instead of sent.
    "PickupDirectory": "mail-pickup"
    // Prod: add "Smtp": { "Host": "smtp.example.com", "Port": 587, "User": "…" },
    // and put the password in the environment as Rask__Mail__Smtp__Password — never in this file.
  }
}
```

> **Zero-config in development.** With no `Smtp` section, Rask.Mail doesn't try to reach a server — it writes each
> message to `mail-pickup` as an `.eml` file, so you can build and test the flow with no mail account. The SMTP
> password comes from the environment — user-secrets on your machine, the deploy's environment file in production
> ([Chapter 11](11-deploy.md)) — never from `appsettings.json` or `Program.cs`.

## 3. Send it from the job

Markup is written in a component, a test or a mail — and an email's is written in a **mail**: a `partial` class
deriving `Mail` that names the subject and builds the body, where `OrderReceipt` is in reach by name as it is in a
component. It takes the order as the job reads it, the read face `OrderRead`. `Features/Orders/OrderReceiptMail.cs`:

```csharp
namespace Shop.Features.Orders;

public sealed partial class OrderReceiptMail(OrderRead order) : Mail
{
    protected override string Subject => $"Your order {order.Id}";

    protected override Component Body() => OrderReceipt.Order(order.Id).Lines(order.Lines.Count);
}
```

Chapter 4's job is where the email belongs — off the request thread. Here is `Features/Orders/SendOrderReceipt.cs`
with the send in place of the comment:

```csharp
using Microsoft.EntityFrameworkCore;

namespace Shop.Features.Orders;

public sealed record SendOrderReceipt(OrderId Order) : IJob;

public sealed class SendOrderReceiptHandler : IJobHandler<SendOrderReceipt>
{
    public async Task Handle(SendOrderReceipt job)
    {
        var order = await Order.Query((q, ct) => q.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == job.Order, ct));
        if (order is null || order.ReceiptSent)
        {
            return;   // deleted since, or already done: a job may run twice
        }

        await Mail.To(order.Customer.Value).Send(new OrderReceiptMail(order));

        await Order.MarkReceiptSent(job.Order);
    }
}
```

- **The order's address is its own.** `order.Customer` is the `CustomerEmail` the order was placed with — the read
  face holds the value object as itself — and its `Value` is the address `Mail.To(…)` takes.
- **The lines are read with it.** The read face leaves an aggregate's children out unless asked, so the handler asks:
  `Order.Query((q, ct) => q.Include(o => o.Lines)…)` is the read face's own query, with EF Core's `Include`.
- **The send, then the mark.** `Send` only queues a row — the background sender delivers it — and then the order
  records that its receipt went. A worker that dies between the two sends again on the retry: mail is
  at-least-once, and the order's `ReceiptSent` keeps it to one in every other case.

The handler only sends; the mail builds the body. A job handler is not a component, so `OrderReceipt.Order(…)`
written in it does not compile (*CS0120: An object reference is required*) — [RASK118](../diagnostics.md#rask118)
says why and points at the mail. `Send` renders `Body()` to HTML at once, so the queued row holds only strings. Every
Rask component is built by its chain, never `new` ([RASK014](../diagnostics.md#rask014)).

## 4. Prove it

`Mail.Fake()` stands in for the mail battery for one test, and records what would have been sent. Chapter 4's test
becomes `Shop.Tests/Features/Orders/ReceiptTests.cs`:

```csharp
using Shop.Features.Orders;
using Shop.Features.Products;
using Shop.Features.Shared;

namespace Shop.Tests.Features.Orders;

public sealed class ReceiptTests
{
    [Fact]
    public async Task The_receipt_goes_to_the_customer_once()
    {
        await using var database = await TestDatabase.Start();
        var order = await Placed();
        using var mail = Mail.Fake();

        await new SendOrderReceiptHandler().Handle(new SendOrderReceipt(order.Id));
        await new SendOrderReceiptHandler().Handle(new SendOrderReceipt(order.Id));

        mail.Sent().To(order.Customer.Value).Once();
        Assert.True((await Order.Where(o => o.Id == order.Id).First()).ReceiptSent);
    }

    // An order of one anvil, placed as a shopper places one; the anvil is made by an admin, as the app's roles ask.
    private static async Task<Order> Placed()
    {
        User.SignIn("admin", Role.Admin);
        var anvil = (await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(3))).Id;

        User.SignIn("shopper");
        return await Order.Create(
            CustomerEmail.Create("ann@example.com"), ShippingAddress.Create("1 Main Street", "Springfield", "12345"), null,
            [new OrderLineSpec(null, anvil, Quantity.Create(1))]);
    }
}
```

The job runs twice and one receipt goes out: the order remembered.

## Verify

- With no SMTP host configured, *Send receipt* writes a mail row and, within the poll interval, an `.eml` file in
  `mail-pickup` — its body rendered from `OrderReceipt`, addressed to the order's customer.
- Add a `Smtp` section under `Rask:Mail` for a real server (or a local catcher like Mailpit) and the receipt arrives.
- `dotnet test` passes.

**Learn more:** [transactional email](../mail.md) · [background jobs](../jobs.md) ·
[a flow across batteries](../testing.md#a-flow-across-batteries)

Next → **[Chapter 6: Caching the catalog](06-cache.md)**
