# Routing

Rask routing is declaration-driven and source-generated. A routable component carries a `[Route]` attribute
naming the URL it answers; a module initializer (emitted by the `RoutesGenerator`) registers it at startup, and the `Router` in your `App` tree matches
the current URL against the registry and renders the matching page. The same generator also emits a **type-safe URL
builder** for every route — `Routes.OrdersPage(…)` — so links and navigation never carry stringly-typed paths that rot.

These APIs live in `Rask.Core.Routing`, which a `rask new` app already has in `GlobalUsings.cs`. A hand-wired
project or a component library adds it itself:

```csharp
using Rask.Core.Routing;
```

In a Web SDK project without it, `[Route]` finds ASP.NET's `Microsoft.AspNetCore.Routing.Route` class instead
and the build stops with `CS0616: 'Route' is not an attribute class` — the fix is the line above. A hand-wired host
puts it in the page files rather than in a global using when it also has MVC controllers: their `[Route]` is
`Microsoft.AspNetCore.Mvc.RouteAttribute`, and both in scope is CS0104 (see [moving an existing app onto Rask](#moving-an-existing-app-onto-rask-a-page-at-a-time)).

See also: [lifecycle.md](lifecycle.md) for hook timing on routed pages, [authentication.md](authentication.md) for
auth gating, and [diagnostics.md](diagnostics.md) for the routing analyzers (RASK003–RASK013, RASK241–RASK243).

## Registering routes

Put `[Route]` on a component. That's the whole registration:

```csharp
[Route("/about")]
public sealed partial class AboutPage : Component
{
    protected override Component? Render() => H1["About"];
}
```

The template is read **at compile time** — it builds the route table and the typed URL helpers below. Being an
attribute argument, it is constant by construction: a literal, a `const`, or constant concatenation all work, and
nothing computed can be written there at all. Carrying `[Route]` is also what makes a class a valid target for
`[RouteParam("x")]`/`[QueryParam]` ([RASK009](diagnostics.md#rask009)/[RASK010](diagnostics.md#rask010)).

### One page, several URLs

`[Route]` is repeatable, which is how a page answers more than one URL — an old path kept alive after a rename, or
one screen whose sub-states are their own links:

```csharp
[Route("/todos")]
[Route("/todos/new")]
[Route("/todos/{Id}/edit")]
public sealed partial class TodosPage : Component
{
    public TodoId? Id { get; set; }
}
```

Every template is matched by the router and renders the same page. The **first one declared is canonical**: it is
what `Routes.TodosPage(...)` formats, so a generated link can never drift onto a path you
meant to keep only for old bookmarks. Read the current URL from `RouteState` to tell the states apart. Under a
`[ParentRoute]`, each template composes onto the parent's first template rather than every combination of the
two.

Routes use Blazor-style `{Param}` placeholders and optional segments (`{Name?}`). **A segment fills the property of its
own name, and that property's type is what the segment must be** — there is no attribute and no `{id:int}` constraint
to write (a constraint is [RASK241](diagnostics.md#rask241)). **A segment that is not its property's type does not
match**: `/users/abc` and `/users/99999999999999999999` are not `/users/{Id}` over an `int Id`, so the next route is
tried and the [not-found page](#not-found-and-auth-gating) answers — with a 404 on a first request — when none takes it:
`/on/2026-13-45` is not a `DateOnly`, and `/drivers/new` is not a `DriverId`, so `[Route("/drivers/new")]` and
`[Route("/drivers/{Id}")]` live side by side. A number is read as .NET reads it, culture-invariant: `007` and `+5` are numbers, `1,000` and
`1.5` are not an `int`. A `bool` reads `true`/`false` in any case and `1`/`0` (as Laravel's `boolean` rule
does) — never `on`/`off` or `yes`/`no` — and a generated URL always writes `true`/`false`. The generator validates the template at compile time:

- A malformed template raises [RASK003](diagnostics.md#rask003).
- A segment with no property of its name raises [RASK004](diagnostics.md#rask004).

A route only matters once a `Router` is somewhere in the tree to match against it. The standard place is the page
root (`App`):

```csharp
public sealed partial class App : Component
{
    // The root renders into <body> — Rask composes the document around it.
    protected override Component? Render() =>
        Router;                   // matches RouteState.Path and renders the page
}
```

`Router` matches `RouteState.Path`, builds the route chain, instantiates each page via DI, binds URL pieces to
properties, and fires the page lifecycle. A class of your own a page asks for in its constructor is registered for you
([app services](getting-started.md#app-services)).

### Type-safe URLs — `Routes.SomePage(...)` and its `.Go()`

Each page gets one generated method on the project's [`Routes` class](#one-routes-class-per-project), building the
page's `RouteUrl`. Its parameters mirror the route's bound properties; `.Go()` on the result navigates there:

```csharp
[Route("/")]
public sealed partial class HomePage : Component
{
}
// → Routes.HomePage()        a RouteUrl for "/"
// → Routes.HomePage().Go()   navigates there

[Route("/users/{Id}")]
public sealed partial class UserPage : Component
{
    public required UserId Id { get; init; }
}
// → Routes.UserPage(UserId Id)  — the path param is a required argument, of the property's type
```

A `[QueryParam]` property is an optional argument after the path's, whatever its type, and **a query argument
that is not given is not written**. Its key is the property's name in camelCase:

```csharp
[Route("/orders")]
public sealed partial class OrdersPage : Component
{
    [QueryParam] public int Page { get; set; } = 1;
    [QueryParam] public OrderSort Sort { get; set; }
}
// Routes.OrdersPage()                              → /orders                 (the page shows Page = 1)
// Routes.OrdersPage(Page: 3)                       → /orders?page=3
// Routes.OrdersPage(Page: 1)                       → /orders?page=1          (given, so written — nothing is compared)
// Routes.OrdersPage(Page: 3, Sort: OrderSort.Due)  → /orders?page=3&sort=due
```

A [list](#a-list-is-the-key-repeated-with-) is its key repeated with brackets, one pair per element, and an
empty one is left out like an ungiven argument: `Routes.FleetPage(Drivers: ["ada", "theo"])` →
`/fleet?drivers%5B%5D=ada&drivers%5B%5D=theo` (`drivers[]=ada&drivers[]=theo`), `Routes.FleetPage(Drivers: [])` →
`/fleet`.

A key left out lands on [the property's initializer](#route-and-query-parameters), so the link to a list is
its clean address and only a link that says a page carries one.

Use the route where a link's target belongs and `.Go()` where a handler navigates:

```csharp
NavLink.Href(Routes.UserPage(Id: id))["View user"];
Button.OnClick(() => Routes.UserPage(id).Go())["View user"];
```

`.Go()` hands back a step that overwrites the current history entry instead of pushing a new one
(`Routes.UserPage(id).Go().Replacing()`). It is called from an event handler, or from a page's lifecycle hook to
[send the reader on](#redirecting-from-a-lifecycle-hook). A route handed to `Go.To` — which takes a raw path — is
[RASK243](diagnostics.md#rask243); its quick-fix writes the `.Go()`.

> **`NavLink`, not `A`, for anywhere in your own app — and never a `target` on one.** The runtime intercepts
> clicks on `a[data-rask-nav]`, which `NavLink` writes — as do the kit's `Ui.Button.Href` and `Ui.Link.Href`
> when they are handed a generated route rather than a string ([UI kit](ui-kit.md#buttons-and-links-that-go-somewhere)). An
> `A.Href("/orders")` renders a perfectly valid link that the browser handles itself: a full document
> navigation that downloads and boots the whole app again, discarding every piece of client state on the way.
> Nothing warns you, because nothing is wrong with the markup — the link works, it is just not client-side.
> `target="_blank"` has the same effect from the other end: interception deliberately skips a link with a
> target, because the reader asked for a new browsing context. Reserve both for URLs that genuinely leave the
> app. This is worth being blunt about because it cost the framework's own site every internal link on its
> front door, and the symptom — a boot screen and a re-render on a link that "works" — reads as a
> performance problem rather than a markup one.

`RouteUrl` is a small `readonly record struct` carrying `Path` and an optional `QueryString`. It converts implicitly
to and from `string`, so you can pass it straight to `NavLink`, `Ui.Button.Href`, or anywhere a path string is
expected; when you do want the string, the implicit conversion (or `.ToString()`) gives it to you.

Path and query values are formatted invariantly, so an `int`, `Guid`, `DateOnly`, typed id, etc. round-trips
correctly without a manual `.ToString()`; an enum is written as its member's name in camelCase (`descending`).

### One `Routes` class per project

The generator writes **one** `Routes` class, in the project's root namespace (`RootNamespace`, else the assembly
name), so code anywhere under it reaches every page with no `using` — a page in `Features.Shared` links to the
one in `Features.Home` directly:

```csharp
// before: Routes was per-namespace, so another folder needed an alias
using HomeRoutes = MyApp.Features.Home.Routes;
NavLink.Href(HomeRoutes.HomePage())["Home"];

// after: one Routes for the whole project
NavLink.Href(Routes.HomePage())["Home"];
```

A page whose type name is unique in the project is a flat method (`Routes.ProductPage(id)`). Pages that share a
type name nest under the folders that tell them apart — `Features.Admin.HomePage` and `Features.Shop.HomePage`
become `Routes.Admin.HomePage()` and `Routes.Shop.HomePage()`, and one whose namespace is the part they share
stays flat. A page named like one of those folders (a page called `Admin` beside `Routes.Admin`) cannot be
emitted and raises [RASK097](diagnostics.md#rask097).

> The generated `Routes` class and component chain symbols do not exist until the generator runs. If the
> IDE flags them as undefined, run `dotnet build` once and reload the solution.

For one page that has to answer more than one URL, repeat `[Route]` (see above): the first is the canonical URL
the helpers build, the rest are alternates the router matches.

## Route and query parameters

A **path segment** fills the property of its own name, with no attribute; `[QueryParam]` binds a **query-string**
value, under the property's name in camelCase:

```csharp
[Route("/users/{Id}")]
public sealed partial class UserPage : Component
{
    public required UserId Id { get; init; }          // /users/42     → Id = 42
    [QueryParam] public UserTab Tab { get; set; }     // ?tab=profile  → Tab = UserTab.Profile

    protected override Component? Render() => Span[$"User #{Id} — {Tab}"];
}
```

A name is written only where it differs from the property's: `[RouteParam("id")] public UserId UserId`,
`[QueryParam("q")] public string? Search`. A name that is the property's anyway — in any case — is
[RASK242](diagnostics.md#rask242), and its quick-fix drops it.

**Supported types.** A bound property must be `string`, an enum, or implement `IParsable<T>` (covers `int`, `long`,
`double`, `bool`, `Guid`, `DateOnly`, `DateTime`, your own `IParsable<T>` types, and a
[typed id](domain.md#strongly-typed-ids) — `public readonly partial record struct VehicleId(int Value);` — which Rask
makes one). An enum is written and read as its member's name in camelCase — `[QueryParam] SortDirection Dir` is
`?dir=descending` — in any case, and a word it does not know is read as absent. A
[`DateRange`](domain.md#ranges-of-days-daterange) — or a range derived from it — is a query parameter written as ISO
8601's interval, `[QueryParam] public DateRange? Days { get; set; }` ↔ `?days=2026-11-01/2026-11-30`; a backwards range,
one its own rules refuse, or text that is no interval is read as absent (never a path segment: its `/` would split the
path, [RASK011](diagnostics.md#rask011)). A `[QueryParam]` may also be a
[list](#a-list-is-the-key-repeated-with-) of such a type. A non-parsable type raises [RASK011](diagnostics.md#rask011).

**An absent query parameter keeps the property's initializer.** Write the default where the property is
declared:

```csharp
[QueryParam] public int Page { get; set; } = 1;       // /orders → 1 · ?page=3 → 3 · ?page=abc → 1
[QueryParam] public string? Sort { get; set; }        // no initializer: null without ?sort=
```

A page instance is reused from one address to the next, and each bind starts over from the address: going
from `?page=3` to no `page` puts `Page` back to `1` — not the `3` of the address before, and not `0`. What
comes back is the value the property held when the page was built (an initializer, or what the constructor
gave it), so a value your own code assigned to the property since is not kept either. A property with no
initializer gets its type's default — `null`, `0`, `false` — and so a `[QueryParam]` is never a required step of
the page's chain, whatever its type: `OrdersPage` alone builds the page, `OrdersPage.Sort(OrderSort.Due)` sets one. An initializer that is an object (a type of your
own implementing `IParsable<T>`) comes back as that same object, not a copy: keep such a type immutable.
The generated `Routes.OrdersPage(…)` knows nothing of the initializer — it writes the parameters it is
given and leaves out the ones it is not, so `Routes.OrdersPage()` is `/orders` and
`Routes.OrdersPage(Page: 1)` is `/orders?page=1`.

**An optional segment left out keeps the initializer too** — it is one rule: what is not in the URL gets the
value the page was built with.

```csharp
[Route("/items/{count?}")]
public sealed partial class ItemsPage : Component
{
    public int Count { get; set; } = 5;     // /items → 5 · /items/7 → 7 · back to /items → 5
}
```

The same holds for a segment that only some of a page's routes have: on `[Route("/todos")]` +
`[Route("/todos/{Id}/edit")]`, going from `/todos/…/edit` to `/todos` puts `TodoId? Id` back to `null` —
it has no initializer — which is what closes the edit dialog. A segment that is *there* and cannot be read is
not absent: it [does not match](#registering-routes).

**A query value the page cannot read is read as absent.** `?weightFrom=abc`, `?weightFrom=1.5`, `?weightFrom=`
or digits past what an `int` holds bind `[QueryParam] public int? WeightFrom` exactly as a URL
with no `weightFrom` does, and the page renders — a link with filters in it is mailed around, kept for a year
and edited by hand, so its values are a visitor's input and never an error. That holds for every bindable
type, nullable or not, on a first request and on a live navigation alike, and absent means what it means
above: the property's initializer, or its type's default when it has none. The readable parameters beside an unreadable one are bound as usual, a
repeated key (`?page=two&page=2`) is read from its first value only, and the address stays as the visitor
wrote it. In Development the ignored parameter is named once on the `Rask.Routing` log category, without its
value. (A path *segment* the page cannot read is different: it [does not match](#registering-routes).)

### A list is the key repeated with `[]`

A `[QueryParam]` of type `T[]`, `IReadOnlyList<T>`, `IReadOnlyCollection<T>` or `IEnumerable<T>` is written and
read as Laravel and Rails do it — the key repeated with empty brackets, one pair per element — `T` being any type a
single query value can be (`string`, `bool`, any `IParsable<T>`):

```csharp
[Route("/fleet")]
public sealed partial class FleetPage : Component
{
    [QueryParam] public IReadOnlyList<string> Drivers { get; set; } = [];  // ?drivers[]=ada&drivers[]=theo → ["ada", "theo"]
    [QueryParam("tank")] public int[] Tanks { get; set; } = [];            // ?tank[]=3&tank[]=abc&tank[]=2 → [3, 2]
}
// Routes.FleetPage(Drivers: ["ada", "theo"])  → /fleet?drivers%5B%5D=ada&drivers%5B%5D=theo
// Routes.FleetPage(Drivers: [])               → /fleet        (nothing to write: the key is left out)
```

- **Read:** `drivers[]=ada&drivers[]=theo` (Rails' `to_query`, PHP's form arrays), Laravel's indexed
  `drivers[0]=ada&drivers[1]=theo` (what `http_build_query` writes — read in the order of the indexes), and,
  leniently, a plain `drivers=ada` as a list of one. The key matches without regard to case, as a single query
  parameter's does, and a comma is part of its element (`drivers[]=Lovelace%2C%20Ada` is one driver).
- **Each element is read as a single value is**, and one that cannot be read is left out —
  `?tank[]=3&tank[]=abc&tank[]=2` is `[3, 2]`, never an error or a not-found. An empty element (`tank[]=`) is
  left out too. In Development the left-out elements are named once on the `Rask.Routing` log category, without
  their value.
- **A key with no element left keeps the initializer**, as an absent one does, and going back to an address
  without the key puts the initializer back.
- **Write:** `Routes.FleetPage(…)` writes the elements in order, invariant culture, each under `drivers%5B%5D`. A `null` or empty list, or one whose every element writes as nothing,
  leaves the key out. From a handler, `Go.With("drivers", drivers)` sets the list — like Laravel's
  `route(…, ['drivers' => [...]])` or Rails' `url_for(drivers: [...])` — replacing the key in every form it had
  (`drivers`, `drivers[]`, `drivers[0]`); an empty list removes it, as `Go.Without("drivers[]")` would.
- A list whose binding reads the same elements again is no change: the page keeps the list it holds and
  `OnUpdated` does not fire for it. A path segment is never a list ([RASK011](diagnostics.md#rask011)).

Other binding-related analyzers worth knowing:

- [RASK006](diagnostics.md#rask006) — `[QueryParam]` placed on a property that's actually a path segment.
- [RASK008](diagnostics.md#rask008) — `[RouteParam("x")]` with no matching path segment in the template.
- [RASK009](diagnostics.md#rask009) / [RASK010](diagnostics.md#rask010) — `[RouteParam]` / `[QueryParam]` on a class
  that isn't a routed page (carries no `[Route]`).

Route/query binding feeds the lifecycle: `Updated*` fires on first render and whenever a bound param actually
changes value. See [lifecycle.md](lifecycle.md).

A worked example: the kit's **table** page at `/ui/table` keeps its list's UI state — the search filter,
the sort column and direction, the current page — in the query string, and writes each search, header click
and pager button back through `Go.With`. Because the state lives in the URL, it's shareable and bookmarkable,
and browser back/forward replay it for free.

## Nested routes — `[ParentRoute]` + `Outlet`

A page can declare a parent layout with `[ParentRoute]`. The child's template is joined onto the
parent's, and the parent renders the matched child wherever it places an `Outlet`:

```csharp
[Route("/")]
public sealed partial class Layout : Component
{
    protected override Component? Render() =>
        Div[
            Nav[ /* sidebar */ ],
            Main[Outlet]        // the matched child page renders here
        ];
}

[Route("about")]
[ParentRoute(typeof(Layout))]
public sealed partial class AboutPage : Component
{
    protected override Component? Render() => H1["About"];
}

// /about now matches Layout → AboutPage, with AboutPage rendered into Layout's Outlet.
```

An empty child template (`[Route("")]`) means "the default child for this layout". The showcase app is built this
way: every page declares `[ParentRoute(typeof(ShowcaseLayout))]` and the layout hosts the `Outlet`.

<!-- demo:routing-nested-layout -->

`Outlet` must be called inside a `Router` render tree (it throws otherwise). A `[ParentRoute]` cycle raises
[RASK007](diagnostics.md#rask007).

### A page over a list — `Over`

An entry's form opens in a flyout over its list at an address of its own — a plain page that draws
`Ui.Dialog.Flyout()` ([forms](forms.md#an-entrys-form-in-a-flyout)). `[Over<CompaniesPage>]` says which list it opens over:

```csharp
[Route("/companies"), ParentRoute(typeof(Layout))]
public sealed partial class CompaniesPage : Component { … }

[Route("/companies/{Id}/update"), Over<CompaniesPage>]
public sealed partial class CompanyUpdate : Component { public CompanyId Id { get; set; } … }
```

- Its template is written as the list's is — under the same `[ParentRoute]`, starting with the list's address — and the
  generator registers it under the list by the part after it (`{Id}/update`), so `/companies/7/update` matches
  `Layout → CompaniesPage → CompanyUpdate`. The list needs no `Outlet`: the router draws the page after it.
- `Routes.CompanyUpdate(id)` writes the whole address and, written where the reader stands at the list or over it, keeps
  the list's query. The kit's dialog it draws opens by itself; closing it, or a submit the entry took, goes to the
  list's address with that query, replacing the flyout's history entry.
- An address that does not start with the list's is [RASK268](diagnostics.md#rask268).

### A page's title — `PageTitle` and `route.Title`

A layout usually shows what the page inside it is called: the last breadcrumb, the heading of a header bar, the
browser tab. The page **declares** it, and the layout **reads** it:

```csharp
[Route("/relations/{Id}")]
[ParentRoute(typeof(AppLayout))]
public sealed partial class RelationEditPage : Component
{
    private Relation? _relation;

    public int Id { get; set; }

    protected override async Task OnUpdated() => _relation = await Relation.Find(Id);

    protected override string? PageTitle => _relation is { } r ? $"Edit {r.Name}" : null;

    protected override Component? Render() =>
        _relation is null ? Ui.Callout["No such relation"] : [Ui.Heading[PageTitle], /* the form */];
}

[Route("/")]
public sealed partial class AppLayout(RouteState route) : Component
{
    protected override Component? HeadAssets => Title[route.Title is { } t ? $"{t} | Acme" : "Acme"];

    protected override Component? Render() =>
    [
        Ui.Breadcrumbs[
            Ui.BreadcrumbsItem.Href(Routes.HomePage()).Icon(Ui.IconName.Home),
            route.Title is { } t ? Ui.BreadcrumbsItem[t] : null
        ],
        Main[Outlet],
    ];
}
```

`PageTitle` is a member of every component and `null` by default; `route.Title` is the injected `RouteState`'s.
There is nothing to register, no shared service for the page to write into, and no event for the layout to
subscribe to.

**Only the routed page is asked.** A component the page renders — a form shared between a "new" and an "edit"
page, say — cannot name the page. So the routed page owns the load that names it: load the record in the page's
`OnUpdated`, state `PageTitle` there, and hand the record down to the form as a prop. A page whose record is
missing answers `null`: the tab shows the layout's fallback and the trail ends at the list.

**If your app already has a component called `PageTitle`,** rename it: inside a component the bare name now
means this member, not your component's chain entry.

**The first HTML already carries it.** A page is mounted where its layout places the `Outlet`, so the layout
has rendered by the time the page's title is known. When the title turns out to have changed, Rask renders
whatever read it once more before anything is sent: a direct load shows the crumb and the tab title with no
script at all, and a navigation changes the page, the crumb and `<title>` in one frame. Rask does not write
`<title>` for you: the layout's one `HeadAssets` line does, in whatever words the app wants around it.

- **It follows the page's data.** The title is read again on every render, so one built from a record loaded in
  `OnMount` / `OnUpdated` appears as soon as the record does, and a rename on the page — no navigation — moves the
  crumb and the tab in the same frame as the heading.
- **The layout renders once more when the title changes, and never otherwise.** A component that read
  `route.Title` while rendering renders again when the title differs — a navigation to a page called something
  else, a rename — and a page that re-renders with the same title costs its layout nothing. The page itself is
  not rendered again, and none of its hooks re-run. That holds for a small component inside the layout's header
  as much as for the layout itself, and reading the title from the smallest component that shows it keeps
  that extra render small.
- **`null` is a page with no title.** The layout decides what that looks like — above, no crumb and the bare
  site name.
- **The deepest page that declares one wins.** With layouts nested through `[ParentRoute]`, the leaf's title is
  the one read; a leaf that declares none takes the title of the nearest layout above it that does.
- **It can be read above the `Router` too** — an `App` whose own `HeadAssets` writes the `<title>` — on the
  same terms.

Two things to know:

- **A title loaded after a real `await` arrives with the data.** The initial `GET` waits for it (see
  [the first response](render-modes.md#the-initial-get-waits-for-your-data)), so the served document is complete.
  A *navigation* in an open page sends the page at once ([a page reached in place is sent at
  once](#a-page-reached-in-place-is-sent-at-once)), so until the record is back the title is `null` and the
  page shows its loading state; the crumb, the tab title and the form then arrive in one frame. Declare a
  fallback (`_relation?.Name ?? "Relation"`) where an empty crumb would be wrong, and say "No such relation"
  only once the read has answered.
- **The page keeps its place.** A layout that renders a breadcrumb only once there is a title changes shape
  around its `Outlet` when the title arrives. The page is remembered by its place in the route, not by the
  outlet that shows it, so it is not created again and what it loaded stays loaded. Nothing else about a routed
  page's life changed: it is constructed and mounted where the layout places the `Outlet` and only there, so a
  layout that withholds it (`Authorize(Roles.Admin)[Outlet]`) keeps the page's hooks from running.

### A page reached in place is sent at once

A page reached **in place** — a `NavLink`, Back, `Go()` from a handler, a redirect, the page a sign-in returns
to — is sent the moment it is mounted, with its address: the reader sees the page switch at once, and what its
`OnMount` and `OnUpdated` read follows in a frame of its own when it is back. Nothing is waited for and nothing
is cancelled. Only the first request waits for the page's reads
([the initial `GET` waits for your data](render-modes.md#the-initial-get-waits-for-your-data)), because its HTML
is the whole document a crawler sees.

```csharp
protected override async Task OnUpdated() => (_rows, _total) = await Relation.Page(Page);   // follows the page

private async Task Save()
{
    await _relation.Save();
    Routes.RelationListPage().Go();     // the list and its address at once, its rows a frame later
}
```

- **So a page says what it shows while it loads.** A list whose rows are not back yet renders its loading
  state — a placeholder, a skeleton, `orders.IsLoading ? Spinner() : …` — and then its rows; an edit page
  renders a loading state until its record is there, and says "No such relation" only once the read has
  answered that there is none (`_loaded && _relation is null`), never before.
- **To keep the rows the reader already sees**, keep them in the component instead of emptying them: a page
  that stays mounted (a pager or a sort that only changes the query string) and assigns the new rows when they
  are back keeps the old ones on screen, dimmed by the pager's mark
  ([a slow page change keeps the rows and dims them](ui-kit.md#tables), the `data-rask-loading`
  hook). A component's `Query(…)` keeps them by itself
  ([queries](query.md#a-query)): the previous key's rows stay on screen, `IsPlaceholderData` true, until the
  new ones land.
- **A second link before the first has begun** is the only page sent: a navigation that a newer one is
  already queued behind is skipped.
- **A page that sends the reader on before its first `await` is never shown**: its destination is sent in its
  place. One that calls `Go()` after an `await` is shown while it loads, and its destination then replaces its
  address ([redirects](#redirecting-from-a-lifecycle-hook)).
- **The page's `autofocus` field has focus when it arrives**, as it has when the address is loaded: the first
  one on screen, in place of the move to the page's `<main>`, with the route announced all the same
  ([accessibility](accessibility.md#autofocus-on-a-page-reached-in-place)). A page with none is focused as before.
- **A save's own repaint waits for the address.** A handler that has called `Go()` is not repainted while it is
  still running, so the destination never appears before the address bar says it.

There is no setting: `NavigationQuiescenceTimeout`, which once held the page back for up to 150 ms so it
arrived in one frame with its reads, was removed. Measured in production, holding the page back showed the
reader nothing for 250–480 ms per click; sent at once, the new page is on screen in 110–160 ms.

### A handler's work reaches the screen once

The same holds for a page that stays where it is. **Nothing changes on screen until the handler has
answered** — as in Livewire — so paging, sorting and filtering arrive as one frame, the pager and the rows
together, however the page loads them:

```csharp
// the handler awaits the read itself
.OnPage(async page => { _page = page; _rows = await Orders.Page(page); })

// the handler only moves the number, and a child reads again in OnUpdated
.OnPage(page => _page = page)          // … OrderRows.Page(_page)

// or a query's key moves
Query<RowPage<OrderRead>> Orders => Query(async () => await Order.OrderBy(o => o.CreatedAt).Page(_page, 20));

// or the address does: sort and filter that live in the query string
.OnSort(() => Go.With("sort", "date"))
```

- **What a handler sets between its awaits is not sent while it runs.** `_loading = true; _rows = null;`
  before a read that is back in time is never seen: the reader keeps the rows they have, and gets the new
  ones. A handler that finishes within the budget is one frame, its last.
- **The render after the handler waits for the reads its change started** — a child's `OnUpdated`, a
  query whose key moved or that a save outdated — as the first request waits for its page.
- **The budget is 150 ms**: for the handler, counted from when it starts, and then again for the reads the
  render after it started. Spending it cancels nothing: the page is sent as it stands at that moment, and the
  rest follows when it arrives. So a slow page change shows the
  pager ahead of the old rows for a while, and a long save shows its "Saving…" — at 150 ms rather than at
  once. Past the budget every later `await` repaints as it lands, as before.
- **Every frame is drawn as the page, never inside the handler's scopes.** A repaint between two awaits is
  made in the flow the handler was dispatched in, so a handler that reads inside `using (Tenant.Across())` or a
  `Db.Transaction` keeps them for its own code, while `Render()` still sees the session's `Tenant.Current`,
  user and services — the same as the render after the handler.
- **The reader is told the event is done only when the rows are there.** The pressed control's busy mark
  (200 ms) and the bar across the top (150 ms) end with the server's acknowledgement, and that is sent after
  the reads the page went without — so a slow sort by `Go.With` is busy until its rows arrive, where the mark
  used to end at the budget. The next event is not held up by it, and the wait lasts **at most two seconds**
  from that frame: a read that takes longer, or never returns, is told done then, and what it brings later is
  an ordinary frame.
- **A handler with nothing to wait for is answered at once.** A keystroke, a toggle, a counter: there is no
  delay, and not even a timer.
- **Work blocked on JavaScript is not waited for**, nor is work you detach, nor a render nobody dispatched (a
  timer's `StateHasChanged`, a subscription's value): those are sent as they stand.

```jsonc
{ "Rask": { "Server": { "HandlerQuiescenceTimeout": "00:00:00.150" } } }   // default; "00:00:00" repaints at every await
```

In a WebAssembly app it is `host.Configure(o => o.HandlerQuiescenceTimeout = 150.Milliseconds)`. Zero turns it
off: every intermediate state is sent the moment the handler awaits, and nothing is waited for. The kit's table dims
its rows while a page change is slow — see [tables](ui-kit.md#tables).

## Programmatic navigation — `Go`

`Go` moves the user from code, with nothing injected — a page of the app goes by its route (`Routes.UserPage(id).Go()`),
and a path you only have as text — one that is no page of the app — goes through `Go.To`:

```csharp
public sealed partial class ProductsPage : Component
{
    protected override Component? Render() =>
        Button.OnClick(() => Go.To("/dashboard"))["Open dashboard"];
}
```

**Where it works.** In an event handler — a click, a submit — and in a page's `OnMount` / `OnUpdated`, where it
is a redirect ([below](#redirecting-from-a-lifecycle-hook)). Anywhere no session is handling something for a
reader — a background task, a component rendered with no host — `Go.To`, `Go.With` and `Go.Without` throw
`InvalidOperationException`, and the message says where to call them instead.

`Go` changes the session's `RouteState`; after the handler returns, the live runtime pushes (or replaces) the
resulting URL into browser history.

Try it — every button changes this page's own query string with `Go.With` / `Go.Without`; watch the address bar and
the readout update over the live diff:

<!-- demo:routing-navigator -->

### Methods

```csharp
// Somewhere else — CLEARS any existing query string:
Routes.UserPage(id).Go();                   // a page of the app: by its route, type-safe
Go.To("/legacy/users/42");                  // a raw path (Go.To(Routes.X()) is RASK243)

// A path with a complete new query in one step (REPLACES the whole query):
Go.To("/users/ada", [KeyValuePair.Create<string, string?>("tab", "profile")]);

// This page, with its query changed (path unchanged):
Go.With("page", "2");                       // set/update; a null value removes the key
Go.With(                                    // several at once
    KeyValuePair.Create<string, string?>("page", "2"),
    KeyValuePair.Create<string, string?>("sort", "asc"));
Go.Without("page");                         // remove one key (missing key = no-op)
Go.Without();                               // drop the whole query, keep the path
```

Key behaviours:

- `Go.To(path)` and a route's `.Go()` **clear the query** unless the route itself carries one. To go
  to a path and keep params, use the `Go.To(path, query)` overload or follow up with `Go.With`.
- `Go.To(path, query)` **replaces** the entire query string with the supplied pairs. Pairs with a `null` value are
  dropped; repeated keys concatenate into a multi-value param.
- A LINK to a page with one key changed is `route.With("tab", "archived")` on the injected `RouteState` (this page,
  every other key kept — the filters a reader set) or `Routes.DriversPage().With("tab", "archived")` on any `RouteUrl`; a
  `null` value takes the key out. A component that writes `route.With(...)` renders again when the address moves.
- AN EDITOR'S ADDRESSES: a page whose own code draws an aggregate's editor (`Driver.Editor(…)`) also answers
  `/drivers/new` and `/drivers/{id}/edit` — the routes generator registers both beside the page's route, after it, so
  `Routes.DriversPage()` is still the list. `Routes.DriversPage().New()` and `.Edit(driver.Id)` write them, the URL's
  query kept; on a page with no editor they throw. See [the editor over its list](ui-kit.md#the-editor-over-its-list).
- `Go.With` / `Go.Without` operate on the **current** path and leave it unchanged — they're for
  partial query updates (`?page=2&sort=asc`). A move that changes only the query **replaces** the current history
  entry, as Livewire's `#[Url]` does, so a live search adds no Back stop at every pause; follow it with `.Pushing()`
  (`Go.With("page", "2").Pushing()`) when the move is a place the reader should be able to go Back to.

### Replacing the history entry

`Go.To(…)` and a route's `.Go()` push a new history entry. Follow either with `.Replacing()` to replace the current
one instead, so it adds no extra Back-button stop (`Go.With` and `Go.Without` replace by default, and take
`.Pushing()` to add one):

```csharp
Go.To("/login").Replacing();               // redirect without a back-stack entry
Routes.LoginPage().Go().Replacing();
```

Files go to the browser with `Download.File(…)`, under the same event-handler-only rule — see
[HTTP & files](http-and-files.md#downloading-files).

### Scroll position on navigation

Forward navigation — a `NavLink` click or `Go.To(...)` that **pushes** a history entry — scrolls the window back to
the top of the new page, matching how a server-rendered page load behaves. `.Replacing()` navigations and the browser's
Back/Forward buttons do **not** force a scroll reset: the browser's native scroll restoration owns those, so returning to
a page restores where you were. If a `NavLink`'s `Href` includes a `#fragment` that matches an element on the destination
page, the runtime scrolls to that element (and keeps the fragment in the address bar) instead of jumping to the top. This
is handled entirely in the client runtime and applies to both transports.

A `NavLink` to a section of a page — `NavLink.Href("/#contact")` — lights up while that section is the one being read.
The server never sees a fragment, so it cannot mark the link active; the link carries its active class in
`data-rask-nav-spy` and the runtime adds that class and `aria-current="true"` while the section's top has passed a third
of the way down the viewport (at the very bottom of the page, the lowest section that shows). Above the first section
none is lit. An empty `ActiveClass` opts out. Pressed while its page is the one on show, such a link is the browser's
own fragment move — no navigation, nothing asked of the server — so the page's CSS `scroll-behavior` decides whether
the scroll glides; a link to a section of another page navigates as any other.

## Reading the current URL — `RouteState`

`RouteState` is the scoped, per-session source of truth for the current location. Inject it to read the live URL:

```csharp
public sealed partial class CurrentLocation(RouteState route) : Component
{
    protected override Component? Render() =>
        Div[
            "path: ", Code[route.Path],
            " query count: ", route.Query.Count
        ];
}
```

- `route.Path` — the current path, always starting with `/` (defaults to `"/"`).
- `route.Query` — the parsed query string as an `IQueryCollection` (defaults to empty).
- `route.Title` — what the current page calls itself, or `null`; see [A page's title](#a-pages-title--pagetitle-and-routetitle).
- `route.In("de")` — the page being shown in another language, for a language switcher in an app with
  [a URL per language](#a-url-per-language).

Mutate `RouteState` through `Go`, not by setting `Path`/`Query` directly, so browser history stays in sync.

### A URL per language

With `UrlPrefix = true` in `Rask:Cultures` ([Localization](localization.md#a-url-per-language), on both hosts) the language is the
path's first segment — none for the default, `/en/…` for the others — and the prefix is to a route what the
deploy's `PathBase` is: part of the address, never part of the route. A page declares `[Route("/rolunk")]` once and
answers `/rolunk`, `/en/rolunk` and `/de/rolunk`; `route.Path` is the address, `/en/rolunk`.

Generated URLs keep the language of the page they are rendered on, and `.In` asks for another:

```csharp
A.Href(Routes.About())                // on /en/contact: /en/rolunk
A.Href(Routes.About().In("de"))       // /de/rolunk
A.Href(Routes.About().In("hu"))       // the default language: /rolunk
Ui.Link.Href(route.In("de"))["DE"]    // the page being shown, query included, in German
Routes.About().In("de").Go();         // navigate, and switch the session's language with it
```

A string used as a URL (`"/rolunk"`) is used as written. A route whose first segment is a language tag the app
ships is shadowed by the prefix, so do not name a route `/en`.

### Reacting to navigation — `RouteState.Changed`

`RouteState` raises an `event EventHandler? Changed` whenever `Path` or `Query` actually changes (`Path` is compared by
value, `Query` by reference, so a no-op set doesn't fire). Components **inside** the routed page subtree usually don't
need it — the router re-renders them on navigation. But a component rendered **above** the `Router` (a sidebar,
breadcrumb, header path display) won't be re-rendered by the router, so it must subscribe explicitly. Subscribe in
`OnMount`, unsubscribe in `OnUnmount`:

```csharp
public sealed partial class PathDisplay(RouteState route) : Component
{
    protected override async Task OnMount() => route.Changed += StateHasChanged;
    protected override async Task OnUnmount() => route.Changed -= StateHasChanged;

    protected override Component? Render() =>
        Span["path: ", Code[route.Path]];
}
```

The handler is just `StateHasChanged` — the framework coalesces the resulting render with whatever the dispatcher is
already processing. **Always pair the subscribe with the unsubscribe**, or `RouteState` keeps a strong reference to the
unmounted component. (`NavLink` and `Outlet` do this subscription internally so they stay current even outside the
router subtree.)

<!-- demo:routing-route-state -->

## Not-found and auth gating

**404 / catch-all.** An address no page answers shows the built-in not-found page **inside the app's root layout** —
the one route at `/` with no parent that other pages nest under through `[ParentRoute]` — so the menu stays in reach
and the app writes no not-found page of its own. With the UI kit on it is [`Ui.NotFound`](ui-kit.md#not-found-and-forbidden):
Flux's warning callout with one sentence from the catalog (`PageNotFound`, „A kért oldal nem található.” in Hungarian)
and a button home. An app with no such layout (or two of them) gets the page on its own, as before.

Mark a component `[NotFound]` to replace it; yours always wins, and is placed where its own `[ParentRoute]` says:

```csharp
[NotFound]
[ParentRoute(typeof(Layout))]
public sealed partial class NotFoundPage : Component
{
    protected override Component? Render() => Ui.NotFound.Home(Routes.DashboardPage());
}
```

Without the kit, the built-in page says three things — a heading that is also the tab's title, a sentence with the path that was
asked for, and a link home — in the visitor's language: `RaskString.NotFoundTitle`, `NotFoundBody` (the path is its
`{0}`) and `NotFoundBackHome` ([localization](localization.md)). The path is written as text, and nothing else of
the request is shown.

Only one `[NotFound]` component is allowed ([RASK012](diagnostics.md#rask012)), and `[NotFound]` cannot be combined
with `[Route]` on the same class ([RASK013](diagnostics.md#rask013)).

On the Server host that page is served with a real **404** status. It used to answer `200`, which
told every cache, crawler and uptime check that a missing page was fine. The body is unchanged — the
page still renders and the live session still attaches — so navigating away from it still works.

An app that declares its **own** catch-all `[Route("/{**rest}")]` is deliberately serving those
paths, so it stays `200`.

**A page that finds nothing.** A page that matches a real route but finds no data — `/products/9999` — needs no code
for it: the `await Product.Find(Id)` it loads with throws `NotFound` (so does `First()` over nothing), and
Rask draws the same not-found page in the page's place, inside its layouts, and answers the first request **404** — a
live navigation shows it too. Once per address: if the not-found page itself finds nothing, or the app has no
not-found page (its own catch-all), the error page says the exception's sentence ("No such product: 9999."), still
with a 404. A page that wants to show "maybe" reads `FindOrDefault(Id)` / `FirstOrDefault()` and draws its own empty
state. An `ErrorBoundary` the app wrote around the content takes it as any exception, as asked. See
[not there](lifecycle.md#not-there-notfound).

```csharp
protected override async Task OnMount() => _product = await Product.Find(Id);   // 9999 → the not-found page, 404
```

### Redirecting from a lifecycle hook

A page that decides the reader belongs elsewhere says so with the `Go()` it would call from a handler:

```csharp
protected override async Task OnMount()
{
    if (!_tenant.IsProvisioned)
    {
        Go.To("/onboarding");                  // before the first await
        return;
    }

    _record = await Record.FindOrDefault(Id);
    if (_record is null)
    {
        Routes.RecordListPage().Go();          // after it: record not found, back to the list
    }
}
```

It means the same however the page was reached — its address typed, a `NavLink`, Back, `Go()` from a handler,
the page a sign-in returns to, a session rebuilt after a deploy — on the Server host and in WebAssembly:

- **Before the first `await`** (and in `OnUpdated`, when a parameter changes on a page that stays mounted) the
  reader sees nothing of the page that redirected. A first request is answered with a real `302`, which a
  crawler and a cache understand; in an open session they get one frame, the destination's, with its address
  and its title.
- **After an `await`** the page is shown, and its destination then **replaces** its address. A first request
  is still answered with the `302` when the page decides within the time the response waits for it
  (`Rask:Server:QuiescenceTimeout`). A load that outlasts it — or that waits on the browser, as a passkey
  check does — is answered with the page; the `Go()` is kept for the live connection, which carries the reader
  on as the first thing it does when it opens (over the socket or the HTTP stream alike), or at once if it is
  already open. In an open session the page was sent at once
  ([above](#a-page-reached-in-place-is-sent-at-once)), so its placeholder is on screen while it loads; the
  destination then takes its place and its address. In WebAssembly the first page is rendered in the browser,
  so it is the same as an open session.

```csharp
// /login: a reader already signed in is sent on — after the store has said so.
protected override async Task OnMount()
{
    if (_users.Current.Identity?.IsAuthenticated == true && await _revalidator.Revalidate(_users.Current) is not null)
    {
        Go.Out(Where());                       // shown as /login while it checks, then replaced by Where()
    }
}
```
- **Back never returns to the page that redirected.** It takes no place in the history — the destination
  replaces it — so Back is the page the reader was on before.
- **The destination is guarded.** Its `[Authorize]` runs before it is built, exactly as for a link.
- **A page the reader has already left sends them nowhere**: a `Go()` from a hook of an unmounted component is
  dropped.
- **Ten in a row is the limit.** The eleventh page to redirect gets `InvalidOperationException: Too many
  redirects`, shown by the page's error boundary — two pages that send the reader to each other end there
  rather than for ever. Give one of them a condition under which it shows itself.

### Leaving the app — `Go.Out`

An app mapped under a path base (`app.MapRask<App>(pathBase: "/new")`) owns the addresses under it, and
`Go.To("/tenants")` means `/new/tenants`. To send the reader to a page of the same site that the app does
**not** render — the old application it runs beside — say so:

```csharp
protected override Task OnMount()
{
    if (!_partner.IsChosen)
    {
        Go.Out("/tenants");                    // the old application's page, not /new/tenants
    }

    return Task.CompletedTask;
}
```

The address is used as written, and the browser loads it as a page: a `302` on a first request, a full-page
navigation from a handler or a lifecycle hook (before or after an `await`, as
[above](#redirecting-from-a-lifecycle-hook)), on the Server host and in WebAssembly. From a hook it takes the
place of the page that asked — after an `await`, or on a first page in WebAssembly — so Back does not return
to it; from a handler or a link it is a new entry. The app sent the reader
there, as a handler's `Go.To` does, so a form with [`ConfirmLeave`](forms.md) is not asked about.

**Only a path on this site.** `Go.Out` takes what the app wrote: one `/` and then the path. Another site, a
scheme (`https:`, `javascript:`), `//host`, `/\host` and anything with a control character throw
`ArgumentException` — the rule of `LocalUrl.Sanitize`, applied where the address is given and again where it
is sent. Never hand it a value that arrived from outside (a `returnUrl` from the query string) without
passing it through `LocalUrl.Sanitize` first. A plain link out needs none of this: a string `Href` is a
plain `<a>` and already leaves.

**Route-level authorization.** Put `[Authorize]` (optionally `[Authorize(Roles = "admin")]`) or `[AllowAnonymous]` on
a page component; the `RouteAuthorizationGuard` enforces it before the page renders. `[Guest]` (or
`[Guest(Then = "/app")]`) is its opposite for a sign-in page: a reader already signed in is sent to `Then` — a
`302`, or in place of the page in an open session — and never sees it
([guests](authentication.md#a-page-only-for-guests)). The session is a cookie and
`Rask.Auth` owns that scheme; roles and policies are ASP.NET's own `AddAuthorization`. Full flows on Server and
WASM are in [authentication.md](authentication.md).

## Moving an existing app onto Rask, a page at a time

An ASP.NET app that already has an API and pages of its own does not have to move at once. Give Rask a
prefix, and leave everything else where it is:

```csharp
builder.AddRask();

var app = builder.Build();
app.UseWebSockets();
app.MapControllers();                    // the API and the existing pages, unchanged
app.MapRask<App>(pathBase: "/new");      // pages that have moved
```

`AddRask()` and `MapRask<App>()` need no `using`: referencing `Rask.Server` imports its namespace for the
project. A page file imports routing itself, because `[Route]` lives in `Rask.Core.Routing`:

```csharp
using Rask.Core.Routing;

[Route("/orders")]
public sealed partial class OrdersPage : Component { … }
```

Without that line the Web SDK's own `Microsoft.AspNetCore.Routing.Route` class answers to `[Route]`, and
the build stops with `CS0616: 'Route' is not an attribute class`. Rask does not import the namespace for
the whole project, because the app's controllers already use `[Route]` from `Microsoft.AspNetCore.Mvc`, and
two `RouteAttribute`s in scope break every one of them (CS0104).

**The prefix reaches the browser by itself.** The runtime's `<script>` tag carries it
(`data-rask-base="/new/"`), and the runtime builds its connection, the addresses it pushes to history and the
paths it routes from that, so the app writes no `<base href>`. Rask leaves `<base>` alone on purpose: one would
re-resolve every relative URL of the page — `href="#reviews"` would lead to `/new/#reviews`. An app that writes
its own `<base href>` keeps it; the runtime still takes the prefix from its tag.

**Files under `wwwroot` are the host's to serve.** `MapRask` serves its own runtime and scoped assets under the
prefix, never a `wwwroot` file, so a stylesheet linked as `LiveOptions.PathBase + "/css/app.css"`
(`/new/css/app.css`) falls through to Rask's page catch-all and answers with a page. Link the address the host
already serves the file at — `/css/app.css`, from its `MapStaticAssets()` or `UseStaticFiles()`:

```csharp
protected override Component? HeadAssets => Link.Rel("stylesheet").Href("/css/app.css");
```

The app's own compiled sheet is the exception: the server answers `css/app.css` under the prefix as well, so
`AppStylesheet` (`HeadAssets => [AppStylesheet]`) links `/new/css/app.css?v={hash}`, the link `RaskApp` writes.

To serve `wwwroot` under the prefix instead, the host calls `app.UseStaticFiles(new StaticFileOptions { RequestPath = "/new" })`
BEFORE an explicit `app.UseRouting()`: once routing has matched Rask's catch-all, static files step aside.

Each answers only its own paths — a route the old app owns is still its own, a page under `/new` is rendered
by Rask, and the Rask runtime is served under the prefix and nowhere else. The old app links to a moved page
with an ordinary `<a href="/new/…">`, a full page load, and a Rask page sends the reader back with
[`Go.Out`](#leaving-the-app--goout).

Two things the move runs into first:

- **Sign-in.** A Rask page is rendered from the request, so it sees who is signed in only when the
  browser sends that with a navigation — a cookie. An app that keeps its token in `localStorage`
  renders every Rask page signed out until sign-in also sets one. See
  [authentication](authentication.md).
- **Per-request services.** After the first response a Rask page works over its connection, where there
  is no `HttpContext`. A service that reads the tenant or the user from `IHttpContextAccessor` has to
  get it some other way — from the signed-in principal, for instance.
