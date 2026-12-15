# Events (`Rask.Cqrs`)

`Rask.Cqrs` publishes **events**: you define an `IEvent` record and the code that hears it, and every handler is
wired by a source generator at compile time, so publishing does **no runtime reflection and no assembly scanning**.
It publishes clean under the WASM/AOT trimmer. It is standalone — it depends only on the `Microsoft.Extensions` DI,
configuration and hosting abstractions plus `Rask.Wire` — and works in any .NET app, not just Rask.

> **Queries and commands are retired.** A read is a `Query(() => …)` at the call site or a read face
> ([queries](query.md)); a write is the aggregate's entry (`Supply.Add(form)`, [domain modelling](domain.md)), or a
> page's `Command(() => …)`; an outside caller uses a plain [minimal API](http-endpoints.md). `IQuery`, `ICommand`,
> their handlers, `Dispatcher.Query`/`Send`, pipeline behaviors and request validators are gone, and RASK349 names
> the replacement wherever the old shape is still written ([upgrading.md](upgrading.md)).

> Included in [`Rask.Server`](../README.md) and [`Rask.Wasm`](../README.md) — nothing to install. A `RaskApp` always has
> it; a WebAssembly host that does without it says so:
>
> ```csharp
> host.Configure(c => c.Cqrs.Off());
> ```

## Register and publish

Call `AddRaskCqrs` once at startup. It is **host-agnostic** — the same call works on the Rask Server and WASM hosts —
and every discovered handler is registered for you; you never list them.

```csharp
builder.Services.AddRaskCqrs();
```

`Dispatcher.Publish` announces that something happened, from anywhere — a page, a handler, a hosted service — with
nothing injected:

```csharp
await Dispatcher.Publish(new CounterIncremented(value));
```

## Events

An aggregate's domain events are published by its save, after the commit; an event with no save behind it is
published through the dispatcher. Either way every `On(E e)` of it runs. Choose
`Sequential` (default) or `WhenAll` fan-out via `CqrsOptions.EventPublishStrategy`. Handlers are
matched by the event's **concrete runtime type** (a handler declared against a base type is not
invoked for a derived one — see Limitations), their run order is deterministic but not the declaration
order, so don't depend on it, and an event with no handlers reaches only the open pages that hear it
([below](#refreshing-a-page-on-an-event)).

```csharp
public static class CounterLog
{
    static Task On(CounterIncremented e, ILogger<CounterIncremented> log)
    {
        log.LogInformation("counter at {Value}", e.Value);
        return Task.CompletedTask;
    }
}
```

### A page that handles an event

A component hears an event with an instance `On(E e)`. **A static `On` runs once per event; a component's runs once
per open page** that has the component mounted, in that page's own session — after what the page is doing, as its
user, and rendered once:

```csharp
public sealed partial class OrdersPage : Component
{
    async Task On(OrderPlaced e) => _orders = await Order.Where(o => o.Open).ToList();
}
```

The same `Publish` reaches both, and so does a domain event an aggregate raises, after its commit. A component is
never registered as a DI service. See [lifecycle](lifecycle.md#a-page-that-handles-an-event).

**Whose scope each side runs in.** The event's service handlers — in memory and durable — are part of the
publisher's work: a job that publishes inside `Tenant.Use(row.Tenant)` and as the user who enqueued it has its
handlers run in that tenant, as that user. A domain event a save raised runs them in the tenant of the row that
raised it, even when the save ran under `Tenant.Across()`
([multi-tenancy](multi-tenancy.md#an-event-is-handled-in-the-tenant-it-was-raised-in)). A page that hears it never is: its handler runs in the page's own
session, with that session's tenant and user (`Tenant.Current`, `User.Current`), whatever scope the
publisher had open — and so does a query's reload on it (`.On<E>()`). Publishing from a job
needs no `ExecutionContext.SuppressFlow()` around it.

### Durable handlers

A `static Task On(E e, …services)` — on the aggregate it changes, or on a static class — is durable by default: written
to the [outbox](outbox.md) and run from there after the commit, retried until it succeeds; `[Immediate]` runs it in
memory instead ([domain events](domain.md#domain-events)):

```csharp
public static class Orders
{
    [Immediate] static Task On(OrderPlaced e, IDashboard board) => …;   // in memory, at once
    static Task On(OrderPlaced e, IMailer mail) => …;                    // outbox: atomic, retried
}
```

Raised on an aggregate, the event's durable rows commit in the save's own transaction; published through the
dispatcher, they are stored in a transaction of their own. With no outbox (a browser app, or `Rask.Cqrs` on its own)
a durable handler runs in memory like any other.

### Refreshing a page on an event

A page does not subscribe to an event: the query it reads names the events it reloads on (`.On<E>()`), and
`Publish` reloads every open query that does. See [Queries and commands](query.md).

## Configuration

`EventPublishStrategy` and `StopOnFirstEventException` can also be set in `Rask:Cqrs` in `appsettings.json`, and the
`AddRaskCqrs(o => …)` callback runs after them. `Rask:Cqrs` is read while `AddRaskCqrs` itself runs; it comes from the
host builder's configuration, so a container that is not a host reads none. `Rask:Cqrs:HandlerLifetime` and
`Rask:Cqrs:ValidateRequests` are retired with the requests and refuse to start the app — delete them.

## Off the page's thread — `[OffThread]`

Work that runs for a while without yielding — `Xlsx.Read` of a large workbook, a big XML parse — holds whatever thread
runs it. In a browser that is the page's one thread: nothing paints and nothing answers a click until it returns. Put
the work in a **static method** that returns a `Task` or a `Task<T>` and mark it `[OffThread]`; the call site stays a
plain call:

```csharp
public static class Fuelings
{
    [OffThread]
    public static Task<IReadOnlyList<Fueling>> Read(byte[] file, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Fueling>>([.. Xlsx.Read(file).Rows.Select(Fueling.From)]);
}

var fuelings = await Fuelings.Read(bytes, cancel.Token);
```

The build intercepts every call to the method where it is written. **In a browser app** the call goes to one **Web
Worker** that runs a second .NET runtime beside the page, made from the app's own `_framework` files, so there is
nothing more to download. The worker starts at the first `[OffThread]` call — or once the first page is on screen, with
`host.Configure(c => c.OffThread.Warm = true)` — and stays for the next one. The arguments and the result cross in the
generated [wire encoding](#wire-codecs-and-rask053), with a `byte[]` moved beside the JSON as binary rather than turned
into base64 (a `byte[]` result too), and an `IRaskFile` argument read into the call. The method sees the page's culture.

**Parameters** follow the same rule as an event handler's `On(E e, …services)`: a parameter whose type the worker has as
a service — `HttpClient` (on the page's origin), `ILogger<T>`, `ILoggerFactory` — is the worker's own there, and the
value the page passed stays behind; every other parameter is **carried**. A trailing `CancellationToken` is the call's
cancellation and is never carried. On the server, every argument is the one the caller passed.

**Arguments are checked on both sides.** Before the call leaves the page, each record or class argument is checked by
its DataAnnotations and its `AbstractValidator<T>` ([validation](validation.md#an-offthread-call-is-checked-before-it-leaves)); a
value object argument is read in the worker through its `Create`, so one its rules refuse — or a non-`?` argument
left `null` — never reaches the method: the call fails with an `UnprocessableContent` naming the parameter.

**Cancelling** — the token you pass, or the ambient one when you pass none — answers the caller at once and cancels the
method's token (and `Current.Cancellation`) in the worker. A method that never looks at it (a synchronous `Xlsx.Read`)
cannot hear that, so if the worker has not answered a second later it is **restarted**: stopped, and started again by
the next `[OffThread]` call. Anything else that was waiting on it fails with a `RemoteDispatchException`. A page's
handlers take their turns, so a **Cancel button** reaches a read that the button before it *started* rather than
awaited — `_ = ReadAsync(cancel.Token)`, whose continuation sets the outcome and calls `StateHasChanged()`; leaving the
page cancels the component's own `CancellationToken` either way.

**Exceptions** come back as the page would have seen them: an `UnprocessableContent` with its failures, a `Conflict`,
`NotFound` or `Forbidden` with its sentence (the app's own case type stays behind; its base comes along), an
`OperationCanceledException`, and anything else as a `RemoteDispatchException` whose `ProblemType` is the exception's
type and whose `Detail` is its text and stack.

**The worker has only what the method can carry across**: its arguments, console logging and an `HttpClient` on the
page's origin. Program.cs never runs there, so nothing it registers is there either — no DOM, no `IJSRuntime`, no
`ElementRef`, no `Rask.Ui` service, no signed-in user. Pass the method what it needs, and do the page's part with its
result. The build says what cannot work:

- **RASK123** — the method is not static, does not return `Task`/`Task<T>`, is generic, private, an extension method,
  takes a `ref` parameter or a token that is not last, asks for a page service, or carries `[Authorize]` or
  `[Uninterruptible]` (one call takes one interceptor); and a call written inside an expression tree, which no
  interceptor reaches.
- **[RASK053](#wire-codecs-and-rask053)** — a carried parameter or the result has no wire encoding.

A method taken as a delegate (`Func<Task<int>> read = Fuelings.Read;`) is not a call, so nothing intercepts it: it runs
where it is invoked — warned as [RASK350](diagnostics.md#rask350). Call it inside a lambda.

**On the server** an `[OffThread]` method runs on the thread pool, so the page's live session keeps answering while it
works. A server-rendered app (no `Client/`) builds no codec for it and meets no RASK053.

What it costs, measured on a Release publish in Chromium: the two scripts are 1.3 KB and 0.7 KB minified, fetched only
when the first `[OffThread]` call is made; the worker answers its first call about 229 ms later and holds about 38 MB
of WebAssembly memory beside the page's 46 MB — [`docs/spa.md`](spa.md#work-off-the-pages-thread).

### Wire codecs, and RASK053

What an [`[OffThread]`](#off-the-pages-thread--offthread) call carries to its worker is written by **source-generated**
`Utf8JsonWriter`/`Utf8JsonReader` codecs, not reflection, so it publishes clean under the WASM/AOT trimmer.
**RASK053** reports an argument or result shape that has no wire encoding. Codecs are generated only for an
`[OffThread]` call. Nothing else crosses a process through Rask.Cqrs: an outside caller uses a
[minimal API](http-endpoints.md).

**A contract carries what the domain holds.** A `record struct` is a member like a record class. A one-value
[value object](domain.md#value-objects) and a typed id travel as the bare value they hold, so the JSON reads like the
data, not like its wrappers:

```csharp
public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 1000);
public readonly partial record struct VehicleId(int Value);

[OffThread]
public static Task<VehicleId> Assign(VehicleId vehicle, DriverName driver, KmRange km) => …;
// {"vehicle":42,"driver":"ABC-123","km":{"start":10,"end":20}}
```

- **A one-value value object** (declared from `Text`, `Number`, `Integer`, `Day`, or from `Value` with one
  positional parameter) and **a record struct of one value** (`record struct VehicleId(int Value)`, over a `Guid`,
  a `string`, a number, an enum, …) are their value. A record struct of several values, a `Range`, and a value
  object of several members are an object of their members.
- **A value object is read through its generated `Create`, and the receiving side checks it.** What arrives is
  untrusted, so the worker reads every value object in the arguments through its rules: one they refuse never reaches
  the method — the call fails with an `UnprocessableContent` with every refusal under the field it was read at
  (`Driver.Name`, `Seats[1].Driver`, `Reserves[night]`). A member declared without `?` that is left out or sent as
  `null` is refused the same way, with the sentence a form's required field says; a member declared `?` stays null.
  The page reads what comes back — a result — inside the loading scope a row read from the database is built in.
  A typed id is built with its constructor.
- A one-value record **class** that is not a value object keeps its object shape (`{"text":"…"}`), as before.

An app's own [HTTP endpoint](http-endpoints.md) reads and writes with System.Text.Json: a one-value value object is
its value there too (the value object generator gives each one a `[JsonConverter]` that writes it so —
[domain modelling](domain.md#value-objects)), while a record struct is an object of its members, `{"value":42}`, and
a `Password` keeps its object form.

## Diagnostics

- **RASK029** (warning) — an event handler is an open generic or has no public constructor, so it can't be
  registered and is skipped.
- **RASK123** (error) — an `[OffThread]` method cannot run in a Web Worker (see
  [above](#off-the-pages-thread--offthread)).
- **RASK349** (error) — a retired query, command, pipeline or transport shape; the message names what replaces it.

## Limitations

These follow directly from the reflection-free, compile-time design — the same thing that makes it
trim-safe:

- **Handlers must live in a loaded assembly.** Registration is driven by a per-assembly
  `[ModuleInitializer]`, which runs when the CLR first loads that assembly. If your handlers are in a
  separate library that nothing touches before `AddRaskCqrs()`, they won't be registered. In practice a
  Rask app already uses types from its handler assemblies at startup; if yours doesn't, reference
  any type from that assembly (or keep handlers in the app assembly).
- **Events match the concrete published type.** There is no base-type/polymorphic fan-out
  (that would need runtime type-hierarchy reflection). Declare a handler for the exact `IEvent`
  type you publish.

## Trimming

Every handler's constructor is preserved with a generated `[DynamicDependency]`, and publishing is a
compile-time closed-generic map, so a WASM app using `Rask.Cqrs` publishes with **zero IL warnings**.

## Testing

Handlers are plain code — unit-test them directly. To test wiring, register `AddRaskCqrs` into a `ServiceCollection`,
build the provider, and publish; `Events.Fake()` records what a test published instead ([testing.md](testing.md)). See
[`tests/Rask.Cqrs.Tests`](../tests/Rask.Cqrs.Tests) and the generator tests in
[`tests/Rask.Batteries.Generators.Tests`](../tests/Rask.Batteries.Generators.Tests).
