# Composition — lists, toasts, drag & error boundaries

Windowed and reorderable lists, transient toast messages, drag-and-drop, and error boundaries.

‹ Back to [Composition](composition.md)

## Virtualize — windowed lists

`Virtualize.Items<T>` is **headless**: *you* render the scroll container and rows from a
`VirtualizationContext<T> ctx`, and it tells you which slice is visible. The first argument is
the body builder; pass **exactly one** of `Items` (positional or named) or `ItemsProvider`,
plus `ItemSize` (a row's height in px, 32 unless you say) and optional `OverscanCount` (how many
rows past either edge of the box are drawn too, 10 unless you say).

It is the one place on the surface that is a **method call rather than a chain**, and for a reason a
chain cannot work around: a chain infers its type argument from the step that opens it, and `T` here
comes from the *render delegate*, not from a leading step. `Virtualize` is a global alias for the class
that holds it, so no `using` is needed.

```csharp
Virtualize.Items<Row>(
    ctx => Div.Style("height:400px; overflow:auto;").OnScroll(ctx.OnScroll)[Rows(ctx)],
    _rows,                 // Items (in memory)
    ItemSize: 32)          // the starting estimate: the rows are measured from here on

IEnumerable<Component> Rows(VirtualizationContext<Row> ctx)
{
    yield return ctx.Above;                                          // the spacer above
    foreach (var item in ctx.VisibleItems)
        yield return Div.Key(item.Index)[item.IsPlaceholder ? "—" : item.Value!.Name];   // key → reuse the row on scroll
    yield return ctx.Below;                                          // the spacer below
}
```

**Draw the rows between `ctx.Above` and `ctx.Below`, and rows of any height scroll true.** The two spacers are
as tall as the rows not drawn, and the browser measures the rows between them as the box scrolls: one running
average of every window it has seen, exactly as .NET 11's `Virtualize` keeps it, so `ItemSize` is only where the
estimate starts. The rows the reader is looking at stay where they are as the window moves and the average
settles. Rows inside a table take `ctx.AboveRow` / `ctx.BelowRow` — `<tr>` spacers inside the `Tbody`; there the
runtime holds the rows in view itself, as it does in a browser without CSS scroll anchoring. The rows must sit
directly between the two spacers, siblings of them both.

A list with spacers of its own (`Div.Style($"height:{ctx.OffsetBefore}px")`, `ctx.OffsetAfter`) keeps the
fixed-height maths: every row exactly `ItemSize` tall, a wrong value showing up as drift.

The measured list does three more things, each a parameter:

| Parameter | What it does |
|---|---|
| `InitialItemIndex: 1234` | Opens the list with that row at the top of its box — drawn there on the first render, prerendered pages too. Applied once, clamped to the rows there are. |
| `Anchor: VirtualAnchor.End` | Follows the tail, as a log or a chat does: the list opens at its last row, and rows added at the end scroll into view while the reader is at the bottom; scrolled up, it stays put; back at the bottom, it follows again. `VirtualAnchor.Start` (the default) keeps a box at the top at the top; `None` holds neither edge; the flags combine. |
| `Scroller: _scroller` | Scrolls to a row from code: `await _scroller.ScrollTo(500)` brings row 500 to the top of the box and finishes once it is in view. The latest call wins. |

```csharp
private readonly VirtualScroller _scroller = VirtualScroller.New();   // in a field, like ElementRef.New()
private readonly List<LogLine> _log = [];

Virtualize.Items(
    ctx => Div.Style("height:320px; overflow:auto;").OnScroll(ctx.OnScroll)[Lines(ctx)],
    _log,
    ItemSize: 24,
    Anchor: VirtualAnchor.End,
    Scroller: _scroller)

Button.OnClick(() => _scroller.ScrollTo(0))["Back to the first line"]
```

For lazy / server-paged data pass `ItemsProvider:` instead of the items list. **The
provider must propagate the `CancellationToken` it receives** or it will leak in-flight
requests:

```csharp
ItemsProvider: async req =>
{
    var page = await _api.GetRows(req.StartIndex, req.Count, req.CancellationToken);
    return new ItemsProviderResult<Row>(page.Items, page.TotalCount);
}
```

Provider mode caches by index, marks rows `IsPlaceholder` while a page is in flight, and
cancels + disposes superseded requests (and on unmount).

Pass **`InitialTotalCount:`** as well when the first paint matters. Until the provider has answered
there is no total, so there is no window and your body renders *no rows at all* — an empty box that
pops into a full list when the fetch resolves. That is a layout shift on every load, and on a
prerendered page it makes the markup's shape depend on when it was sampled. With an estimate the
window is drawn at full size immediately, every row flagged `IsPlaceholder`, so a body that already
renders a pending row needs no new branch:

```csharp
ItemsProvider: FetchRowsAsync,
ItemSize: 32,
InitialClientHeight: 360,
InitialTotalCount: 500        // a guess; the provider's real total replaces it on the next paint
```

An estimate is all it needs — the real count wins as soon as the provider reports one, and only the
spacer heights change. It is the provider-mode sibling of `InitialClientHeight`, and for the same
reason: the first render happens before the thing that knows the answer has answered. Ignored in
items mode, where the count is never in doubt.

**The kit's long lists sit on the same window.** `Ui.Select` (listbox and combobox) and `Ui.Pillbox` draw every option
up to a hundred, as Flux does, and past that only the rows in view — on `Virtualize`'s fixed-height arithmetic (every
option one line, cut short), held by the select itself so its rows stay its own. Nothing to write: a select of 1098 vehicles puts about thirty rows on the page,
searches all of them, and its keys, type-ahead and ARIA reach every one ([UI kit](ui-kit.md#select)).

**Items mode** — a fixed in-memory list, windowed:

<!-- demo:virtualize-items -->

**Provider mode** — rows fetched on demand as they scroll into view:

<!-- demo:virtualize-provider -->

**A log** — lines of any length between `ctx.Above` and `ctx.Below`, following the tail with `Anchor: VirtualAnchor.End`, and back to the first line with `ScrollTo`:

<!-- demo:virtualize-log -->

---

## Keyed lists

A `.Key(…)` on a list item gives it a stable identity across renders, so a reorder **moves** the live
DOM node (with its focus, caret, and uncommitted input) instead of detaching and re-creating it. This
is the same reconciliation identity the diff uses everywhere — not a reactive prop.

What a keyed row holds is the row's: an unkeyed component inside it — a cell, a counter, a row's delete menu — is
told apart by its order among that row's children, so its state and its handlers follow the row when rows above it
are removed or reordered ([composition](composition.md), #1309).

<!-- demo:keyed-lists-reorder -->

A **master-detail** grid is the same identity trick at work: each order row carries a `Key`, and expanding
one **inserts a keyed detail `<tr>`** right after it. The diff reconciles that as an in-place keyed insert
(collapse → remove), so the other open rows keep their own independently-sorted inner grid across the change
— no wholesale re-render of the table:

<!-- demo:master-detail -->

---

## Toast messages

Toasts are built in. Say something to the person using the app from anywhere — an event handler, a save, a
render — with nothing injected and nothing mounted:

```csharp
private async Task Save()
{
    await Product.Create(_model);
    Toast.Success("Saved");
    Routes.ProductsPage().Go();   // the toast shows on the page they land on
}
```

`Toast.Info`, `Toast.Warning` and `Toast.Error` say the rest. A toast can carry a heading, a button or a link,
and its own time on screen:

```csharp
Toast.Success("Your order was placed").Heading("Order 42");
Toast.Info("Changes saved.").Action("Undo", UndoChanges);          // runs it, then dismisses the toast
Toast.Success("Invoice created.").Link("View invoice", Routes.InvoicePage(invoice.Id));
Toast.Error("Payment failed").For(30.Seconds);
Toast.Error("Couldn't reach the server").UntilDismissed();   // or .For(TimeSpan.Zero), Flux's duration: 0
```

<!-- demo:toast-built-in -->

A toast belongs to the session, not the page, so one raised by the handler that navigates survives the navigation
and shows on the destination, even when the handler awaited in between and the page it left had shown it already. One
from before the reader's last press or link goes with the page it was on, as Flux's does on `wire:navigate`; `Ui.Toast.Persist()` in the layout keeps it, as Flux's `@persist('toast')`. The host draws them — as the [UI kit](ui-kit.md)'s `Ui.Toast`, or in a small
look of Rask's own when the kit is off — in the bottom end corner, one at a time, each gone after five seconds
unless it says otherwise. Where they appear and how long they stay is the app's to set, in `Program.cs` or
`appsettings.json`:

```csharp
RaskApp.Create(args)
    .Configure(c => c.Toasts.At(Ui.ToastPosition.TopEnd).For(8.Seconds))
    .Run<App>();
```

```json
{ "Rask": { "Toasts": { "Position": "TopEnd", "Duration": "00:00:08" } } }
```

For anything else — a stack, the inverted look — place the kit's toast in your layout and the built-in one
steps aside:

```csharp
Ui.ToastGroup[Ui.Toast]          // toasts stack, and the deck opens under the pointer
Ui.Toast.TopEnd.Invert()         // one at a time, dark on a light page
Ui.Toast.Persist()               // toasts showing stay across navigations
```

### Your own look

Mount a `ToastOutlet` anywhere and the built-in one steps aside — your outlet gets every toast, and draws
them through `Template`, which receives the messages showing now and a `dismiss(id)` callback:

```csharp
protected override Component? Render() =>
[
    Router,
    ToastOutlet.Template((messages, dismiss) =>
        Div.Class("notices")[messages.Select(m => Div.Key(m.Id).Class("notice")[
            m.Message,
            Button.OnClick(() => dismiss(m.Id))["×"]])]),
];
```

Each message is delivered to exactly one outlet and never reappears on a later render, and stays — across
navigations too — until it is dismissed. `AutoDismissAfter` sets
how long a toast stays in your outlet when it did not say (`.For`, `.UntilDismissed()`).

### In a test

A toast is on screen, so a test that visits the page sees it: `page.Shows("Saved")`. A test that runs no page
records them instead:

```csharp
using var toasts = Toast.Fake();

await Orders.Place(cart);

toasts.Shown("Order placed").Once();
toasts.Shown("Order placed").As(ToastLevel.Success);
toasts.Shown("Payment failed").Never();
```

## Drag and drop

A headless drag-and-drop primitive lives in `Rask.Core/DragAndDrop`. It tracks the
dragged item and the drop target and raises a callback when an item is dropped; you own
the visuals — a sortable list and a kanban board built on the same primitive:

<!-- demo:drag-drop-sortable -->

<!-- demo:drag-drop-kanban -->

---

## Error boundaries

An error boundary catches an exception thrown by a descendant — during an event handler **or** during
render — and shows a fallback instead of tearing down the whole app. The nearest boundary you wrote handles it;
everything outside it (the navbar, the rest of the page) keeps running, and `Recover` restores the
healthy subtree. Boundaries nest, so a local failure stays local. With no boundary of yours around the part, a
handler that throws leaves the page as it is and an error toast says so; only a render that throws reaches
the root error page ([lifecycle](lifecycle.md#what-a-visitor-sees-when-something-throws)).

The `Fallback` is handed the exception so it can choose its words, **not** so it can print them: an
exception's message or type name on a page can carry a path, a query or a user's data, and the boundary has
already logged it ([what a visitor sees](lifecycle.md#what-a-visitor-sees-when-something-throws)). Each
fallback below says one fixed sentence and offers the way back.

<!-- demo:boom-handler -->

A render-time throw is rewound cleanly (the serializer discards the partial output) and caught exactly
once:

<!-- demo:boom-render -->

Nested boundaries — the innermost one catches, leaving its siblings untouched:

<!-- demo:boom-nested -->

### A handler that refuses

Not every exception is a fault. When the app says no on purpose, to the person who asked, it throws a
case of its own deriving `Conflict` (namespace `Rask`), whose `Sentence` is written for them — and that sentence
is the one shown. A handler that lets it through is answered with that sentence as an error toast. No boundary
is tripped, nothing is logged as an error, there is no reference to quote, the page keeps whatever the handler
changed before it threw, and the next click is answered. Press the button twice:

<!-- demo:refused-handler -->

Any exception that carries field failures is a refusal the same way: `IFieldFailures`, which `Conflict`,
`NotFound`, `UnprocessableContent` and `Forbidden` all are. The store's own refusals arrive like that:

```csharp
// The confirm button of a list's bin. The store refuses: "The trailer cannot be deleted: a waybill refers to it. Delete or change that waybill first."
async Task Delete(Guid id)
{
    await Trailer.Delete(id);   // throws InUse — nothing to catch
    _asking = false;            // not reached, so the dialog stays open, as the handler left it
}
```

The sentence is the refusal's own, the same in Development and in Production. Several failures in one
exception are one toast, each different sentence once, in order. A failure that names fields is said in the
toast as well: outside a form there is no field to put it under ([in a form](forms-validation.md#the-database-said-no)
it goes there). The exception is recognised inside an `AggregateException` or a `TargetInvocationException`
too. Every other exception trips
the boundary you wrote around it, or is [a handler that fails](#a-handler-that-fails). A refusal in a
hand-wired host whose layout draws no toasts goes to the boundary too — there would be nowhere to read it.

The same refusal thrown from a `Render` or a lifecycle hook shows its sentence on the error page (the
first request answers with its status — 409 for a `Conflict`), and on a request that is not a page — an endpoint,
a controller — it is a problem document with that status whose `detail` is the sentence. Every other exception there answers a problem document too, by
default, carrying a reference and nothing of the exception ([a request that is not a
page](lifecycle.md#a-request-that-is-not-a-page)).

### A handler that fails

A handler that throws anything else — the database is down, a null where a row should be — with **no
`ErrorBoundary` of yours around it** does not replace the page. The page stays as the handler left it, the
reader gets one error toast, and the next click is answered:

```text
That did not work. Please try again. The problem has been recorded. If it keeps happening, quote this reference: K7WQ2MZP
```

```csharp
// No try/catch, no boundary: the list, its filter text and the open dialog are all still there.
async Task Delete(Guid id)
{
    _attempts++;                 // rendered: it happened before the throw
    await Trailer.Delete(id);    // throws SqlException
    _asking = false;             // not reached
}
```

Nothing of the exception is in the toast or in the frame that carries it outside Development; it is logged
once at Error on `Rask.Errors` with the reference the toast shows
([what a visitor sees](lifecycle.md#what-a-visitor-sees-when-something-throws)). In Development the toast
adds the exception's type and message, and the overlay shows the rest. The sentence is
`RaskString.HandlerFailed` ([localization](localization.md)).

Which of the two a fault gets is decided by where the handler was **written**:

| The handler | What the reader gets |
| --- | --- |
| is written in a component with no boundary of yours around it | the toast; the page stays |
| is written in a component inside an `ErrorBoundary` you wrote | that boundary's fallback, as above — a boundary is a request to take that part over |
| is the page's, handed to a child or a kit control (`Ui.Button.OnClick(Delete)`, `Ui.Pagination.OnPage`, a select's `OnChange`) | decided by the page that wrote it, not by where the control sits |
| throws after an `await` | the same as before one |
| is a form's submit | [the form's own sentence](forms-validation.md#a-save-that-fails), *The save failed. Please try again.* |
| throws `OperationCanceledException`, as `Ui.Confirm.Require` does on a No | nothing: the work was called off, and the page is drawn as the handler left it |
| runs where no toast can be drawn (a hand-wired host with no outlet) | the boundary, as before — a fault is never swallowed |

A `Render` or a lifecycle hook that throws is never a toast: there is no page left to keep, so the nearest
boundary — yours, or the app's own error page — takes it. To say something of your own for one failure,
catch it in the handler and raise the toast you want.
