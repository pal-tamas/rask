# Queries and commands

A component reads through **queries** and writes through **commands**, both declared as members. Nothing is
loaded by hand, nothing is invalidated by hand, and nothing is registered: they are part of `Component`.

```csharp
[Route("/periods")]
public sealed partial class PeriodsPage : Component
{
    [QueryParam] public int Year { get; set; } = 2026;

    private Query<List<Period>> Periods => Query(() => Period.Where(p => p.Year == Year).OrderBy(p => p.Start));

    private Command<PeriodId> Close => Command((PeriodId id) => Period.StartClosing(id));

    protected override Component? Render() =>
        Ui.Table.Of(Periods)[
            Ui.TableRows[(Periods.Data ?? []).Select(p => Ui.TableRow.Key(p.Id)[
                Ui.TableCell[p.Name],
                Ui.TableCell.End[Ui.Button.Sm.Loading(Close.IsRunning(p.Id)).OnClick(() => Close.Run(p.Id))["Close"]]
            ])]
        ];
}
```

## A query

`Query(() => …)` is written once, as an expression-bodied member, and read as often as the component likes: every
read of `Periods` hands back the same query. There is no `field ??=` and no options.

- **Keyed by what it reads.** The source generator sees that the lambda reads `Year`, and that it reads `Period`. A
  new `Year` (here from `?year=`) is a new read; the rows of the old year stay on screen,
  as `Loaded<T>.IsPlaceholder` says, until the new ones land. A `record`, a primitive, a string or an enum is compared by value; a mutable class
  is compared member by member.
- **Read again when what it read is saved.** Any save of a `Period` — on this page, on another user's page, or in a
  background job — outdates every open query that reads `Period`, and each one reads again inside its own page, as
  that page's user and tenant. A save of a child entity counts as its aggregate.
- **Read again when asked.** `Periods.Reload()`.
- **Read again on an event.** `.On<E>()` reads again whenever an `E` is published, `.On<E>(e => …)` when the filter
  says so, and the calls chain:

  ```csharp
  private Query<IReadOnlyList<Job>> Jobs => Query(ct => board.Mine(ct))
      .On<JobStarted>()
      .On<JobEnded>(e => e.Owner == Me);
  ```

### Shared across a tenant's sessions when it depends only on the tenant

A query whose read depends on nothing but the tenant — it reads no member of the component, nothing about the user
(`Current.Principal`, `User.Current`, a service it was handed), no clock and no chance — is read **once per tenant**
for every open page of that tenant, not once per session:

```csharp
private Query<Dictionary<string, double>> Stocks => Query(() => CurrentStocks.Of());
```

A save of a `Fueling` then reads it once, and every open page of that tenant shows the new figures; a page that asks
while the read is on its way waits for that same read. Nothing changes at the call site: the source generator follows
the read through the methods it calls and shares it only when it can prove all of that. Anything it cannot follow — a
service, an interface, a delegate, a library outside the BCL, EF Core and Rask's data — keeps the query the session's
own, as is any query with a key. A result is never handed to another tenant (or another culture), a failed read is
handed to the pages waiting for it but kept by none, and a tenant's result is dropped once no open page holds it.
Every page gets the same instance of the rows: read them, do not change them in place.

A read nobody waits for any more — the component left the page, or another question took its place — is cancelled down to the
database. That is no error: it ends in an `OperationCanceledException` on every provider, and nothing is logged above Debug.

The lambda may return the rows (`Func<T>`), a task of them (`Func<Task<T>>`, `Func<CancellationToken, Task<T>>`), or
a read face (`Order.Where(…)`, `Order.All.Select(…)`), which is run for you. A method group is the same query:
`Query(Read)` is keyed and read again exactly as `Query(() => Read())` — the generator follows `Read`'s body.

What a query says:

| Member | |
|---|---|
| `Data` | The rows, or the previous key's rows while the new ones load, or `default` before the first land. |
| `State` | `Loading`, `Loaded<T>` or `Failed` — below. |
| `IsFetching` | A read is under way, the first or a later one. |
| `await Periods` | The rows, once read. |

`State` is one case at a time:

```csharp
Periods.State switch
{
    Loading => P["Loading…"],
    Failed => P["The periods could not be read."],              // no rows at all: tried three times, except a refusal or a missing row
    Loaded<List<Period>> rows => Ul[rows.Data.Select(p => Li[p.Name])],
}
```

`Loaded<T>` says two things more: `IsPlaceholder`, that these are the previous key's rows, and `Error`, why the last read failed
when the rows from before it are still shown.

On the server the first paint waits for a query with nothing to show yet, so the page arrives with its rows; after
that a read never blocks a render.

### Where a query is read

A query is read in `Render` and in what `Render` calls. **A read straight from `Render`** — `await Period.Where(…)` or
`Period.Find(id)` in a component's render path — is **RASK260**, and its code fix extracts it into a query member.
Lifecycle hooks (`OnMount`, `OnUpdated`, …) and event handlers may read directly: they run once, not every render.

## A command

`Command(…)` is a query's pair: it wraps a write so the screen can show it.

```csharp
private Command Close => Command(() => Periods.StartClosing(Id, version));
private Command<PeriodId> Delete => Command((PeriodId id) => Period.Delete(id));
private Command<OrderId, Label> Print => Command((OrderId id) => Labels.Print(id));
```

| Member | |
|---|---|
| `Run()` / `Run(arg)` | Runs it. A button takes the command itself, `.OnClick(Close)`, and a form one over its request, `.OnSubmit(Save)`. |
| `State` | How the last run stands: `Idle`, `Running`, `Done`, `Refused` or `Faulted`. |
| `IsRunning` / `IsRunning(arg)` | It runs now — for this row's argument. |
| `OnSuccess(…)` | What follows a run that succeeded, handed its answer when it has one. |
| `Reset()` | Forgets the last run: `Idle` again. |

`State` is one case at a time, and the compiler knows them all:

```csharp
Close.State switch
{
    Refused no => Ui.Callout.Danger.Role("alert")[no.Sentence],      // the app's rules said no, in a sentence for the reader
    Faulted => Ui.Callout.Danger.Role("alert")["It did not work."],  // a fault of the program: the log has it
    Idle or Running or Done => null,
}
```

`Running<TArg>` holds the argument and `Done<TResult>` the answer. A form's submit and what follows it, in two members:

```csharp
private Command<Driver.CreateRequest, Driver> Save => Command((Driver.CreateRequest r) => Driver.Create(r))
    .OnSuccess(driver => Routes.DriverPage(driver.Id).Go());

Ui.Form.Model(Model).OnSubmit(Save)[r => [ … ]]
```

**A command runs once at a time for each argument.** A second `Run(id)` while the first is on its way joins it: the write is
made once, and both calls end as it does. Runs for different arguments go beside each other, and `State` tells of the last one to begin.

A refusal (`throw UnprocessableContent.Of(Problem.Whole("…"))`, or `UnprocessableContent.When(problems)`, in the aggregate) is shown as a toast with its sentence, as from any handler. A save the
command makes reads the queries over what it wrote again by itself — there is nothing to invalidate.

A lambda written straight into a handler (`.OnClick(() => Period.Delete(id))`) is the same thing without a name: it
has no state to show, and it runs for every press.

## Try it

Every shape above on one small page. The parcel list is a query keyed by the URL's `?page=` — watch the address bar —
and keeps the previous page on screen while the next one loads. **Details** reads nothing until you pick a parcel. The
contents search is a query keyed by the box. Each **Ship** button runs one command for its row: it disables itself
while it runs. The parcels live in an in-process store, not an aggregate, so the ship reads the page and the picked
parcel again with `.Reload()`; over an aggregate the save would do it by itself.

<!-- demo:query-parcels -->

## Diagnostics

| Id | When | Fix |
|---|---|---|
| RASK260 | A data read in `Render`, or in a member `Render` calls. | Extract it into a `Query(…)` member. |
| RASK261 | An aggregate's method called on an instance from a component. | Write through the entry (`Period.StartClosing(id)`). |
| RASK262 | A write inside a `Query(…)` lambda. | Move it into a `Command(…)`. |
| RASK263 | An `On(E)` handler whose body only reloads a query. | `.On<E>()` on the query. |
| RASK264 | A `Query(…)` or `Command(…)` lambda reads a local or a parameter of the member it is in. | Read a member instead, so it is part of the key. |
| RASK265 | `.On<E>()` with an `E` that is not an event. | |

See [diagnostics.md](diagnostics.md).

## From the old shapes

| Before | After |
|---|---|
| `Query<T> X => field ??= QueryClient.Query(new GetX(Id));` | `Query<T> X => Query(() => …read…);` |
| `QueryClient.Query(QueryKey.For<Order>(), () => input, (i, ct) => …)` | `Query(ct => …reads input…)` |
| `QueryClient.Command<ShipOrder>(key: id)` | `Command<OrderId> Ship => Command((OrderId id) => Order.Ship(id));` + `IsRunning(id)` |
| `QueryClient.Invalidate<GetOrders>()` | nothing — the save does it |
| `QueryClient.Subscribe<E>()` + `On(E e) => X.Reload()` | `.On<E>()` on the query |
| `new QueryOptions { KeepPreviousData = true }` | the default |
| `AddRaskQuery()` | nothing |
