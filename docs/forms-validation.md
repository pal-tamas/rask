# Forms — validation

**A rule that decides what may be saved lives in the domain**, and a form that writes asks it there: a value object's
own rule, the aggregate's `Saving()` and a unique index are shown under their field by
[a form over the entry's request](forms.md#an-entrys-request-and-uiformmodel) with nothing written on the form
([rules in a value object](#rules-in-a-value-object), [domain modelling](domain.md)); an operation's own refusal (a `Conflict` it throws) is shown above the form. This page is also how a form
that writes nothing — a search box, a filter, a sign-in — says its rules: `.Validate(…)` on an input, or on the form
for a rule that spans fields, and `Rules()` on a model of its own. There are no validation attributes and no
validator classes: a validation attribute left on a model is the compile error [RASK369](diagnostics.md#rask369).

This is the **form side**. Which rule to write, and where a rule on a type runs beyond the form — a job's payload,
an HTTP endpoint — and what a caller gets back when it fails, is the type side: [validation](validation.md).

‹ Back to [Forms & validation](forms.md)

## Inline validation

A rule takes the value and returns the messages that reject it. An empty sequence means valid.

```csharp
Input.Bind(() => _model.Email)
    .Validate(v => v.Contains('@') ? [] : ["Email looks wrong."])
```

There is no package to add and nothing to register. The rule runs when the field's value arrives —
with the next action, unless the field says `.Live()` or `.Blur()` — and again on submit
([When the rules run](#when-the-rules-run)).

**A second `.Validate(…)` adds a rule.** They run in the order written, and a rule is not asked about a
value an earlier one rejected:

```csharp
Input.Bind(() => _model.Name)
    .Validate(DestinationName.Check)      // required, length, format
    .Validate(NameIsFree)                 // then, only if the first let the value through
```

### A rule across fields

A rule that no single field owns goes on the form. It runs on submit, and its messages belong to the
form rather than to an input, so they show in `Validation.Summary`:

```csharp
Form.Model(_model)
    .OnSubmit(m => _submission = "Welcome")
    .Validate(m => m.Password == m.Confirm ? [] : ["Passwords do not match."])[
    Input.Bind(() => _model.Email)
        .Validate(v => v.Contains('@') ? [] : ["Email looks wrong."]),
    Validation.Message.Template(errs => Div.Class("err")[errs[0]]).For(() => _model.Email),
    Validation.Summary.Template(SummaryAlert),
    Button.Type(ButtonType.Submit)["Sign in"]
]
```

<!-- demo:validation-inline -->

### Rules the model says itself (`IRules`)

A form's own model — a filter, a search, a request an entry or an endpoint takes — says its rules across fields the
way an aggregate does: it implements `IRules` (`Rask.Values`) and yields a `Problem` per broken rule, under the member
it is about. A form over it asks them with nothing written on it — over a model of your own or an entry's
request (`Company.CreateRequest`, declared `public sealed partial class CreateRequest : IRules` beside the aggregate): as a field is committed (with the next action, at a
`.Live()` pause or on `.Blur()` — never per keystroke, since a rule may ask the store) and on submit. Each message lands
under the member it names; `Problem.Whole("…")` is the form's own message, shown in `Validation.Summary`.

```csharp
public sealed class ShippingWindow : IRules
{
    public DateOnly Pickup { get; set; } = new(2026, 6, 1);
    public DateOnly Delivery { get; set; } = new(2026, 6, 1);

    public async IAsyncEnumerable<Problem> Rules()
    {
        if (Delivery <= Pickup)
        {
            yield return Problem.At(Delivery, "Delivery must be after pickup.");
        }
    }
}

Form.Model(_model).OnSubmit(m => Ship(m))[
    Input.Bind(() => _model.Pickup),
    Input.Bind(() => _model.Delivery),          // "Delivery must be after pickup." lands here
    Validation.Message.For(() => _model.Delivery),
    Button.Type(ButtonType.Submit)["Ship"]
]
```

The same `Rules()` is asked wherever the model travels: by an entry called with it, by `Jobs.Enqueue` for a job's
payload, and by a minimal API or a controller that binds it, which answer the [422 problem](validation.md#a-rejected-request) with each
problem under its field ([a model's own rules](validation.md#a-models-own-rules-irules)). Unlike `.Validate(…)` on the
form, which only that form asks, the rule is written once, on the type.

<!-- demo:validation-model-rules -->

A registration form whose model's `Rules()` say what each field needs, each message under its field:

<!-- demo:validation-fields -->


### Rules in a value object

A field's simple rules — required, length, format — belong to the value, not to one form. Declare the
value object from one of Rask's [base records](domain.md#declared-from-a-base-record) (`Rask.Values`, in the `Rask` package, so
a browser app has them too) and its constructor
checks them — `public sealed partial record DestinationName(string Value) : Text(Value, MinLength: 2, MaxLength: 255);`
— and a form over the aggregate's entry (`Destination.CreateRequest`) asks the same rules
[by itself](domain.md#what-a-form-over-an-entry-asks-by-itself), with nothing written on the field.

**A form over a model of your own holds the value object itself.** Give the model's property the value object's
type, and bind it as you would a `string` or an `int` — no primitive beside it, no `.Validate(…)` on the field:

```csharp
using Rask.Values;

public sealed partial record TankName(string Value) : Text(Value, MaxLength: 40);
public sealed partial record Litres(int Value) : Integer(Value, Min: 100, Max: 50000);

public sealed class TankForm
{
    public TankName Name { get; set; }            // must be given: the form starts it empty (no null!, RASK199)
    public Litres? Size { get; set; }             // may be left empty
}

Form.Model(_form).OnSubmit(Save)[
    Ui.Field.Bind(() => _form.Name),
    Ui.Input.Bind(() => _form.Size).Label("Size"),
    Ui.Button.Primary.Submit["Save"]
]
```

It behaves as a field of [an entry's request](forms.md#an-entrys-request-and-uiformmodel) does, on a model you wrote:

- **The control holds the value the value object holds** — the text, the number, the day — and is drawn from its
  rules: `maxlength`, `min`, `max`, `step`, a number input for a number and a date input for a day, *required* for a
  property that may not be null. `Ui.Field.Bind` picks the control by the value object's kind.
- **What is typed is made through its `TryCreate`** when the field writes, on its own [timing](forms.md#bind-timing),
  and what its rules refuse is said under the field, in their own words. The property is set only to a value they
  accept: until one arrives the model keeps what it held, and the form does not submit.
- **Emptied, a nullable property is null**; one that may not be null keeps its value and says *This field is
  required.* — on submit too, for one never filled in.
- The model's own `Rules()` and a `Validate` step of your own still run beside them.

**A value object of several values is held the same way, and bound a member at a time.** A `Range`, or a `: Value`
record of two members or more, is a group of fields, one per member, each bound by its path:

```csharp
public sealed partial record Opening(DateTime? Date, decimal? Quantity) : Value
{
    protected override IEnumerable<Problem> Rules()
    {
        if (Date is null && Quantity is not null) yield return Problem.At(Date, Rules.Required);
        if (Quantity is null && Date is not null) yield return Problem.At(Quantity, Rules.Required);
        if (Quantity is < 1) yield return Problem.At(Quantity, "Start from one litre or more.");
    }
}

public sealed class TankForm
{
    public Opening? Start { get; set; }
}

Form.Model(_form).OnSubmit(Save)[
    Ui.Field[Ui.DayAndTime.Bind(() => _form.Start!.Date).Label("Counted from"), Ui.Error],
    Ui.Field[Ui.Input.Bind(() => _form.Start!.Quantity).Label("Litres"), Ui.Error],
    Ui.Button.Primary.Submit["Save"]
]
```

The `!` only quiets the compiler: the bind is never run, and the property may well be null. A value object's members
are init-only, so the form keeps a **draft** of it per model and property — what was typed into each member — and
makes the value object again through its `TryCreate` each time a member is written:

- **The property is set only once its rules take the whole.** A member typed in while another is still missing, or
  a value they refuse, leaves the property as it was; the form does not submit until the draft is whole.
- **A refusal about a member is said under that member** (`Start.Quantity`), one about the whole (`Problem.Whole`)
  under the property (`Start`) — `Ui.Error.For(() => _form.Start)` shows it. A member left empty that may not be
  (`int Start`) is *required*. A save that throws under `Start.Quantity` lands on the same control.
- **Every member emptied, a nullable property is null.** A property code sets shows its new value; what was typed
  and not taken is dropped with it.
- **A range draws itself:** `Ui.Field.Bind(() => _form.Km)` over `public KmRange? Km { get; set; }` is its two ends
  under one label, each of the ends' kind and within the range's bounds, a backwards end said under `Km.End`.

**A `Change<T>` of one is bound the same way**, for a save that leaves a stored value alone unless the form changed
it. Start the field from the stored value with `Change<T>.Kept(…)`, and bind its members through `.Value`:

```csharp
public sealed class SupplyPartRow
{
    public Change<Opening?> Start { get; set; }   // Change<Opening?>.Kept(part.Start) when a stored part is loaded
}

Ui.DayAndTime.Bind(() => row.Start.Value!.Date)
Ui.Input.Bind(() => row.Start.Value!.Quantity)

// the save hands it on as it is: new SupplyPartSpec(…, row.Start)
```

Untouched — or typed back to what it keeps — it stays a **Keep**, so a stored value is never asked again by rules
tightened since; every member emptied, it is a **Clear** (a `Change<T>` of a value that may not be absent stays a
Keep); a value its rules take is a **Set**.

**A password, a secret or a file needs no `Change<T>`.** An operation parameter of a
[`Password` or `Secret`](domain.md#passwords-and-secrets-password-and-secret) kind, or an `Attachment`, named after a
property of the aggregate is a field that starts empty: left empty it keeps the stored value, typed (or picked) it
replaces it, and the method gets the final value — `Update(UserName name, UserPassword password, AmnisApiKey? apiKey)`.
`Ui.Input.Bind(() => _form.ApiKey)` is the same call as any field. A nullable one with a value stored draws Flux's ×
inside the field; clicked, the field says "Cleared on save" with an Undo, and the save hands the method `null`.

A model that holds the plain value instead names the value object's rules from the field. Every value object of one
value — declared from `Text`, `Number`, `Integer`, `Day` or `Moment`, or `: Value` with one member — gets a generated
`X.Check(value)`, which answers what `X.Create` would refuse with, in the shape of a field's rule:

```csharp
using Rask.Values;

public sealed partial record DestinationName(string Value)
    : Text(Value, MaxLength: MaxLength, Pattern: @"^\p{L}", Message: "A name starts with a letter.")
{
    public const int MaxLength = 255;
}

Ui.Input.Bind(() => _model.Name)
    .MaxLength(DestinationName.MaxLength)
    .Validate(DestinationName.Check)
```

`Validate` takes it by name: the value in, the messages out, synchronously. Every form that edits a destination's name
asks the same question the domain asks, and the constant sets the input's `maxlength` too. A number gets `Check` for
the value and for its nullable form, so it fits a `decimal` field and a `decimal?` one. Any static method of that shape
works the same way; one named `Validate` on a value object an aggregate holds is never run by itself
([RASK132](diagnostics.md#rask132)) — declare that one from a base record.

<!-- demo:validation-value-object -->

**A range of days is one field.** A property that holds a [`DateRange`](domain.md#ranges-of-days-daterange) — or a
range of your own derived from it — is two date pickers under one label from one call,
`Ui.Field.Bind(() => _model.Holiday)`. A last day before the first is said under the second picker, and so is a rule of
the derived range that names `To`:

```csharp
public sealed partial record HolidayDates : DateRange
{
    protected override IEnumerable<Problem> Rules()
    {
        if (Days > 14)
        {
            yield return Problem.At(To, "A holiday is 14 days at most.");
        }
    }
}
```

<!-- demo:validation-date-range -->

**The framework's own sentences, for the common rules.** `Rules` answers in the reader's language from the
[strings catalog](localization.md#translating-the-frameworks-own-text) — the kit carries the Hungarian — so a
rule that only needs "filled, and not too long" writes no words of its own:

```csharp
Ui.Input.Bind(() => _model.Driver).Validate(name => Rules.Text(name, 100))
Ui.Input.Bind(() => _model.Note).Validate(note => Rules.Optional(note, 500))
Ui.Input.Bind(() => _model.Litres).Validate(Rules.Given)   // a decimal? that must be given
Ui.Select.Bind(() => _model.Country).Validate(Rules.Given)  // a Country (a class) that must be picked
```

| Rule | Says | Hungarian |
|---|---|---|
| `Rules.Text(value, max)` | `Required` when empty or blank, `TooLong(max)` past `max` | |
| `Rules.Optional(value, max)` | `TooLong(max)` past `max`; empty is fine | |
| `Rules.Given(value)` | `Required` when a nullable value — a number, a date, a `Country` — is null | |
| `Rules.Required` | *This field is required.* | *Kötelező kitölteni.* |
| `Rules.TooLong(max)` | *Enter at most 100 characters.* | *Maximum 100 karakter hosszúnak kell lennie.* |

A value object's `MaxLength` and a field required by its type say the same sentences, and so does a save past a text
column's `HasMaxLength` ([validation](validation.md#a-writes-rules-are-the-domains)).

A model whose data layer has registered its properties' rules needs no step at all: the field runs the
rule its property's type carries, first, and the steps written on the field run after it, only for a
value it accepted. It runs when a written step would — whenever the field's value is written to the
model, and on submit.

```csharp
Input.Bind(() => _model.Name)             // DestinationName's rules run, on this field's own timing
    .Validate(NotOnTheBlocklist)          // then this, for a name the first rule accepted
```

This belongs to the form and the bound field, so a plain `Input`, `Select` or `Textarea` has it exactly
as `Ui.Input` does.

**A [form over an aggregate's entry](domain.md#what-a-form-over-an-entry-asks-by-itself) asks them by itself.**
`Delivery.CreateRequest` holds each parameter as a member, and a value object of one value is required when the
parameter cannot be null; a number, a day, an enum
or an id the parameter cannot be null for is held empty until one is typed and refused as required when left so,
in the framework's one sentence — *This field is required.*, in the reader's language.

A value object declared from one of Rask's [base records](domain.md#declared-from-a-base-record) —
`public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 1000)` — is held as its value on the
form (`f.Driver` a `string?`) and made through its `Create` as the field is committed, every refusal under the field:
its rules are the base's arguments and its own `Rules()`. The messages (*Enter at most 1000 characters.*, *Enter 1 or
more.*, *Choose a date on or before …*) come from the strings catalog in the reader's language. A nullable one left
blank says nothing. A value object of several values — a `Range`, a `Value` record — is a group of fields, one per
member (`f.Km.End`), made through its `Create` as a member is committed, so its rule — a range's end against the start
beside it, strict or not, and both within `Min`/`Max` — says *It must be after the start, 10.* under `Km.End` before
the save does.

**Field shapes.** A form over an entry also tells every control bound to it what its field is — a
`Rask.Core.Forms.FieldShape`, registered per input type through `RaskValidation.RegisterFieldShapes`: the kind
(`FieldKind.Text`, `Number`, `Integer`, `Day`, `Moment`, `Range`, `Id`, `Choice`) and the rules the value object's base call
states as constants (`MaxLength`, `MinLength`, `Min`, `Max`, `Scale`, `NotAfterToday`, `NotAfterNow`; a range's `Strict`, the
names of its two ends and their kind). Each value object answers its own generated `X.__Field`; a member holding
another aggregate's typed id is `FieldKind.Id`; an enum is `FieldKind.Choice` with its members and their labels
(`[Display(Name = …)]`, else the member's name), written out at compile time so nothing reflects over the enum. A
plain `string`, number, date or `bool` says what it is through its type, and is registered only when its
display attributes say more (below). A range's ends whose
type is not a whole number, a number or a `DateOnly` — a `DateTime` moment — have `Ends = null`. A bound text input
or textarea is given the declared lengths as its `maxlength` and `minlength`, so the browser stops at 1000
characters instead of the save refusing the 1001st; a `.MaxLength(…)`/`.MinLength(…)` written on the control wins.
A value object declared `Text(Value, Upper: true)` has `Upper`, and every input or textarea bound to it draws what is typed in capitals
(`uppercase`, the text-transform only: the value object puts the value in capitals as it is made); `Lower: true` has
`Lower` and draws `lowercase`. One that overrides `Normalize` ([a text that tidies
itself](domain.md#a-text-that-tidies-itself-normalize)) has `Normalize`, the text as the value object keeps it: a text
field bound to it holds the tidied text once the reader leaves it (on the change, never at a keystroke), and the
next render shows it — the record's C# runs where the handler does, never in the browser.

**What a member's attributes tell its control.** Beside the rules, a `FieldShape` carries the hints a property's
display attributes give, read at compile time for a form over an entry — off the parameter, or for a
[`Create`/`Update` from a draft](domain.md#create-and-update-from-a-draft) the property it was made from — and off the
property itself for a model written by hand (a model type that registered shapes answers for itself; a property it
answers `null` for is read off its attributes):

| Attribute | `FieldShape` | A bound control |
| --- | --- | --- |
| `[Editable(false)]` | `ReadOnly` | `readonly` on an input or a textarea, which then wires no write; `Ui.Field.Bind` disables a control that cannot be read-only |
| `[DisplayFormat(ConvertEmptyStringToNull = false)]` | `KeepEmpty` | an emptied `string?` is written `""`, not `null` |
| `[UIHint("…")]` | `Hint` | `Ui.Field.Bind` draws `Ui.Switch` for `FieldHints.Switch` on a `bool`, `Ui.RadioGroup` for `FieldHints.RadioGroup` on an enum, `Ui.Textarea` for `FieldHints.MultilineText` |

A rule — a length, a pattern, the input a value is typed into — is never an attribute's: it is the value object's.
A step written on the control wins over each hint — `.Type(…)`, `.MaxLength(…)`, `.MinLength(…)`, `.Pattern(…)`,
`.Autocomplete(…)`, `.InputMode(…)`, `.Min(…)`/`.Max(…)`/`.Step(…)`, `Ui.Field.Bind(…).Multiline(false)` — except
`[Editable(false)]`, which a control cannot be talked out of.

**The value object says what its field is.** Declare it from the [kind of text](domain.md#kinds-of-text-email-phone-url-password-multiline-taxnumber-iban)
or number it holds, and the bound control follows; the value object also carries the rule to every place the value is
made, and gives its column the length. Each row says what replaces the DataAnnotations attribute an app may still
have ([RASK369](diagnostics.md#rask369)'s quick-fix writes it):

| Was | Value-object base | `FieldShape` | The bound control |
|---|---|---|---|
| `[EmailAddress]` | `Email(Value, …)` — at most 254 unless declared | `Input = Email`, `AutoComplete = "email"` | `type="email" autocomplete="email"` |
| `[Phone]` | `Phone(Value, …)` — at most 32 unless declared | `Input = Tel`, `InputMode = Tel`, `AutoComplete = "tel"` | `type="tel" inputmode="tel" autocomplete="tel"` |
| `[Url]` | `Url(Value, …)` — at most 2048, absolute `http`/`https` only | `Input = Url` | `type="url"` |
| `[DataType(DataType.Password)]` | `Password(Value, …)`, `New: true` for a chosen one; never trimmed, stored or sent back | `Input = Password`, `AutoComplete = "current-password"` / `"new-password"` | `type="password"`, its value never written |
| `[DataType(DataType.MultilineText)]` | `Multiline(Value, …)` | `Hint = FieldHints.MultilineText` | `Ui.Field.Bind` draws a `Ui.Textarea` |
| `[StringLength(100, MinimumLength = 2)]`, `[MaxLength]`, `[MinLength]`, `[Length]` | `Text(Value, MaxLength: 100, MinLength: 2)` (and every kind above) | `MaxLength`, `MinLength` | `maxlength`, `minlength` |
| `[RegularExpression("^[A-Z]{2,3}$")]` | `Text(Value, Pattern: "^[A-Z]{2,3}$")` — found anywhere in the trimmed text, so an unanchored one is told as `[\s\S]*(?:…)[\s\S]*`; none with `Upper: true` | `Pattern` | `pattern="[A-Z]{2,3}"` where the browser reads the expression as .NET does — none for a lookbehind, a named group, an inline option, `\w`/`\b`/`\S`, a class subtraction or a counted run of anything; `\d` is written `\p{Nd}` |
| `[Range]` | `Number(Value, Min: 1, Max: 999.5m, Scale: 2)` | `Min`, `Max`, `Scale` | `type="number" min="1" max="999.5" step="0.01"` |
| `[Range]` | `Integer(Value, Min: 0, Max: 1000)` | `Min`, `Max` | `type="number" min="0" max="1000" step="1"` |
| `[DataType(DataType.Date)]` on a `DateTime` | a `DateOnly` member, or `Day(Value, …)` | `Kind = Day` | `type="date"`; `Ui.Field.Bind` a `Ui.DatePicker` |
| — (a `DateTime` member) | `Moment(Value, …)` | `Kind = Moment` | `type="datetime-local"`; `Ui.Field.Bind` a `Ui.DayAndTime` |
| — | `Range(Start, End, …)` | `Kind = Range`, its ends | `Ui.Field.Bind` draws two controls under one label |
| `[Required]` | hold the member without `?` | — | `aria-required`, and *required* when left empty |

A number's bounds and step, the autocomplete and the keyboard are said by the bound input itself — Core's `Input`,
and so `Ui.Input.Bind` and `Ui.Field.Bind` alike.

A model written by hand names its rule from the field, as above. The registration is
`RaskValidation.RegisterFieldRules(typeof(DestinationForm), property => …)`, made once per model type
by a layer that generates the model; it is keyed by the type that declares the property, so a nested
object and a row of a collection bring their own.

### How a control knows a field is required

A bound control announces a field that must be filled as `aria-required="true"`, so a screen reader says
"required" on the way in rather than only once Save has refused. It asks one question, with the expression
it is bound with — `RaskValidation.IsRequired(() => m.Name)` — which answers yes when either is true:

- the member's type cannot be left empty: on a model written by hand, a value object, a typed id or a value type
  (but a `bool`) held without `?` — `public LegDriver Driver { get; set; }`, `public CompanyId Company { get; set; }`,
  `public DateOnly Due { get; set; }`. A typed id starts at its default (`CompanyId(0)`, `Guid.Empty`), which names no
  row, so the form reads it as **unset**: its control shows nothing, the field says *required* until something is
  picked, and an unset one is never submitted. Hold it `CompanyId?` for a field that may stay empty;
- generated code registered it — a form over an entry registers its input this way, with
  `RaskValidation.RegisterRequiredFields`, which is for generated code only (`[EditorBrowsable(Never)]`): a model
  written by hand says what it requires by its types, as above. A registration says a field is required and enforces
  nothing.

**A field that must be filled says so when it is left empty, whatever control draws it.** A day never picked,
a select never opened, a group with nothing ticked, a file never chosen: the field says *This field is required.*
(`Rules.Required`, in the reader's language) under itself, at the moment its rules run — when its value
arrives, with `.Live()` or `.Blur()` as you chose, and for every field on Save ([When the rules run](#when-the-rules-run)).
Nothing has to be collected by hand in the submit handler:

```csharp
public sealed class DeliveryNoteDraft
{
    public DateOnly StartDay { get; set; }               // required by its type: the unset day is no answer
    public DateOnly EndDay { get; set; }                 // required too
    public DateOnly? CallDay { get; set; }               // optional: may stay empty
}

Ui.DatePicker.Bind(() => draft.StartDay).Label("Start"),
Ui.DatePicker.Bind(() => draft.EndDay).Label("End").Validate(_ => TripTime.Validate(draft.Start, draft.End)),
```

Empty is nothing at all (`null`), blank text, no item in a collection, or the unset day of a `DateOnly`,
`DateTime` or `DateTimeOffset`, which every date control shows as empty. A number at `0` is a number. The check
runs before the field's own rules, so a `.Validate(…)` is not asked about an empty value — the field says it is
required instead. A member that cannot hold nothing and is emptied — a number input cleared over `int Floor`, a
day taken away over `DateTime Due` — keeps what it held and says it is required at once. A nullable member
nobody requires stays optional: emptied, it is `null`, and nothing is said.

A plain `Input`, `Select` and `Textarea` write `aria-required`, and so does every `Ui.*` control, on the element that
carries its other `aria-*`. A typed date writes it on each of its parts (the group around them has no
required state), and `Ui.DayAndTime` on both its day and its time. It is only `aria-required`, never the native
`required` attribute, which would switch the browser's own validation bubble on. An `aria-required` written on the control wins:
`Input.Bind(() => m.Name).AriaRequired(false)`. A radio, a range, a slider and a plain `group` write none,
because ARIA has no required state for their roles. A labelled kit control also shows it: Flux's badge beside the
label says *Required* (`RaskString.FieldRequired`), hidden from assistive tech, which hears `aria-required`.

A registration is keyed by the type that declares the property and covers the types derived from it. A path
is followed through the declared types of the properties it walks, and an index stands for the collection's
item type, so `IsRequired(() => order.Rows[2].Weight)` asks what the row's type registered for
`Weight`, and `order.Price.Amount` asks the type of `Price`. The answer is worked out once per field and kept until
a type is registered again, so asking on every render costs a lookup.

**A part of the model that may be left empty.** One nested type can be held where it must be there and where
it may be absent — `Address Shipping`, `Address? Billing` — so "may be left wholly empty" is said of the
property that holds it: `RaskValidation.RegisterOptionalFields(typeof(OrderCreateInput), property => property is
"Billing")`, made by the same layer. Nothing under such a property is required, however deep:
`RaskValidation.IsRequired(() => order.Billing.Street)` is false while `() => order.Shipping.Street` is true:
a bound control asks with its own bind expression, so it answers for the place it sits in. The rule a field's type carries is asked there only about a value that was
filled in (not `null`, blank text or an unticked box). It relaxes what a form asks and enforces nothing: the
save still says what a part that *was* given lacks.

A field required only by a `Validate` step or a line of `Rules()` is not visible to this question; say it on the control with `.AriaRequired()`. A field required only in some cases — a VAT number for a
company, not for a person — says so while its condition holds, with the rule itself in the model's
[`Rules()`](#rules-the-model-says-itself-irules):

```csharp
Input.Bind(() => buyer.VatNumber).AriaRequired(() => buyer.IsCompany)
```

The condition is asked each time the control is drawn, so it follows the field it reads. A kit control takes the same
step — `Ui.Input.Bind(() => buyer.VatNumber).Label("VAT number").AriaRequired(() => buyer.IsCompany)` — and its label
shows the *Required* badge while the condition holds. It announces; the rule
refuses. While it does not hold, nothing is written, and a field its own type requires still says so.

### An async rule

A rule that has to ask something is the same step with an `async` lambda or method. There is no second
name to learn:

```csharp
Ui.Input.Bind(() => _model.Code).Validate(async code =>
    await codes.IsReserved(code, Current.Cancellation) ? [$"\"{code}\" is reserved."] : [])
```

**The latest value wins.** A new change cancels the check still in flight through
`Current.Cancellation`, which anything awaited inside the rule picks up, so an answer for an older
value never lands on a newer one.

A field's async rule runs each time its value arrives: with the next action for a plain field, at each
pause in typing for a `.Live()` one, on leaving a `.Blur()` one (see
[When the rules run](#when-the-rules-run)). A check too expensive even for that belongs in the form's
rule, which runs once, on submit:

```csharp
Form.Model(_model).OnSubmit(Redeem).Validate(async m =>
    await codes.IsReserved(m.Code, Current.Cancellation) ? ["That code is reserved."] : [])[ … ]
```

<!-- demo:validation-inline-async -->

A form's check is a convenience for the reader, never the control: check again where the data is
written.

### The database said no

Some rules only the store can check: a name that must be unique, a booking that must not overlap
another. When the submit handler throws an exception that names the fields it is about, the form shows
each message under its field. The reader stays on the page, and the handler has no `try`/`catch`:

```csharp
Form.Model(_model).OnSubmit(Save)[
    Ui.Input.Bind(() => _model.Name).Label("Route"),
    Ui.Button.Submit["Save"]
]

Task Save(RouteModel route) => Route.Create(route.Name);   // "A route with this name already exists." under Name
```

The message is drawn exactly as a rule's message is, and it goes away when the reader changes the field.
A failure over several fields — a unique pair of year and number — shows under each of them, and changing
any one clears it from all. The next submit validates again from the start.

Any exception can do this by implementing `IFieldFailures`. A failure is a message and the fields it
is shown under, named as the form's model names them (`Name`, `Price.Amount`, `Lines[2].ValidFrom`):

```csharp
public sealed class RouteNameTakenException() : Exception("The route name is taken."), IFieldFailures
{
    public IReadOnlyList<FieldFailure> Failures { get; } =
        [new("A route with this name already exists.", [nameof(RouteModel.Name)])];
}
```

`Marked` names fields that turn invalid without a message of their own. An overlapping booking says so
under the driver and marks the two dates:

```csharp
new FieldFailure("This driver is already booked then.", ["DriverId"], Marked: ["ValidFrom", "ValidTo"])
```

A failure that names no field on this form shows where the form's own messages do, in
`Validation.Summary`. A form with no summary says it in an error toast: the failure's own sentence, as it
was written, in Development and in Production alike — never *The save failed*. Several such failures of one
save are one toast, each different sentence once, in order. A save refused for a field and for the whole
record shows both, each in its place.

```csharp
throw new MonthClosed();   // a Conflict of the app's own: the summary, or a toast
```

Only a refusal with nowhere at all to be read — no bound field, no summary, and a hand-wired host whose
layout draws no toasts — fails as any other submit does: see [a save that fails](#a-save-that-fails).

The same exception thrown by a handler that is not a form's submit — the confirm button of a list's bin —
is a toast too: see [a handler that refuses](composition-lists.md#a-handler-that-refuses).

It is not logged as an error: the reader was told, and nothing is broken.

<!-- demo:validation-refused-save -->

#### …and it is checked before you save

A model whose store has registered its rules is asked while the form is filled in, with no step on the
field and none on the form:

```csharp
Form.Model(_destination).OnSubmit(Save)[
    Ui.Input.Bind(() => _destination.Name),   // no unique step
    Ui.Button.Submit["Save"]
]
```

The store is asked when a field is **committed** — its value written to the model at a moment the reader
stopped: the next action for a plain field, the pause of `.Live()` or `.Debounce(…)`, leaving a `.Blur()`
field — and once more on submit, for
the whole model. It is never asked about a value still being typed into a field that writes every
keystroke, and never about a value one of the field's own rules rejects; on submit it is asked only once
every rule on the form has passed, so a known duplicate does not reach the save — but an entry's dry run is asked beside them,
so the first submit marks every field the entry refuses.
A field under a unique rule keeps the default binding, as above: the name it holds is asked with the
reader's next action, and a taken one is told at Save.

What it says is shown exactly as a refused save is: under each field the failure names, the `Marked`
ones only turned invalid, gone from all of them at the first keystroke of a correction. A value the store
has already answered for is not asked about again until some field changes.

The save can still be refused — someone else took the name in between — and that is shown the same way.
If the store cannot be asked, the form says nothing and the save decides; the failed check is logged as a
warning.

**Rask.Data registers them for every [form over an aggregate's entry](forms.md#an-entrys-request-and-uiformmodel)**:
a form over `Destination.CreateRequest` asks the entry's dry run as each field is committed and on submit, [shown for the
fields the reader has been to](forms.md#bind-timing), so every unique value it holds is asked this way — for the rows the index covers
(the current tenant's for a `Unique<Tenant>` one), and an edit form's dry run runs over the row it was filled from, so
it never collides with itself. A tenant's aggregate also asks, as an id's field is left, whether the id names a row
of the tenant in flight — the save's
[reference check](multi-tenancy.md#a-reference-names-a-row-of-the-same-tenant), in Rask's own "No such company." sentence.
A model written by hand is not asked about; its save still is. See
[what a form over an entry asks by itself](domain.md#what-a-form-over-an-entry-asks-by-itself).

A store announces its rules for a model with `RaskValidation.RegisterStoreRules(typeof(Destination.CreateRequest),
services => rules)`, where `rules` is an `IStoreRules`: one method, given the model and the path of the
committed field (`null` on submit), handing back `FieldFailure`s. A model no store registered is not
asked about, and its form awaits nothing extra.

None of this needs the kit. The form and its bound fields do it, a plain `Input`, `Select` or `Textarea`
with `Validation.Message` beside it shows it, and a bound control says `aria-invalid="true"` by itself
while its field holds a message or is marked by one told under another field.

### A save that fails

A save can also throw something that is nobody's fault to correct: the database is down, a service timed
out. The form tells the reader, with no code for it:

```csharp
Form.Model(_model).OnSubmit(Save)[
    Ui.Input.Bind(() => _model.Name).Label("Route"),
    Ui.Button.Submit["Save"]
]

Task Save(RouteModel route) => Route.Create(route.Name);   // throws TimeoutException
```

The reader sees an error toast, *The save failed. Please try again.* — `RaskString.FormSaveFailed`, with
its Hungarian in the kit — what they typed is still in the fields, and the button works again. A form
that draws its own messages with `Validation.Summary` says the sentence there instead, and no toast is
raised. The exception is logged as an error, and it is the `f.Error` of `Form.Model(m)[f => [ … ]]`.

The sentence never carries the exception's text: that is written for the log and can name a server or a
user. A server app running in Development adds the exception's type and message to it, so you see what
broke without opening the log.

A cancelled save (`OperationCanceledException`) says nothing, and a `RaskApp` and the browser host
always have somewhere to show a toast. A hand-wired host whose layout has no `Ui.Toast` or `ToastOutlet`
shows none; the log entry is still written.

To say something else, catch it where you save. What the handler catches never reaches the form:

```csharp
async Task Save(RouteModel route)
{
    try { await Route.Create(route.Name); }
    catch (TimeoutException) { Toast.Warning("The server is busy. Your route is not saved yet."); }
}
```

<!-- demo:validation-save-fails -->

### What validation walks, and what it leaves alone

Every check walks the model's object graph — its properties, the items of its lists, the values of its
dictionaries — so a rule on an address inside an order is heard with nothing declared. The walk never goes
into a query (`IQueryable`, a `DbSet`), a delegate, a stream, a task or reflection's own objects, and stops at
32 levels or 10,000 objects. One more thing is left alone:

- **An Entity Framework navigation that is not loaded.** Reading it would load it — a query per navigation per
  check. An entity that lazy-loads holds EF's `ILazyLoader` (a proxy, or the "injected loader" pattern), and the
  walk asks it `IsLoaded` before it reads a navigation; one not loaded is skipped, never loaded. Rask finds the
  loader by its type's name, so `Rask` takes no dependency on EF. The delegate pattern
  (`Action<object, string>`) cannot be asked, and is not detected: give a form its own model rather than an entity
  that loads that way.

### A removed row, and a field the page does not show

**A row taken out of the model takes its fields with it.** `driver.Permits.Remove(permit)`: the rules its fields were bound with
are not asked again, and what they said, could not read or were still checking is dropped, for the rows inside it too. The
model decides, not the page: a row put in another place is still asked.

**A field that is only not drawn is asked like any other**, on a tab that is not shown, past a virtual list's window or behind an
`if`, because its value is saved like any other. What it refuses is on the page all the same. A message no part of the form
draws, no `Validation.Message`, `Ui.Error` or `Validation.Summary`, is said by the form itself, at its end, with the
field's name: `Name: This field is required.`; with the kit on, in a `Ui.Callout.Danger`. It goes as soon as something draws the
message or the field is corrected. So a submit is never refused without a word.

In the browser a refused submit takes focus to the first field marked invalid, opening a closed `<details>` around it; with no
such field on the page, what the form says itself is scrolled to. A part you hide with CSS of your own is drawn as far as Rask
can tell: open it yourself, or put the fields in `Ui.FormTabs`, which opens the tab that holds the first one.

### When the rules run

A field's rules run when its value reaches the model, and a bound field says nothing until the next
action. So a plain form shows no message while the reader types or moves between fields: the messages come
when they press Save, and each one goes at the first key of its correction.

`.Live()`, `.Debounce(…)` and `.Blur()` move a field's rules to the moment it speaks:

```csharp
Ui.Input.Bind(() => _model.Traveller).Label("Traveller")
    .Validate(name => name.Length > 0 ? [] : ["Who is travelling?"]),   // runs with the next action: Save
Ui.Input.Bind(() => _model.Name).Label("Destination")
    .Live()                               // runs as the reader types, 150 ms after the last key
    .Validate(DestinationName.Check)
    .Validate(NameIsFree),                // a lookup: only for a name the first rule accepted
Ui.Textarea.Bind(() => _model.Notes).Label("Notes")
    .Blur()                               // runs on leaving the field
    .Validate(notes => notes.Length <= 40 ? [] : ["Keep the notes under 40 characters."])
```

Both rules of the live field answer in the one round trip its pause makes. Enter and Save send what was
typed before they submit, and a lookup still running when Save is pressed is run again and waited for.
The steps themselves are described under [Bind timing](forms.md#bind-timing).

Two kinds of rule that Rask adds for you follow the same clock. A **value object's** rule follows its
field's bind timing: with the next action for a plain field, at the pause for a `.Live()` one. A rule
answered by the **store** — a unique name, a range that must not overlap — runs when the field writes and
on submit, which for a plain field is on submit.

<!-- demo:validation-bind-timing -->

---

### What a number field says when it cannot read what was typed

A bound number, date or time field is typed text until it reaches the model, and some text does not fit
the member it is bound to: `1.5` in a field over an `int`, `99999999999` in one, a lone minus, a date with
only its month typed. Rask does not treat that as an empty field, and never as the value the model already
held. The model is left as it was, the field says what it could not read, and the save does not run:

| Bound type | Typed | The field says |
|---|---|---|
| `int`, `long`, `short`, `byte` and their unsigned kin | `1.5`, `-`, `abc`, `1e400` | `Enter a whole number.` |
| `decimal`, `double`, `float` | `-`, `12.5.0`, `1e400` | `Enter a number.` |
| any number | `99999999999` in an `int`, `-5` in a `uint`, `1e30` in an `int` or a `decimal` | `The number is out of range.` |
| `DateOnly`, `DateTime`, `DateTimeOffset` | a date half typed, `2026-02-31` | `Enter a valid date.` |
| `TimeOnly`, `TimeSpan` | a time half typed, `25:99` | `Enter a valid time.` |

`1e400` is more than a number input can hold at all: the browser hands it over as text it could not read,
not as a number too large, so the field says the number sentence. Out of range is a number the browser did
read and the member cannot hold.

```csharp
Form.Model(_tank).OnSubmit(Save)[
    Ui.Input.Bind(() => _tank.Weight).Label("Weight (kg)"),   // int: "1.5" → "Enter a whole number."
    Ui.Button.Submit["Save"]
]
```

It is a message like any other: under the field (`Ui.Error`, `Validation.Message`), with `aria-invalid` on
the control, gone at the first key of the correction. Three things set it apart from a rule you wrote:

- **It comes first.** A required field says this instead of "required" — the reader did type something —
  and an inline `.Validate(…)` is not asked at all, because there is no value to hand it. Once a value
  arrives that fits, the field's own rules run as usual.
- **It needs nothing switched on.** No attribute, no rule, and nothing removes it.
- **The submit handler does not run** until the field holds a value that was read. On an edit form that is
  what keeps the stored value from being saved in place of the one on screen.

The sentences are framework text (`RaskString.ValidationWholeNumber`, `ValidationNumber`,
`ValidationNumberRange`, `ValidationDate`, `ValidationTime`): the UI kit carries their Hungarian, and an app
overrides or translates them in `Resources/RaskStrings.{culture}.json` ([localization](localization.md)).

**The browser's own bubble does not get there first.** A browser refuses to submit a form over a number
input holding `1.5` when the step is whole, or over a date half typed, and says so in its own words and its
own language; and it reports such a field's value as empty. Rask's runtime tells the page the field held
something it would not hand over, calls the bubble off and lets the submit go, so the page refuses it with
the sentence above. A limit Rask wrote from the field's own rule goes the same way — a value object's `Pattern`, its `Min` and `Max`, its
`MinLength`, a `Number`'s `Scale` (marked `data-rask-pattern`, `data-rask-min`, `data-rask-max`, `data-rask-minlength`,
`data-rask-step`): the submit goes, the field is refused with that rule's message under it, not the browser's generic one,
and every other field is marked with it. The limit stays on the input, so its spinner, a slider and the phone's keyboard
keep to it. That applies only to what Rask can
speak for: a constraint you wrote yourself (`required`, a `.Pattern(…)` of your own, `min`, `max`, a `step`
of your own) is still the browser's to enforce — and so is
the whole form when its handler is `OnAnySubmit`, which takes what was posted whatever the rules say.

**How a number is spelled.** A number input always sends digits and a dot, whatever the reader typed:
`12,5` in a Hungarian browser arrives as `12.5`. Such text is read the same in every culture, and `1e3`
is read as 1000. A number that arrives spelled another way — written by a test, or by hand into a frame —
is read in the session's culture: `12,5` and `1 234,5` under `hu`, `1,234.5` under `en`, with separators
accepted only around groups of three. Anything else is not a number, and the field says so; a comma is
never quietly read as a separator of thousands.

**A number in a text field speaks the reader's language both ways.** A numeric member bound to a field
typed into as text (`.Type(InputType.Text)`, often with `.InputMode(InputMode.Decimal)`) is *shown* with
the reader's decimal mark — `1234,5` under `de` and `hu`, `1234.5` under `en` — and *read* in the same
culture, every time: under `de`, `1.234` is one thousand two hundred and thirty-four and `1,234` is a
fraction. What the field shows reads back as the same number. A number input (`type="number"`) is not
this: the browser sends it in digits and a dot, and it is read so. An amount (`Ui.Input.Money()`) keeps
its own marks.

**The kit's typed pickers follow the same rule.** `Ui.DatePicker` and `Ui.TimePicker` with
`Type(…Input)` are typed a part at a time. Left with parts that make no value — a day and no month, an
hour and no minute, one end of a range — the field says `Enter a valid date.` or `Enter a valid time.`
and the save is refused; the value the picker held before is not saved in its place. With every part
emptied the picker is simply empty: `null` where the member is nullable, and a required one says so.

The demo under [When the rules run](#when-the-rules-run) has such a field: type `1.5` into Travellers and
press Save.

---

## From DataAnnotations and FluentValidation

Rask asks no validation attribute and no `AbstractValidator<T>`. A model that still carries one does not compile:
a validation attribute or `[DataType]` is [RASK369](diagnostics.md#rask369), `IValidatableObject` is
[RASK370](diagnostics.md#rask370), and each has a quick-fix. What each becomes:

| Before | After |
| --- | --- |
| `[Required] public DateOnly? Due` | `public DateOnly Due` — required by its type |
| `[StringLength(80)] public string Name` | `public DriverName Name`, with `record DriverName(string Value) : Text(Value, MaxLength: 80)` |
| `[Range(1, 100)] public int Seats` | `public Seats Seats`, with `record Seats(int Value) : Integer(Value, Min: 1, Max: 100)` |
| `[EmailAddress]`, `[Phone]`, `[Url]`, `[DataType(Password)]`, `[DataType(MultilineText)]` | a value object declared from `Email`, `Phone`, `Url`, `Password`, `Multiline` ([the table above](#rules-in-a-value-object)) |
| `[DataType(DataType.Date)] DateTime` | `DateOnly`, or a value object declared from `Day` |
| `IValidatableObject.Validate(…)` | `IRules.Rules()` ([above](#rules-the-model-says-itself-irules)); on an aggregate, `Saving()` |
| `AbstractValidator<T>` with `RuleFor(…)` | each one-value rule into the member's value object, the rest into `Rules()` |
| `MustAsync(…)` | an `async` line of `Rules()`, or `.Validate(async …)` on the field |
| a localized attribute message (`AddValidation(o => o.LocalizerProvider = …)`) | a value object's `Message:` or the strings catalog ([localization](localization.md)) |
| `[SkipValidation]` | nothing: the walk already skips what is not loaded |

`[Display]` stays the one naming attribute — the label, and the name a message gives the field — and so do
`[DisplayFormat]`, `[Editable]`, `[UIHint]` and `[ScaffoldColumn]`.

## Async validators and the validating indicator

Three ways to validate asynchronously:

1. **Inline async `.Validate(…)`** — `async v => …`, [above](#an-async-rule). The next change cancels
   the check in flight (latest wins).
2. **An async `Rules()`** on the model, [above](#rules-the-model-says-itself-irules), asked as a field is committed
   and on submit.
3. **`IAsyncFieldValidator`** — reach for this when the rule needs DI (an `HttpClient`, a
   repository) or you want to reuse it across forms. Add it to an `EditContext` you own:

   ```csharp
   public sealed class UniqueUsernameValidator : IAsyncFieldValidator
   {
       public async ValueTask ValidateField(EditContext ctx, FieldIdentifier field, CancellationToken ct)
       {
           if (ctx.Model is SignupModel m && field.FieldName == nameof(SignupModel.Username))
           {
               await Task.Delay(400, ct);            // pretend it's an API call
               if (await IsTaken(m.Username))
                   ctx.AddValidationMessage(field, "Already taken.");
           }
       }
       public ValueTask Validate(EditContext c, CancellationToken ct) => default;
   }

   _ctx = new EditContext(_model);
   _ctx.AddValidator(new UniqueUsernameValidator());
   // Form.Model(_model).Context(_ctx)[ … ]
   ```

Each `await` in a handler triggers a re-render, so a `Validation.Indicator` can surface while a
check is in flight:

```csharp
Validation.Indicator.Template(() => Span.Class("spinner")["Checking…"]).For(() => _model.Username)
```

Place a `Validation.Indicator` yourself beside a raw `Input`, or beside
the kit's fields (`Ui.Input`, `Ui.Textarea`, `Ui.Select`, the checkbox, radio and switch), which draw none.

An `IAsyncFieldValidator` (the username-uniqueness check above) with the validating indicator:

<!-- demo:validation-async -->

Validation can also be driven **programmatically** — `await EditContext.Validate()` and reading `IsValidating`:

<!-- demo:validation-programmatic -->

### `IsValidating` vs `ShouldShowValidatingIndicator`

- `EditContext.IsValidating(field)` / `IsValidatingAny` — the exact "a validator is in flight right
  now" answer. Use it for control flow (e.g. `.Disabled(_ctx.IsValidatingAny)` on a submit button).
- `ShouldShowValidatingIndicator(field)` — `IsValidating` extended with a short **sticky tail**
  (`EditContext.ValidatingStickyMs`, default 200ms). A sub-second check still reads as "showing" for
  the sticky window so the indicator has a footprint screen-readers and Playwright can observe. This
  is what `Validation.Indicator` renders against. The sticky dismissal is a single timer-driven
  re-render at window expiry. Set `ValidatingStickyMs = 0` on a context you own to opt out; it does
  not delay submit or validator completion.

### First-error-wins

The pipeline runs inline → form-level inline → sync `IFieldValidator` → async
`IAsyncFieldValidator`. Once any stage flags a field, later stages stay quiet on that **same** field
— so fixing one error reveals the next rule's message. A validator that throws mid-check surfaces a
generic `"Validation could not be completed."` rather than killing the submit pipeline.

<!-- demo:validation-first-error-wins -->

A **cross-field** rule (form-level `.Validate(…)` feeding the `Validation.Summary`):

<!-- demo:validation-cross-field -->
