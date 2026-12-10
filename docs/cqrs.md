# CQRS (`Rask.Cqrs`)

`Rask.Cqrs` is an opt-in, **source-generated** CQRS/mediator. You define messages — queries, commands
and events — and their handlers, then dispatch through `IDispatcher`. The generator wires every
handler at compile time, so dispatch does **no runtime reflection and no assembly scanning**. That is
the whole point: it publishes clean under the WASM/AOT trimmer, where a reflection-based mediator
cannot. It is standalone — it depends only on the `Microsoft.Extensions` DI, configuration and hosting
abstractions plus `Rask.Wire` (the codec primitives), and works in any .NET app, not just Rask.

> **A write is an aggregate's own operation** ([domain modelling](domain.md)): a page calls its entry
> (`Supply.Update(id, version, …)`), and a domain event is `Raise`d by the aggregate and published by its save. A
> command is what an outside caller sends for it ([a minimal API](http-endpoints.md)), and its handler is one line —
> it calls the operation and decides nothing. There is no service layer in between.

> Included in [`Rask.Server`](../README.md) and [`Rask.Wasm`](../README.md) — nothing to install. A `RaskApp` always has
> it; a WebAssembly host that does without it says so:
>
> ```csharp
> host.Configure(c => c.Cqrs.Off());
> ```

## The four message shapes

| Interface | Meaning | Handler | Returns |
| --- | --- | --- | --- |
| `IQuery<TResult>` | read, no side effects | `IQueryHandler<TQuery, TResult>` | `TResult` |
| `ICommand` | write, no value | `ICommandHandler<TCommand>` | — |
| `ICommand<TResult>` | write, returns a value | `ICommandHandler<TCommand, TResult>` | `TResult` |
| `IEvent` | event, fanned out to many | `static Task On(TEvent e, …)` | — |

```csharp
public sealed record GetCounterState : IQuery<CounterState>;

public sealed class GetCounterStateHandler(CounterStore store)
    : IQueryHandler<GetCounterState, CounterState>
{
    public Task<CounterState> Handle(GetCounterState query) =>
        Task.FromResult(new CounterState(store.Count, store.Log));
}
```

## Register and dispatch

Call `AddRaskCqrs` once at startup. It is **host-agnostic** — the same call works on the Rask Server
and WASM hosts (the dispatcher captures the per-session scope on Server, the root scope on WASM), so
you never split registration per host. All discovered handlers are registered for you; you never list
them.

```csharp
builder.Services.AddRaskCqrs();
```

Inject `IDispatcher` and say which of the three things you are doing: `Query` asks for data,
`Send` tells the system to do something, `Publish` announces that something happened. The
result type is inferred from the message, so you never state it.

```csharp
public sealed partial class CounterView(IDispatcher dispatcher) : Component
{
    private CounterState _view = new(0, []);

    protected override async Task OnMount() =>
        _view = await dispatcher.Query(new GetCounterState(), CancellationToken);

    private async Task Increment()
    {
        await dispatcher.Send(new IncrementCounter(1), CancellationToken); // ICommand<int>
        _view = await dispatcher.Query(new GetCounterState(), CancellationToken);
    }
}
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
public sealed class IncrementCounterHandler(CounterStore store, IDispatcher dispatcher)
    : ICommandHandler<IncrementCounter, int>
{
    public async Task<int> Handle(IncrementCounter command)
    {
        var value = store.IncrementBy(command.By);
        await dispatcher.Publish(new CounterIncremented(value));
        return value;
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

## Who may send it

`[Authorize]` on a handler holds wherever the request comes from: a page's in-process dispatch, an
[`[OffThread]`](#off-the-pages-thread--offthread) hop, or a job.

```csharp
[Authorize(Roles = "admin")]
public sealed class PurgeLogsHandler : ICommandHandler<PurgeLogs> { /* … */ }

try
{
    await Dispatcher.Send(new PurgeLogs());
}
catch (Forbidden) when (User.Current is null)
{
    Routes.LoginPage().Go();
}
```

A caller the handler does not admit gets a `Forbidden` before validation runs — an endpoint answers 403, or 401 when
nobody was signed in, and a page's handler shows the forbidden sentence in a toast — so they do not learn so they do not learn
what was wrong with a request they could not send. `[AllowAnonymous]` is never checked. Work that is nobody's —
a job, a durable handler, a hosted service — runs as the system and is not checked either; the check that
matters there was made when the user's own request enqueued it.

The attribute is read at compile time, so it has to be `[Authorize]` itself, on the handler class or a base
class. One that derives from `AuthorizeAttribute`, or sits on the `Handle` method, is a build error
([RASK101](diagnostics.md#rask101)) rather than a check that silently never runs.

## Pipeline behaviors (decorators)

Behaviors are the extension point for cross-cutting concerns — logging, transactions, caching. You
implement `IPipelineBehavior<TRequest, TResult>` and register it.

`Rask.Cqrs` ships **one**: a `ValidationBehavior` registered outermost, which rejects an invalid
request before its handler runs. See [validation.md](validation.md#requests). Behaviors run as an onion in **registration order** (first-registered is outermost); call `next`
to continue or return without it to short-circuit. A void `ICommand` flows through as `TResult = Unit`,
so one behavior shape covers everything.

```csharp
public sealed class DispatchLogBehavior<TRequest, TResult>(ILogger<DispatchLogBehavior<TRequest, TResult>> log)
    : IPipelineBehavior<TRequest, TResult>
{
    public Task<TResult> Handle(TRequest request, RequestHandler<TResult> next)
    {
        log.LogInformation("dispatch {Request}", typeof(TRequest).Name);
        return next();
    }
}

// register: open-generic wraps every request, closed wraps one request/result pair
builder.Services.AddRaskCqrs(o => o.AddOpenBehavior(typeof(DispatchLogBehavior<,>)));
```

Behaviors are code. The dispatcher's plain switches — `HandlerLifetime`, `EventPublishStrategy`,
`StopOnFirstEventException`, `ValidateRequests` — can also be set in `Rask:Cqrs` in
`appsettings.json`, and the callback runs after them. Unlike every other Rask section, `Rask:Cqrs` is read
while `AddRaskCqrs` itself runs, because those switches decide which services get registered; it comes from
the host builder's configuration, so a container that is not a host reads none.

## Off the page's thread — `[OffThread]`

A handler that works for a while without yielding — `Xlsx.Read` of a large workbook, a big XML parse — holds whatever
thread runs it. In a browser that is the page's one thread: nothing paints and nothing answers a click until it
returns. Mark the message `[OffThread]`; the call site does not change:

```csharp
[OffThread]
public sealed record ReadFuelings(byte[] File) : IQuery<IReadOnlyList<Fueling>>;

public sealed class ReadFuelingsHandler : IQueryHandler<ReadFuelings, IReadOnlyList<Fueling>>
{
    public Task<IReadOnlyList<Fueling>> Handle(ReadFuelings query) =>
        Task.FromResult<IReadOnlyList<Fueling>>([.. Xlsx.Read(query.File).Rows.Select(Fueling.From)]);
}

var fuelings = await Dispatcher.Query(new ReadFuelings(bytes), cancel.Token);
```

**In a browser app** the message goes to one **Web Worker** that runs a second .NET runtime beside the page, made from
the app's own `_framework` files, so there is nothing more to download. The worker starts the first time an
`[OffThread]` message is sent — or once the first page is on screen, with `host.Configure(c => c.OffThread.Warm = true)`
— and stays for the next one. The message and its answer cross in the generated [wire encoding](#wire-codecs-and-rask053),
with a `byte[]` moved beside the JSON as binary rather than turned into base64 (a `byte[]` result too), and an
`IRaskFile` property read into the request. Authorization and validation run on the page before it leaves, as they
would have in-process; the handler sees the page's culture.

**Cancelling** — the token you pass, or the ambient one — answers the caller at once and cancels `Current.Cancellation`
inside the handler. A handler that never looks at it (a synchronous `Xlsx.Read`) cannot hear that, so if the worker has
not answered a second later it is **restarted**: stopped, and started again by the next `[OffThread]` message. Anything
else that was waiting on it fails with a `RemoteDispatchException`. A page's handlers take their turns, so a **Cancel
button** reaches a read that the button before it *started* rather than awaited — `_ = ReadAsync(cancel.Token)`, whose
continuation sets the outcome and calls `StateHasChanged()`; leaving the page cancels the component's own
`CancellationToken` either way.

**Exceptions** come back as the page would have seen them: an `UnprocessableContent` with its failures, a `Conflict`,
`NotFound` or `Forbidden` with its sentence (the app's own case type stays behind; its base comes along), an
`OperationCanceledException`, and anything else as a `RemoteDispatchException` whose
`ProblemType` is the exception's type and whose `Detail` is its text and stack.

**The worker has only what a handler can carry across**: the app's Rask.Cqrs handlers, console logging, and an
`HttpClient` on the page's origin. Program.cs never runs there, so nothing it registers is there either — no DOM, no
`IJSRuntime`, no `ElementRef`, no `Rask.Ui` service, no signed-in user. Pass the handler what it needs in the message,
and do the page's part with its result. A handler that asks for a page service, or a message or result with no wire
encoding, is **RASK123** at build time. `[OffThread]` on an event means nothing — an event is published where it
happened.

**On the server** an `[OffThread]` handler runs on the thread pool, so the page's live session keeps answering while it
works.

What it costs, measured on a Release publish in Chromium: the two scripts are 1.3 KB and 0.7 KB minified, fetched only
when the first `[OffThread]` message is sent; the worker answers its first message about 229 ms later and holds
about 38 MB of WebAssembly memory beside the page's 46 MB — [`docs/spa.md`](spa.md#work-off-the-pages-thread).

### `[LocalOnly]`

Keeps a message off the wire entirely, and on an **interface** covers a whole family: `IJob` derives from `ICommand`,
so without it every job payload would get a wire codec. A domain event that only its own process may publish is
marked `[LocalOnly]` too.

### Wire codecs, and RASK053

What an [`[OffThread]`](#off-the-pages-thread--offthread) message carries to its worker, or a third-party transport
(an assembly marked `[assembly: RaskCqrsTransport]`) to another process, is written by **source-generated**
`Utf8JsonWriter`/`Utf8JsonReader` codecs, not reflection, so it publishes clean under the WASM/AOT trimmer.
**RASK053** reports a message or result shape that has no wire encoding. Codecs are generated only for an
`[OffThread]` message or for a compilation that references a transport, so an app using `Rask.Cqrs` in-process is
unconstrained. Rask ships no HTTP transport: a browser front end or an outside caller uses the
[minimal API](http-endpoints.md).

**A contract carries what the domain holds.** A `record struct` is a member like a record class. A one-value
[value object](domain.md#value-objects) and a typed id travel as the bare value they hold, so the JSON reads like the
data, not like its wrappers:

```csharp
public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 1000);
public readonly partial record struct VehicleId(int Value);

public sealed record AssignDriver(VehicleId Vehicle, DriverName Driver, KmRange Km) : ICommand<VehicleId>;
// {"vehicle":42,"driver":"ABC-123","km":{"start":10,"end":20}}
```

- **A one-value value object** (declared from `Text`, `Number`, `Integer`, `Day`, or from `Value` with one
  positional parameter) and **a record struct of one value** (`record struct VehicleId(int Value)`, over a `Guid`,
  a `string`, a number, an enum, …) are their value. A record struct of several values, a `Range`, and a value
  object of several members are an object of their members.
- **A value object is read through its generated `Create`, and the receiving side checks it.** What arrives is
  untrusted, so the codec reads every value object in a command, query or event through its rules:
  one they refuse never reaches the handler — the request is answered `422` ("Validation failed") with every
  refusal under the field it was read at (`Driver.Name`, `Seats[1].Driver`, `Reserves[night]`), which a form shows
  where it belongs. A member declared without `?` — a value object, a record, a `string`, a list — that the
  message leaves out or sends as `null` is refused the same way, with the sentence a form's required field says;
  a member declared `?` stays null. A handler is never given a value its rules refuse, so it need not ask them again. The
  **sending side** reads what comes back — a result — inside the loading scope a row read
  from the database is built in: a value stored before a rule was tightened still reaches the page. A typed id is
  built with its constructor.
- A one-value record **class** that is not a value object keeps its object shape (`{"text":"…"}`), as before.

**What a frozen call may carry.** Beyond records of primitives, the codec carries every value a domain holds:

- **Value objects:** the Text family (`Email`, `Url`, `Phone`, `Multiline`), the Number family (`Number`, `Integer`,
  `Day`, `Moment`), `Range` and `DateRange` (a plain `DateRange` is made through its constructor, a derived one through
  its `Create`), and any of them marked with `IUnique` / `IExclusive`, which changes nothing on the wire. `Money` is an
  object of its amount and currency; `Currency` and `Country` are their ISO code (`"EUR"`, `"HU"`), made again through
  `Of`, which refuses a code that is none under its member; a `Pricing` is its gross, net and both unit prices
  (`Pricing.Restore`), its currency and VAT worked out on arrival, amounts of two currencies refused as a `Conflict`.
  The extension point for a further kind (`Phone`, `TaxNumber`, `Iban`, a code kind — none is on main yet) is
  `WireShape.TryClassifyRaskValue`: name it with the way it is made. `HasMany` and the other generic holders of Rask.Data are not carried; a child list travels as a `List`, `IReadOnlyList` or `IReadOnlyCollection` of the child entity.
- **Read rows (read faces):** an object of its `init` members. A navigation that points back at a row already being
  written is **cut** — left off the wire and its default on the other side — so `Product.Category.Products` is written
  once, not forever. A plain class that refers back to itself is still a cycle (RASK053). A read face generated in the
  same project as the contract is unseen by the codec; declare the contract in a project the app references.
- **An aggregate's data face:** an aggregate (or child) in a message or result is written as what it stores — its `Id`,
  its `Version`, its properties, its child lists — never a secret, a hash, a navigation, a computed member or a method.
  It is written, never read: the real aggregate has no public way in, so its reader refuses, and a page reads the same
  wire into the data face Rask makes there. The refusals nested in the aggregate (`Driver.NameTaken : Conflict`) travel
  with the face when they can be built from their data (a public constructor matching their properties, or none); one
  that holds only a captured sentence travels as the Rask refusal it derives.
- **Tuples:** a `ValueTuple` of two to seven wire-capable items is an object of `item1`…`itemN` (`{"item1":7,"item2":"Depot"}`), whatever the elements are called, and is made again as the tuple literal; a refused item is named `Crew.Item1`. A longer tuple nests its rest and is RASK053. 
- **Dictionaries:** `Dictionary`, `IDictionary`, `IReadOnlyDictionary` and `ConcurrentDictionary`. A `string` key keeps the plain JSON object; any other wire-capable key — an int, a typed id, an enum, a value object, a tuple — makes the map an array of pairs, `[{"key":1,"value":"one"}]`, a refused key named `Map[0].Key`. A later pair with the same key wins. The API client's System.Text.Json walk still keys by `string` only.
- **Plain classes with setters:** a public parameterless constructor and `set`/`init` properties.

**Never a secret.** A `Secret<T>` and a stored hash (`PasswordHash`, `SecretToken`) are never wire-capable, in either
direction: **RASK346**, wherever they sit in a message or result. A `Password` may travel **in** only, as the argument of a
command or query (a sign-in, a password change); in a result, an event or a data face it is RASK346 too, as
[RASK176](diagnostics.md#rask176) already says. A member of an aggregate's data face that the wire cannot carry is left
off with a **RASK347** warning naming it and why; secrets, hashes, computed members and navigations are left off silently.

An app's own [HTTP endpoint](http-endpoints.md) reads and writes with System.Text.Json: a one-value value object is
its value there too (the value object generator gives each one a `[JsonConverter]` that writes it so —
[domain modelling](domain.md#value-objects)), while a record struct is an object of its members, `{"value":42}`, and
a `Password` keeps its object form there (and is never carried by the codecs, RASK346).

## Diagnostics

The generator validates your handlers at compile time:

- **RASK028** (error) — a query or command has more than one handler; dispatch would be ambiguous.
- **RASK029** (warning) — a handler is an open generic or has no public constructor, so it can't be
  registered and is skipped.
- **RASK123** (error) — an `[OffThread]` message cannot run in a Web Worker: its handler asks for a page service
  (`IJSRuntime`, `ElementRef`, a `Rask.Ui` service), or the message or its result has no wire encoding.

A request with **no** handler is not a compile error (the handler may live in another assembly) — it
throws a clear `InvalidOperationException` at dispatch time.

## Limitations

These follow directly from the reflection-free, compile-time design — the same thing that makes it
trim-safe:

- **Handlers must live in a loaded assembly.** Registration is driven by a per-assembly
  `[ModuleInitializer]`, which runs when the CLR first loads that assembly. If your handlers are in a
  separate library that nothing touches before `AddRaskCqrs()`, they won't be registered. In practice a
  Rask app already uses types from its handler assemblies at startup; if yours doesn't, reference
  any type from that assembly (or keep handlers in the app assembly).
- **One handler per query/command, app-wide.** RASK028 catches duplicates within a compilation. Two
  handlers for the *same* request type in *different* assemblies aren't diagnosed (no whole-program
  view) — keep each query/command's handler unique across the whole app.
- **Events match the concrete published type.** There is no base-type/polymorphic fan-out
  (that would need runtime type-hierarchy reflection). Declare a handler for the exact `IEvent`
  type you publish.

## Trimming

Every handler's constructor is preserved with a generated `[DynamicDependency]`, and dispatch is a
compile-time closed-generic map, so a WASM app using `Rask.Cqrs` publishes with **zero IL warnings**.

## Testing

Handlers are plain classes — unit-test them directly, no dispatcher required. To test wiring, register
`AddRaskCqrs` into a `ServiceCollection`, build the provider, and dispatch. See
[`tests/Rask.Cqrs.Tests`](../tests/Rask.Cqrs.Tests) and the generator tests in
[`tests/Rask.Batteries.Generators.Tests`](../tests/Rask.Batteries.Generators.Tests).
