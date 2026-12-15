# Validation

Validation is built in, and it has two sides. **This page is the type side**: a rule that must hold wherever a
value travels — in a form, in a job's payload, in a posted HTTP body — lives on the type: a value object's own rule,
an aggregate's `Saving()`, a plain model's `Rules()`. It runs with nothing declared, and this page says which one to
write, where each runs, and what a caller gets back when one fails.

**The form side** — `.Validate(…)` beside one input or across a form's fields, either of them `async`, when the rules
run, the indicator while one is pending and the message under its field — is
[forms — validation](forms-validation.md). The rules this page describes are shown there by the same form, with
nothing written on it.

> Included in [`Rask.Server`](../README.md) and [`Rask.Wasm`](../README.md) — nothing to install, and nothing to turn
> on. Inline `.Validate(…)` rules run beside the rules a type carries, and beside the rule the store owns — a unique
> index, a range that must not overlap — which a form [checks before the save](forms-validation.md#the-database-said-no).

Rask asks no DataAnnotations validation attribute and no FluentValidation validator. A rule is C#: a value object's
arguments, or a method that yields a `Problem`. A validation attribute left in an app (`[Required]`, `[StringLength]`,
`[Range]`, `[DataType]`, …) is the compile error [RASK369](diagnostics.md#rask369), and `IValidatableObject` is
[RASK370](diagnostics.md#rask370); each has a quick-fix ([upgrading](upgrading.md)).

## Which one do I write?

Pick by what the rule is about:

| The rule | Write it as | Why there |
| --- | --- | --- |
| One value, always true — a length, a range, a pattern, an e-mail address | A value object: `public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 80);` | It refuses a bad value as it is made — in a form as its field is committed, in a JSON body as it is read, in a save — and gives its column its length ([domain](domain.md)) |
| A value must be given | Hold it without `?`: a value object, a typed id or a value type | It is required by its type: a form says so and refuses it empty; a typed id at its default is unset |
| The aggregate as a whole — its rows together, a state it may not be saved in, whether it may be deleted | `Saving()`, `Creating()`, `Updating(changed)`, `Deleting()` on the aggregate | Every save asks it, however the row was changed ([data — what every save asks](domain.md#what-every-save-asks)) |
| Several members of a model that is no aggregate — an endpoint's body, an entry's request, a job's payload, a form's or a filter's own model | `IRules` on the type: `Rules()` yields a `Problem` per broken rule | Every place the model travels asks it, each problem under its member ([below](#a-models-own-rules-irules)) |
| No two rows alike, or a row still referenced | `HasIndex(…).IsUnique("…")`, `OnDelete(…, "…")` in `Configure` | The database owns it; a form asks before the save, and a collision comes back as a field message ([data](data.md#what-a-unique-indexs-violation-says)) |
| Several fields of one form together — two passwords match, an end after a start | `.Validate(…)` on the `Form` | Its message belongs to the form, not to one input ([forms](forms-validation.md#a-rule-across-fields)) |
| Needs a service or I/O | An async `Saving()` on the aggregate, or an async `Rules()` | The save, or every place the model travels, asks it ([below](#a-writes-rules-are-the-domains)) |

A rule a single input owns and nothing else needs — a hint while the user types — can stay as `.Validate(…)` on
that input. A field that must be filled only in some cases says so with `.AriaRequired(() => model.IsCompany)` — the
control announces it while the condition holds (a `Ui.*` control also draws its *Required* badge) — and the rule
itself is a `Rules()` line.

## Where it runs

| Where | What runs | Guide |
| --- | --- | --- |
| A form | Each bound field's value object rule and required-by-type check as it is committed, the inline `.Validate(…)` rules, then the model's own `Rules()` (an `IRules` model) as a field is committed and on submit | [forms-validation.md](forms-validation.md) |
| An entry called with its request | The request's own `Rules()` (a generated request is `partial`, so it can implement `IRules`), then the entry's save | [domain](domain.md#what-a-form-over-an-entry-asks-by-itself) |
| A job's payload, at `Jobs.Enqueue` / `Jobs.Run` | The payload's value objects, as it was made, then its own `Rules()` | [jobs.md](jobs.md) |
| An `[OffThread]` call | Each argument's own `Rules()`, before the call leaves the page | [below](#an-offthread-call-is-checked-before-it-leaves) |
| Any save of an aggregate — `Save()`, `Update(id, apply)`, `Delete`, a `db:` context | Its bare columns' length, digits and NOT NULL, then `Saving()` (then `Creating()` or `Updating(changed)`) — or `Deleting()` for a delete | [data](domain.md#what-every-save-asks) |
| A controller action or a minimal API endpoint | The body's value objects as it is read, then its own `Rules()` — asynchronous rules included | [HTTP endpoints](#http-endpoints) |

A rule written on the type is asked the same way everywhere: a `Shipment`'s `Rules()` refuses the form that fills it,
the job that carries it **and** the `Shipment` posted to `/api/shipments`. Write the rule once.

## A model's own rules (`IRules`)

An aggregate says its rules across members in `Saving()`. A model that is no aggregate — an endpoint's body, an
entry's request, a job's payload, a form's or a filter's own model — says them in `Rules()`, by implementing `IRules`
(`Rask.Values`):

```csharp
public sealed class PlaceOrder : IRules
{
    public CustomerId Buyer { get; set; }                    // required by its type
    public Quantity Quantity { get; set; } = null!;          // a value object: its own rules, as it is read
    public bool Gift { get; set; }
    public GiftNote? Note { get; set; }

    public async IAsyncEnumerable<Problem> Rules()
    {
        if (Gift && Note is null)
        {
            yield return Problem.At(Note, "A gift carries a note.");
        }

        if (!await Customer.Where(c => c.Id == Buyer).Any(Current.Cancellation))
        {
            yield return Problem.At(Buyer, "There is no such customer.");
        }
    }
}
```

Nothing is registered. Every problem is told at once, each under the member it names — `Problem.At(Note, "…")`, a
row's with `Problem.At(() => Lines[i].Quantity, "…")` — or `Problem.Whole("…")` for the model as a whole, under the
empty key. A `Problem.When(…)` counts only while its condition holds. The rules are asked, the same way, by:

- **a form** over the model: as a field is committed and on submit, each message under its field
  ([forms](forms-validation.md#rules-the-model-says-itself-irules));
- **an entry** called with its request, before the entry makes it into its arguments;
- **`Jobs.Enqueue` and `Jobs.Run`**, for a job's payload, and the page, before an
  [`[OffThread]`](cqrs.md#off-the-pages-thread--offthread) call leaves for its worker — refused as an
  `UnprocessableContent`;
- **a minimal API and a controller action** that bind it: the [422 problem](#a-rejected-request), each problem under
  `errors.<Field>`.

A single value's rule — a length, a range, a pattern — stays in its value object, which refuses a bad value as it is
made and as a body is read ([below](#a-value-refused-as-the-body-is-read)); `Rules()` is for what is about several
members together, or what has to ask the store.

**From Rails and Laravel.** `IRules` is what `validate :delivery_after_pickup` is on an `ActiveModel::Validations`
model and what `after()`/`withValidator` is on a Laravel `FormRequest`: the rules travel with the type, and a failure
names its attribute (`errors.add(:delivery, …)`, `$validator->errors()->add('delivery', …)`). Unlike Rails, the
model's single values are value objects that refuse a bad value as they are made, so `Rules()` is left with only what
spans members. Unlike a `FormRequest`, the same type is checked by the form that fills it, the job that carries it
and the endpoint that reads it — and a refusal answers 422 with `errors` by field, as Laravel's does.

## A write's rules are the domain's

A rule about what may be saved is the domain's — a value object's, the aggregate's `Saving()`, a unique index — and
the save asks it however the write arrived: a page's entry, a job, a minimal API
([what every save asks](domain.md#what-every-save-asks)). A rule that needs a service or the database is an async rule
there:

```csharp
protected override async IAsyncEnumerable<Problem> Saving()
{
    if (!await Customer.Where(c => c.Id == CustomerId).Any())
    {
        yield return Problem.At(CustomerId, "There is no such customer.");
    }
}
```

A **bare column** — a `string` or a `decimal` property with no value object around it — is checked by the save
against what its `Configure` says of it: past `HasMaxLength(n)` it is refused with `Rules.TooLong(n)`, a number with
more digits before the point than `HasPrecision(p, s)` leaves (`p - s`) with *"Enter at most p digits, s of them after
the decimal point."*, and a NOT NULL text column holding `null` with `Rules.Required` — each under the field, before
anything is written. Digits past the scale are not refused: the database rounds them to the scale as it stores. A new row is checked whole, a
stored one only in the columns the save changes. A value object's column is its value object's to say, which refused
a bad value as it was made.

A **job's payload** is checked when it is enqueued, by its own `Rules()`: an invalid job throws
`UnprocessableContent` at `Jobs.Enqueue`, field by field, and nothing is written ([jobs.md](jobs.md)). Every rule runs
and their failures are collected — a caller fixing a payload wants the whole list.

<a id="rejected"></a>

## A rejected request

In process, a failure reaches the caller as an `UnprocessableContent` whose `Errors` are grouped by
field, with the empty key holding rules about the request as a whole. It also names its fields for a form
(`IFieldFailures`): let it out of a `Form`'s submit handler and each message is shown under the field it is
about, when the form's model is the request — the field names are the request's property paths.

Over a [minimal API endpoint](http-endpoints.md) it becomes **422** `application/problem+json`:

```json
{
  "type": "https://github.com/pal-tamas/rask/blob/main/docs/validation.md#rejected",
  "title": "Validation failed",
  "status": 422,
  "errors": {
    "Product": ["No such product."],
    "Quantity": ["Quantity must be at least 1."]
  }
}
```

The `type` is stable across releases, so it is the right thing for a client to branch on.

Note that this is the one failure whose text crosses the wire. A handler exception is opaque by
default because its message is written for an operator and routinely names tables, paths and
credentials; a validation message is the opposite — it was authored to be shown to whoever sent the
request.

Inside a form nobody catches it. A submit handler that throws an exception carrying field failures
leaves each message [under its field](forms-validation.md#the-database-said-no).

What raises it:

- a body's value object that refused a value as the body was read
- a model's own `Rules()` that yielded a problem
- a save that a rule refused — `Saving()`, a bare column's limit — or that violated a unique index declared with a
  message, [`IsUnique("…")`](data.md#what-a-unique-indexs-violation-says) — under the index's fields

A delete of a row that is still referenced —
[`OnDelete(behavior, "…")` or Rask's own sentence](data.md#what-deleting-a-referenced-row-says) — is no
`UnprocessableContent` but an `InUse` (a `Conflict`, **409**), its sentence under the empty key, because it is about
no field.

### An `[OffThread]` call is checked before it leaves

Each record or class argument of an [`[OffThread]`](cqrs.md#off-the-pages-thread--offthread) call is asked its own
`Rules()` **before** the call is sent to its worker, so an invalid one costs nothing but the check. In the worker each
value object argument is read again through its rules, and a non-`?` argument left `null` is refused there.

Catch **both**: a rejection caught before the hop and one that only the worker could evaluate are both an
`UnprocessableContent`, with the same field map in `Errors`.

Events are not validated: a rule on an event would be enforced nowhere; put it on the aggregate that raises it.

## HTTP endpoints

An [endpoint](http-endpoints.md) asks the same rules, with nothing declared: the body's value objects as it is read,
then its own [`IRules.Rules()`](#a-models-own-rules-irules). A controller action and a minimal API both reject an
invalid request with the [422 shown above](#a-rejected-request) — the same document from the same `type`, so one
client-side handler covers every seam.

```csharp
public sealed partial record Reference(string Value) : Text(Value, MaxLength: 20);
public sealed partial record Quantity(int Value) : Integer(Value, Min: 1, Max: 100);

public sealed class NewOrder : IRules
{
    public Reference Reference { get; set; } = null!;
    public Quantity Quantity { get; set; } = null!;

    public async IAsyncEnumerable<Problem> Rules()
    {
        if (await Order.Where(x => x.Reference == Reference).Any(Current.Cancellation))
        {
            yield return Problem.At(Reference, "That reference is already used.");
        }
    }
}
```

The same rules run on both of these, and in a form over a `NewOrder`:

```csharp
[HttpPost("")]
public ActionResult<Order> Place(NewOrder body) => …;      // a controller action

app.MapEndpoints(e =>
    e.MapPost("/api/orders", (NewOrder body, AppDb db) => …));   // a minimal API
```

**The asynchronous rule is the point.** MVC's `ModelState` is synchronous, so a rule that asks the store could never
ride the platform's own pass. Rask adds an asynchronous filter beside it: an action filter for controllers, an
endpoint filter for minimal APIs.

Only what the **caller** sent is asked. An injected service is left alone — a `DbContext` bound as an endpoint
parameter is the container's, not the request's.

### A value refused as the body is read

A body's value objects are made as it is read, through their rules, so a bad value is refused before any filter runs:
`{"seats":0}` for a `Seats Seats` whose rule is `Min: 1`. Every endpoint answers it with the same
[422 problem](#a-rejected-request) — a controller, and a minimal API whether or not it is mapped through
`MapEndpoints` — the sentence under the member it was read for — `errors.Seats`, a row's under
`errors["Lines[1].Seats"]` — never the serializer's own words, which name the CLR types. (The field is the C# member, found through
the serializer's own metadata for the body's type: `$.lines[1].seats` is `Lines[1].Seats`, and a member renamed with
`[JsonPropertyName("return_seats")]` is `ReturnSeats` — the same key `Problem.At(ReturnSeats, …)` in its `Rules()` lands
under. A name no metadata knows, such as a dictionary's key, is the JSON name with its first letter capitalised.)

### Where the filter reaches

A controller is covered wherever it lives; MVC runs its filters for every action.

A minimal API is covered when it is mapped through `app.MapEndpoints(e => …)`, which is where an app
writes them. ASP.NET has no such thing as a global endpoint filter — a convention reaches only what is
mapped into the group carrying it — so an endpoint mapped somewhere else asks for the convention by
name:

```csharp
var app = raskApp.Build<App>();
app.MapPost("/api/orders", (NewOrder body) => …).RequireRaskValidation();
```

A host assembled by hand, without `RaskApp`, adds the services half itself:

```csharp
builder.Services.AddRaskApiValidation();
```

### What it leaves to ASP.NET

Model binding's own failures on a controller — a value that would not convert, a body that would not read — are
carried into the same 422 document. .NET's own endpoint validation (`AddValidation()`) is not switched on: its filter
would answer in a shape no Rask client reads, so the group Rask maps minimal APIs into steps it aside.

## See also

- [forms-validation.md](forms-validation.md) — inline `.Validate(…)` rules, value-object rules, async, and the validating indicator.
- [forms.md](forms.md) — binding and the `EditContext`.
- [domain.md](domain.md) — value objects and what every save asks.
- [diagnostics.md](diagnostics.md#rask369) — RASK369 and RASK370, the leftover attributes and `IValidatableObject`.
