<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Core

The core of Rask, a full-stack .NET web framework: C# components and the element chain, routing, forms, the typed browser APIs and scoped CSS/TypeScript, with the source generators and build integration that make them work. Shared by the server host (Rask.Server) and the browser host (Rask.Wasm); reference it on its own from a library of components.

A value that carries its own rule: a name, a price, a period. One line declares it, and the form, the column and the message under the field follow from it.

```csharp
public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 200);
public sealed partial record Vin(string Value) : Text(Value, MinLength: 17, MaxLength: 17, Upper: true);
public sealed partial record UnitPrice(decimal Value) : Number(Value, Min: 0, Scale: 2);
public sealed partial record InvoiceDay(DateOnly Value) : Day(Value, NotAfterToday: true);
public sealed partial record KmRange(int Start, int End) : Range(Start, End, Strict: true);
```

```csharp
var price = UnitPrice.Create(9.90m);
var dearer = price.Value + 1;                       // what it holds is .Value
```

A rule over several members is a [`Problem`](https://rask.sh/docs/rules/) under the one it is about:

```csharp
public sealed partial record Opening(DateOnly? Date, decimal? Quantity) : Value
{
    protected override IEnumerable<Problem> Rules()
    {
        if (Date is null != Quantity is null)
        {
            yield return Problem.At(Quantity, "Give both, or neither.");
        }
    }
}
```

`Create` checks the rules and refuses what breaks them, so a value that exists is right and no code after it checks again. Trimming, the column's length, the input's `min` and `step` need nothing more.

## What to derive from

| Base | Holds, and the rules it takes |
|---|---|
| `Text` | a text, never blank: `MaxLength`, `MinLength`, `Pattern`, `Upper`, `Lower`, `Required: false` |
| `Number` | a decimal: `Min`, `Max`, `Scale`, `Precision`, `Round` |
| `Integer` | a whole number: `Min`, `Max` |
| `Day` | a date: `NotBefore`, `NotAfter`, `NotAfterToday` |
| `Moment` | an instant in UTC: `NotBefore`, `NotAfter`, `NotAfterNow` |
| [`Range`](https://rask.sh/docs/ranges/) | two ends, the second not before the first: `Strict`, `Min`, `Max` |
| `DateRange` | a first and a last day, used as it is |
| `Email`, `Phone`, `Url`, `Password`, `Multiline` | a text that also picks the input's type and keyboard |
| `Value` | any members, with rules you write in `Rules` |

A base whose rules are arguments also takes a `Message`, said instead of Rask's own words.

## Making one

| Call | When a rule is broken |
|---|---|
| `UnitPrice.Create(5m)` | throws; a form shows it under the field, an endpoint answers 422 |
| `UnitPrice.TryCreate(5m, out var price, out var problems)` | answers `false` and says why |
| `UnitPrice.CreateOptional(null)` | nothing given is `null`; anything else as `Create` |

## The common mistake

Writing the rule once more beside the value: an `if` in the page, a `[MaxLength]` on the property, a check in the aggregate. A property is the value object, `UnitPrice Price`, and only a `bool` or an `enum` stays what it is.

More guides of this package:

- [Rules of a save](https://rask.sh/docs/rules/)
- [Queries](https://rask.sh/docs/query/)
- [Commands](https://rask.sh/docs/commands/)
- [Events](https://rask.sh/docs/outbox/)
- [Money](https://rask.sh/docs/money/)
- [Fixed lists](https://rask.sh/docs/codes/)
- [Ranges that may not overlap](https://rask.sh/docs/ranges/)
- [Who may do what](https://rask.sh/docs/authorization/)
- [Who a live page belongs to](https://rask.sh/docs/live-user/)
- [HTTP & files](https://rask.sh/docs/http-and-files/)
- [Writing components](https://rask.sh/docs/building-components/)
- [Handlers and callbacks](https://rask.sh/docs/callbacks/)
- [Values for everything below](https://rask.sh/docs/context/)
- [Tags](https://rask.sh/docs/elements/)
- [Routing](https://rask.sh/docs/routing/)
- [Moving the reader](https://rask.sh/docs/navigation/)
- [Lifecycle](https://rask.sh/docs/lifecycle/)
- [Live pages](https://rask.sh/docs/render-modes/)
- [What a page answers](https://rask.sh/docs/page-response/)
- [Toasts](https://rask.sh/docs/toasts/)
- [Drag and drop](https://rask.sh/docs/drag-and-drop/)
- [Long lists](https://rask.sh/docs/long-lists/)
- [When something fails](https://rask.sh/docs/errors/)
- [Work beside the page](https://rask.sh/docs/off-thread/)
- [Cached parts of a page](https://rask.sh/docs/cached-fragments/)
- [Styles and scripts of a component](https://rask.sh/docs/js-interop/)
- [Element refs](https://rask.sh/docs/element-refs/)
- [Wrap a JavaScript library](https://rask.sh/docs/js-libraries/)
- [Styles with Tailwind](https://rask.sh/docs/tailwind/)
- [Forms](https://rask.sh/docs/forms/)
- [Binding](https://rask.sh/docs/form-binding/)
- [Form rules](https://rask.sh/docs/form-rules/)
- [Validation](https://rask.sh/docs/validation/)
- [Building form controls](https://rask.sh/docs/form-controls/)
- [Languages](https://rask.sh/docs/localization/)
- [Dates, numbers and order](https://rask.sh/docs/formatting/)
- [An address per language](https://rask.sh/docs/url-per-language/)
- [Secrets](https://rask.sh/docs/secrets/)
- [What survives a deploy](https://rask.sh/docs/surviving-a-deploy/)
- [Pages written at publish](https://rask.sh/docs/prerendering/)
- [Share and gesture triggers](https://rask.sh/docs/sharing/)
- [IndexedDB](https://rask.sh/docs/indexeddb/)
- [Passkeys in the browser](https://rask.sh/docs/webauthn/)
- [Browser APIs](https://rask.sh/docs/browser-apis/)
- [Mobile and PWA](https://rask.sh/docs/pwa/)

## Install

```sh
dotnet add package Rask.Core
```

The whole guide: https://rask.sh/docs/value-objects/
