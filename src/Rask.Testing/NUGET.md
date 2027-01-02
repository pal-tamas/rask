<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Testing

Test a Rask app the way a person uses it — no browser, no server, no WebSocket. Rendered.Visit("/products/new") opens a URL through the real router, and page.Type("Tea").Into("Name"), page.Click("Save") and page.Shows("Saved") find fields by their label and buttons by their text. Rendered.Render(component) renders one component whose Html reflects the current state; page.On("#save").Click() drives one element and Invoke(id) dispatches a handler by its data-rask-on-* id, each returning the re-rendered HTML. Mail.Fake(), Jobs.Fake(), Cache.Fake() and Clock.Fake() stand in for a battery or the clock for one test. Wraps Rask.Core's live-render + handler-dispatch seam. Reference from your test project; Rask.Core comes transitively from your app's Rask.Server / Rask.Wasm.

The base of a test of a component or a page. It draws the markup without a browser and without a server, clicks in it, and reads what it shows.

```csharp
using Rask.Testing;
using Xunit;

public sealed partial class Counter : Component
{
    private int _count;

    protected override Component? Render() => Button.OnClick(() => _count++)[$"Count: {_count}"];
}

public sealed partial class CounterTests : ComponentTest
{
    [Fact]
    public async Task A_click_counts_up()
    {
        var page = Render(Counter);

        await page.On("button").Click();

        Assert.Contains("Count: 1", page.Html);
    }
}
```

`rask new` writes a test project with a first test. A test class derives from this and is `partial`, so a component of the app is there by its name. A test's name is a sentence that says what holds.

| What you test | How |
|---|---|
| a component | `Render(Counter)`, on this page |
| a page of the app | `Visit("/products")`: [like a person](https://rask.sh/docs/testing-pages/) |
| an aggregate | on [a database of the test's own](https://rask.sh/docs/testing-data/) |
| a rule that refuses | `Test.Refuses`: [refusals](https://rask.sh/docs/testing-refusals/) |
| what only a browser shows | [in a real browser](https://rask.sh/docs/testing-e2e/): few of these, they are slow |

`page.On("button")` finds one element by a CSS selector and sends it an event: `Click()`, `Input("Ada")`, `Change("42")`, `Submit()`. `page.Html` is the markup now. Of what a component loads by itself, `page.Shows("2 orders")` waits until it is there.

## What a component asks for

Hand it the services it takes: `Render(Copier, TestServiceProvider.With<IClock>(clock))`. `TestJSRuntime` stands for the browser's scripts and records each call; `TestFileBackend` holds the files a reader would have picked.

## The common mistake

`Task.Delay` before looking. It is too short on a slow machine and wasted on a fast one: `page.Shows(…)` waits for the text, and `await page.Settled()` for everything the page has begun.

More guides of this package:

- [Testing a refusal](https://rask.sh/docs/testing-refusals/)

## Install

```sh
dotnet add package Rask.Testing
```

The whole guide: https://rask.sh/docs/testing/
