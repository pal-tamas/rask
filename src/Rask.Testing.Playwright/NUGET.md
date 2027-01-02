<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Testing.Playwright

Browser tests for a Rask app. RaskSite<Program> starts the app's own build as a process of its own on a free port, over a database of its own, waits for its health check, and hands out pages in one shared Chromium — signed out, or await site.SignedIn(site.Admin), signed in once and reused. await site.Walk("/orders") opens a page and fails on a console or page error, a failed request, a not-found or forbidden answer, a dropped connection, or a page wider than a phone; RaskSite.Pages<Program>() lists every page the app's route table can open without a value, for a walk-every-page test. await site.Journey("Orders", site.Admin) runs a flow as named steps that stop at the first failure and keep its trace, screenshots and HTML; a site's Arrange writes its data through the app's own entries on the app's database (site.Database<TContext>()) before the first page; Listbox, Controls, page.Fill/Submit, page.Rows and page.AsPhone drive Rask's kit as a person does. await page.WaitForRask() waits until a page has settled: every event answered and its render on the page, every navigation landed, the connection open, what was typed sent — no sleeps, no DOM-quiet windows. The Rask answer to Laravel Dusk.

Your app, running for tests in a real browser, with a database of its own. For what only a browser shows: styles, focus and keys, a live connection that breaks, a phone's width.

```cs
using Rask.Testing;

[assembly: AssemblyFixture(typeof(RaskSite<Program>))]

public sealed class EveryPageTests(RaskSite<Program> site)
{
    public static TheoryData<string> Pages() => [.. RaskSite.Pages<Program>().Without("/logout")];

    [Theory]
    [MemberData(nameof(Pages))]
    public Task Every_page_opens_whole(string path) => site.Walk(path).As(site.Admin);
}
```

The app is the build your test project references; it starts when the first test needs it and is removed at the end. The browser is fetched once. Every test has a page of its own, and `site.SignedIn("ann")` hands one with her signed in.

`site.Walk(path)` opens a page and fails on whatever is wrong with it: an error in the console, a request that failed, a connection that closed, something wider than a phone. That one test over all pages finds most of what breaks.

## A flow

A journey is what one person does, in named steps on one page. It stops at the first that fails and keeps a picture, the page and a trace of it under `TestResults/E2E`. Write one for each thing the app must never lose, not one for each page.

```cs
await using var journey = await site.Journey("Orders", site.Admin);
var page = journey.Page;

await journey.Step("adds a product", async () =>
{
    await page.GotoAsync(Routes.ProductCreate());
    await page.Fill(("Name", "Tea"), ("Price", "3.50"));
    await page.Submit();
    await Controls.Said(page, "Tea saved.");
});
```

What a journey needs to be there is written in the site's `Arrange`, through the aggregates' own methods.

## The common mistake

Looking at the page right after `ClickAsync`. The click is over before the app has answered: `await page.WaitForRask()` waits until the answer is drawn. The calls of a journey do it themselves.

## `RaskSite`

| | |
|---|---|
| `.Database()` | The app's database as the app itself opens it, for a test to arrange data through the app's own entries — or to read what a page wrote: `await using var database = await site.Database<ShopContext>();` then `await Order.Place("A-1");`. Its schema is made from the model when the database has none yet. |
| `.Journey(string name)` | A journey through the app, signed out: a browser context of its own, one page, named steps — `await using var journey = await site.Journey("Checkout");`. |
| `.Journey(string name, string user)` | A journey through the app signed in as `user`, from the shared sign-in `SignedIn` keeps: `await using var journey = await site.Journey("Orders", site.Admin);`. |
| `.Host` | The app's built assembly, which `dotnet` runs. |
| `.ContentRoot` | The folder the app runs in — its `appsettings.json` and `wwwroot`: the app's project folder for a build. |
| `.Environment` | The app's environment variables, over this process's own. A `null` value removes one. ASP.NET reads `Rask__Section__Key` as the setting `Rask:Section:Key`. A connection string named here, or in this process's own environment, is the app's: the SQLite file in `Folder` is only for one named nowhere. |
| `.HostLog` | A file the app's output is appended to as it writes it, line by line, so what it said survives a run cut short; `null`, the default, for none. `Log` and `Said` answer either way. |
| `.Health` | The path the site waits on until it answers with a success status. A `RaskApp` answers at `/health`. |
| `.StartWithin` | How long the app may take to answer `Health`: three minutes, for a cold start on a busy machine. |
| `.Admin` | The administrator's name. Signing in through Rask.Auth (no `SignIn` of the app's own) — its API, or the `/login` and `/register` pages `rask new` writes — the site registers this account first, with the app's one-time token, so it is the account that claims the app. |
| `.Password` | The password every account the site signs in with uses: a new one each run, unless the app's test data says otherwise. |
| `.SignIn` | How the app signs a person in, for an app that signs in neither through Rask.Auth's API nor through the pages `rask new` writes: the page is blank, and the sign-in is done once it returns. `site.SignIn = async (page, name) => { await page.GotoAsync("/login"); … };` |
| `.Contexts` | What every browser context the site opens starts from — the viewport, the locale, the time zone: `site.Contexts.Locale = "hu-HU";` |
| `.SignInPage` | Where the app sends a visitor to sign in: `/login`, as Rask.Auth does. A walk signed in that lands there fails — the sign-in did not hold. |
| `.Patience` | How long every wait of a test may take before it fails: a page's load, a click's actionability, `Settled`, `Rows`, `Submit`, `Said`, a locator's `WaitFor` — one setting, so no call carries a timeout of its own. One minute, for a busy CI machine. Read when a browser context opens: set it before the first page. |
| `.PhoneWidth` | The width a walk checks the page fits, in CSS pixels: 390, a phone held upright. |
| `.Folder` | The run's own folder: the app's database files and mail. Deleted with the site. |
| `.Address` | Where the app listens, `http://localhost:{port}/`. Every page the site opens resolves a relative URL against it. |
| `.Log` | Everything the app has written so far, standard output and error together. |
| `RaskSite.Pages()` | The pages of the app `TProgram` is in, for a test that walks every one. |
| `.Said(string text)` | Whether the app has written `text` since it started — a warning it should have given. |
| `.Start()` | Starts the app, once, waits until it answers `Health`, and runs `Arrange`. Every page the site opens calls it. |
| `.SignedOut()` | A new page, signed out, in a browser context of its own. |
| `.SignedIn(string name, bool fresh)` | A new page signed in as `name`, in a browser context of its own. The first one signs in; every later one starts from that sign-in's cookies — once the app still answers them as signed in: a sign-in a test ended (signed out, its session gone) is replaced by a new one, so no test can sign the others out. |
| `.Context(string? storageState)` | A new browser context on the app, started from `Contexts`, every relative URL resolved against `Address` — for a test that opens its pages itself. Starts the app first. |
| `.Walk(string path)` | Opens `path` and fails on anything wrong with it: an answer that is not a success (the not-found page, the forbidden one), a console or page error, a request to the app that failed or answered 400 or worse, a connection opened twice or closed, the error overlay, and a page wider than `PhoneWidth`. |
| `.Watch(IPage page)` | Watches `page` from now on for a console error, an error it throws, and a request to the app that failed or answered 400 or worse. |
| `.DisposeAsync()` | Ends the app and every process it started, closes the browser, and deletes `Folder`. |

## `Journey`

| | |
|---|---|
| `.Context` | The journey's own browser context. |
| `.Page` | The journey's page, opened in [`Context`](https://rask.sh/docs/context/). |
| `.Problems` | Every page error and every answer of 400 or worse the journey's pages met so far, tolerated ones too. |
| `.Console` | What the journey's pages wrote to their consoles so far. |
| `Journey.Start(IBrowserContext context, string name)` | Opens a journey named `name` in `context` — one the site opened, signed in or not: tracing, and one page. `site.Journey(name)` opens the context too. |
| `.Tab()` | Another page of the journey's context — a second tab — watched as the first is. |
| `.Watch(IPage page)` | Watches `page`, a page opened outside the journey (another person's), as the journey's own: its errors and failed answers count against the step that meets them, and its context is traced from here on. |
| `.Step(string step, Func<Task> body)` | Runs one step. A step that throws, or in which a page meets an error or an answer of 400 or worse, ends the journey there: the failure names the step and the folder its trace was kept in, and no later step runs. |
| `.Step(string step, Func<Task> body, Func<string, bool> tolerated)` | Runs one step that expects some failed answers: `tolerated` says which problems — `"404 …"`, `"page error: …"` — do not fail it. |
| `.DisposeAsync()` | Stops tracing — keeping nothing, once every step passed — and closes the journey's context. |

## Install

```sh
dotnet add package Rask.Testing.Playwright
```

The whole guide: https://rask.sh/docs/testing-e2e/
