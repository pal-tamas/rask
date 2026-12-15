# Building components — the chain

Markup in Rask is C#. You name a component and chain onto it; there is no `new`, no factory call, and no
`using` to remember.

```csharp
Div.Class("panel")[
    H2.Class("mb-1 text-lg font-semibold")["Products"],
    P["Everything we sell."]
]
```

The `[…]` is an indexer, not a collection initializer, so the last child takes no trailing comma.

The name is the component. `Div` *is* a `Div`, so `.` shows every property it has — its own and the whole
inherited HTML surface. Children go in the indexer.

A `bool` step turns on with no argument, and `Class` takes its names in parts — a null or blank part is left
out, so a conditional class needs no string arithmetic:

```csharp
Button.Disabled()["Save"]                                 // Disabled(true)
Button.Disabled(_saving)["Save"]                          // decided at run time
Div.Class("p-4 rounded", _wide ? "w-full" : "w-1/2")      // "p-4 rounded w-full"
Li.Class("item", _active ? "active" : null)
Ui.Table.Class("w-full").Class("mb-8")                    // "w-full mb-8" — a second Class adds
```

A second `.Class(…)` adds to the first by the same rules rather than replacing it, and so does every other
class-carrying step — a kit component's `ContainerClass`, `InputClass`, `TrackClass` and the rest. The join starts
afresh on every render, so re-rendering never grows the list. Repeated names are kept as written; nothing removes
them.

## Components that need something first

Some components cannot exist until you have told them something. A form control does not know what type it
binds until you say, and a component of your own can ask for a title before anything else. Those properties
are **steps** rather than setters, and the chain asks for them first:

```csharp
Ui.Input.Bind(() => order.Email).Label("Email")
```

`Bind` comes first because it says what the input holds; several required steps come first in any order. Everything optional follows. Miss
one and there is nothing to render: the component does not exist yet, so the mistake is a compile error at
the point you made it, not a null at runtime.

## Bound and controlled

A form control is either **bound** to a model expression or **controlled** by a value you hold. You choose
at the first step:

```csharp
Input.Bind(() => _form.Name).Validate(name => Rules.Text(name, 100)).Id("name")   // bound
Input.Value(_text).OnChange(v => _text = v)                           // controlled
```

**The two openings are mutually exclusive**, and the compiler still says so. They live on the chain's
entry and nowhere else, so taking one hands back the control itself and the other is simply not a member
of it. A control bound to an expression *and* handed a value would have two sources of truth with nothing
to decide between them, and the chain cannot express it.

Everything after the opening is an ordinary step on the control, in any order — `Validate`, `AfterBind`,
`Checked`, `OnInput`, `OnChange`, `Placeholder`, `Type`, `Required`, and the whole `Class`/`Id`/`Aria`
element surface.

That is a change: each mode's steps used to be declared only on that mode, so a `Validate` on a
controlled chain did not compile. The chain carried a `Bound` or `Controlled` type argument to arrange
it, and that type argument had to be threaded through every generated signature, forced the ordering
rules that came with it, and kept accumulating members that were silently unreachable. What it bought is
narrower than it looks: choosing a mode is still enforced, because the openings are exclusive. What is
no longer enforced is which steps *follow* one — a `Validate` on a controlled control compiles and does
nothing, as an unread property always could.

Both spellings infer the type from what you passed. A control you give no value at all names its type with
`Of<T>()`:

```csharp
Input.Of<string>().Placeholder("Anything")
```

## Two things to settle

A few components need more than one fact before they exist. `Ui.Select` binds a value *and* offers
options:

```csharp
Ui.Select.Bind(() => _m.Country)                       // T — what the model holds, and the mode
        .Listbox.Label("Country")[
    Ui.SelectOption.Value("hu")["Hungary"],            // the options are children: a value, and the words shown
    Ui.SelectOption.Value("gb")["UK"]
]
```

**The opening step is the one that pins the type argument**, and for a form control it is also where the
mode is chosen: `Bind` opens a bound control, `Value` a controlled one, and the two are mutually
exclusive because a control with both would have two sources of truth for one field. Everything else —
`Label`, `Placeholder`, `Listbox` — follows in any order, because none of them says anything about `T`.

That is a language constraint rather than a house rule: a step whose type mentions `T` cannot be
written before something has said what `T` is.

## Two components on one entry

`[RaskChainEntry("UiSelect")]` puts a component's openings on another component's entry, so the two read as
one name and the argument tells them apart: `Ui.Select.Bind(() => m.Country)` is one answer,
`Ui.Select.Bind(() => m.Tags)` several. The entry joined to may also be a plain container — no type to pin,
nothing required — as `Ui.Field` is:

```csharp
Ui.Field[Ui.Label["Email"], Ui.Input.Bind(() => m.Email), Ui.Error]   // the container, as always
Ui.Field.Variant(Ui.FieldVariant.Inline)[…]                            // its steps, unchanged
Ui.Field.Bind(() => m.Email)                                           // UiBoundField<string>, T from the lambda
```

The entry then hands back a seed that carries the container's own steps, its children indexer and a
conversion to it, and the generic component's openings beside them. Nothing is built until a step says
which of the two the chain is, and **the first step decides**: once `.Class(…)` or `[…]` has made it the
container there is no `Bind` to take, and once `Bind` has opened the other there is no container step. A
container that is an element, a second container on the name, or a container step an opening also takes is
two components claiming one name — [RASK040](diagnostics.md#rask040).

## What the IDE shows you

- Typing a component name and `.` on an ordinary component lists **every** setter it has.
- On a component with something outstanding, it lists **only what is still missing** — which is the answer
  to "how do I start?" rather than a hundred properties you cannot use yet.
- Once nothing is outstanding you get the component, and with it the full surface and the `[…]` indexer.

The intermediate types you may glimpse — `RaskSeed_…`, `RaskStage_…`, `RaskPending_…` — are generated
machinery. They are hidden from completion and never written by hand.

## Callbacks

Callbacks are ordinary properties, set like any other, and each one takes a synchronous or an
asynchronous handler at the call site:

```csharp
Button.OnClick(Save)["Save"]
Ui.Dialog.Open(_open).OnClose(() => _open = false)
```

On a component you write, an event is a `Callback` (or `Callback<T>` when it carries an argument), and a
value the framework asks you for — a template, a selector — is an `Fn<…>`:

```csharp
public Callback OnPick { get; set; }               // Pick or PickAsync — one property, either shape
public Callback<int> OnRate { get; set; }
public Fn<Product, Component>? Template { get; set; }
```

The chain's receiver is the component itself, and both are **structs**, not delegates. That is what keeps
`.OnPick(fn)` a setter: a delegate-typed property on the receiver would be *invocable*, and C# would read
the call as invoking it (CS1593) and never reach the step. There is no `OnPickAsync` twin to declare.
Declare an event as `Action<T>` or `Func<T, Task>` and [RASK096](diagnostics.md#rask096) stops the build with
`Declare 'OnPick' as Callback<int>, not Action<int>` — its quick-fix rewrites the type and the `?.Invoke` calls.

Fire an event with `await OnPick.Invoke();`, or hand a child's click straight on to it —
`Button.OnClick(() => OnRate.Invoke(n))` — which is awaited like any other handler. An unset event does nothing, so there is no null check, and a
non-nullable `Callback` is never a required step — leave it off the chain and it stays unset. `Invoke` returns a
`ValueTask` already complete for a synchronous handler, so the sync path never picks up a `Task`. Call a template
with `Template?.Invoke(item)`.

## Where the names come from

Every name you chain from is reached one of three ways, and each reads the same wherever you write it:

```csharp
using Rask;                        // every template's GlobalUsings.cs
using static Rask.Markup;            // the C# templates' too, so the tags are bare in any class

Div.Class("panel")[                          // an element: bare
    Ui.Button.Primary["Save"], // the UI kit: through `Ui`
    Trigger.Fullscreen.Template(g => Button.Data(g)["⛶"]).For(_video),   // a browser capability: through `Trigger`
    Validation.Message.Template(m => Span[m[0]]).For(() => _m.Email)     // form feedback: through `Validation`
]
```

- **Elements and markup primitives are bare** — `Div`, `Span`, `Text`, `Raw`, `Outlet`. A component
  inherits them; any other class (a test, a helper, a static factory) gets them from the templates'
  `global using static Rask.Markup;` — and with your own components too from your project's generated
  `Markup` class ([below](#your-own-components)). The `<html>` element is `Html`, like every other tag.
- **A family is reached through its group**, so typing the group lists it and nothing in it can shadow an
  element: `Ui.` (the [kit](ui-kit.md)), `Trigger.` (the browser-capability wrappers), and `Validation.` (a
  form's feedback).
- **When a member of your own takes an element's name** — a `Footer` property, a `Label` — the member wins
  inside that component, and `Markup.Footer` still reaches the element. The same holds for a step the
  generator writes for a small enum's value: `Ui.TableColumn.Code` (the `Code` column width) and `Ui.Button.Div`
  work from any component and are members of their sealed component, which reaches the element itself as
  `Markup.Code`/`Markup.Div`. A component that writes the element bare, or one that isn't sealed, keeps the step
  as an extension. Inside a component that one is hidden, so you write the setter instead: `.Width(ColumnWidth.Code)`.
- **Element types are MDN's, in `Rask.Core`** — `HTMLParagraphElement`, `SVGCircleElement` — so a signature names
  one with no import, and no type is named like an entry. Don't import `Rask.Core.Components` beside
  `using static Rask.Markup`, though: it holds the primitives' types (`Text`, `Raw`, `NavLink`), and a bare `Text(…)`
  would name both the type and the member (CS0229). The templates never import it.

## Your own components

Nothing above is special to the framework's components. A component you write gets the same surface:

```csharp
public sealed partial class ProductCard : Component
{
    public required string Title { get; set; }   // a step
    public string? Subtitle { get; set; }        // a setter
    public Callback OnPick { get; set; }         // a setter too — an event is never required

    protected override Component? Render() => …;
}

ProductCard.Title("Coffee").Subtitle("Dark roast").OnPick(Pick)
```

The entry is named after the type, so a name you share with a referenced library's component — your
`NotFoundPage` beside Rask.Dashboard's — is yours: your component gets the bare entry and the library's is
built through its entry host (`global::RaskEntriesRask_Dashboard.NotFoundPage`). Only two components of
your own on one name are [RASK040](diagnostics.md#rask040).

Outside a component — a test, a mail or job handler, a helper — your components come from the **`Markup`
class Rask generates into your root namespace** (as it generates `Routes`): the framework's tags, every
component of yours and every referenced component library's. Import it below the `namespace` line, where it
wins over a component type the namespace lookup would otherwise find first:

```csharp
namespace Shop.Tests.Catalog;

using static Shop.Tests.Markup;   // a test project's carries the app it tests

public sealed class ProductCardTests
{
    [Fact]
    public void The_title_is_the_heading() =>
        Assert.Contains("Coffee", ProductCard.Title("Coffee").ToHtml(), StringComparison.Ordinal);
}
```

A component declared in the file's own namespace keeps its bare name for the type there, so its entry is
`Markup.ProductCard` — which reads from anywhere under the root namespace with no `using` at all.
[RASK118](diagnostics.md#rask118) and [RASK043](diagnostics.md#rask043) say which, and their quick-fix writes it.

A non-nullable property with no initializer is required — the same rule
[RASK001](diagnostics.md#rask001) describes — so it becomes a step. Give it a nullable type or an
initializer if it is genuinely optional. Skip one and [RASK095](diagnostics.md#rask095) names it —
`'ProductCard' needs 'Title' before anything else — write ProductCard.Title(…).Subtitle(…)` — and its
quick-fix inserts the step.

**Never `= null!`** ([RASK199](diagnostics.md#rask199)). It made a non-nullable prop an optional step whose value is
a lie. An optional prop says so with `?` — `public string? Subtitle { get; set; }` — which the lightbulb writes. A
prop something else fills is written bare: `public Loader Loader { get; set; }` and
`[QueryParam] public string Tab { get; set; }` (the router binds them, and the chain keeps them optional steps), or
`[SkipFactory] public Grid Grid { get; set; }` (no step at all). Rask answers their CS8618, and the lightbulb deletes the
`= null!`.

**What a component asks for in its constructor** is not a step — the services hand it over. A class of your own is
registered for you (scoped, and what it asks for in turn), so `Program.cs` names none of them:

```csharp
public sealed partial class StockBadge(StockLevels levels) : Component { … }   // StockLevels: nothing to register
```

An interface needs its registration in `Program.cs` ([RASK367](diagnostics.md#rask367) says so when nothing registers
it); the whole list of what is and is not registered is in [getting started](getting-started.md#app-services).

## Lists of components

A chain that ends at the `[...]` children indexer is already a component, so projecting one has always
worked:

```csharp
Tbody[rows.Select(r => Tr.Key(r.Id)[Td[r.Name], Td[r.Total]])]
```

So does a chain that ends at a **step**: the receiver is the component, so `OpsBadge.Key(k).Label(v)`
is an `OpsBadge`, and a projection of those is a sequence of components:

```csharp
Div[scopes.Select(s => OpsBadge.Key(s.Key).Label($"{s.Key}={s.Value}"))]
```

Literals and a projection can also sit in one list, which saves a `Concat`:

```csharp
Div["Showing ", rows.Select(r => Row.Key(r.Id).For(r)), " of ", total]
```

Nested sequences flatten, so `SelectMany` is optional, and a sequence of plain values renders as text
exactly as a literal child does.

This last overload takes `object?`, so it is the one place in the chain where a mistake is not a
compile error: an element that is neither a component, nor a chain, nor a value with a text
representation throws while rendering, naming the type. A generic indexer cannot express the typed
version — C# forbids generic indexers, and a C# 14 extension block cannot declare one either
(`CS9282`).

Keys still matter. [RASK022](diagnostics.md#rask022) reads a chain that ends at a step, so a list item
without `.Key(…)` is reported in every one of the shapes above — as a build error when the item is a
component (it renders itself), a warning when it is a plain element.

## See also

- [Composition](composition.md) — context, callbacks, and passing components around.
- [Forms](forms.md) — binding, validation, and the form controls in full.
- [Diagnostics](diagnostics.md) — RASK001, RASK038, RASK095 and RASK096, which are the rules above stated as
  errors.
