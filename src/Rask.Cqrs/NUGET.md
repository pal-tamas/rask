# Rask.Cqrs

**Source-generated, reflection-free events for .NET.** Publish an event and every handler of it runs —
with every handler wired at **compile time**, so there is no runtime reflection and no assembly scanning.
It publishes clean under the WASM/AOT trimmer.

Standalone: the only dependency is `Microsoft.Extensions.DependencyInjection.Abstractions`. You do
**not** need the rest of Rask to use it.

## Install

```bash
dotnet add package Rask.Cqrs
```

## Use

Define an event and a handler:

```csharp
public sealed record OrderPlaced(int OrderId) : IEvent;

public sealed class EmailReceipt(Mailer mailer) : IEventHandler<OrderPlaced>
{
    public Task Handle(OrderPlaced e) => mailer.SendReceipt(e.OrderId);
}
```

Register once, then publish — from a page, a handler, or a singleton (a `BackgroundService`, a timer), with
nothing injected:

```csharp
builder.Services.AddRaskCqrs();

// ...
await Dispatcher.Publish(new OrderPlaced(order.Id));
```

`Publish` fans out to every handler, and reloads every open query that names the event.

## Reads and writes

Rask.Cqrs dispatches no queries or commands. A read is a `Query(() => …)` at the call site or a read face, a
write is the aggregate's entry (or a `Command(() => …)` on a page), and an outside caller uses a minimal API
— see the [upgrade guide](https://github.com/pal-tamas/rask/blob/main/docs/upgrading.md).

## Off the page's thread

Long synchronous work leaves the page's thread with `[OffThread]` on a static method (Rask.Core): in a
Rask WebAssembly app the call runs in a Web Worker, on a server on the thread pool — see the
[SPA guide](https://github.com/pal-tamas/rask/blob/main/docs/spa.md#work-off-the-pages-thread).

## Notes

- **Reflection-free / trim-safe** — a Roslyn generator emits the handler registry via a
  `[ModuleInitializer]`; nothing is discovered at runtime.
- **Host-agnostic** — the same `AddRaskCqrs()` works on a Rask Server or WASM host, or any plain
  .NET app.

Full documentation: <https://github.com/pal-tamas/rask/blob/main/docs/cqrs.md>
