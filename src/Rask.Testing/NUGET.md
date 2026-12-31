# Rask.Testing

Unit-test [Rask](https://github.com/pal-tamas/rask) components — render a component to HTML, invoke its
event handlers, and assert on the re-rendered markup. No browser, no server, no WebSocket.

```csharp
namespace Shop.Tests;

// Markup is written in a component, a test or a mail: a test derives from ComponentTest and is partial, as a
// component is, so your components are in reach by name, as they are in markup.
public sealed partial class CounterTests : ComponentTest
{
    [Fact]
    public async Task Clicking_increments()
    {
        var page = Render(Counter);
        Assert.Contains("Count: 0", page.Html);

        await page.On("button").Click();     // dispatch the button's click handler + re-render
        Assert.Contains("Count: 1", page.Html);
    }
}
```

## A feature test

For a test about a feature rather than one component, open the app at a URL instead. `Visit` goes
through the real router, and the verbs read as what a person does:

```csharp
[Fact]
public async Task Saving_a_product_shows_it_in_the_catalogue()
{
    var page = Visit("/products/new", services);

    await page.Type("Tea").Into("Name");
    await page.Click("Save");

    page.Shows("Product saved");     // waits for async work, up to page.Patience (5 s)
    page.IsAt("/products");
}
```

A field is found by the text beside it — its label, then its placeholder, then its `aria-label` — so a
test fails when the screen breaks, not when the markup is rearranged. `.In("region")` narrows a word that
appears more than once, and a lookup that finds nothing or too much throws a `PageException` naming what
it did find.

## API

`ComponentTest` gives a test its calls; each returns a **`Rendered`** (or `Rendered<T>`), which carries the verbs below.

- **`Visit(url, services?)`** → a `Rendered` at that URL, routed. Its verbs: `Type(text).Into(field)`,
  `Pick(option).From(field)`, `Check(label)`/`Uncheck(label)`, `await Click(text)`, `Shows(text)`,
  `DoesNotShow(text)`, `IsAt(path)`.
- **`Pressed.Never(typeof(App).Assembly)`** → what the whole run left untouched: the handlers a page drew and no test
  pressed, by file and line, and the endpoints none asked for. Ask it in a test that runs after the others.
- **`Render(component, services?)`** → a `Rendered<T>`. Renders the component with its
  event handlers wired; pass an `IServiceProvider` when the component constructor-injects services.
- **`Render(factory, services?)`** → a `Rendered`; same, but the factory runs on **every** render, so the tree is
  rebuilt from your current state each time. Use it whenever a re-render should see changed props:
  `Render(() => Form.Model(model)[Input.Bind(() => model.Name)])`. The `component` overload renders one fixed
  instance, so a tree you build at the call site keeps the values it was built with.
- **`RenderDocument(app, services?)`** — renders the component the way a host does, with the whole
  document composed around it, so you can assert on the **page**: the doctype, `<html lang>`, the `<head>`
  every mounted component contributed to, `<body class>`. `Render` adds no markup of its own, which is what
  keeps an assertion about a component from quietly becoming one about a page — reach for this only when
  the page is the thing under test.
- **`.Html`** — the current markup, reflecting the latest state.
- **`.Shows(text)`** / **`.Shows(html => …)`** — re-renders until the page shows the text (or the markup
  satisfies the condition), waiting up to `.Patience` (5 s by default); throws a `PageException` carrying
  what the page does show. Synchronous — no `await`. Use it for a component that loads in `OnMount`:
  `Render` mounts it, but the load completes on a continuation, so the result is not in the markup yet
  when `Render` returns.
- **`await .Settled(timeout?)`** — waits until every `OnMount`/`OnUpdated` still running and every query read
  still out is back and rendered (the work of what it mounted too) — no polling. A page that starts nothing is
  settled at once; past `timeout` (`.Patience` when null) a `PageException` names the stalled work.
- **`.On(selector)`** — drive one element: `.Click()`, `.Input(value)`, `.Change(value)`, `.Submit(form?)`,
  `.Files(...)`, `.Raise(domEvent, json?)`. Each dispatches and re-renders; returns the new `Html`.
- **`.Invoke(handlerId, json?)`** — dispatch a handler by id (optionally with a JSON event payload like
  `"{\"value\":\"hi\"}"` for an input) and re-render; returns the new `Html`.
- **`.Publish(e, …)`** — hand published events to the page's listeners (a component's `On(E e)`) as a live page
  hears them: one batch, one render; held until commit inside `Db.Transaction`. Returns the new `Html`.
- **`.HandlerId(domEvent)`** — the handler id wired to `"click"`/`"input"`/`"change"`/`"submit"`/…
- **`.Attr(name)`** — the first `name="…"` attribute value in the current `Html`.
- **`.HandlerIds(domEvent)`** / **`.Attrs(name)`** — every match, in document order. Index these to target
  one of several same-event elements: `await page.Invoke(page.HandlerIds("click")[1])`.

### Finding elements

`.Find(selector)` returns the element, so an assertion can say *which one* rather than substring-matching
the whole page — which is brittle against exactly the attribute-order invariant the framework pins.

```csharp
var badge = page.Find("#items li.selected .badge");
Assert.Equal("7", badge.TextContent);

Assert.Equal(["3", "7"], page.FindAll(".badge").Select(b => b.TextContent));
Assert.Equal("7 shipped", page.TextOf("#items li.selected"));   // whitespace collapsed
page.TestId("refresh");                                          // [data-testid="refresh"]
```

`.Find` throws when there is **no** match *and* when there is **more than one** — a test that silently
took the first of several keeps passing after somebody adds a second. Use `.FindAll` when several are the
point, and `.Exists(selector)` for presence.

**The selector is a documented subset**, and anything outside it throws rather than quietly matching
nothing: `tag`, `*`, `#id`, `.class`, `[attr]`, `[attr="v"]`, `[attr^="v"]`, `[attr$="v"]`, `[attr*="v"]`,
`:has-text("…")`, and the descendant and `>` combinators. For anything else, give the element an id or a
`data-*` attribute — the test reads better for it too.

### Driving one element

```csharp
await page.On("#save").Click();
await page.On("#name").Input("Ada");
await page.On("form#signup").Submit();
await page.On("#search").Raise("keydown", "{\"key\":\"Enter\"}");   // event data the verbs don't carry
```

`.HandlerId(domEvent)` returns the **first** match in the document and `.HandlerIds` is indexed by
position — so adding an unrelated button above the one under test silently re-points the assertion and the
test keeps passing. `.On(selector)` names the element instead. (It's a handle rather than a
`Click(selector)` overload because `page.Click("Save")` already finds a button by the text a person reads.)

### Fakes for the things a component needs

- **`TestDownloadSink`** — an `IDownloadSink` that records what a component staged. `Download.File`
  refuses to run without one and tells you to "register a fake"; this is that fake. Assert on
  `.Staged` (`FileName`, `ContentType`, `Bytes`, `.Text`).
- **`TestFileBackend`** — an `IBrowserFileBackend` serving files a test staged in memory, so an `OnFiles`
  handler can be tested at all. Stage with `.Add("notes.txt", "hello")`, register it, then
  `page.On("#picker").Files(file)`. The handler gets real files: `OpenReadStream()` returns the bytes
  and `maxAllowedSize` is enforced as the real backends enforce it. **Without a backend registered the
  handler is handed an empty list** — it still fires, so a test can pass while proving nothing.
  `.FormPayload(field, …)` covers a file inside a submitted form; `.Released` records the framework's
  release call.
- **`TestServiceProvider`** — a minimal `IServiceProvider` for handing a component the one or two services it
  resolves: `TestServiceProvider.With<IBrowserFileBackend>(files)`, or `.Add(...).Add(...)` for several. Exists
  because `Render` takes an `IServiceProvider` and this package depends on no DI container.
- **`TestRoute.At("/search?q=hello%20world")`** — a `RouteState` at a URL, query string parsed and
  decoded, repeated keys kept. Hand it (and a `TestDownloadSink` as `IDownloadSink`) to the page through its
  provider, and a handler's `Go.To`/`Go.With`/`Download.File` runs against them, so a component that
  navigates or downloads on click can be unit-tested at all.
- **`CapturingDiagnostics.Install()`** — captures the framework diagnostics raised while it is installed,
  so you can assert that a swallowed fault happened (or that none did). Swallow-and-log is the framework's
  designed behaviour for navigate faults, JS dispatch faults and faulted async lifecycle hooks, and
  without this there is no supported way to see them. Safe under xUnit's default parallelism: several
  captures can be installed at once, every one of them sees every diagnostic, and disposing one never
  unhooks another — so they may be disposed in any order. Because concurrent captures share the events,
  a test asserting on a *count* should filter to what it provoked (`OfCategory(...)`) rather than assert
  over everything captured.
- **`.TryInvoke(handlerId, json?)`** — dispatch only if the id is still live; returns `false` rather
  than throwing, so you can assert a handler is gone.
- **`.Instance`** — the component object you passed in, for asserting its state directly.
- **`.Render()`** — re-render after mutating external state the component reads.
- **`TestJSRuntime`** — an `IJSRuntime` that records calls and returns canned values, for components that
  inject `IJSRuntime`. Register it in the provider, then assert with `.ArgsFor(id)` / `.Calls` /
  `.CallCount(id)`; configure with `.SetResponse(id, value)` / `.SetException(id, ex)`. An unconfigured
  call returns `default`; a call configured with the **wrong type** now throws and names both types,
  rather than also returning `default` — `SetResponse("getCount", 1)` against `InvokeAsync<long>` used to
  hand back `0`, indistinguishable from "not configured".
- **`Test.EditContextProbe(capture)`** — placed inside a `Form`'s children, hands you the form's
  `EditContext` so you can assert validation state (`GetValidationMessages`, `IsModified`, `IsValidating`)
  that never appears in the markup.

## Install

Reference from your **test project**. `Rask.Core` comes transitively from the app under test (via its
`Rask.Server` / `Rask.Wasm` reference), so you don't reference it directly.

```
dotnet add <YourApp>.Tests package Rask.Testing
```

See the [testing guide](https://rask.sh/docs/guides/testing/) for forms,
validation, and DI examples.
