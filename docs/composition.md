# Composition: context, callbacks, children & lists

How Rask components talk to each other — passing data down without prop drilling,
sending events up, nesting children, and rendering windowed or reorderable lists.

## On this page

- [Children & fragments](#children--fragments)
- [Hosting a component you built yourself](#hosting-a-component-you-built-yourself)
- [Component tiers: static method · stateless · stateful](#component-tiers-static-method--stateless--stateful)
- [Callbacks & context](composition-callbacks-context.md) — child→parent callbacks (each runs for the component that wrote it), provide/consume context.
- [Lists, toasts, drag & error boundaries](composition-lists.md) — virtualize, keyed lists, toasts, drag-and-drop, error boundaries.

---

## Children & fragments

Children attach through the **indexer**, not a `Children:` parameter:

```csharp
Div.Class("panel")[
    Span.Class("title")["Hello"],
    "plain text becomes a Text node",   // string → Text (HTML-encoded)
    items.Select(i => Li.Key(i.Id)[i.Name])
]
```

> **Keys must be unique among siblings.** `.Key(…)` is the reconciliation identity the live diff
> uses to move a row instead of rebuilding it. If two siblings share a key, keyed
> reconciliation can't tell them apart, so the diff falls back to a positional walk that may
> attach a row's DOM state (focus, input value, scroll) to the wrong sibling on reorder. The
> diff codec reports a one-time `data-rask-key="…"` error (via the diagnostics seam) when it detects
> a duplicate — treat it as a bug to fix, not noise.

> **For a component, `Key` also decides which instance is reused.**
> A keyed component is identified by its key rather than by its position among its siblings, which
> is what keeps the state it holds *itself* — a private field, an edit buffer, an open/closed
> toggle, a subscription taken in `OnMount` — with the item rather than with the slot when the list
> changes shape. Where on the chain you write it does not matter: steps written before `Key` are
> carried onto the instance the key keeps.
>
> ```csharp
> TodoRow.Key(item.Id).Item(item)   // reads best: which item, then what about it
> TodoRow.Item(item).Key(item.Id)   // the same thing
> ```
>
> **A component's key names one component of its type in the component that writes it** — a wider
> scope than an element's, which is its siblings. `Render()` builds a child, and runs its `Key` step,
> before the element it will sit under has been given its children, so the parent cannot ask "the same
> list?"; it asks "the same key, on the same type, written by me?". Two lists of the same row type in
> one component therefore need keys that differ between the lists as well:
>
> ```csharp
> Ul[recent.Select(o => OrderRow.Key($"recent-{o.Id}").Order(o))],
> Ol[pinned.Select(o => OrderRow.Key($"pinned-{o.Id}").Order(o))]
> ```
>
> A key written twice still gives each row an instance of its own and its own values — they are told
> apart by the order they are written in, so the state one holds moves to the other when the first
> stops being written. Rask reports it once, as a `Rask.Live` warning naming the component, the row
> type and the key. Keys in different components never meet: a row keyed `"a"` in a page and one keyed
> `"a"` in a component that page renders are two rows.
>
> **Children of the same type without a key keep their instance too**, by their order among the
> unkeyed ones: `Ui.Modal.Open(_confirming)` beside any number of keyed `Ui.Modal`s is the same modal
> on every render, however the keyed ones come, go or reorder around it. Key the ones that are items
> of a list; leave the fixed ones alone.
>
> **Without a key, a component is the *n*-th of its type that its owner writes.** The owner is the
> component whose `Render()` builds it: one sequence per type for the whole `Render()`, in the order it
> is written, whichever element each child ends up under (`UiInput<string>` and `UiInput<int>` are two
> types). A callout, an element, or a component of *another* type that comes or goes ahead of it
> therefore leaves it alone — its fields, what it loaded in `OnMount`, whether it is open. A child of
> its *own* type coming or going ahead of it does not: every later one of that type moves one place,
> and takes over the instance — and the state — of its neighbour. Nothing but a `Key` can tell those
> apart, so key a component that is written conditionally ahead of others of its type, just as you
> key the rows of a list — a component row made from a list without a `Key` does not build
> ([RASK022](diagnostics.md#rask022)), because an event already on its way would reach whichever
> record sits in its place by then. The same holds for a repeated key, and for the unkeyed children beside keyed
> ones: among themselves they are told apart by order alone.
>
> **Inside a keyed row, the order counts within that row only.** A component written without a key under a
> node that has one — an element or a component row keyed by its item — is the *n*-th of its type *in that row*, not
> among everything its owner writes. So the cells, buttons and menus of a list row stay with the row when rows above
> it come, go or reorder, and a press made on one row's delete a moment before can only reach that row:
>
> ```csharp
> Ui.TableRows[suppliers.Select(s => Ui.TableRow.Key(s.Id)[
>     Ui.TableCell[s.Name],
>     Ui.RowActions.Edit(Routes.EditSupplierPage(s.Id)).Remove(() => Delete(s))   // this row's, whatever goes above it
> ])]
> ```
>
> The row is the NEAREST keyed ancestor, so in nested lists a line is told apart within its own keyed line, and the
> line keys are looked up across the component like any key: key lines that repeat between groups by the group too
> (`$"{group.Id}-{line.No}"`). Only children held in the row's children — not one passed in a prop, nor one built
> before the render — are the row's; what was built elsewhere keeps the identity its builder gave it.
>
> `Key` is available before a component's *required* steps too, generic ones included
> (`Ui.Select.Key(id).Value(v)`), so a row can say which item it is first. An element is re-specified
> in full every render, so its instance carries nothing and `Div.Class("line").Key(i)` never claims one.

A `[...]` collection expression renders its items with **no wrapping element** — use it for a list
of siblings. For the conditional "render nothing" branch, return `null` (a `null` child renders
nothing):

```csharp
show ? Panel() : null    // null renders nothing
```

> The `..` spread fails inside `[…]` (the compiler parses it as a `Range`). Pass the
> enumerable directly — `Div[items]` — instead of `Div[..items]`.

A layout is often a fragment for the same reason — several siblings that share no wrapper:

```csharp
protected override Component? Render() =>
    [Header[H1["My app"]], Main[Outlet], Footer["Contact"]];
```

The page root is an ordinary component too: it renders into `<body>`, and Rask composes the document
around it — see [the document and the `HeadAssets` override](getting-started.md#7-the-document-and-the-headassets-override).

What a layout shows *about* the page inside it — the last breadcrumb, the tab title — is not passed down or
shared through a service: the page declares `PageTitle` and the layout reads `route.Title`, right in the
first HTML. See [A page's title](routing.md#a-pages-title--pagetitle-and-routetitle).

---

## Hosting a component you built yourself

Components normally enter the tree through their **generated chain**, and that chain is what
registers the instance with its parent. Occasionally you can't call one — because the type isn't known
until runtime:

```csharp
var page = (Component)ActivatorUtilities.CreateInstance(services, pluginType);
```

Put it in the tree like any other child:

```csharp
Div.Class("host")[page]
```

It gets the whole lifecycle — `OnMount`, `OnUpdated`, `OnFirstRender`, `OnRendered`, `OnUnmount` — and a handle to re-render
through, exactly as a component a chain built does: the render walk notices an instance nothing registered and
registers it under the component whose subtree it sits in. Several instances of one type under one parent each
keep their own lifecycle.

> Constructing a component with `new` outside the framework is a compile error
> ([RASK014](diagnostics.md#rask014)) — a type you can name, you build through its chain. Reflection-built
> instances, whose type the compiler never sees, are the case this is for.

---

## Component tiers: static method · stateless · stateful

There are **three ways** to author a reusable unit of UI, in ascending order of cost and
capability. Reach for the cheapest one that does the job.

<!-- demo:component-tiers -->

**Tier 0 — a plain static method.** Just a function that returns markup:

```csharp
internal static class Tags
{
    public static Component Badge(string label) => Span.Class("pill")[label];
}
// call it like any method — Tags.Badge("new")
```

There is no `Component` instance, so it has **no state, no lifecycle hooks, and no independent
render cache** — its markup is inlined into whichever component calls it, on every render of that
caller. It is the leanest way to factor out repeated markup. Two things it *cannot* do: hold
mutable state, and safely consume ambient context — a static helper has no instance to carry the
"re-run me when context changes" latch, so a `Context.Get<T>()` inside one only refreshes when its
caller happens to re-render. The moment you need either, promote to Tier 1.

**Tier 1 — a stateless component.** A `Component` subclass whose `Render()` is a pure function of
its props, with **no mutable fields**:

```csharp
public sealed partial class Greeting : Component
{
    public required string Name { get; set; }   // non-nullable, no initializer → a required chain step
    protected override Component? Render() => P["Hello, ", Strong[Name], "!"];
}
// name it and chain — Greeting.Name("Ada")
```

Public settable props become chain steps and setters (see the rules in
[the README](../README.md) and [lifecycle.md](lifecycle.md)). Over a static method it gains a
reconciliation identity, the [lifecycle hooks](lifecycle.md), render caching, `<head>`
contribution, and safe context reads — it simply carries no local state.

**Tier 2 — a stateful component.** A `Component` subclass that keeps local state in **private
fields** and mutates them in handlers:

```csharp
public sealed partial class Counter : Component
{
    private int _count;
    protected override Component? Render() =>
        Button.OnClick(() => _count++)[$"Clicked {_count} times"];
}
```

The instance persists across renders (Rask reconciles it by its type and its order among the children
of that type its owner writes, or by an explicit `Key` — see
[children](#children--fragments)), so the field survives. The `OnClick` lambda captures `this`, so after it runs the
framework re-renders this component **automatically — no `StateHasChanged()`** (the same auto-wrap
that powers [callbacks](composition-callbacks-context.md#callbacks-child--parent)). You only call `StateHasChanged()` when the
mutation happens *off* the event-dispatch path (e.g. a background poll loop — see
[lifecycle.md](lifecycle.md)).

| Tier | You write | State | Lifecycle | Render cache | Chain | Context reads |
|------|-----------|-------|-----------|--------------|---------|----------------|
| **0 · static method** | `static Component Foo(…)` | none (inlined) | none | none | none — call it | ⚠️ only refreshes with the caller |
| **1 · stateless component** | subclass, props → `Render()`, no fields | none | ✅ | ✅ | ✅ generated | ✅ |
| **2 · stateful component** | subclass with private fields | private fields | ✅ | ✅ | ✅ generated | ✅ |

**Rule of thumb:** start with a static method; promote to a stateless component when you need an
identity, lifecycle, `<head>` assets, context-driven re-render, or a clean chain API; promote to
a stateful component when you need mutable local state.

---

See also: [Lifecycle](lifecycle.md) for when `OnUpdated` refires, and
[element refs](js-interop-runtime.md#element-refs) and [scoped CSS & TypeScript](js-interop.md).
