# Domain modelling — aggregates, entities and value objects

> **All on one page:** [an aggregate, all in one](aggregate.md) — one aggregate whole, then the five principles.
> **In practice:** [Tutorial Ch 2](tutorial/02-first-feature.md) · [forms](forms.md#an-entrys-request-and-uiformmodel) · [testing the domain](testing.md#testing-the-domain) · [cheat sheet](cheatsheet.md).
> **The rest of Rask.Data:** [storage — queries, conventions and the database](data.md) · [writing many rows](data-writes.md).
> **An app written before this?** [Upgrading to the domain way](upgrading-to-domain.md), step by step.

A Rask app's business code is its **domain**: aggregates, the entities they hold and the value objects their
properties are. Every write is one of the aggregate's own methods, and everything else — the form that calls it,
the save, the transaction, the check that a field is valid — is Rask's. There is one way to write it:

- **A write is an aggregate method.** `supply.Change(…)`, `order.Ship(…)`. There is no service layer, no
  application service and no domain service: a rule that decides something is on the aggregate it is about, and
  another aggregate is read through its [read face](data.md#reading-the-read-face), never changed from here.
- **The aggregate is the transaction boundary.** One aggregate is loaded whole, changed and saved in one
  transaction — the operation's generated entry does exactly that. A change to a second aggregate follows from a
  [domain event](#keeping-state-inside-the-aggregate); a save of two at once is
  [the last resort](#the-transaction-boundary).
- **A value object carries its rule.** Required, length, format and range are said once, in the type —
  `public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 200);` — and every form, every
  save and every message reads it from there ([value objects](#value-objects)).
- **Properties are value objects or typed ids.** `DriverName`, `Litres`, `VehicleId` — only a `bool` and an `enum`
  stay primitive ([strongly-typed ids](#strongly-typed-ids)).
- **A domain refusal is a type.** A step that cannot go ahead throws a case of its own deriving `Conflict` (or
  `NotFound`, `Forbidden`), named for what happened; a form shows its sentence, a test asserts its type
  ([refusing an operation](#refusing-an-operation-a-conflict-of-its-own)). One that says nothing but its sentence
  needs no class: `Conflict.When(cond, sentence)`, or `UnprocessableContent.When(cond, () => field, sentence)` under a
  field ([refusing in one line](#refusing-in-one-line-conflictwhen-and-unprocessablecontentwhen)).
- **A form fills in the operation's request.** `Supply.UpdateRequest` has a member per parameter, checked by the method's own
  rules as each field is left, and the form's submit is the call `Supply.Update(id, request)`
  ([an entry's request](forms.md#an-entrys-request-and-uiformmodel)).
- **No SQL and no provider API.** The app names what it means — a bare `OrderBy`, `Db.Lock`, `.Covering(…)` — and
  Rask writes it for SQLite, SQL Server and PostgreSQL alike ([provider neutrality](data.md#code-written-for-one-database)).
- **Tests run on SQLite in memory**, a database per test, in parallel — `TestDatabase.Start<T>()`,
  `Test.Refuses`, `Test.Concurrently` ([testing a model](#testing-a-model)).

> Included in [`Rask.Server`](../README.md), so there is nothing to install. The value-object bases
> (`Rask.Values`) are the `Rask` package's, so a library on `Rask` alone declares its values the same way.

## The whole of it

```csharp
public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);    // a value object: one line
public sealed partial record UnitPrice(decimal Value) : Number(Value, Min: 0, Scale: 2);

public sealed class Product : Aggregate<ProductId> // ProductId: generated
{
    public new void Delete() => base.Delete();

    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public ProductName Name { get; private set; }
    public UnitPrice Price { get; private set; }
    public bool Discontinued { get; private set; }

    public static Task<Product> Create(ProductName name, UnitPrice price) =>  // the opener IS the entry: Product.Create(…)
        Create<Product>(() => new Product { Name = name, Price = price });

    public void Reprice(UnitPrice price)                                     // an operation: Product.Reprice(id, version, …)
    {
        if (Discontinued) throw new KeepsItsPrice();
        Price = price;
    }

    public void Discontinue() => Discontinued = true;
}

public sealed class KeepsItsPrice : Conflict                                // a refusal: its type is its name
{
    public override string Sentence => "A discontinued product keeps its last price.";
}
```

That is the whole declaration — no `partial`. The build turns it into a mapped table, a read face to query, and a
static entry per operation that runs it as one write:

```csharp
var product = await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m)); // the factory, saved
await Product.Reprice(product, UnitPrice.Create(12.50m));                                // Find(id, version) → Reprice → Save()

var cheap = await Product.Where(p => p.Price.Value < 10).OrderBy(p => p.Name);            // the read face, in SQL
```

A page binds a form to the operation's request — a member per parameter, checked by `UnitPrice`'s rule and by
the `KeepsItsPrice` `Reprice` throws as each field is left — and its submit calls the entry:

```csharp
private Query<Product.RepriceRequest> Model => Query(() => Product.RepriceRequest.Of(Id));

Ui.Form.Model(Model).OnSubmit(r => Product.Reprice(Id, r))[r => [
    Ui.Field.Bind(() => r.Price).Label("Price"),
    Ui.Button.Submit["Save"],
]]
```

And a test proves the rule on SQLite in memory, a database of its own:

```csharp
[Fact]
public async Task A_discontinued_product_keeps_its_price()
{
    await using var database = await TestDatabase.Start();
    var product = await Product.Create(ProductName.Create("Tea"), UnitPrice.Create(9.90m));   // the saved product
    product.Discontinue();
    await product.Save();

    var refusal = await Test.Refuses(() => Product.Reprice(product.Id, product.Version, UnitPrice.Create(5m)));

    refusal.Only("Price");
}
```

`TestDatabase.Start()` is a SQLite database in memory for this test alone (`TestDatabase.Start<AppDbContext>()` for an
app with a context of its own), so tests run side by side; [testing a model](#testing-a-model) has the rest.

Note `p.Price.Value < 10`: the read face holds **the value objects the aggregate holds** — `p.Price` is the
`UnitPrice` itself, and a value object of several values is itself too — and a query reads what one holds straight
from its column ([the read face](data.md#what-the-read-face-is)).

**Generated, never reflected.** A source generator finds every aggregate at build time and hands it to
`RaskAppDbContext`; no assembly is scanned and no method is found by name, so a trimmed publish cannot quietly drop
an aggregate and leave you a missing table with a green build.

## Aggregates, entities and value objects

Rask.Data speaks domain-driven design, and the base class you derive from says which of the three a type is. Two
entities are equal when they are of the same type with the same `Id` — two loads of one row are the same entity —
and one with no id yet (an integer key before its insert) is equal only to itself:

| You declare | What it is | What it gets |
| --- | --- | --- |
| `Aggregate<TId>`, plus the trait interfaces it names | A consistency boundary: the thing you load, change and save as one | Its table, the static writes, its read face, domain events, the operations it opens (`Create`, `Update`, `Delete` — each a public one-liner over the base, [below](#create-and-update-from-a-draft)) — and the [traits](#choosing-what-a-table-carries) it names: timestamps, `Version`, an archive (`ArchivedAt`) |
| `Entity<TId>` | Something with identity inside an aggregate, such as an order's line | Its table, and the rows its parent's form carries ([below](#children)); it is loaded, saved and deleted with its aggregate |
| a `record` or a `record struct` it holds | A value object: `Money`, `Address`, `Email` | Columns on the owner's row ([below](#value-objects)) |

`Aggregate<TId>` derives from `Entity<TId>`, and the framework's columns are the ones the class declares (`Version`
and the key are the exception: every aggregate has them). They are real properties with no public setter, so a
screen can show them and a query can sort by them, while only the framework writes them:

| Property | Declared on | Effect |
|-----------|--------|--------|
| `Id` | `Entity<TId>` | The key. A `Guid` (or a typed id over one) is assigned in the factory — [the default](#choosing-the-key-a-typed-id-over-a-guid); an integer (or a typed id over one) is the store's identity. A `[Key]` on another member is [RASK143](diagnostics.md#rask143). |
| `CreatedAt`, `UpdatedAt` | declared on the class | **When you declare them:** `public Moment CreatedAt { get; }`. Stamped (UTC) when the row is added and on every save that changes it. Nothing is inherited. See [stamps](#timestamps-by-declaration). |
| `Version` | `Aggregate<TId>` | **On every aggregate.** The optimistic-concurrency token, bumped on every save that changes the row. See [the version](#the-version-on-every-aggregate). |
| `ArchivedAt` | the class itself | **Declared by the class** — `public Moment? ArchivedAt { get; }` — [archiving](#archiving-archivedat) it: when the row was archived, kept, read-only and out of lists. `Archive()` / `Restore()` are protected on `Entity<TId>`. |

```csharp
var recent = await Product.OrderByDescending(p => p.CreatedAt).Take(10);
```

`Aggregate<TId>` also carries the domain-events buffer: `Raise(…)` inside a method, beside the `XCreated`/`XUpdated`/
`XDeleted` every save raises. After the save commits, each `static Task On(E e)` hears it — from the [outbox](outbox.md),
which stored it in the same transaction, or in memory when it says `[Immediate]` ([domain events](#domain-events)).

**Aggregates declare no constructor.** The implicit parameterless one is what EF Core materialises rows
through, and what a [generated `Create`](#create-and-update-from-a-draft) starts from before it sets each
property. Domain creation goes in a static factory, as `Product.Create` does above; a constructor that takes
arguments leaves the aggregate with no mapped `Create`. Nor is a `private Product() { }`
needed to keep `new` out: `new Product()` anywhere outside `Product` is an error that names its factories
([RASK107](diagnostics.md#rask107)), and the empty private constructor is reported as one Rask does not need,
with a quick-fix that deletes it ([RASK149](diagnostics.md#rask149)).

**State changes through the type's own methods.** A public `set`, a hand-written public `init` or a public
mutable field on an aggregate, an entity or a value object one of them holds is a build error
([RASK084](diagnostics.md#rask084)). EF Core and the generated writes both work through private setters, so
nothing needs a public one.

**`{ get; }` or `{ get; private set; }` says who changes it.** `{ get; private set; }` is a value a business step of
the type changes — `Price` above, which `Reprice` sets, or `Name`, which the factory's initializer sets. `{ get; }` is
a value nothing in the type ever assigns after it is built: the fields of a [data-shaped aggregate](#create-and-update-from-a-draft)
that only its generated `Create` writes, a reference a constructor of a child sets once. Rask maps the two the same — EF Core
loads, saves and change-tracks a `{ get; }` auto-property through the compiler's backing field, a generated `Create`
reaches the field through an `[UnsafeAccessor]`, and the column, its name and its type are the ones
`{ get; private set; }` had, so moving between them is no migration. That holds for a string, a number, an enum, a
nullable one, a typed id, a value object, a `BelongsTo` and a `HasMany` alike; an expression-bodied property
(`Display => …`) stays computed, never a column — and a query reads its body
([data.md](data.md#a-getter-in-a-query-is-its-body)).

```csharp
public sealed partial class Destination : Aggregate<DestinationId>
{
    public static Task<Destination> Create(CreateRequest r) => Create<Destination>(r);
    public new void Delete() => base.Delete();

    public DestinationName Name { get; }          // only the generated Create sets it: { get; }
    public CountryCode Country { get; }
    public bool Closed { get; private set; }      // Close() changes it: { get; private set; }

    public void Close() => Closed = true;
}
```

A `{ get; private set; }` that nothing in the type assigns outside its constructors is a suggestion to drop the setter
([RASK166](diagnostics.md#rask166)), whose Fix all converts a whole project. The other way round is the compiler's:
assigning a `{ get; }` property in a method or a factory's initializer is CS0200 — give it `private set`, since a
step of the type now changes it.

## Value objects

A value object is **its values**: two with the same values are the same. Any composite an entity holds that is
not itself an entity is one, and its values become columns on the owning row: one that holds a single value is that
value's column, and one that holds several is an EF Core **complex type**.

### Declared from a base record

A value object never converts to the value it holds: `litres + price` would add up, `CustomerName.Create(productName)` would
pass, and `"p=" + password` would write the password unmasked. Its value is read where it is meant, `name.Value`.

A value object is declared from the base record of what it holds, with its rules as the base's arguments, and is
checked as it is made — no instance exists that its rules refuse. Rask writes the rest. The bases — `Value`, `Text`,
`Number`, `Integer`, `Day`, `Moment`, `Range`, `DateRange` and their `Problem` — are the `Rask` package's (namespace `Rask.Values`), and so is the
generator that writes `Create`, `TryCreate`, `CreateOptional` and `Check`: a browser app or a component library on
`Rask` alone, with no data layer, declares its values the same way with a `using Rask.Values;`. Rask.Data maps them to
columns and imports the namespace for you, with `Range` aliased over `System.Range`:

```csharp
public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 1000);
public sealed partial record ChipCode(string Value) : Text(Value, MaxLength: 1000, Trim: false);
public sealed partial record Vin(string Value) : Text(Value, MinLength: 17, MaxLength: 17, Upper: true);
public sealed partial record ProductCode(string Value) : Text(Value, Pattern: @"^[A-Z]{3}-\d{4}$", Message: Texts.ProductCodeForm);
public sealed partial record Litres(decimal Value) : Number(Value, Min: 1, Scale: 2);
public sealed partial record UnitPrice(decimal Value) : Number(Value, Min: 0, Scale: 9, Round: true);   // computed: rounded, not refused
public sealed partial record Pieces(long Value) : Integer(Value, Min: 0, Max: 1000);
public sealed partial record InvoiceDay(DateOnly Value) : Day(Value, NotAfterToday: true);
public sealed partial record FuelingMoment(DateTime Value) : Moment(Value, NotAfterNow: true);
public sealed partial record KmRange(int Start, int End) : Range(Start, End, Strict: true);   // End > Start
public sealed partial record ChipPeriod(DateTime From, DateTime? To) : Range(From, To);       // no end: open
public sealed partial record RefundMonths(int From, int To) : Range(From, To, Min: 1, Max: 12);
public sealed partial record KmReading(int StartKm, int EndKm) : Range(StartKm, EndKm, Strict: true,
    Message: "A záró km-nek nagyobbnak kell lennie a kezdőnél.");                              // its own words

public sealed partial record Opening(DateOnly? Date, decimal? Quantity) : Value
{
    protected override IEnumerable<Problem> Rules()
    {
        if (Date is null != Quantity is null) yield return Problem.At(Quantity, "Both or neither.");
    }
}

public sealed class Delivery : Aggregate<Guid>
{
    public DriverName Driver { get; private set; }   // no made-up value, no null! (RASK150): Start sets it (RASK198)
    public Litres Fuel { get; private set; }
    public KmRange Km { get; private set; }

    public static Delivery Start(string driver) => new() { Driver = DriverName.Create(driver, nameof(Driver)), Fuel = Litres.Create(1), Km = KmRange.Create(0, 1) };

    public void Fill(decimal litres) => Fuel = Litres.Create(litres, nameof(Fuel));
    public void Drive(int start, int end) => Km = KmRange.Create(start, end, nameof(Km));
}
```

| Base | Holds | Rules |
|---|---|---|
| `Text` | `string Value` | filled (`Required: false`: an empty text is the value `""`), `MaxLength`, `MinLength`, `Pattern`, `Trim` (on by default), `Upper` (kept in capitals) or `Lower` (in small letters), its own `Normalize` (tidies the text) |
| `Number` | `decimal Value` | `Min`, `Max`, `Scale` (most decimal places), `Precision` (most digits), `Round` (to the scale instead of refusing) |
| `Integer` | its own `int` or `long Value` | `Min`, `Max` |
| `Day` | `DateOnly Value` | `NotBefore`, `NotAfter`, `NotAfterToday` (today is `Clock.Today`) |
| `Moment` | an instant, always UTC: `.Utc` (a `DateTimeOffset` at offset 0) | `NotBefore`, `NotAfter` (in UTC), `NotAfterNow` (now is `Clock.Now`); `.Day` is its `DateOnly` in `Clock.Zone`, `FromLocal(local[, zone])` makes one from a clock's local time |
| `Range` | its own two members | the end not before the start (`Strict`: after it), `Min` and `Max` for both ends; a null end is open. `Contains(value)` answers half-open: from the start, inclusive, to the end, exclusive — `public bool InForce => Period.Contains(Clock.Now);` |
| `DateRange` | `DateOnly From`, `DateOnly To`, both whole days — used as it is, or derived with rules of its own | `To` not before `From`, always; a derived range's own `Rules()` ([ranges of days](#ranges-of-days-daterange)) |
| `FileValue` | `Upload File` — an uploaded file in hand | given and not empty, `MaxSize` (bytes: `10.Megabytes`), `Types` (extensions: `[".pdf", ".jpg"]`), and bytes that start as that type's do ([a file the row holds](#a-file-the-row-holds-attachment)) |
| `Value` | its own members | whatever `Rules()` yields — `Problem.At(member, message)` or `Problem.Whole(message)`; with ONE member it is a one-value value object: one column, asked on its field, refused under it |

**Every base but `Value` takes a `Message`**: what a value that breaks any rule declared there is told, in the app's
own words, said once however many rules it breaks (a `Range` says it under each end it is about) — instead of the
framework's sentence for each, from Rask's strings catalog. A text left blank is still told it is required.

#### Ranges of days: DateRange

A pair of days that belong together — a period, a refund from–to, the days a report covers — is ONE value, a
`DateRange`. It is Rask's own, used as it is; nothing is declared:

```csharp
public DateRange Dates { get; private set; }                       // DatesFrom, DatesTo

public static Period Open(int year, int month) => new() { Dates = DateRange.Month(year, month) };

Period.Where(p => p.Dates.Contains(note.On))                       // DatesFrom <= @on AND @on <= DatesTo
```

- **`From` and `To`** are `DateOnly`, both included, both required: a range is always closed. `DateRange.Create(from, to)`
  refuses a `To` before `From` under `To` — the range's own rule, so no range exists that ends before it starts; one day
  is a range of one day. `TryCreate` answers without an exception; `CreateOptional(from, to)` is nothing when neither
  is given and refuses an end without the other.
- **Made from the calendar**: `DateRange.Month(2026, 11)`, `DateRange.Quarter(2026, 4)`, `DateRange.Year(2026)`,
  `DateRange.Of(day)`.
- **Asked**: `Contains(day)`, `Contains(someDay)` and `Contains(moment)` — the moment's day on the calendar of
  `Clock.Zone`, so a fueling at 23:59 on the last day is in, across the night summer time ends too; `Overlaps(other)`
  when the two share a day (meeting on one day is sharing it); `Days` counts them, 30 for November.
- **Read by a person** as the visitor's short dates with a dash between — `ToString()` is `2026. 11. 01. – 2026. 11. 30.`
  in Hungarian. JSON writes the two ISO days, `{"from":"2026-11-01","to":"2026-11-30"}`; the columns are `date`.
- **Stored as two columns** named after the property and the end, `DatesFrom` and `DatesTo` — the pair a table held
  before the range existed, so adopting one moves no data (RASK244 suggests it for an `XFrom`/`XTo` pair). A pair named
  otherwise is renamed to these by a migration, so the code names no column; Rask has no API of its own for other names.
  Should one have to stay, EF Core's own way names it in `Configure`:
  `b.ComplexProperty(r => r.Period).Property(p => p.From).HasColumnName("StartDate")`, and the same for `To`.
- **A rule of its own** goes on a range derived from it — `public sealed partial record RefundPeriod : DateRange` with a
  `Rules()` — and Rask writes its constructor and makers: `RefundPeriod.Create(from, to)`, and
  `RefundPeriod.TryCreate(from, to, out var refund, out var problems)` with `refund` a `RefundPeriod`.
- **In a query** `Contains` and `Overlaps` are SQL on every provider, two comparisons of the columns and never a function
  over them, so an index on `(DatesFrom, DatesTo)` serves them — whether the range is a row's columns or a value handed to
  the query (`november.Contains(f.On)`, its ends then parameters).
- **A form** binds it whole: `Ui.Field.Bind(() => f.Dates)` draws two date pickers under one label, a `To` before `From`
  said under the second; a form over an operation that takes a `DateRange` holds it as `f.Dates.From`, `f.Dates.To`.
- **Days that start at another hour** — a fuel day from 06:00 to the next 06:00 — are `days.StartingAt(new TimeOnly(6, 0))`,
  a window of time half-open at its end, so a fueling at 06:00 on the dot is in one fuel day, never two:
  `var fuelDays = days.StartingAt(new TimeOnly(6, 0)); Fueling.Where(f => fuelDays.Contains(f.At))` is `At >= @start AND At < @end`, the two instants
  read in `Clock.Zone` (the day summer time ends lasts 25 hours). It is a query's window, never stored.

A range with rules of its own derives from it, and is all of the above too — Rask writes its constructor and makers:

```csharp
public sealed partial record RefundPeriod : DateRange
{
    protected override IEnumerable<Problem> Rules()
    {
        if (From.Year < 2017)
        {
            yield return Problem.At(From, "Az év nem lehet korábbi 2017-nél.");
        }
    }
}

public RefundPeriod Period { get; private set; }                   // PeriodFrom, PeriodTo
Period = RefundPeriod.Create(from, to, nameof(Period));            // From ≤ To, then its own rules
```

#### Kinds of text: Email, Phone, Url, Password, Multiline, TaxNumber, Iban

Seven bases are a `Text` that also knows what kind of text it holds — its format rule and the input it is typed into.
Each takes `Text`'s arguments (`MaxLength`, `MinLength`, `Message`, `Trim`, `Upper`, `Lower`, `Required`; `Password` and
`Multiline` a `Pattern` too), is made, stored and asked exactly as a `Text`, and gives the control bound to it in a
[form over an entry](#forms-over-an-aggregates-entries) its input type, autocomplete and keyboard:

```csharp
public sealed partial record ContactEmail(string Value) : Email(Value, MaxLength: 200);
public sealed partial record ContactPhone(string Value) : Phone(Value);
public sealed partial record Homepage(string Value) : Url(Value, Required: false);
public sealed partial record SignInPassword(string Value) : Password(Value, MinLength: 8);
public sealed partial record ChosenPassword(string Value) : Password(Value, MinLength: 12, New: true);
public sealed partial record Remark(string Value) : Multiline(Value, MaxLength: 4000);

Ui.Field.Bind(() => m.Email)    // <input type="email" maxlength="200" autocomplete="email">, the email rule on change, on submit, on save
```

| Base | Its rule | Column | A bound control | Replaces |
|---|---|---|---|---|
| `Email` | one `@`, neither first nor last | 254 unless declared | `type="email"`, `autocomplete="email"` | `[EmailAddress]` |
| `Phone` | a telephone number's characters | 32 unless declared | `type="tel"`, `inputmode="tel"`, `autocomplete="tel"` | `[Phone]` |
| `Url` | an absolute `http` or `https` address | 2048 unless declared | `type="url"` | `[Url]` |
| `Password` | its lengths, its pattern and its `Rules()`; not trimmed unless `Trim: true` | — never stored | `type="password"`, `autocomplete="current-password"` (`New: true`: `"new-password"`), its value never written by the server | `[DataType(DataType.Password)]` |
| `Multiline` | as `Text` | as declared | `Ui.Field.Bind` draws a `Ui.Textarea` | `[DataType(DataType.MultilineText)]` |
| `TaxNumber` | an EU-27 (or Northern Irish, `XI`) tax number's form and check digits ([below](#tax-numbers-taxnumber)) | 16 | drawn in capitals, no `maxlength` (separators may be typed) | — |
| `Iban` | an IBAN's country form and check digits; in Hungary a GIRO number too ([below](#bank-accounts-iban)) | 34 | drawn in capitals, no `maxlength` (spaces may be typed) | — |

The attributes in the last column are no longer asked by Rask: one left on a property is
[RASK369](diagnostics.md#rask369), and its quick-fix declares the value object.

The two paths give the identical `FieldShape` (`Input`, `AutoComplete`, `InputMode`, `Hint`, the lengths), so a
control cannot tell them apart; the value-object path also checks the rule wherever the value is made — a command,
a job, an import — not only where a form posts it. The format messages are the strings catalog's
(`ValidationEmail`, `ValidationPhone`, `ValidationWebAddress`), or the record's own `Message`.

**A password is input only.** Its `ToString()` and its debugger view say `••••`, so a log line or `$"{password}"`
never shows it. An aggregate that stores one keeps its **hash**, never the text (see
[Passwords and secrets](#passwords-and-secrets-password-and-secret)): `Matches(typed)` checks a sign-in, and the
generated read face leaves it out; an event that carries one is [RASK176](diagnostics.md#rask176). A form or an entry's
argument that takes one in — `record SignIn(ContactEmail Email, SignInPassword Password)` — is what it is for.

The record's positional parameter `Value` is the base's get-only `Value` (so `name with { Value = … }` does not
compile); a `Range` or `Value` record keeps its own typed members. The constructor asks the rules and throws a
`UnprocessableContent` — one failure per problem, under the member it names — and the generated half adds,
over the primary constructor's parameters:

- `X.Create(…, field)` — the same, with `field` in front of each failure: `KmRange.Create(10, 5, "Km")` is refused
  under `Km.End`, `DriverName.Create(text, "Driver")` exactly under `Driver`, so a form whose submit lets it through
  shows each message there. The `field` is optional.
- `X.TryCreate(…, out var x, out var problems)` — the answer without an exception.
- `X.CreateOptional(…, field)` — nothing when nothing was given (text: only blanks), a required failure under each
  member left empty when only some were (`KmRange.CreateOptional(5, null, "Km")` → `Km.End`), otherwise `Create`.
- `X.Parse(text, format, field)` and `X.TryParse(text, out var x)` / `X.TryParse(text, format, out var x)` — a `Moment`
  or a `Day` read from text, for a file or an API: **culture-invariant**, ISO 8601 unless an exact `format` is named
  (`FuelingMoment.Parse("2026.11.23. 08:35", "yyyy.MM.dd. HH:mm")`), read as the UTC instant it names. A moment
  written with its offset (`2026-11-23T08:35:51+01:00`, `…Z`) is that instant, and one without is a local time of the
  app's zone (`Clock.Zone`), made an instant as `FromLocal` makes one — across summer time too; a `Day` is the day of a
  moment on the calendar of `Clock.Zone` (`2026-11-23T23:30:00Z` is the 24th in Budapest). Text that is no moment
  throws a `FormatException`, a moment a rule refuses the `UnprocessableContent` `Create` throws (under `field`);
  `TryParse` answers false for both. A record declaring a `Parse` or `TryParse` of its own keeps it.

`new KmRange(…)` would throw without naming the field, and a `with` copies a value past its rules:
[RASK127](diagnostics.md#rask127) refuses both outside the type, tests included, and its quick-fix writes the
`Create` (`km with { End = 5 }` → `KmRange.Create(km.Start, 5)`). It must be `sealed partial`
([RASK129](diagnostics.md#rask129)), since Rask writes its other half. Two values are equal when they are of the
same type and hold the same values; a one-value record's `ToString()` is its value — `$"{chip}"` is `C-17`, never
`FuelingChip { Value = C-17 }`. Every base writes it culture-invariant — `Number` and `Integer` as
`1234.5` on every machine, never `1234,5`, a `Day` as ISO 8601 `2026-01-31` and a `Moment` as `2026-01-31T14:05:00`: it is the value's text, and showing it to a reader is the UI's and
`Format`'s job. One declared straight from `Value` (`FuelingChip(string Value) : Value`) gets it generated the same
way; a `ToString` the record declares itself is kept.

**`Required: false` lets a text be empty**: `public sealed partial record FuelingChip(string Value) : Text(Value,
MaxLength: 1000, Required: false);` makes `FuelingChip.Create("")` (or only blanks) the value `""` with no problem, while
a filled one is still held to its lengths and its pattern. A form field of it is neither
refused nor announced as required when left empty, and saves `""`; `CreateOptional("")` is still nothing.

**`Upper: true` keeps the text in capitals**, culture-invariant (`"wvwzzz1jzxw000001"` → `"WVWZZZ1JZXW000001"`,
`"árvíztűrő"` → `"ÁRVÍZTŰRŐ"`): after the trim and before the lengths and the pattern, so a `Pattern` is written
for the capitals. A stored value is loaded as it was stored. A bound input draws what is typed in capitals (the
text-transform only); the text is put in capitals when it is made. **`Lower: true`** is the same in small letters
(`"Ada@Example.COM"` → `"ada@example.com"`, an `Email(Value, Lower: true)`); a text is kept in one case, so declaring
both throws as the value is made.

#### Tax numbers: TaxNumber

A tax number is a kind of text that knows its country's rules. Declare it once; every door — `Create`, a form, a JSON
read, an import — keeps the same compact form:

```csharp
public sealed partial record PartnerTaxNumber(string Value) : TaxNumber(Value);              // the app's home region
public sealed partial record SupplierUid(string Value) : TaxNumber(Value, Region: "AT");     // an explicit region wins

PartnerTaxNumber.Create("12345676-2-41");   // Value "HU12345676241"
PartnerTaxNumber.Create("12345676");        // Value "HU12345676"   (the törzsszám alone)
PartnerTaxNumber.Create("hu 12345676");     // Value "HU12345676"
PartnerTaxNumber.Create("ATU 135 856 27");  // Value "ATU13585627"  (another member state's prefix: that country)
PartnerTaxNumber.Create("XI 434 0314 94");  // Value "XI434031494"  (Northern Ireland: Country.XI)
PartnerTaxNumber.Create("GB434031494");     // refused: GB is outside the EU VAT area
PartnerTaxNumber.Create("12345678");        // refused: "Enter a valid tax number, e.g. 12345676-2-41."
```

- **What is kept:** the ISO country and the **full** national number, compacted — `HU12345676241`, never cut to the
  8-digit community form, because the ÁFA code and the directorate code are what a NAV form needs. A column is 16
  characters (a Romanian CNP, the longest, is 15). `ToString()` is the kept form.
- **The forms read off it:** `.Country` (`Country.HU`; `EL…` is `Country.GR`), `.National` (`12345676241`),
  `.Domestic` (`12345676-2-41`; a törzsszám alone as its 8 digits), `.Community` (`HU12345676`, `EL023456780` — what
  VIES and an EU invoice name), `.Region`. `Format.TaxNumber(x)` and `Format.Value(x)` show a number of the region as its
  country writes it and a foreign one in its community form.
- **The checks:** every EU-27 member state's form and check digits, ported from stdnum-js (MIT; its licence is in
  `THIRD-PARTY-NOTICES.txt`, packed into the `Rask` package), with its test vectors. Northern Ireland, in the EU VAT
  area under the Windsor Framework, is the one more: `XI` and 9 digits, 12 (a branch 001-999), `GD` and 000-499 (a
  government department) or `HA` and 500-999 (a health authority), the digits checked as the UK's — MOD97 or MOD9755,
  each with the ranges it never issues (the member states' published construction rules, BMF Austria, November 2020).
  `GB` is refused, as a prefix and as a `Region`. A Hungarian one: the törzsszám's check digit
  (weights 9-7-3-1), and on the 11-digit adószám an ÁFA code of 1-5 and a tax directorate that is (02-20 and 22-40 the
  counties, 41-43 Budapest, 44 and 51 the large taxpayers and priority cases). Whether a number is *registered* is not asked here — that is VIES, online. The message is the strings catalog's
  `ValidationTaxNumber` (`Érvényes adószámot adjon meg, pl. 12345676-2-41.` in Hungarian), or the record's `Message`.
- **`Region`** is the country a number typed **without a prefix** is of. Left out, it is the app's **home region**: the
  country of the first language in `Rask:Cultures` (`"hu-HU"` is HU; a bare `"hu"` is HU by CLDR's likely subtags). It
  never follows the visitor's language — a stored number means the same whichever language a reader picks. An app whose
  language names no EU country (English, unconfigured) is told, as the value is made, to declare `Region:`.

```csharp
// Before: the app's own check, and the HU prefix stripped or kept by hand at each door
public sealed partial record PartnerTaxNumber(string Value) : Text(Value, MaxLength: 11, Pattern: @"^\d{8}(\d{3})?$")
{
    protected override string Normalize(string text) => new(text.Where(char.IsAsciiDigit).ToArray());
}

// After: Rask:Cultures is ["hu-HU", …], so the region is HU without saying so
public sealed partial record PartnerTaxNumber(string Value) : TaxNumber(Value);
```

A row stored before the column held the country (`12345676`) is loaded as it was stored and still read in its region:
`.Country` is HU, `.Community` `HU12345676`. Move such rows with a data migration that prefixes the region's code.

| | Rails | Laravel | Rask |
|---|---|---|---|
| Check digits | `valvat` gem's `valid_checksum?` | a package rule (`ibericode/vat`) | `TaxNumber`'s own rules, every door |
| Kept form | as typed, unless the app normalizes | as typed | country + compact national number |
| A domestic number without its prefix | the app adds it | the app adds it | the declared or home `Region` |
| Registered? (VIES) | `valvat` `exists?` | `ibericode/vat` `validateVatNumber` | not built in yet |

#### Bank accounts: Iban

An IBAN is a kind of text that knows each country's account form, from SWIFT's IBAN Registry. Declare it once; every
door keeps its electronic form:

```csharp
public sealed partial record PayoutAccount(string Value) : Iban(Value);               // the app's home region
public sealed partial record GermanAccount(string Value) : Iban(Value, Region: "DE"); // an explicit region wins

PayoutAccount.Create("HU42 1177 3016 1111 1018 0000 0000"); // Value "HU42117730161111101800000000"
PayoutAccount.Create("11773016-11111018");                  // the same: a Hungarian GIRO number, as its IBAN
PayoutAccount.Create("de89 3704 0044 0532 0130 00");        // Value "DE89370400440532013000" (any country's IBAN)
PayoutAccount.Create("11773016-11111019");                  // refused: "Enter a valid IBAN, e.g. HU42 1177 3016 1111 1018 0000 0000."
```

- **What is kept:** the electronic form — capitals, no spaces, an `IBAN` before it dropped. A column is 34 characters
  (ISO 13616's longest).
- **The forms read off it:** `.Country`, `.Bban` (what follows the check digits), `.Bank` and `.Branch` (where the
  registry places them: `117` and `7301` for the example), `.Domestic` (the national account part: a Hungarian account
  as its GIRO number, `11773016-11111018`, 8-8-8 where the last eight digits are not zeros; any other as its BBAN),
  `.Grouped` (groups of four). `Format.Iban(x)` always shows the groups of four; `Format.Value(x)` shows an account of
  the region as its country writes it (a Hungarian app: `11773016-11111018`) and a foreign one in groups of four, as a
  tax number is shown.
- **The checks:** the country is one the registry names, the length and each position's kind (digit, capital, either)
  are the country's, and the check digits hold (modulo 97). A Hungarian account's GIRO check digits too (each part,
  weighted 9-7-3-1, a multiple of 10). Whether the account exists is the bank's to say. The message is the strings
  catalog's `ValidationIban` (`Érvényes bankszámlaszámot adjon meg, pl. HU42 1177 3016 1111 1018 0000 0000.` in
  Hungarian), or the record's `Message`.
- **`Region`** is the country whose domestic account number is read as well as an IBAN: in `HU`, the 16- or 24-digit
  GIRO number. Left out, it is the app's home region (the first `Rask:Cultures` language's country), never the
  visitor's. In any other region only IBANs are taken.
- **The registry** is SWIFT's, which serves it only to a person who accepts its terms: the TXT is committed as it was
  downloaded (`scripts/upstream/iban/IBAN_Registry.txt`) and `scripts/upstream/iban-registry.py` writes each country's
  form from it. Its daily follower run asks for a new download once the pinned one is a year old.

```csharp
// Before: a GIRO number in one column, an IBAN in another, each checked by hand
public sealed partial record AccountNumber(string Value) : Text(Value, MaxLength: 26, Pattern: @"^\d{8}-\d{8}(-\d{8})?$");

// After: Rask:Cultures is ["hu-HU", …], so a GIRO number is read without saying so
public sealed partial record AccountNumber(string Value) : Iban(Value);
```

A row stored before the column held the IBAN (`11773016-11111018`, or an IBAN with spaces) is loaded as it was stored
and still read: `.Country` is HU, `.Domestic` `11773016-11111018`. Move such rows with a data migration.

| | Rails | Laravel | Rask |
|---|---|---|---|
| Check digits and country form | `ibandit` gem (its own copy of the registry) | a package rule (e.g. `iban` validation packages) | `Iban`'s own rules, every door |
| Kept form | as typed, unless the app normalizes | as typed | electronic form |
| A domestic account number | `ibandit`'s pseudo-IBANs, by country | the app converts | the declared or home `Region` (HU GIRO) |

#### A text that tidies itself: Normalize

A text that arrives with marks around it — a card number a fuel card file writes as `="AB12"`, a tax number with its
spaces — tidies itself: the record overrides `Normalize`, and every way the value is made keeps the same text. Like
Rails' `normalizes`, it is the value's own rule, written once beside its other rules:

```csharp
public sealed partial record CardNumber(string Value) : Text(Value, MaxLength: 50, Upper: true)
{
    protected override string Normalize(string text) => text.Replace("=", "").Replace("\"", "").Replace("'", "");
}

CardNumber.Create(" ='ab12' ");   // "AB12"
```

- **The order is fixed: trim → `Normalize` → `Upper`/`Lower` → the lengths and the pattern.** `Normalize` is given the
  trimmed text (as given with `Trim: false`), so the rules check what is kept: `MaxLength: 4` takes `"='ab12'"`.
- **A text it leaves blank is no text:** `CreateOptional("''")` is null, `Create("''")` is refused as required, and a
  `Required: false` text is `""`.
- **Every door tidies it:** `Create`, `TryCreate`, `CreateOptional`, `Check`, a form's rule and a JSON read (the bare
  value goes through the constructor). A stored value is loaded as it was stored, never tidied again.
- **A lookup tidies its parameter the same way:** `cards.Where(c => c.Number == CardNumber.Create(raw))` finds the row
  stored from `="AB12"` — there is no hand-written `NumberOf(raw)` helper beside the type to keep in step.
- **A form shows the kept text once the reader leaves the field.** No browser can run the record's C#, so a bound
  field is tidied where its handler runs (the server, or the WASM app): on the change — never at a keystroke — a field
  holding the value object holds the made value, a text field of a [form over an entry](#forms-over-an-aggregates-entries)
  holds the tidied text, and the next render shows it. `Upper` and `Lower` are also drawn as the reader types; a `Pattern` is not told to the browser
  for a tidied (or cased) text, since the browser would check the text as typed.

It is called from the constructor, so it reads only the text it is given, never a member of the record.

**`Round: true` rounds a number to its `Scale` instead of refusing its extra digits** — half away from zero, as SQL
Server rounds what it stores — before the bounds and the precision are checked. It is for a number nobody typed: a
unit price or a share of a total computed in the domain, which used to be rounded silently by the column and would
otherwise be refused for its fourteenth decimal. `UnitPrice.Create(1.0000000005m)` holds `1.000000001m`. A `Round`
with no `Scale` throws as the value is made.

**A one-value record of an ordered value orders like it.** Over a number, a whole number, a day, a moment or a
text (any value that is `IComparable` of itself) the generated half makes the record `IComparable` and gives it `<`,
`>`, `<=` and `>=` against its own type: `fuelings.OrderBy(f => f.Moment)` sorts a list as the database sorts the
column, and `f.Moment >= since` reads as it means — and translates on the write model, see
[value objects of any shape](#value-objects-of-any-shape). A record that writes its own `CompareTo` or operators keeps them.

**An enum is a one-value record over `Value`**: `public sealed partial record FuelKind(Fuel Value) : Value;`, with
any rule of its own in `Rules()`. It is one column of the enum's own type — EF Core's enum-to-number, or whatever
`HasConversion` the app gives the enum — a form over an entry that takes it holds `Fuel? Fuel`, and a control bound to it is
offered the enum's members, labelled by their `[Display(Name)]`, as for a bare enum.

**A test makes one as the app does**: `Vin.Create("WVWZZZ1JZXW000001")` — see [testing](testing.md#test-data-written-out-through-the-apps-own-entries).

**A `Moment` is an instant, and always UTC — in storage and in code.** `.Utc` is the one value it holds (a
`DateTimeOffset` at offset 0 — what every database keeps, and what two moments are equal, ordered and subtracted by);
there is no local `.Value` to compute with. The `DateTime` it is made from is read as UTC (an unspecified one
too; one of `DateTimeKind.Local` is converted from the machine's zone), so `FuelingMoment.Create(Clock.Now.UtcDateTime)`
is now. **Local** is Rask's one word for a clock reading in the app's time zone — `Clock.Zone`, set by
`AddRask(timeZone: …)`, never the server's — and local time appears at the two edges only: **display** — `Format.Moment(m)`, the `Ui` tables, facts and pickers
show it on the clocks of `Clock.Zone` — and **ingest** — `FromLocal(local[, zone])`. `.Day` is its calendar day in
`Clock.Zone` (what a report groups by), and `.LocalIn(zone)` the one explicit local `DateTime`, for a protocol. A bound
field of one draws a `Ui.DayAndTime`, in `Clock.Zone`, ending now for `NotAfterNow`. See [Moment and Day](#moment-and-day).

**A stored value is loaded, never re-checked.** EF Core builds what a row holds without asking the rules — a row
stored before a rule was tightened still loads, a tracked entity holding one still saves, and a query that fails on
a row leaves the next `Create` checking again. Only what the code makes goes through them.

**Over a wire it travels as what it holds.** An argument or result crossing to an `[OffThread]` worker, or a message
over a [transport](cqrs.md#wire-codecs-and-rask053), may carry one: a one-value record is its bare value
on the wire — `"ABC-123"`, `12.5`, never `{"value":"ABC-123"}` — and a `Range` or `Value` record an object of its
members. The server rebuilds what a browser sent through the generated `Create` **with its rules asked**, so no handler is
given a value they refuse: the request is answered `422` with each refusal under its field (`Driver.Name`). The
browser rebuilds what the server answers as a loaded row is, unchecked, so a value stored before a rule was
tightened still reaches the page. See [the wire codecs](cqrs.md#wire-codecs-and-rask053).

**In System.Text.Json it is its value too.** A read row an endpoint returns, an API body, a job's stored command or
an outbox message writes a one-value value object — declared from `Text` or one of its kinds (`Email`, `Phone`,
`Url`, `Multiline`), `Number`, `Integer`, `Day`, or `Value` over one member — as the value it holds: `"Ada"`,
`12.5`, `"2026-11-28"`, never `{"Value":"Ada"}`, the same as the wire codecs and the generated API client. The value
object generator gives each record its own `[JsonConverter]` (System.Text.Json reads none off a base type) — no
reflection, so it trims and runs AOT. Read, the value is made through the record's constructor, so its rules are
asked; the object form written before, `{"Value":"Ada"}` in any casing, is still read. A `Password` (input only),
a generic record, one over a nullable member and one that names its own `[JsonConverter]` keep their object form;
a `Moment` is [its instant](#moment-and-day).

**The column takes what the value object declares**, read from its base arguments when the app is compiled —
constants included (`Text(Value, MaxLength: Limits.Name)`), and without building an instance: a `Text(Value,
MaxLength: 1000)` is `HasMaxLength(1000)`, a `Number(Value, Scale: 2, Precision: 9)` is `HasPrecision(9, 2)` (a
scale alone keeps EF Core's precision of 18). A one-value record is one column; a `Range` or `Value` record is a
complex type, one column per member. EF's `[Precision]` on the property is the app's word for that one column and
wins over the value object's, and the entity's own `Configure` runs after both and has the last word.
[RASK128](diagnostics.md#rask128) warns when either gives the column a length or precision other than the value
object's, since a value the rule accepts would then not fit.

**Say the size once, in the value object.** A `HasMaxLength(100)` or `HasPrecision(18, 4)` in `Configure` for a value
object that declares none is [RASK169](diagnostics.md#rask169): its quick fix writes `MaxLength: 100` (or `Precision:
18, Scale: 4`) into the base record and deletes the call — the column stays what it was, so no migration follows, and
the rule and the form field now say it too. Two columns of one value object at different sizes are
[RASK151](diagnostics.md#rask151): two values, which want two types.

**A value object held inside another keeps its own column shape.** `Opening(DateTime Date, Amount Quantity) : Value`
with `Amount : Number(Value, Scale: 16, Precision: 32)` stores `Start_Quantity` as `decimal(32,16)` — the `Amount`
says so, and no `HasPrecision` in `Configure` is needed; a plain `decimal Quantity` member has no rules to read, so
it keeps EF Core's default.

**An optional complex value is null when its row has none.** `public Opening? Start { get; private set; }` is an EF
Core optional complex property: every column under it is nullable, a row with no opening holds `NULL` in all of
them and loads `Start` as `null`, and the read face's `Start` is the same `Opening?`, `null` for such a row. When a member is not nullable, that one column tells a
row with an opening from one without. **When every member is optional** — `Opening(DateTime? Date, decimal? Quantity)`
held as `Opening?`, the shape a legacy table with two nullable columns has — every column `NULL` is none: a row
holding only a date, or only a quantity, loads as that `Opening`, a row holding neither loads as `null`, and
`Where(p => p.Start == null)` asks that every column is `NULL`. No column is added for it, so a schema another tool
made is read as it is. An `Opening(null, null)` saved is therefore read back as `null`: a value whose members are all
empty is no value. EF Core alone refuses such a property (it asks for a discriminator column); every
`RaskDbContext` holds it on any relational provider, and `UseRaskSqlite`, `UseRaskSqlServer` and `UseRaskPostgres`
hold it on a plain `DbContext` too. Don't start it from a placeholder (`= Opening.None`, which
[RASK150](diagnostics.md#rask150) flags): leave it `null`.

**An empty text, or nothing?** A nullable text left empty is stored as nothing: `CreateOptional` turns blank text
into `null`, and the column holds `NULL`. A table whose rows tell `''` from `NULL` — an older client that refuses
`NULL`, a report that counts the two apart — keeps them apart with `KeepEmpty` in the aggregate's `Configure`:

```csharp
public VatNumber? VatNumber { get; private set; }
public string? Remark { get; private set; }

public static void Configure(EntityTypeBuilder<Company> b)
{
    b.KeepEmpty(c => c.VatNumber);   // a string, or a value object of one text
    b.KeepEmpty(c => c.Remark);
}
```

A field left empty, or emptied, then writes `''` — the value object holding it, whose rules are not asked of an
empty text — and a new row starts with `''`. A row that holds `NULL` there and is saved with the field still empty
keeps its `NULL`, so a save that changes nothing writes nothing; a filled field still answers to every rule. A
stored `''` loads as the value object holding it and fills an edit form's field with `""`. The writes read the call from the
aggregate's own static `Configure`, as they read every other `Configure` rule — written anywhere else it is
[RASK165](diagnostics.md#rask165); on a member not stored as text it throws when the model is built.

**Columns named before the value object existed.** EF Core names a complex type's columns `Km_Start` and `Km_End`,
and Rask has no column-naming API of its own: a table whose columns were `StartKm` and `EndKm` is renamed to them by a
migration (`migrationBuilder.RenameColumn("StartKm", "DeliveryNotes", "Km_Start")`), or, where reports and raw SQL
must keep the old names, EF Core's own `b.ComplexProperty(n => n.Km).Property(k => k.Start).HasColumnName("StartKm")`
names them — the read face then follows what the write model decided.

A [form over an entry](#forms-over-an-aggregates-entries) holds a one-value record as its value (`string? Driver`):
it asks the same rules under the field and gives a text input the `MaxLength`/`MinLength` as its
`maxlength`/`minlength` (its field shape, `X.__Field` — see [forms validation](forms-validation.md)), and the entry
asks them before anything is written — each message in the reader's language from Rask's strings catalog. A
parameter that is not nullable is required; a nullable one may be left empty.

An aggregate that stores a bare `string`, number, moment or `Guid` gets [RASK130](diagnostics.md#rask130) — a
suggestion, and a warning under `<RaskStrict>` — pointing at the value object that would carry its rules.

A value object of any other shape — below — holds no rule of its own: a `public static Validate` beside its
value is never asked ([RASK132](diagnostics.md#rask132)).

### Value objects of any shape

One an abstract base declares is mapped the same way, at any depth, on every aggregate deriving from it: each
concrete aggregate is its own table holding the base's columns, and its read face and generated `Create` carry them too.
A generic base (`Filing<TSelf> where TSelf : Filing<TSelf>`) is no different: `VatReturn : Filing<VatReturn>` holds
the base's children and collections of values behind its private fields as its own.
The base itself is never an entity of the model.

It must compare by value, or the build says so ([RASK105](diagnostics.md#rask105)): it is a `record` or a
`record struct`, which already does and needs nothing else. A plain class compares by reference, and is refused.

```csharp
public sealed record Address(string Street, string City);
```

A record declared from one of Rask's bases (`: Value`, `: Text(…)`) is made only through its generated `Create` —
[RASK127](diagnostics.md#rask127) guards its `new`.

A record that compares some other way says so in its own `Equals` — the language uses it for `==` too:

```csharp
public sealed record Email(string Value)
{
    public bool Equals(Email? other) =>
        other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);
}
```

**The database may disagree with C#.** A string record compares ordinally and case-sensitively, while SQL Server's
default `*_CI_*` collation — and a unique index under it — treats `"Abc"` and `"abc"` as one. Compare the value
object the way its column does, as `Email` above does.

```csharp
public sealed record Email(string Value);

public sealed partial class Customer : Aggregate<Guid>
{
    public static Task<Customer> Create(CreateRequest r) => Create<Customer>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    public Money CreditLimit { get; private set; } = Money.Zero(Currency.EUR);   // CreditLimit_Amount, CreditLimit_Currency
    public Email Email { get; private set; } = new("");                 // one column: Email
}
```

**A one-value value object is one column named after the property**, so `Email Email` is stored as `Email`, and a
[form over an entry](#forms-over-an-aggregates-entries) holds it as its value, `string? Email`. A value object with
several values is prefixed by the property, and a form holds it as a group of fields (`f.CreditLimit.Amount`).

**Declare it nullable and it is optional** — a class or a struct alike:

```csharp
public sealed partial record Percent(decimal Value) : Number(Value, Min: 0, Max: 100);
public readonly record struct Grade(int Value);

public Email? Backup { get; private set; }        // nullable column Backup,   form field string?  Backup
public Percent? Discount { get; private set; }    // nullable column Discount, form field decimal? Discount
public Grade? Rank { get; private set; }          // nullable column Rank,     form field int?     Rank
```

An empty field is stored as `NULL` and is not put to the rule; a filled one is asked `Percent`'s rules by the form
and by `Create`/`Update`, and the read face holds `Percent? Discount`. A value object that checks a rule is a
`sealed record`: a struct has a `default` that no constructor checked, so `Grade` holds no rule. A nullable struct of **several**
values (`Money?` over a `record struct`) is not unwrapped: no form field holds it, and its
mapping is yours to write in `Configure`.

That one column is an ordinary scalar column with a conversion — the value object goes in and out through its
one value — so everything a column can have, it can have, configured on the property itself:

```csharp
public static void Configure(EntityTypeBuilder<Customer> builder)
{
    builder.Property(c => c.Email).HasMaxLength(255);
}
```

A value that no two rows may share says so in its type, and the type adds the index
([unique values](data.md#unique-values)): the value object says it of itself —
`public sealed partial record Email(string Value) : Text(Value), Unique<Tenant>;`, so every property holding an `Email`
is unique within its tenant; the column is the same. A condition (unique among the waiting rows only) is the value object's `UniqueWhen<TEntity>`, and
only `TEntity` may hold it ([RASK327](diagnostics.md#rask327)).

A unique one's failure names the field `Email` — the form's own name for it — not `Email.Value`. The value
object is rebuilt through the constructor that takes its value, or, for the private shape, a parameterless
constructor and its property; both may be private.

**A query on the aggregate reads the value as its column.** `.Value` is the column itself, typed as the value — on
SQL Server, SQLite and PostgreSQL alike, with the column's own store type and no `CAST` — so a write-side query
filters, sums and sorts by it; and a value object of one ordered value (a number, a whole number, a day, a moment,
a text) is generated `IComparable` with `<`, `>`, `<=` and `>=` against its own type, so the whole value compares and
sorts too, in the database and in a list:

```csharp
// on the read face the value object is itself, and its value reads the column as it does here
await Customer.Where(c => c.Email.StartsWith("ada@")).OrderBy(c => c.Email);

// on the write model (plain EF Core over the aggregate) the value inside translates…
await db.Set<Transaction>().Where(t => t.Quantity.Value > 0).SumAsync(t => t.Quantity.Value, ct);

// …and so does the whole value: compared, ordered, set by ExecuteUpdate
await db.Set<Fueling>().Where(f => f.Moment >= since).OrderBy(f => f.Moment).ThenBy(f => f.Id).ToListAsync(ct);
await db.Set<Fueling>().Where(f => f.Id == id).ExecuteUpdateAsync(s => s.SetProperty(f => f.Moment, moment), ct);

// …and outside the database it orders the way the column does
fuelings.OrderBy(f => f.Moment);
```

Only Rask's own conversion is read through: a column the app maps with a converter of its own stores what that
converter writes, which need not be the value, and `.Value` there is still "could not be translated". Two value
objects of different types are never compared — the operators take the one type.

**The same holds inside another value object.** `Currency` in Rask's `Money(decimal Amount, Currency Currency)`
is a converted scalar column of `Money` — `Price_Currency`, its ISO code — which is what lets EF Core hand it to
`Money`'s constructor. Facets go on such a property:

```csharp
builder.ComplexProperty(c => c.Label).Property(l => l.Code).HasMaxLength(16);
```

One shape stays out of reach: a value object built through its **constructor** cannot hold another value object
of **several** values (`record Order(Money Total, …)`) — EF Core binds a constructor parameter to a column, never
to a complex type. The build refuses it ([RASK103](diagnostics.md#rask103)) rather than let the app fail when it
starts: give the outer type a private parameterless constructor and private setters, and it maps.

What is **not** a value object: a type EF Core maps as a column on its own (`string`, `DateTime`, `Guid`, an
enum, anything from `System` or `Microsoft`), a collection, an abstract or generic type, and an `Entity<TId>`.

**A value object with several values is a complex type, not an owned entity**, and the distinction is the point. An owned entity is a row
with hidden identity: tracked separately, nullable in ways a value has no business being, and quietly
producing a join. A complex type is part of the row, which is what a value object *is*, and it is why `Money` can
be held by two aggregates without either owning it.

Nesting works: a value object made of value objects is mapped all the way down. **One EF Core
constraint applies to the outer one**: a complex type is materialised through its constructor, and EF
cannot bind a nested complex type to a constructor parameter. So a value object that *contains another
value object* needs a parameterless constructor and private setters, which is all EF Core needs:

```csharp
// holds only scalars: a positional record is fine
public sealed record Weight(decimal Value, string Unit);

// contains a value object: a parameterless constructor and private setters
public sealed class Packaging
{
    private Packaging() { }

    public Packaging(Weight weight, string material) => (Weight, Material) = (weight, material);

    public Weight Weight { get; private set; } = new(0m, "kg");

    public string Material { get; private set; } = "card";
}
```

A *collection* of value objects is not mapped automatically; configure it in the aggregate's own
`Configure`.

### Splitting a total: `Allocation.Split`

A delivery shared among the vehicles that took fuel, a cost spread over categories: each share is rounded to what the
column keeps, and the shares must still add up to the total — rounding each one on its own loses or invents a cent.
`Allocation.Split` (namespace `Rask.Values`, in the `Rask` package) does it in one call:

```csharp
IReadOnlyList<decimal> shares = Allocation.Split(100m, 3, step: 0.01m);              // [33.34, 33.33, 33.33]
var byWeight = Allocation.Split(total, litres, step: 0.01m, remainder: Remainder.ToLargest);
```

- **The sum is the total, exactly.** Each share is its exact part rounded toward zero to a whole number of `step`s;
  what that leaves over goes out a step at a time to the parts `Remainder` names — `ToFirst` (the default: the first
  parts, in the order given), `ToLast`, or `ToLargest` (the parts that lost most to the rounding, the earlier one first
  on a tie). No share is more than one step from its exact part.
- **Equal parts** take a count (`Split(total, receivers.Count, step: 0.01m)`); **weighted** parts take the weights. A
  weight of zero gets zero and none of the remainder; a negative weight, or none above zero, is refused.
- **A total off the step's grid** (`10.005m` by `0.01m`) keeps its last fraction on the part that takes the first step
  of the remainder (`[5.005, 5.00]`), so the sum still is the total. A negative total splits into negative shares.
- **Pure and deterministic** — no database, no clock, no culture — so it belongs inside an aggregate's method, and the
  same arguments give the same shares on every host. Give the order a meaning (by moment, then number, then id) and the
  remainder lands on the same rows every time.

### Money, prices and VAT

Rask carries money as value objects of its own (`Rask.Values`), so no app writes `record Money(decimal, string)`:

| Type | What it is | Columns |
|---|---|---|
| `Currency` | An ISO 4217 currency: `Currency.EUR`, `Currency.Of("huf")` | its code, `char(3)` |
| `Country` | An ISO 3166-1 country: `Country.HU`, `Country.Of("at")`, `country.CurrencyOn(day)`; also `Country.XI`, Northern Ireland in the EU VAT area (below) | its code, `char(2)` |
| `Money` | `new Money(1270m, Currency.HUF)`: an exact amount and its currency | `Price_Amount decimal(28, 9)`, `Price_Currency` |
| `VatRate` | `VatRate.Create(27m)`: a percentage from 0 to 100, two places | one column |
| `Pricing` | A gross, a net, the VAT and both unit prices, in one currency | `Supplier_Gross`, `_Net`, `_Vat`, `_GrossUnit`, `_NetUnit`, `_Currency` |

```csharp
public sealed class Supply : Aggregate<int>
{
    public Pricing Supplier { get; private set; }                     // six columns
    public Money? TotalSumEur { get; private set; }                   // one column, always euros (below)

    public static Supply Delivered(Money gross, VatRate vat, decimal litres) =>
        new() { Supplier = Pricing.FromGross(gross, vat, litres) };

    public static void Configure(EntityTypeBuilder<Supply> builder) =>
        builder.Money(s => s.TotalSumEur, Currency.EUR);
}
```

- **Exact.** An amount is never rounded by itself: `total / litres` keeps every digit. `money.Rounded()` rounds half
  away from zero to the currency's ISO 4217 minor unit (HUF 2, JPY 0); `+`, `-`, `*`, `/`, the comparisons and
  `amounts.Sum(Currency.EUR)` keep the currency. Two currencies counted together throw `CurrencyMismatch`
  (`: Conflict`, 409).
- **Written as the visitor reads it.** `money.ToString()`, `$"{money}"` and `Format.Money(money)` write the CLDR sign
  in the visitor's language and the places CLDR writes the currency in: `1 764,60 €`, `44 514 Ft` in Hungarian,
  `€1,764.60` in English. The names and signs come from Unicode CLDR for the app's own languages (`Rask:Cultures`),
  embedded at build, the same on the server and in the browser; `currency.DisplayName()` and `country.DisplayName()`
  name them. A language the app ships no data for writes the code.
- **A price holds one rule.** `Pricing.FromGross(gross, rate, quantity)` rounds the net and leaves the VAT as gross −
  net; `FromNet` rounds the VAT and adds it. `FromBoth(gross, net, rate, quantity)` keeps a file's two amounts when the
  rate joins them within one minor unit, and throws `InvalidPricing` (`: UnprocessableContent`, 422) otherwise. Over a
  quantity of 0 the unit prices are 0.
- **A code is checked.** `Currency.Of`/`Country.Of` take any letter case and throw `InvalidCurrency`/`InvalidCountry`
  (422) for a code ISO does not have; `TryOf` and `IParsable` do the same quietly. Historical codes (`HRK`) are members,
  and a country's currencies have dates: `Country.HR.CurrencyOn(new(2022, 12, 31))` is `HRK`.
- **XI is Northern Ireland in the EU VAT area.** VIES and OSS prefix its VAT numbers with `XI` (Windsor Framework), a
  user-assigned code that is not in ISO 3166-1 or CLDR; `Country.XI` carries it beside `Country.GB`, which is unchanged.
  It pays in what GB pays in and is named in the visitor's language ("Northern Ireland", "Észak-Írország"). Its names
  and the reason it exists live in `scripts/upstream/cldr-money.supplement.json`, which the daily CLDR follower writes
  in beside CLDR's data; in the languages no source names it in (ak, as, blo, cop, hi-Latn, ig, kk-Arab, mi, or, pcm,
  sd-Deva, ti, wo, xh, zu) it falls back like other unnamed territories, to its code. `Country` has no EU or
  VAT-area membership API.
- **A VAT number's prefix is the country's.** `Country.GR.VatPrefix` is `"EL"`, as VIES and an invoice write Greece;
  every other country's is its code (`Country.XI.VatPrefix` is `"XI"`). `Country.OfVatPrefix("EL")` is `Country.GR`, and
  an ISO code names its own country too (`"GR"`, `"hu"`), in any letter case; a prefix that names none throws
  `InvalidCountry`, and `Country.TryOfVatPrefix(text, out var country)` asks quietly. `TaxNumber` reads and writes its
  prefix through these, so the rule lives in one place.
- **Money of one currency is one column.** `builder.Money(s => s.TotalSumEur, Currency.EUR)` stores only the amount;
  saving money of another currency there throws `CurrencyMismatch` before anything is written.
- **A form field binds it whole.** `Ui.Input.Bind(() => f.Price)` is the amount typed in the reader's marks, to the
  currency's minor unit, with a select of the currency beside it; over money always of one currency (`builder.Money`)
  the currency is the text after the amount instead.
- **A query reads the columns.** `Supply.Where(s => s.Supplier.Currency == Currency.EUR).SumAsync(s => s.Supplier.Vat.Amount)`
  is a `SUM` over `Supplier_Vat`; `Select(s => s.Supplier.Net)` reads the amount and the price's currency.

### A fixed set in code: `Code`

Reference data that changes with a release, not with a user — the fuel types a fleet tanks, the kinds of a
correction, the modules a tenant may switch on — lives **only in code**: no table, no seed, no foreign key. A code
is a `sealed partial record` deriving from `Code` (an `int` id with a code of its own) or from `Code<TValue>` (stored
as its value: a `string`, `int`, `long`, `short` or `byte`); its values are its `static readonly` fields:

```csharp
public sealed partial record FuelType : Code
{
    [Display(Name = "Gázolaj")] public static readonly FuelType Diesel = new(1, "D");
    [Display(Name = "AdBlue")]   public static readonly FuelType AdBlue = new(2, "AB");

    [Retired, Display(Name = "Ólmozott benzin")]
    public static readonly FuelType Leaded = new(3, "L");
}

public sealed partial record CorrectionKind : Code<string>
{
    [Display(Name = "Helyesbítés")]  public static readonly CorrectionKind Correction = new("H");
    [Display(Name = "Önellenőrzés")] public static readonly CorrectionKind SelfCheck = new("O");
}

public sealed class Invoice : Aggregate<InvoiceId>
{
    public FuelType FuelType { get; private set; } = FuelType.Diesel;   // column fuel_type_id, int, indexed
    public CorrectionKind? Kind { get; private set; }                // column Kind, nvarchar(1)
}
```

The generator writes the rest, with no reflection:

- **`All` and `Every`.** `FuelType.All` is the values not retired, in declaration order — or
  `[Display(Order = …)]`'s, one without an order after them; `FuelType.Every` adds the retired ones.
- **`Value`, `Code`, `Name`, equality.** `FuelType.Diesel.Value` is `1`, `.Code` is `"D"` (a `Code<TValue>`'s code is
  its value written out), `.Name` is its `[Display(Name)]` (else its code); two values are equal when they store the
  same value.
- **`Create`, `TryCreate`, `Check`.** `FuelType.Create(2)` is `FuelType.AdBlue`; a value no static declares is refused
  (422, under the field), as a value object's rule refuses one. Retired values are found: a row may hold one.
- **The column is the value.** `FuelType` is stored in `fuel_type_id` with its index — the column a
  `BelongsTo<FuelType>` had — and a `Code<string>` in a column as long as its longest value. Moving a reference to a
  table of fuel types to a code changes no column: the migration drops the foreign key, and the table if the app
  drops it.
- **A value no longer declared still reads.** A stored `7` that no static names reads as an *unknown* value —
  `IsKnown` is false, `Code` and `Name` are `"7"` — from the database, from JSON and from a form, never an exception.
- **`[Retired]`** values are read, shown and compared as any other, are left out of pickers and `All`, and a save
  refuses one written anew — a new row, or a column the save changes ("Ólmozott benzin is no longer in use."). A row
  that already holds one keeps it. An unknown value is refused the same way.
- **Pickers fill themselves.** `Ui.Select.Bind(() => invoice.FuelType)` and `Ui.RadioGroup.Bind(…)` with no options
  written offer `All` by name, plus the value the field holds when it is retired or unknown; a bound field
  (`Ui.Field`) draws the same select. A table cell shows the name.
- **Queries compare the code.** `==`, `!=`, `Contains` and `OrderBy(i => i.FuelType)` translate to SQL on every
  provider. `Name`, `Code` and anything else the record carries live in code, so reading one inside a query —
  `OrderBy(i => i.FuelType.Name)` — is the compile error [RASK316](diagnostics.md#rask316): order by the code, or
  read the rows and order them in memory.
- **JSON and the browser** carry the stored value: `{"fuelType":1,"kind":"H"}`.

A record may carry more than its value — `public FuelType Fuel { get; init; }` on a `TaxCategory` code — written in
its statics' initializers; only the stored value reaches the database. A code that is not `sealed partial`, derives
from another code or is stored as another type is [RASK317](diagnostics.md#rask317); two statics stored as the same
value are [RASK318](diagnostics.md#rask318). Currencies and countries are not codes: they are
[`Currency` and `Country`](#money-prices-and-vat) — ISO 4217 and ISO 3166-1 from CLDR (plus `Country.XI`, Northern Ireland in the EU VAT area), stored as their code.

**Compared with other frameworks.** Rails' [ActiveHash](https://github.com/active-hash/active_hash) keeps such rows in
a Ruby array and lets a model `belongs_to` one; Laravel's backed enums (`enum FuelType: string { case Diesel = 'D'; }`)
cast a column to a case. A `Code` is the two together: a backed value stored as itself, like Laravel's case, with
the extra data and display names ActiveHash rows carry — and the compiler, not a runtime lookup, catches a query
that orders by a name the database does not have.

## Strongly-typed ids

**The id type is generated; declare it only to choose `int` (or `long`, or `string`) or to document it.** Name it as
the key and Rask writes it:

```csharp
public sealed class Shift : Aggregate<ShiftId>     // no ShiftId anywhere: Rask generates
{                                                  //   public readonly partial record struct ShiftId(Guid Value);
    public BelongsTo<Vehicle> Vehicle { get; private set; } // cannot be handed a DriverId: a compile error
}
```

An `Aggregate<XId>` or `Entity<XId>` whose `XId` no type of the compilation (or a referenced one) declares gets
`public readonly partial record struct XId(Guid Value)` — `internal` when the entity is — in the entity's own namespace,
completed with everything below. Written bare (`Aggregate<VehicleId>`) it lands in the entity's namespace; written
qualified (`Aggregate<Fleet.Ids.VehicleId>`, or bare through the app's own `global using VehicleId = Fleet.Ids.VehicleId;`)
it lands in the namespace that names. Only the class whose base list writes it places it: `Truck : VehicleBase`, where
`VehicleBase : Aggregate<VehicleId>`, shares `VehicleBase`'s `VehicleId`. A `BelongsTo<Vehicle>` or a `HasMany<Line>` adds
nothing: `Vehicle` and `Line` name their own keys. Each generated id is also reachable by its bare name from anywhere in
the project (a `global using VehicleId = Fleet.VehicleId;`), except a name two namespaces both generate, another type of
the project already has, or the app aliases itself — those are written with their namespace, as any other type. A project
that references this one — its tests — gets the same bare names for the public ids, on the same terms.

**Another source generator cannot see it.** .NET's `[LoggerMessage]`, System.Text.Json's `JsonSerializerContext` or any
generator that is not Rask's runs beside Rask's and sees a generated id as a type that does not exist: hand such a
method the value it holds (`id.Value`), or declare that id.

Declared, a typed id is one line, and it wins over the generated one:

```csharp
public readonly partial record struct VehicleId(int Value);       // the store numbers it
public readonly partial record struct PlateId(string Value);      // the caller names it

/// <summary>The id of a driver, as the payroll system issued it.</summary>
public readonly partial record struct DriverId(Guid Value);       // a Guid, declared to carry its documentation

public sealed class Vehicle : Aggregate<VehicleId> { }
```

**What counts as a declared one.** A top-level, non-generic `readonly partial record struct` whose name ends in `Id`, with
exactly one positional parameter named `Value` of `int`, `long`, `Guid` or `string`. Leave out `partial` or
`readonly`, name it otherwise, or wrap another type, and it is an ordinary record struct that Rask still converts
to its value in the database (below) but does not complete.

**What Rask completes it with** (the `Rask` package's generator, so a domain library that references only `Rask`
gets it too):

| Member | Does |
|---|---|
| `VehicleId.Create()` | a new version-7 `Guid`, strictly increasing within the process (RFC 9562's counter in `rand_a`: two ids made in one millisecond still come out in order) — an id over a `Guid` only; the others come from the store or the caller |
| `VehicleId.Parse(s)`, `VehicleId.TryParse(s, out id)` | the id `s` spells; `IParsable<T>` and `ISpanParsable<T>` too. An id over a `string` refuses `""` (whitespace is kept: it may be a real key) |
| `id.ToString()` | the value alone — `42`, `3e18ad13-…` (lower case), `ABC-123` — not `VehicleId { Value = 42 }` |
| JSON | the value alone: `{"Vehicle":42}`, and a `Dictionary<VehicleId, …>` is keyed by it; a number sent as text is read too |
| routing | `public VehicleId Id { get; set; }` binds `/vehicles/42`, and `Routes.VehiclePage(id)` writes `42` back |

A member you write yourself — your own `ToString`, `Parse` or `[JsonConverter]` — is kept, and only the rest is
generated.

The JSON converter is a `[JsonConverter]` attribute, which `JsonSerializer` finds by reflection. A
`JsonSerializerContext` of your own (System.Text.Json's source generation) cannot see what another generator added, so
register it there: `[JsonSourceGenerationOptions(Converters = [typeof(VehicleId.__JsonConverter)])]` — or, simpler, keep
the reflection serializer for types that hold typed ids. Rask's own wire (commands, events, jobs) carries a typed id as
its bare value without either.

**In the model.** Use one as the aggregate's key and it is converted to its underlying value automatically. The
converter is registered once for the type, in `ConfigureConventions`, so **every** property of that type is
converted — the key, a foreign key on another entity, a nullable one — without any of them being named. An id the
generator cannot build a converter for is reported as [RASK073](diagnostics.md#rask073) rather than left to fail
at model build. Ids that need no converter — `Guid`, `int`, `long`, `string` — are left alone.

**On the read face** a column of a type some entity is keyed by keeps that type, nullable as declared: an order line's
`ProductId Product` reads back as a `ProductId`, and a `ProductId? ProductId` as a `ProductId?` beside its inferred
`Product` navigation ([what the face holds](data.md#what-the-read-face-is)). A one-value type no entity is keyed by is
kept as itself too, like every value object — only it is no reference, so it gets no navigation.

### Choosing the key: a typed id over a `Guid`

**The default key is a typed id over a `Guid`, given where the entity is constructed** — the one Rask generates when
nothing declares `OrderId`. Nothing writes `Id = …`: `new Order { Reference = r }` already holds its key, and EF Core sets
the stored one over it when it loads a row.

```csharp
public sealed class Order : Aggregate<OrderId>
{
    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public static Order Place(string reference)
    {
        var order = new Order { Reference = reference };
        order.Raise(new OrderPlaced(order.Id));          // the row's id, from the first line
        return order;
    }
}
```

The key is a version-7 `Guid` (`Uuid.Create()`, what `OrderId.Create()` returns too): time-ordered and strictly
increasing — the 12 bits after the millisecond count, where `Guid.CreateVersion7()` fills them at random, so two ids made
in one millisecond still sort in the order they were made. An `Id = …` written by hand — in an object initializer, a
constructor or a factory — is [RASK239](diagnostics.md#rask239), an error whose quick-fix deletes it. The
primary-key index stays append-only as an identity's does, and unique without asking the database. That is what makes the id real before the
save: an event raised in the factory, a child pointing at its parent, a log line, a redirect to `/orders/{id}` all name
the row that will be written. `rask new`'s first-entity example and a [generated `Create`](#create-and-update-from-a-draft) use it. `ORDER BY
Id` and paging by it (`Where(o => o.Id > last)`) follow that time on SQL Server, PostgreSQL and SQLite alike — see
[Guid keys sort by time on every database](data.md#guid-keys-sort-by-time-on-every-database).

An integer identity is for a table the database must number — one an existing schema owns, or one whose number is the
business's (an invoice's, which [`Numbered`](data-writes.md#a-running-number) keeps gap-free). Its `Id` is `0` until
the insert, and so is anything that read it first: an event raised in the factory with `Id` carries `0` for good, which
the build reports as [RASK145](diagnostics.md#rask145) (an error under `<RaskStrict>`).

Who produces the key follows the value it holds:

- **Over an `int` or a `long`** the key is the store's identity, exactly as the integer would be: `Vehicle.Create(…)`
  inserts it and reads the number back, and a generated `Create` takes no `id`. An application-numbered table says
  `b.Property(x => x.Id).ValueGeneratedNever()` in its `Configure`, as for an integer key, and its generated `Create`
  takes the `id` first.
- **Over a `Guid`** the key is Rask's, given where the entity is constructed; nothing writes it.
- **Over a `string`** the caller names it: a generated `Create(id, …)` takes it first.

**An outside system's id is never the row's `Id`.** A row loaded from another system keeps that system's id in a column
of its own — `Source` (which system) and `ExternalId` (its id there), unique together — and gets its own key like every
other row, so the import is idempotent by `(Source, ExternalId)` and the key stays Rask's:

```csharp
public sealed class Supply : Aggregate<SupplyId>
{
    public SupplySource Source { get; private set; }      // e.g. Ta, Eurowag
    public string ExternalId { get; private set; } = "";  // the id the source gave it

    public static Supply From(SupplySource source, string externalId) => new() { Source = source, ExternalId = externalId };

    public static void Configure(EntityTypeBuilder<Supply> b) =>
        b.HasIndex(s => new { s.Source, s.ExternalId }).IsUnique();   // two columns: no one property says it, so EF's own index
}
```

**A `Guid` id in a text column is written lower case.** Where the column holds text — every `Guid` on SQLite, or an
existing schema's text key — the id is written as `ToString()` prints it,
`3e18ad13-d95e-4808-97bd-918b457c006b`, rather than the provider's own spelling (SQLite's is upper case). A row an
older tool wrote in upper case still loads. Whether a `Where` by the id still finds it is the key column's comparison:
on SQL Server's usual `_CI_` collations it does; [a key is binary](sqlite.md#text-in-the-apps-language) on SQLite
(`BINARY`) and PostgreSQL (`"C"`), and there it does not, so lower-case such a column once. A column that
stores a `Guid` natively (`uniqueidentifier`, `uuid`) is untouched.

## Relationships: `HasMany`, `BelongsTo` and `HasOne`

A relationship says which side of the border the other row is on. Inside the boundary are the aggregate's own parts,
loaded and saved with it; across it is another aggregate, which this one only names. Rask has one word for each, and
they read as the Rails and Laravel ones do:

| Rails | Laravel | Rask | The other row |
|---|---|---|---|
| `has_many :lines` | `hasMany(Line::class)` | `public HasMany<OrderLine> Lines { get; } = [];` | a **child**, inside the boundary: loaded, saved and deleted with the root ([Children](#children)) |
| `has_many :transactions, dependent: :destroy` | `hasMany(Transaction::class)` + `cascadeOnDelete()` | each `Transaction` holding `BelongsTo<TransactionFile>?`, deleted first by `Transaction.DeleteOf(file)` | **another aggregate's rows that belong to this one**: read as a query, and deleted before the parent, each through its own delete — the parent's delete is refused while one names it ([below](#another-aggregates-rows-that-belong-to-this-one-deleted-first-through-their-own-type)) |
| `belongs_to :vehicle` | `belongsTo(Vehicle::class)` | `public BelongsTo<Vehicle>? Vehicle { get; private set; }` | **another aggregate**, across it: the row stores its id, and nothing loads, tracks or saves it from here ([below](#another-aggregate-belongsto)) |
| `belongs_to :gas_refund` (a row nested in another record) | `belongsTo(GasRefund::class)` | `public BelongsTo<GasRefund>? HeldBy { get; private set; }` | **a child of another aggregate**, across the border the same way: its id, its foreign key ([below](#a-child-of-another-aggregate)) |
| `fueling.vehicle = vehicle` / `vehicle_id = id` | `->associate($vehicle)` | `Vehicle = vehicle;` / `Vehicle = vehicleId;` | only the id is kept |
| `fueling.vehicle_id` | `$fueling->vehicle_id` | `fueling.Vehicle?.Id` | the id, typed, with no query |
| `Fueling.where(vehicle: v)` | `Fueling::whereBelongsTo($v)` | `Where(f => f.Vehicle == vehicleId)` | the column compared with the id |
| `fueling.vehicle.plate` | `$fueling->vehicle->plate` | `Fueling.Include(f => f.Vehicle)` on the read face | read, never loaded with the aggregate |
| `belongs_to :vehicle, optional: true` | `->nullable()` foreign key | `BelongsTo<Vehicle>?` — required without the `?` | — |
| `has_one :address` | `hasOne(Address::class)` | a [value object](#value-objects) (`Address Address`), its columns on the row | a part with no identity of its own |
| `has_one :content` | `hasOne(Content::class)` | `public HasOne<TransactionFileContent> Content { get; }` | **the one row of another entity that names this one**, its reference uniquely indexed: read on the read face, never written from here ([data.md](data.md#the-one-row-that-belongs-here-hasone-and-belongstothrough)) |
| `belongs_to_through :tank, through: :tank_pistol` (gem) | `belongsToThrough(Tank::class, TankPistol::class)` (staudenmeir/belongs-to-through) | `public BelongsToThrough<Tank, TankPistol> Tank { get; }` | **another aggregate's row, reached through a link entity**: across the boundary, read-only, read the same way |
| `has_many :through`, `has_and_belongs_to_many` | `belongsToMany(...)` | a link child — `HasMany<DriverVehicle>` on ONE side, the generated `Update`'s `vehicleIds` ([Children](#children)) | the other side reads it on its read face |

The difference from Rails and Laravel is the border. There, `fueling.vehicle` hands back a live `Vehicle` you can change
and save along with the fueling; here an aggregate is a consistency boundary, so the other one is **read** — from its read
face, explicitly — and changed only by its own write. There is no lazy loading behind a property and no graph save across
aggregates. A one-to-one part is a value object; the one row of another entity that names this one — a file's
content — is a [`HasOne<X>`](data.md#the-one-row-that-belongs-here-hasone-and-belongstothrough), and the tank a pistol
draws from through a link a `BelongsToThrough<Tank, TankPistol>`: read, never written from here.

### Aggregate boundaries

The border is guarded by the compiler and the tests, not by discipline. The words say which side a row is on:
**inside** an aggregate are its parts, `HasMany<X>` — owned, loaded, saved and deleted with the root;
**across** aggregates one holds the other's key, `BelongsTo<X>` (many of them: a part of this aggregate that is a link row holding the other's
key, or a list of ids), or reads it back without writing it (`HasOne<X>`, `BelongsToThrough`).

| What crosses the border | What says no |
|---|---|
| A `HasMany<X>` whose `X` is an `Aggregate<TId>` | [RASK319](diagnostics.md#rask319), an error: reference it with `BelongsTo` |
| One entity listed by two parents' `HasMany` | [RASK320](diagnostics.md#rask320), an error: one parent per entity |
| `OnDelete(DeleteBehavior.Cascade)` / `ClientCascade` on a key from one aggregate (or its part) to another | [RASK321](diagnostics.md#rask321), an error; inside one aggregate the cascade stays |
| A static method of aggregate `A` that writes aggregate `B` (its entries, its operations, a `ForEach` over them) | [RASK322](diagnostics.md#rask322), an error: bulk work lives on the aggregate it changes |
| One save — a `SaveChanges`, or every save of one `Db.Transaction` — that writes rows of two aggregate roots | a `ManyAggregatesException` naming both — a save alone refused before it writes, a transaction rolled back ([below](#one-aggregate-per-transaction-manyaggregates)) |

**Deleting across the border.** A delete never reaches into another aggregate behind its back. Every reference to the
deleted one refuses the delete while it names it — a **non-null** one and a **nullable** one alike (`NoAction`, the
default of every reference that is no part) — and the refusal is an `InUse` in Rask's own sentence naming who uses it:
*The vehicle cannot be deleted: a fueling refers to it. Delete or change that fueling first.* (*A jármű nem törölhető,
mert tankolás hivatkozik rá. …*). A **nullable** reference may say that it lets go instead, in its aggregate's
`Configure`: `b.Reference(f => f.Vehicle).ClearsOnDelete()`. Deleting the vehicle then sets `Vehicle` to null on every
fueling that names it, in the same save: each fueling is loaded whole, its rules asked (`Updating(changed)` is told
`Vehicle` changed), its `Version` moved, and it raises its `FuelingUpdated` — as an update of its own would. The
delete's permission covers the cleared references: clearing does not ask the fueling's own `[Authorize]`, as Rails'
`dependent: :nullify` does not. The
key stays `NoAction` in the database (no migration), so a row the save did not clear — another tenant's, or one written
meanwhile — still refuses the delete. `DeleteWhere` of a type a clearing reference names is refused (one statement
raises no event per row); archiving keeps the row and clears nothing. A reference to a **part** the
delete takes along — a fueling naming one of the deleted pump's pistols — refuses the same way, with the same sentence,
whether the context tracks the fueling or not. `ClearsOnDelete()` on a
non-null reference is [RASK363](diagnostics.md#rask363).

**One save, one aggregate.** The save check counts a child as its aggregate — a part deleted with its root, by the
cascade inside the aggregate, is that aggregate — and Rask's own tables not at all. It is on in tests (`TestDatabase`)
and on a Development host, off on a Production host, and off for a migration's data steps and a test's setup through
`TestDatabase.Context`; `RaskDataOptions.OneAggregatePerTransaction` sets it either way. Where two aggregates really are
only valid together, the reason is written where the decision is made: `Db.Transaction(async () => …, manyAggregates:
"why")`. **That escape hatch is going:** one save is one aggregate, always — move each use to a domain event, a data step
or a child, and a later release removes `Db.Transaction` and `manyAggregates:`.

**Rails and Laravel enforce none of this.** `has_many`, `dependent: :destroy`, `cascadeOnDelete()` and a save that walks
the whole graph all cross the border freely; keeping one aggregate per transaction is a DDD rule (Evans, Vernon's
"Effective Aggregate Design") that those frameworks leave to discipline. Rask makes the build and the tests say it.

### Another aggregate: `BelongsTo`

Declare the reference as a plain property with a private setter, on an entity — an aggregate or one of its children:

```csharp
public sealed class Fueling : Aggregate<FuelingId>
{
    public BelongsTo<Vehicle>? Vehicle { get; private set; }   // optional: the fueling may name no vehicle
    public BelongsTo<Driver> FilledBy { get; private set; }    // required

    public void Assign(VehicleId vehicle) => Vehicle = vehicle;   // from its typed id
    public void Assign(Vehicle vehicle) => Vehicle = vehicle;     // from the aggregate: only its id is kept
    public void Unassign() => Vehicle = null;
}
```

**It holds the id and nothing else.** Set it from the other aggregate's typed id (`Vehicle = vehicleId`, a `VehicleId?`
too) or from the aggregate itself (`Vehicle = vehicle` — its id only; a new one has its id from its factory already), clear
it with `null`, and read the id back typed, with no query: `fueling.Vehicle?.Id` is a `VehicleId?`, a required one's
`fueling.FilledBy.Id` a `DriverId`, and an optional one known to be set — `fueling.Vehicle!.Id`, or inside an
`is not null` branch — a plain `VehicleId` too (an unset one throws there; `?.Id` is the null-safe read, and a bare `.Id` on an optional reference nothing proves set is the [RASK326](diagnostics.md#rask326) warning, quick-fix `?.Id`). Another aggregate's id does not convert (CS0029). An aggregate keyed by a plain
`Guid`, `int` or `string` has no type to carry the conversion, so its reference is made with
`BelongsTo.Of<Quarry, Guid>(id)` — or from the aggregate. Nothing is added to the entity: Rask registers each reference as
the assembly loads, and generates the typed `Id` and the typed id's conversion for every aggregate a reference in the same
project names. The typed `Id` lives in `Rask.Data`, beside `BelongsTo` itself, so no `using` of the target's namespace is
needed to read it.

**It is one column**, the reference's name plus `Id` — `VehicleId`, of the other aggregate's key type, nullable exactly
when the reference is — the column a hand-written `VehicleId` had. EF Core reads and writes it through the entity's own
indexer, so the reference is the one place the id is held: a load fills it, a save writes it, and a `Reload()` or a
`CurrentValues.SetValues(…)` puts the row's id back into it. Configure the column through the reference, never by a
string: `b.Property(f => f.Vehicle).HasColumnName("vehicleId")`, `b.HasIndex(f => new { f.Pump, f.Vehicle })` — Rask moves
both onto the column. `ApplyRaskConventions()` (which `RaskDbContext` calls) maps it; a context that never calls it is
refused with that line rather than EF Core's "could not be mapped".

**A query of the aggregate compares it with an id**, and the database compares the column:

```csharp
var fuelings = await db.Set<Fueling>().Where(f => f.Vehicle == vehicleId).ToListAsync();   // WHERE vehicle_id = @vehicleId
var loose = await db.Set<Fueling>().Where(f => f.Vehicle == null).ToListAsync();           // WHERE vehicle_id IS NULL
```

Everywhere else a query names it, it is that column too — no `EF.Property` in the app. Its id is read with the typed
id's generated conversion, `(VehicleId?)t.Vehicle`: C# keeps the `Id` extension property out of an expression tree (CS9296).


```csharp
db.Set<Trip>().Select(t => (VehicleId?)t.Vehicle);                        // SELECT vehicle_id
db.Set<Trip>().Where(t => ids.Contains(t.Vehicle));                      // WHERE vehicle_id IN (…) — a list or a query of ids
from t in db.Set<Trip>() join v in db.Set<Vehicle>() on (VehicleId?)t.Vehicle equals (VehicleId?)v.Id …
db.Set<Trip>().Where(t => t.Vehicle == t.PlannedVehicle);                 // two columns of the row
db.Set<Trip>().Where(t => db.Set<Trip>().Any(o => o.Vehicle == t.Vehicle)); // two rows' columns
await Trip.UpdateWhere(t => t.Vehicle == null, s => s.SetProperty(t => t.Vehicle, vehicleId)); // SET vehicle_id = @id
await Trip.UpdateWhere(t => t.Planned, s => s.SetProperty(t => t.Vehicle, t => t.PlannedVehicle));
b.Property(c => c.AccountCurrency).HasDefaultValue(CurrencyIds.Huf);      // DEFAULT on account_currency_id
b.Projects(t => new { t.Vehicle, t.Date }, changed => …);                 // a moved reference is a change
b.HasIndex(t => t.Station).Covering(t => t.Vehicle);                      // INCLUDE (vehicle_id)
```

Compared with a reference held outside the query instead (`f.Vehicle == other.Vehicle`), the other side reaches the
query as an object no database holds: [RASK135](diagnostics.md#rask135) says so — compare with `other.Vehicle?.Id`,
read before the query.

**One-to-one.** A hand-written `HasOne<Vehicle>().WithOne()` was one-to-one through its unique index alone; the
`BelongsTo` says the same with `b.HasIndex(t => t.Vehicle).IsUnique()` — the same schema, no migration.

**Reading the other aggregate is the read face's**, on purpose and out loud — the reference itself never queries:

```csharp
// on a query, the read face's navigation of the same name
var rows = await Fueling.Include(f => f.Vehicle).ThenInclude(v => v.Owner);
var plates = await Fueling.Where(f => f.Vehicle!.Plate.StartsWith("AB")).Select(f => f.Vehicle!.Plate);
var id = fueling.Vehicle?.Id;                                    // one row, by the id it holds
VehicleRead? vehicle = await Vehicle.SingleOrDefault(id);
```

`ThenInclude` continues an `Include` on any read face — a reference, a child list
(`Order.Include(o => o.Lines).ThenInclude(l => l.Product)`) or the rows that point here — and, as in EF Core, only right
after the `Include` it continues. On the target the reference works backwards like any inferred one:
`VehicleRead.Fuelings`, the fuelings whose `VehicleId` is the vehicle's ([the rows that point
here](data.md#the-rows-that-point-here)).

**Nothing about it is part of this aggregate's load or save.** `Fueling.Find(id)` loads the fueling and its children, not
the vehicle; a save writes the `VehicleId` column and nothing of the vehicle's. Asking EF Core to load one anyway —
`db.Fuelings.Include(f => f.Vehicle)` on the write context, or a `ThenInclude` onto one — is
[RASK195](diagnostics.md#rask195), an error: EF Core maps the id and no navigation, which is the border.

**It is a foreign key that never cascades.** The relationship is mapped as `HasOne<Vehicle>().WithMany()` over the
column, with `OnDelete(DeleteBehavior.NoAction)` — a vehicle a fueling still names cannot be deleted, the database says
so, and a context holding both never nulls the fueling's id — a nullable `BelongsTo<Vehicle>?` as much as a required
one ([what deleting a referenced row says](data.md#what-deleting-a-referenced-row-says)). There is nothing to write for
that; to let a nullable reference go when its vehicle is deleted, or to say the sentence a refused delete fails with,
name the relationship through the reference:

```csharp
public static void Configure(EntityTypeBuilder<Fueling> b)
{
    b.Reference(f => f.Vehicle).ClearsOnDelete();   // the vehicle's delete clears it; each fueling raises FuelingUpdated
    b.Reference(f => f.FilledBy).OnDelete(DeleteBehavior.NoAction, "The driver has fuelings and cannot be deleted.");
}
```

**Moving to it is no migration.** A hand-written id — `public VehicleId? VehicleId { get; private set; }`, with or without
a `Vehicle` navigation beside it, with or without the `HasOne<Vehicle>().WithMany().HasForeignKey(…)` that configured it —
is the same column, the same index and the same constraint, so EF Core's migration differ finds nothing between them on
SQLite, SQL Server and PostgreSQL. Two things do move, and say so: a **required** reference whose relationship was left to
EF Core's default deletes in cascade, and becomes `NoAction` (say `Reference(…).OnDelete(DeleteBehavior.Cascade)` to keep
it); an id that had no relationship at all gains its foreign key and index. **The column is always indexed:** EF Core's
foreign-key index convention makes the index, and an app that removed that convention for its hand-written keys
(`c.Conventions.Remove<ForeignKeyIndexConvention>()`, as TA does) gets it from Rask all the same — so the lone
`HasIndex(x => x.VehicleId)` the RASK269 quick-fix deletes takes nothing with it. An index or key that already leads with
the column (`HasIndex(x => new { x.Vehicle, x.Moment })`, a unique one) is the column's index, and nothing is added
beside it; a lone `HasIndex(x => x.Vehicle)` says what Rask does anyway ([RASK192](diagnostics.md#rask192)). The read face keeps its `Vehicle` navigation
and its `VehicleId` column as they were. **Every reference to another aggregate is a `BelongsTo`, and the build says so:**
the typed id of another aggregate, or of [a child of another aggregate](#a-child-of-another-aggregate), stored on an
aggregate or a child — `VehicleId? VehicleId`, `DriverId FilledBy`, `PistolId PistolId` (a `Pistol` held by a `Pump`),
whatever it is called — is the error [RASK269](diagnostics.md#rask269); a plain key that names another aggregate by a
configured `HasOne<T>()` or by its name is the suggestion [RASK196](diagnostics.md#rask196). One quick-fix makes the move for both — for
an id named `{X}Id`, whose reference `X` keeps the column; another name keeps it by
`b.Property(x => x.FilledBy).HasColumnName("FilledBy")` — **Fix all for a whole app in one pass**: the property becomes the reference,
`VehicleId = id` becomes `Vehicle = id`, a read `x.Vehicle?.Id`, a comparison `x.Vehicle == id` (in a query too), an index
or a column name the reference's, and the `HasOne…HasForeignKey` line goes —
or becomes `Reference(x => x.Vehicle)` where it said more than Rask does by itself (an `OnDelete` other than `NoAction`).

**What it cannot be**, each [RASK194](diagnostics.md#rask194), an error: a reference that is `partial` (the retired
form, with a quick-fix to `{ get; private set; }`) or has neither a setter nor a backing field (`{ get; }` set by a constructor is fine), on a type that is no entity, is generic or is
nested where generated code cannot see it; to something that is no entity, to the tenant (that is
[`IBelongsTo<Tenant>`](#choosing-what-a-table-carries)), from a child to the root that holds it, or from an aggregate to a
child it holds itself — each reaches the other already; and a column name the entity already uses for a member of its own.

#### A child of another aggregate

The row a reference names may be a **child** of another aggregate — a transaction held by one gas refund of a refund
case, where the refund is an `Entity<GasRefundId>` the case holds, never an aggregate of its own:

```csharp
public sealed class GasRefundCase : Aggregate<GasRefundCaseId>
{
    public HasMany<GasRefund> Refunds { get; } = [];
}

public sealed class GasRefund : Entity<GasRefundId> { … }

public sealed class Transaction : Aggregate<TransactionId>
{
    public BelongsTo<GasRefund>? HeldBy { get; private set; }

    public void HoldFor(GasRefundId refund) => HeldBy = refund;
}
```

It is the same reference: the column `HeldById` of the refund's key type, a foreign key to the refunds' table that is
indexed and never cascades — withdrawing a refund a transaction still names is refused by the database, in the
refund's `ValidationInUseBy` sentence ("A refund cannot be deleted: a transaction refers to it. Delete or change that transaction first.") — `transaction.HeldBy?.Id` with no query, `Where(t => t.HeldBy == refundId)`,
the typed id's conversion, and a tenant's save refusing another tenant's refund under `HeldBy` like any reference it
sets. `changed.AnyExcept(() => HeldBy)` in `Updating(changed)` and `e.Changed.Has(t => t.HeldBy)` on the event name it as they
name any reference.

**Reading the refund is its read face's**, as for an aggregate: `Transaction.Include(t => t.HeldBy)` loads the
`GasRefundRead` the id names (and `ThenInclude` goes on from it). Nothing loads it on the write side — a child is
loaded, changed and saved only through its own aggregate, so changing the refund stays a step of `GasRefundCase`.

**The store's declarations name it by the reference**, as they name one to an aggregate — TA's fueling, counted at a
pistol its pump holds:

```csharp
public BelongsTo<Pistol>? CountedAt { get; private set; }

static void Configure(EntityTypeBuilder<Fueling> b)
{
    b.Numbered(f => f.Sequence, within: f => f.CountedAt, by: f => new { f.Moment, f.Id });  // numbered per pistol
    b.LockedBy(f => f.CountedAt, (Pistol p) => p.Sealed, "The pistol is sealed.");          // the pistol locks its fuelings
    b.Gated(f => f.CountedAt, Module.Stock);                                                 // written while the gate is open
    b.HasIndex(f => new { f.CountedAt, f.Moment });                                          // CountedAtId, Moment
}
```

Each reads the column, `CountedAtId`: a numbering groups the rows by the id (`Renumber(pistolId)` names a group by it),
moving a fueling to another pistol numbers both anew, a lock's refusal is told under `CountedAt`, a shut gate keeps the
id the row was loaded with — and a read face hands back neither the id (`CountedAtId`) nor the pistol it joins while
the gate is shut.

**A child its aggregate lets go of while a row names it is refused, as a deleted aggregate is.** The key never
cascades (`NoAction`), so `pump.Pistols.Remove(p)` — or deleting the pump, which deletes its pistols — while a fueling
is counted at one is refused by the database, nothing of the save is written, and the refusal is an `InUse` in the
child's `ValidationInUseBy` sentence. Release the rows first (`CountedAt = null`, or move them), or say otherwise on
the reference: `b.Reference(f => f.CountedAt).OnDelete(DeleteBehavior.SetNull)`. A child the aggregate keeps — reordered
by `InOrder`, changed — is the same row, and every reference to it stays.

**From a hand-held id it is no migration.** `public PistolId PistolId` with
`b.HasOne<Pistol>().WithMany().HasForeignKey(f => f.PistolId).OnDelete(DeleteBehavior.NoAction)` and
`public BelongsTo<Pistol> Pistol` map the same column, foreign key and index: the `HasOne` line goes. The hand-held
id is the error [RASK269](diagnostics.md#rask269), as another aggregate's is, and its quick-fix (Fix all too) makes
the move.

**On a form it is the id it holds.** An entry takes a `BelongsTo<Vehicle>? Vehicle` as the id —
`VehicleId? vehicle` in a written `Create` or step, and in a [generated one](#create-and-update-from-a-draft) — so its
field is the vehicle's key type, under the reference's name, and a picker binds it with nothing in between:

```csharp
Ui.Form.Model(Model).OnSubmit(r => Fueling.Update(Id, r))[r => [
    Ui.Select.Bind(() => r.Vehicle).Choices(Vehicle.Choices(v => v.Plate)),
    Ui.Button.Submit["Save"],
]]
```

An edit form reads the id off the stored reference, and the save writes back the reference that id makes — never an
object. A required reference (`BelongsTo<Driver> FilledBy`) is a required field with the same message as any other, and a
create form starts with nothing picked; an optional one left empty clears the reference. A query string parses it
through the key's own `IParsable`, and a check the store asks as the field is left — a unique rule over the column, or a
tenant's reference — is told under `Vehicle`, not `VehicleId`.

### Another aggregate's rows that belong to this one: deleted first, through their own type

A transaction file and the transactions read from it: each transaction is an aggregate of its own — its own version, its
own rules, written on its own — and yet it belongs to the file and goes when the file goes. The transaction says which
file it belongs to, as any reference does; the file holds nothing of them (a `HasMany<Transaction>` is
[RASK319](diagnostics.md#rask319)) and reads them as a query. While a transaction names the file, the file's delete is
refused, naming who uses it (*The transaction file cannot be deleted: a transaction refers to it. …*) — so the
transactions go **first**, each through its own delete, by a static method of their own type (its rules asked, its
`TransactionDeleted` raised), and the file after them:

```csharp
public sealed partial class TransactionFile : Aggregate<TransactionFileId>
{
    public static Task<TransactionFile> Create(CreateRequest r) => Create<TransactionFile>(r);
    public new void Delete() => base.Delete();
}

public sealed partial class Transaction : Aggregate<TransactionId>
{
    public static Task<Transaction> Create(CreateRequest r) => Create<Transaction>(r);
    public new void Delete() => base.Delete();

    public BelongsTo<TransactionFile>? File { get; private set; }
    public BelongsTo<GasReturn>? HeldBy { get; private set; }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        yield return Problem.When(() => HeldBy != null, "A filed return holds the transaction: it stays.");
    }

    // The file's transactions, each through its own delete: a held one refuses, and the file then stays too.
    public static async Task DeleteOf(TransactionFileId file)
    {
        foreach (var id in await Transaction.Where(t => t.File == file).Select(t => t.Id)) await Transaction.Delete(id);
    }
}

// The step that deletes a file with its transactions:
await Transaction.DeleteOf(file);
await TransactionFile.Delete(file);
```

The bulk work lives on the type it deletes ([RASK322](diagnostics.md#rask322)), and the file's delete needs no rule of
its own: a transaction that is still there — one a filed return holds — refuses it. Rows that should outlive the file
instead say `b.Reference(t => t.File).ClearsOnDelete()`: the file's delete clears their `File`, each raising its
`TransactionUpdated`. A delete never cascades from one aggregate into another — an `OnDelete(DeleteBehavior.Cascade)`
across the border is [RASK321](diagnostics.md#rask321).

`Problem.When(() => condition, "…")` is a problem only while its condition holds: it works in `Deleting()`,
`Saving()` and a value object's `Rules()` the same way.

## Children

An aggregate holds its parts. Declare them as `Entity<TId>` and hold them in one `HasMany<TChild>`, started with the
empty collection expression `= []` — nothing else is configured, and no EF `HasMany(…)` call, no foreign key and no key
generation is written anywhere:

```csharp
public sealed partial class Order : Aggregate<Guid>
{
    public void Update(UpdateRequest r) => base.Update(r);
    public new void Delete() => base.Delete();

    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public string Reference { get; private set; } = "";

    public HasMany<OrderLine> Lines { get; } = [];

    public static Order Place(string reference) =>
        new() { Reference = reference };

    public OrderLine Add(string product, int quantity)   // the aggregate guards its own invariants
    {
        var line = OrderLine.For(product, quantity);
        Lines.Add(line);
        return line;
    }
}

public sealed class OrderLine : Entity<Guid>
{
    public string Product { get; private set; } = "";

    public int Quantity { get; private set; }

    public void SetQuantity(int quantity) => Quantity = quantity;

    internal static OrderLine For(string product, int quantity) =>
        new() { Product = product, Quantity = quantity };
}
```

`{ get; } = [];` is the one way to write it: plain C#, no generator and no `partial`. `= new()` and
`= new HasMany<OrderLine>()` say the same another way — the same property over the same backing field, so EF Core maps
them alike and the move is **no migration** — and are [RASK201](diagnostics.md#rask201)'s (a suggestion, an error under
`<RaskStrict>`), whose quick-fix — Fix all does a document, a project or the solution — writes `= []`. Children the
aggregate always starts with go in the same place: `{ get; } = [Part.Spare()]` is the aggregate's own, while one
that starts the property from another type (`new Order { Lines = [line] }` through an `init`) is
[RASK180](diagnostics.md#rask180)'s.

**Only the aggregate changes them.** Everyone reads `Lines` — it is an `IReadOnlyList<OrderLine>` — and only `Order`
changes it: `Add` (one child, or several),
`Remove`, `RemoveAll(match)`, `Clear()` and `Set` called from any other type, or on the children held in a local, or
the collection cast to `ICollection<OrderLine>` there, or the property started from `[line, …]` there, are
[RASK180](diagnostics.md#rask180), an error. It is also the
collection EF Core maps, through the property's own backing field: a child added is inserted, one changed is updated,
one let go is deleted, all in the aggregate's save, and `Find` loads them with the root.

Moving from the hand-written pair — `private readonly List<OrderLine> _lines = [];` and
`public IReadOnlyList<OrderLine> Lines => _lines;` — is **no migration**: the navigation keeps its name and the child
its foreign key (`OrderId`), and the schema EF Core creates is the same to the byte. [RASK193](diagnostics.md#rask193)
suggests the move (an error under `<RaskStrict>`) and its quick-fix makes it — `HasMany<OrderLine> Lines { get; } = [];`,
`_lines.Add(line)` becoming
`Lines.Add(line)`. A read-only auto-property refilled whole — `IReadOnlyList<OrderLine> Lines { get; private set; } = [];`
with `Lines = [.. Lines, line]` — still works too: Rask hands EF Core a collection it can add to as it loads or saves.

**The order is kept only when it is asked for.** A store returns rows in no order of its own, so the children load in
whatever order it reads them. Where the order is the data — the lines of a document, the items of a checklist — say so
in the aggregate's `Configure`:

```csharp
public static void Configure(EntityTypeBuilder<Supply> b) => b.InOrder(s => s.Parts);
```

Each part's place is then stored in a `Position` column Rask adds to the child's table (`Columns.Position`, a shadow
property written on every save — so declaring it on children already stored is a migration), and the parts load back in
the order the aggregate last gave them. A child that declares a `Position` of its own keeps it. Nor is the key an order: a
version-7 id is time-ordered only to the millisecond and random below it, so two children made in one save sort either
way by it. A form's row list (`Supply.UpdateRequest.Of(id)`) reads the children in the order they loaded, so a list
people edit by place — and expect back as they left it — is one to declare `InOrder`.

**Children made from a form's rows: `base.Update(draft)`, and only it.** When the children are whatever a list of
rows says — a delivery's parts, a driver's chips — the aggregate opens `public void Update(UpdateRequest r) => base.Update(r);`
and writes no `Update` body of its own: the mapping takes the children as rows of a generated `{Child}Row` and does the add/change/remove loop, as Rails'
`accepts_nested_attributes_for` does ([Create and Update from a draft](#create-and-update-from-a-draft)):

```csharp
public sealed partial class Supply : Aggregate<SupplyId>
{
    public static Task<Supply> Create(CreateRequest r) => Create<Supply>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    public HasMany<SupplyPart> Parts { get; } = [];
}

await Supply.Update(id, version, new() { …, Parts = [
    new() { Tank = tank, Quantity = quantity, Id = kept },   // writes that part
    new() { Tank = tank, Quantity = quantity },              // no Id: a new part
] });                                                        // a part in no row: let go
```

- **A row whose `Id` is a part's writes that part's members** on the tracked part, so the save writes only what changed
  and the part's `Updating(changed)` sees it.
- **A row with no `Id`** (or one that names no part of this supply) **adds a part**, made from the row alone — the parent
  is set by the collection, so a child needs nothing of it.
- **A part no row names is let go** — deleted in the save, its `Deleting()` asked first.
- **Two rows naming one part** throw an `ArgumentException` before any part is touched.

After it, `Parts` is in the rows' order — the order a form posted them, so a part's rule fails under
`Parts[1].Quantity` as for any child. **Nothing else writes a whole list**: a member holding children assigned in a
method, or a child list written by hand around `base.Update(draft)`, is [RASK309](diagnostics.md#rask309). The
aggregate's own verbs — `Parts.Add(part)`, `Parts.Remove(part)` — change one child at a time and stay.

**A child's own rules.** A child has the hooks an aggregate has ([the four hooks](#what-every-save-asks)): `Saving()`
whenever a save adds or changes it, `Creating()` only when the save adds it, `Updating(changed)` only when it changes a
stored part, `Deleting()` when the save lets go of it. Every problem is told under its row:

```csharp
public sealed class SupplyPart : Entity<SupplyPartId>
{
    protected override async IAsyncEnumerable<Problem> Creating()           // a part the save adds
    {
        if (Quantity.Value > 20_000)
            yield return Problem.At(Quantity, "A tank holds at most 20 000 litres.");   // under Parts[1].Quantity
    }

    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)   // a stored part the save changes
    {
        if (Distributed && changed.AnyExcept(() => Start))
            yield return Problem.Whole("Szétosztott tétel nem módosítható.");   // under Parts[1]
    }

    protected override async IAsyncEnumerable<Problem> Deleting()           // a part the save lets go of
    {
        if (await Distribution.Any(d => d.SupplyPartId == Id))
            yield return Problem.Whole("Szétosztott tétel nem törölhető.");     // under Parts
    }
}
```

`changed` tells what the save writes of the child, as it does of an aggregate. A part let go of has no row left on the
form, so what its `Deleting()` says is told under the collection (`Parts`); a part deleted with its aggregate refuses
that delete as the aggregate's own `Deleting()` would. An aggregate has `Updating(changed)` too, asked when a save
changes anything in a stored one; no rule asks which path it is on.

**A unique value on a child holds among the rows of one save too.** `public PartName Name` (`PartName` says `Unique<Supply>`: the aggregate
it sits under names the scope)
refuses two rows of the form with one name before either is stored — a dry run as the field is left, and the save —
compared as the database compares them (the app's collation, case aside), and **always under the later row**, the one
entered second (`Parts[3].Name`), never the one already there. No hand check of the rows is needed.

A **link** — children that each name one row of another aggregate and hold nothing else, a driver's vehicles, keyed
by the two ids — is taken by the generated `Update` as the other side's ids alone (`vehicleIds`): a child whose id is
among them stays, an id no child holds adds one, the rest are let go ([link tables](#link-tables-and-child-rows-on-the-form)).

**Loading one root loads it whole.** Every write that starts from an id brings the children with it, and so
does `db.Orders.FindAsync(id)`. On the read face the children are an ordinary navigation, so you ask for them
when you want them — listing a thousand orders should not drag in every line each of them holds:

```csharp
await Order.Update(id, o => o.Add("anvil", 1));                      // loaded whole, changed, saved

var open = await Order.Where(o => o.Reference.StartsWith("2026"));   // Lines EMPTY
var withLines = await Order.Query((q, ct) => q.Include(o => o.Lines).ToListAsync(ct));

// …and a child is queryable on its own, because the read side has no borders:
var heavy = await OrderLine.Where(l => l.Quantity > 10 && l.Order.Reference.StartsWith("2026"));
```

**A change to any part is a change to the whole.** A line's quantity moving stamps the order's `UpdatedAt` and
bumps its `Version` (it declares `UpdatedAt`; `Version` is on every aggregate), so the version a caller read stops being current — which is what makes the aggregate, and
not the row, the unit of concurrency:

```csharp
await Order.Update(id, o => o.Lines.First().SetQuantity(5));
// UPDATE OrderLine SET Quantity = 5 …
// UPDATE Order     SET Version = Version + 1, UpdatedAt = @now WHERE Id = @id AND Version = @read
```

**`base.Update(draft)` takes them as rows, and writes them by `Id`.** An `Order` that opens `Update` with the one-liner
gets an `Update` ([Create and Update from a draft](#create-and-update-from-a-draft)) taking `IEnumerable<OrderLineRow>? lines`,
each row carrying the child's `Id` so the save knows which stored line it is; a form over `Order.UpdateRequest`
has a row per line (`r.Lines[i].Quantity`):

```csharp
await Order.Update(order.Id, order.Version, "2026-001", lines: [
    new OrderLineRow("anvil", 9, Id: anvilId),    // edits that line
    new OrderLineRow("rope", 2),                  // no Id: a new line
]);                                               // the "spring" line is in no row: DELETED
```

> **What the posted list holds is what the aggregate holds afterwards.** A row with no `Id` is added, a row
> whose `Id` matches a stored child updates it, and **a stored child whose id is in none of the posted rows is
> removed** — so a form that renders only some of the lines deletes the rest, and an empty list deletes them
> all. Bind the whole collection, or apply the change through a domain method (`Order.Update(id, o =>
> o.Add(…))`) instead of a partial list.

An `Id` that matches nothing in *this* aggregate is never followed: it lands as a new child with an id of its
own. A posted id therefore cannot reach — or delete — another aggregate's line.

**A child cannot outlive its parent.** Rask makes the relationship required and its delete a cascade, so taking a
line out of the collection deletes the row. Left to EF Core's own convention the foreign key would be nullable,
and severing a child would set that key to `NULL` and leave the row in the table — invisible through the
navigation, unreachable through the aggregate, and impossible to delete through it either.

Deleting the aggregate follows the same rule: `Order.Delete(id)` removes the order and its lines with it.
An order that declares an [`ArchivedAt`](#archiving-archivedat) instead of opening `Delete` is archived, not deleted: nothing
cascades and the lines are still there when the order is restored.

The child gets a table, a row on its parent's generated writes, and a read face of its own —
`OrderLine.Where(…)` — because the read side has no borders. It gets no **writes** of its own: there is no
`OrderLine.Create`, no version and no delete, because it is not a thing you save on its own. A collection of
another **aggregate** is not a child at all ([RASK087](diagnostics.md#rask087)); a collection that is no `HasMany` leaves the aggregate with no generated `Create` or
`Update`.

The field behind a read-only view can be named anything — `Notes => _items.AsReadOnly()` — and can live on an
abstract base, generic or not: the collection is loaded into and saved from that field, not the view.

**A child is written only through its aggregate.** A save that adds, changes or removes a child whose root the
same context does not hold — a line found through `db.OrderLines` and edited, a `new OrderLine` attached on its
own, a `BulkInsert` of lines — is refused with an `InvalidOperationException` naming the child and its root.
`Tenant.Across()` does not lift it: it is about the aggregate's shape, not whose rows are visible. Load the
order, change it, save the order:

```csharp
await Order.Update(id, o => o.Lines.First().SetQuantity(5));   // ✓ through the aggregate

var line = await db.OrderLines.FirstAsync(ct);
line.SetQuantity(5);
await db.SaveChangesAsync(ct);   // ✗ 'OrderLine' was changed on its own … load its 'Order'
```

**Timestamps are the aggregate's**, like its tenant. A child has no `CreatedAt` or `UpdatedAt` — not in its
table, not on `OrderLineRead`, never stamped — and the root's `UpdatedAt` moves whenever any of its children is
added, changed or removed, so it means "anything in this order changed". A child whose table does carry them
declares them, and keeps them — the stamps are the only things an `Entity` declares of the framework's (and it may declare an `ArchivedAt`):

```csharp
public sealed class OrderLine : Entity<Guid>   // this child table has CreatedAt and UpdatedAt
{
    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }
}
```

### A key of several columns

A child that is the meeting of two aggregates (which transactions fuelled which delivery note) is keyed by the pair,
not by an `Id` of its own. Declare the key as a tuple of the **types** it joins, and make the class `partial`:

```csharp
public sealed class DeliveryNote : Aggregate<int>, IBelongsTo<Tenant>
{
    private readonly List<DeliveryNoteTransaction> _fuellings = [];

    public IReadOnlyList<DeliveryNoteTransaction> Fuellings => _fuellings;

    public void Fill(IEnumerable<(int TransactionId, decimal Quantity)> rows)
    {
        _fuellings.Clear();
        _fuellings.AddRange(rows.Select(r => DeliveryNoteTransaction.For(r.TransactionId, r.Quantity)));
    }
}

public sealed partial class DeliveryNoteTransaction : Entity<(DeliveryNote, Transaction)>
{
    public decimal Quantity { get; private set; }

    internal static DeliveryNoteTransaction For(int transactionId, decimal quantity) =>
        new() { TransactionId = transactionId, Quantity = quantity };
}
```

Rask generates the rest. Each aggregate in the tuple becomes a `{Aggregate}Id` of **that aggregate's own key
type**, so it is never written twice. `Id` becomes the key's values together:

```csharp
// generated
public int DeliveryNoteId { get; private set; }
public int TransactionId { get; private set; }
public new (int DeliveryNoteId, int TransactionId) Id => (DeliveryNoteId, TransactionId);
```

The table's primary key is `(DeliveryNoteId, TransactionId)`, in the order the tuple names them, and nothing
generates either value. A part that is a plain value is named, and the entity declares it:
`Entity<(Order, int LineNo)>` with `public int LineNo { get; private set; }`. The same key reaches a context you
wired yourself, through `ApplyRaskConventions`.

It reads like any child. The read face lists the key's parts where `Id` would be. Each part infers its navigation
by the usual `{X}Id` rule. The tenant comes through the aggregate that holds it, so the row needs no `TenantId`
of its own:

```csharp
var fuellings = await DeliveryNoteTransaction.Where(t => noteIds.Contains(t.DeliveryNoteId))
    .Select(t => new { t.DeliveryNoteId, t.TransactionId, t.Quantity, t.Transaction.ProductId });

var note = await DeliveryNote.Include(n => n.Fuellings).First(n => n.Id == id);
```

**It is written through its aggregate**, like any child. The entity makes itself in a factory of its own, setting
the parts it knows — the generated ones have private setters, so its own type can set them — and Rask fills the
part that names the holding aggregate when the save attaches it. Replacing the whole collection, as `Fill` does,
is the usual shape, and the save matches the new rows to the stored ones **by key**:

```csharp
await DeliveryNote.Update(id, n => n.Fill(rows));
// stored (10, 12.5) (11, 3.25) (13, 2) ← rows (10, 12.5) (11, 4) (12, 1)
// UPDATE DeliveryNoteTransactions SET Quantity = @p0 WHERE DeliveryNoteId = @p1 AND TransactionId = @p2   (11)
// INSERT INTO DeliveryNoteTransactions (DeliveryNoteId, TransactionId, Quantity) VALUES (…)               (12)
// DELETE FROM DeliveryNoteTransactions WHERE DeliveryNoteId = @p0 AND TransactionId = @p1                 (13)
//                                                                                     nothing for (10)

var note = DeliveryNote.Issue("A-1", rows);   // a factory of the note's own, which calls Fill
await note.Save();                           // the note, then its rows under the note's new key
```

The same holds for `Find` + `Save()` and for a shared context (`db:`): every row the aggregate holds afterwards is in
the table, and nothing else is. A row changed or added without its aggregate is refused, as for any child.

**A grandchild names the child that holds it.** A column of a report, keyed by the report and its own number, holds
totals keyed by the column and theirs. The column's whole key becomes the grandchild's, one generated property per
part, named as EF Core names a foreign key to it:

```csharp
public sealed partial class ReportColumn : Entity<(Report, int ColumnId)>
{
    private readonly List<ReportGroupTotal> _totals = [];

    public int ColumnId { get; private set; }

    public IReadOnlyList<ReportGroupTotal> Totals => _totals;
}

public sealed partial class ReportGroupTotal : Entity<(ReportColumn, int TotalColumnId)>
{
    public int TotalColumnId { get; private set; }
}

// generated: ReportColumnReportId, ReportColumnColumnId, and
// public new (int ReportColumnReportId, int ReportColumnColumnId, int TotalColumnId) Id
```

A column that is replaced takes the new instance's totals with it, and they are matched by key the same way.

A class that is not `partial`, a part with no name or a named aggregate or entity part, a name that is already
taken, and a key of several columns on an aggregate **root** are [RASK106](diagnostics.md#rask106).

#### Link tables and child rows on the form

Both shapes reach a form through an entry, and are saved in the aggregate's one save. Tables an existing app made — a
company and the activities it does, a report and its columns:

```csharp
public sealed partial class Company : Aggregate<int>, IBelongsTo<Tenant> // Tenant : Aggregate<int>, ITenant
{
    public static Task<Company> Create(CreateRequest r) => Create<Company>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    public string Name { get; private set; } = "";
    public HasMany<CompanyActivity> Activities { get; } = [];
}

public sealed partial class CompanyActivity : Entity<(Company, Teaor)> { }    // CompanyTeaors(CompanyId, TeaorId)
```

**A link — the holder's part and one other, and nothing else — is a list of ids**, written as a **set**: a link is
added for an id it does not hold yet, removed for one no longer listed, never updated, and the same set in another
order writes nothing. `Company` writes no `Create` or `Update`, so the [generated ones](#create-and-update-from-a-draft)
take it, named after the collection, made singular, plus `Ids` (`Activities` → `activityIds`, `Statuses` →
`statusIds`, `People` → `personIds`); the singular follows Rails' rules — `ies` → `y`, `es` dropped where it was added
(after x/ch/sh/ss/zz, and `Statuses`, `Buses`, `Aliases`), a final `s`, and a short list of irregular plurals — and a
name no rule makes singular keeps the collection's own (`staffIds`). On the form it is one field holding the ids,
filled from the links the aggregate holds:

```csharp
Ui.Form.Model(Model).OnSubmit(r => Company.Update(Id, r))[r => [
    Ui.Input.Bind(() => r.Name).Label("Name"),
    Ui.Pillbox.Bind(() => r.ActivityIds).Choices(Teaor.Choices(t => t.Name)).Label("Activities"),
    Ui.Button.Submit["Save"],
]]

await Company.Update(id, version, "Acme", activityIds: [teaorA.Id, teaorB.Id]);   // INSERT the new link, DELETE the dropped one
```

Laravel's `$company->teaors()->sync($ids)` and Rails' `company.teaor_ids = ids`.

**A row with fields of its own** — the parts of the key the holder does not give (`ColumnId` here, `TransactionId` for
`Entity<(DeliveryNote, Transaction)>`) and the row's own fields — is keyed by the caller, so a
[generated `Update`](#create-and-update-from-a-draft) does not guess at it, and nothing writes its whole list by hand
([RASK309](diagnostics.md#rask309)): the aggregate changes it one line at a time, through its own verbs:

```csharp
public sealed partial class Report : Aggregate<int>
{
    public HasMany<ReportLine> Lines { get; } = [];

    public void Show(int columnId, int order, bool sum) => Lines.Add(ReportLine.For(columnId, order, sum));

    public void Hide(int columnId) => Lines.RemoveAll(l => l.ColumnId == columnId);
}

public sealed partial class ReportLine : Entity<(Report, int ColumnId)>
{
    public int ColumnId { get; private set; }
    public int Order { get; private set; }
    public bool Sum { get; private set; }

    internal static ReportLine For(int columnId, int order, bool sum) => new() { ColumnId = columnId, Order = order, Sum = sum };
}
```

`Report.ShowRequest` is the form's request for one verb; the save inserts the new key, and `Hide` deletes the dropped one.
The holder's part is never on the form: the save fills it. Inside `Db.Transaction` either entry joins the transaction
with everything else, so several aggregates saved together are one transaction. A per-tenant holder keeps its rows to
its tenant through itself — the rows carry no `TenantId`.

**What a form is told.** A row member left empty that may not be is required under its own field
(`Lines[0].ColumnId`). A key given twice is refused by the generated `Update` before any row is touched. An id the database refuses —
no such activity, the foreign key the table declares — is a field error saying `ValidationNotFound`, and the whole
save, every aggregate in it, is rolled back, in the reader's language — the kit carries Hungarian — and an app's own
catalog overrides it ([Localization](localization.md)).

**What a form cannot carry** is a row that holds rows of its own (a `ReportColumn` holding `Totals`): no request is
made for such an entry ([RASK383](diagnostics.md#rask383)); fill those through a method of the aggregate.

### Collections of values

A collection whose elements are **values** rather than entities is one column, not a table. Declare it the same
way as a child — a private field and a read-only view — and nothing else is configured:

```csharp
public sealed class Trip : Aggregate<Guid>
{
    private readonly List<string> _tags = [];
    private readonly List<Stop> _stops = [];

    public IReadOnlyList<string> Tags => _tags;        // one column of plain values
    public IReadOnlyList<Stop> Stops => _stops;        // one JSON column of value objects

    public void Tag(string tag) => _tags.Add(tag);
    public void StopAt(string city, int day) => _stops.Add(new Stop(city, day));
}

public sealed record Stop(string City, int Day);
```

`Tags` becomes a **primitive collection** and `Stops` a **JSON column**. Both appear on
the read face, and both are **queryable in SQL**:

```csharp
await Trip.Where(t => t.Tags.Contains("urgent"));
await Trip.Where(t => t.Stops.Any(s => s.City == "Vienna" && s.Day >= 2));
```

**Values are replaced wholesale, not reconciled.** A child has an id, so a form post updates the rows it names
and deletes the rest. A value has no id, so there is nothing to match against: what the form posts is what the
aggregate holds afterwards, and an empty list clears the collection.

**The column is NULL only where the model says it may be.** `Tags` and `Stops` above are `NOT NULL`, and an empty
collection is stored as `[]`, never as NULL. A nullable one, `List<Stop>? Detours { get; private set; }`, is a NULL
column. This works the same way as Laravel's `$table->json('stops')` and Rails' `t.json :stops, null: false`. An
adopted `Stops nvarchar(max) NOT NULL` column is mapped as it is, with no migration.

The column is the database's own text of any length: `nvarchar(max)` on SQL Server at **every** compatibility level
(EF Core alone would make it SQL Server 2025's `json` at 170, and change the model — and so the migrations — with the
level the server reports), `TEXT` on SQLite and `jsonb` on PostgreSQL. A plain value collection (`List<string>`) is
kept the same way. No app names the type; a `SetContainerColumnType(…)` or `HasColumnType(…)` of its own still wins.

A JSON column is an EF Core *complex collection*, which EF Core writes through a list, so the property needs a
`List<T>` behind it. **A get-only `IReadOnlyList<T>` auto-property keeps a NULL column**, whatever its nullability:

```csharp
public IReadOnlyList<Stop> Stops { get; private set; } = new List<Stop>();   // NULL column: no list behind it

private readonly List<Stop> _stops = [];
public IReadOnlyList<Stop> Stops => _stops;                                  // NOT NULL: the field is the list

public List<Stop> Stops { get; private set; } = [];                          // NOT NULL: the property is the list
```

The first shape is mapped the old way, as an owned collection, and EF Core makes an owned collection's column NULL and
refuses `IsRequired()` on it.

**Moving an existing app onto `NOT NULL` is one migration, with no edit.** Every value-object collection used to be a
NULL column, so the next `rask db add` writes an `AlterColumn` to `NOT NULL` for each non-nullable one, with
`defaultValue: "[]"`. SQLite, SQL Server and PostgreSQL fill every NULL row with `[]` before the column turns
`NOT NULL`, and an `AddColumn` of a new collection fills the rows already there the same way. EF Core on its own would
write `"{}"`, an object that no collection can read back, so a context writes its migrations through Rask's differ
when it is on `UseRaskSqlite`, `UseRaskPostgres` or `UseRaskSqlServer`, or is a RaskApp's. A context on plain
`UseSqlite`, `UseNpgsql` or `UseSqlServer` gets EF Core's `"{}"`: switch it to the Rask call. A JSON column that holds
one value object keeps `"{}"`.

**Choose a child entity instead when the elements need identity** — to be referenced, updated one at a time, or
indexed. That is the real trade-off, and the deciding factor is usually the index:

| | SQLite | PostgreSQL | SQL Server |
|---|---|---|---|
| plain values | `json_each` | native `text[]` | `OPENJSON` |
| value objects | `json_each` | `jsonb` | `OPENJSON` |
| index over every element | **none** | GIN | — |

PostgreSQL can index straight into both. SQLite needs no extension for JSON (`json_extract` is core since
3.38), and it can index a **fixed** path through a generated column — but it has no equivalent of GIN, so a
filter over *any* element of the collection is a scan. If that filter is hot on SQLite, make the elements
`Entity<TId>` children and index the column.

`byte[]` is never a collection of bytes: it stays one BLOB column. Anything Rask has no column for — a
`Dictionary`, a collection of some framework type — is left alone for the entity's own `Configure` to map, and
so is any collection that `Configure` already mapped.

A converter on the **element** is read back on the read face too — an enum list stored by name, or values the app
stores its own way:

```csharp
builder.PrimitiveCollection(s => s.Handling).ElementType().HasConversion<string>();   // ["Fragile","Cold"]

await Skid.Where(s => s.Handling.Contains(SkidHandling.Cold));                         // the enum, not its name
```

### A list that is a value: `ValueList<T>`

A `List<T>` is compared by reference, so a value object that holds one is never equal to another holding the same
elements, and anything holding the list can change it under the value object's feet. **`ValueList<T>`** (namespace
`Rask.Values`) is the list that is a value: equal by its elements in order, and never changed once made — a
collection expression makes one, and a new list replaces it:

```csharp
public sealed class Tenant : Aggregate<TenantId>
{
    public ValueList<CategoryCode> Codes { get; private set; } = [];     // a JSON column, as IReadOnlyList<T> is

    public void Classify(params CategoryCode[] codes) => Codes = [.. codes];
}
```

On an aggregate or an entity it takes the same column an `IReadOnlyList<T>` does — a primitive collection of plain
values, a JSON column of value objects, `NOT NULL` and `[]` when empty — and is queried the same way
(`Tenant.Where(t => t.Codes.Contains(code))`). It implements `IList<T>` only because that is what EF Core reads a
JSON collection into: once anything has read it, a change through that interface throws `NotSupportedException`.

### One value object kept whole as JSON: `b.Json(…)`

A value object of several members is a complex type, one column per member. A value object that **holds a list** —
a partner's settings, a set of pairings — has no columns to spread over, so it is kept whole in **one JSON column**,
named in the entity's `Configure`:

```csharp
public sealed record LocalWell
{
    private LocalWell() { }                                            // EF Core builds a holder of a list
    public LocalWell(LocalWellProvider provider, ApiKey? key, ValueList<Pair> tanks) =>   // through its members
        (Provider, Key, Tanks) = (provider, key, tanks);

    public LocalWellProvider Provider { get; private init; }
    public ApiKey? Key { get; private init; }
    public ValueList<Pair> Tanks { get; private init; } = [];
}

public sealed partial class Tenant
{
    public LocalWell? LocalWell { get; private set; }

    static void Configure(EntityTypeBuilder<Tenant> b) => b.Json(t => t.LocalWell, column: "LocalSettings");
}
```

`column:` names a column an adopted table already has; without it the column is named after the property. A
nullable member is a `NULL` column while it holds nothing. It is EF Core's own JSON mapping, so the column is `TEXT`
on SQLite, `nvarchar(max)` (or `json`) on SQL Server and `jsonb` on PostgreSQL, a filter on what is inside runs in
the database on all three (`Tenant.Where(t => t.LocalWell!.Provider == provider)`, `….Tanks.Any(p => p.DbId == id)`),
and the conformance suite proves it on each (`JsonValueParityTests`). `b.Json(…)` on a collection of value objects
renames its JSON column. The read face holds a value object kept as JSON as itself, on the same column.

EF Core builds a value object that holds another, or a list, through its members rather than its constructor — so
such a holder has a private parameterless constructor and `private init` members, as above.

### Passwords and secrets: `Password` and `Secret`

A sign-in password and an API key a partner issued are both values the app **stores but never shows**. Each is a
value object kind of its own, held by the aggregate like any other value, with no `Change<T>` and no hashing or
encryption code in the app:

```csharp
public sealed partial record UserPassword(string Value) : Password(Value, MaxLength: 64, New: true);   // one-way hash
public sealed partial record AmnisApiKey(string Value) : Secret;                                      // encrypted, readable by code

public sealed partial class User : Aggregate<UserId>
{
    public UserName Name { get; private set; } = null!;
    public UserPassword Password { get; private set; } = null!;   // not nullable: can only be replaced
    public AmnisApiKey? ApiKey { get; private set; }              // nullable: can be cleared

    public void Update(UserName name, UserPassword password, AmnisApiKey? apiKey) =>
        (Name, Password, ApiKey) = (name, password, apiKey);

    public bool Accepts(string typed) => Password.Matches(typed);
}

var key = user.ApiKey?.Reveal();   // the one place the key is used: the request to the partner
```

- **A `Password` is stored as its hash.** The column holds a salted hash (Rask.Auth's hasher: PBKDF2, and it still
  verifies bcrypt and ASP.NET Identity hashes an adopted table holds). A loaded password has no text: `Matches(typed)`
  is all it answers, in constant time. A hash is never rewritten while the password is kept.
- **A `Secret` is stored as ciphertext.** The column — and a `Secret` inside a JSON column, as `LocalWell.Key` above —
  holds the value encrypted through `ISecrets`, which Rask.Server backs with the host's ASP.NET Core Data Protection
  key ring (the ring a Rask deploy persists to its volume, under a purpose of its own). `Reveal()` gives the plain
  value back to code. A dump, a backup or a logged SQL parameter shows nothing usable. **Keep the key ring as long as
  the data**: a ciphertext is only readable with the keys that wrote it.
- **Never shown.** `ToString()`, the debugger, logs, exception text and problem details say `••••`; System.Text.Json
  writes a `Secret` as `"••••"` and never reads one, so an API response, a job's stored command or a cache entry
  cannot carry it. The read face leaves both out, and a query's or a command's result, an item or an event that
  carries one is [RASK176](diagnostics.md#rask176).
- **Never in a query.** Every write of a `Secret` makes a new ciphertext, so a LINQ query that compares one finds
  nothing — [RASK168](diagnostics.md#rask168) refuses it. A key the app finds a row by is a
  [`SecretToken`](authentication.md#passwords-and-tokens-outside-sign-in), kept as its hash.
- **A column that held plain text** is moved by the migration that makes it a `Secret`, with a data step:
  `b.Data(() => Secrets.Encrypt((Partner p) => p.ApiKey))`; before a key of the ring is revoked,
  `Secrets.Reencrypt(…)` moves every secret onto the current key, and `Secrets.Hash((ApiKey k) => k.Token)` turns a column
  of plain tokens into a `SecretToken`'s hashes ([secrets](secrets.md#secrets-the-app-stores)).
- **A form field starts empty.** An operation that takes one gets a password input that is never prefilled and never
  sent the stored value. Left empty, the stored value is kept; typed, it replaces it; the operation gets the final
  value either way. A **nullable** member with a value stored also gets Flux's ×: clicking it shows "Cleared on save"
  ("Törölve a mentéskor") with an Undo ("Visszavonás"), and the save sets it to `null`. A non-nullable member never
  shows a ×.
- **A host wired by hand** registers its own `ISecrets` and `IPasswordHashes`; a test sets `SecretKeeping.Default`
  and `PasswordKeeping.Default`.
- **Never in a draft.** A `Create` or `Update` draft never maps a `Secret` or a `Password`
  ([RASK356](diagnostics.md#rask356)): an operation that takes the plain value object sets it.

### A file the row holds: `Attachment`

A file that belongs to a row — a registration scan, an invoice's PDF — is a value of the aggregate too. It comes in as
a **file value object**, declared like a `Text` with its rules as the base's arguments, and the aggregate keeps it as an
`Attachment`:

```csharp
public sealed partial record InvoiceScan(Upload File) : FileValue(File, MaxSize: 10.Megabytes, Types: [".pdf", ".jpg", ".jpeg"]);

public sealed partial class Invoice : Aggregate<InvoiceId>
{
    public Attachment? Scan { get; private set; }

    public void Attach(InvoiceScan scan)
    {
        if (Scan is not null) throw new ScanAlreadyThere();   // : Conflict, Sentence => "Már van feltöltve számla."
        Scan = Attachment.Of(scan);   // stored through Rask.Storage when the operation saves
    }

    public void Detach() => Scan = null;   // the file goes once the save commits
}

// The page: the operation's form holds the picked file, and its field is told the rules.
Ui.Field.Bind(() => f.Scan).Label("Számla")
```

- **Checked as it is made, synchronously.** `InvoiceScan.Create(upload, field)` refuses a missing or empty file, one
  larger than `MaxSize`, one whose extension `Types` does not name, and one whose bytes are not of the type its name
  says — a `.pdf` must start `%PDF-`, a `.jpg` `FF D8 FF`, a `.png`, `.gif`, `.webp`, `.zip`, `.docx`/`.xlsx`/`.pptx`,
  `.doc`/`.xls` their own signatures. A type with no known signature (`.csv`, `.txt`, `.xml`) is checked by its name
  alone. Every check reads the `Upload` already in hand — its bytes are in memory — so nothing awaits. `Message:` puts
  every refusal but a missing file in the app's own words; otherwise Rask's catalog says them (in Hungarian too).
- **In the browser, before it is uploaded.** A form over `Invoice.Attach` holds the file as an `Upload?` field and
  draws Flux's file upload (`Ui.Field.Bind`) told the value object's rules: its input's `accept` is `.pdf,.jpg,.jpeg`, and a file too
  large or of another type is refused from its name and size before a byte is read, with the value object's own
  message under the field. The bytes' signature is asked when the form makes the value object, on submit.
- **Configured per value object.** `Rask:Uploads:InvoiceScan:MaxSize` (bytes) and `Rask:Uploads:InvoiceScan:Types`
  (a list, or `".pdf,.jpg"`) win over what is declared, which stays the default — read once as the host starts, so
  an install raises its limit without a build. That is the whole of an app's upload settings: no options class of its own.
- **Stored with the row.** `Attachment.Of(scan)` is pending: the bytes are written by the operation's own save, inside
  its transaction, and a file the save replaces is let go after the commit. The store sniffs the type and checks its own
  `MaxFileSize` again. [File storage](file-storage.md#a-file-the-aggregate-holds-attachment) has the whole of it.

## Operations: what the aggregate does

An aggregate is not *updated*: it is placed, paid, shipped or cancelled, and each of those is a public method on it
that keeps its own rules. That method is the whole of a write — there is no handler to put around it and no service
to call it from. Rask gives each one a static entry that loads the aggregate, runs the method and saves it in one
transaction, a dry run a form asks while it is filled in, and a rule — its `[Authorize]` — that says who may run it.

### CRUD names: Create, Update, Delete

An aggregate's writes carry the names Rails and Laravel give them. **The rule: an entry is ONE step** — the load, the
step and the save in one call, called by the type's name — and **several steps in one save are the aggregate flow**:
`Find`, the steps on the aggregate in hand, then `Save()`.

| What | Rails | Laravel | Rask |
|---|---|---|---|
| make and save | `Supply.create(attrs)` | `Supply::create($attrs)` | `var s = await Supply.Create(…)` — the saved aggregate, its `Id` and `Version` set |
| make and save many | `Supply.create([a, b])` | `Supply::createMany([$a, $b])` | `var all = await Supply.Create(rows)` — the saved aggregates, in the order of the rows; one save, one transaction |
| read | `s = Supply.find(id)` | `$s = Supply::find($id)` | `var s = await Supply.Find(id, version)` |
| edit, one call | `s.update(attrs)` | `$s->update($attrs)` | `await Supply.Update(id, version, …)` or `await Supply.Update(s, …)` |
| a step, one call | `s.close!` | `$s->close()` | `await Supply.Close(id, version)` or `await Supply.Close(s)` |
| delete, one call | `s.destroy` | `$s->delete()` | `await Supply.Delete(id, version)` or `await Supply.Delete(s)` |
| several steps, one save | `s.assign_attributes(…); s.close; s.save` | `$s->fill(…); $s->close(); $s->save()` | `s.Update(…); s.Close(); await s.Save();` |

- **Every step entry also takes the aggregate** in place of `(id, version)`: `Supply.Close(supply)` is
  `Supply.Close(supply.Id, supply.Version)` — the stored aggregate is loaded at the version the one in hand was read
  at, so a save somebody made since is refused as stale. The one in hand is not changed; read it again for what was
  saved.
- **`Supply.Create(…)` hands back the saved aggregate** (as Rails' `create` does): its id and version set and its state
  remembered, so a step of its own and `Save()` write only what changed — `var s = await Supply.Create(…);
  s.Close(); await s.Save();` — and `Supply.Close(s)` works on it as well.
- **`Supply.Update(id, version, …)` hands back the saved aggregate too** — its state after the save, the new
  `Version` included — so `var saved = await Supply.Update(id, version, …)` needs no second read (what a toast after it says). A step's entry returns what its method returns: a `void` step's is a `Task`, a
  step that returns its own aggregate (`T`, `Task<T>` or `ValueTask<T>`) gives a `Task<T>`, the saved one.
  `Supply.Delete(id, version)` is a `Task`.
- **`Supply.Create(rows)`** — every create that takes a draft also takes a list of them, under the opener's own name
  ([many at once](#many-at-once-createrows)).
- **Several `Create`s.** An aggregate may write several public `Create(…)` openers — the form's, and a
  loader's `Create(FuelFileRow row)` — and each gets its `Supply.Create(…)`, one and many. `Supply.CreateRequest`
  is made over the first declared overload. A loader hands its rows over,
  `Supply.Create(rows)`: each asks what `Supply.Create(row)` asks — its rules, its tenant, `Create`'s roles, its events —
  a refusal of any row saves none, and the events go out once each after the commit. `db.BulkInsert(…)` is not that: it
  asks no `Create` roles, and its fast path no `Saving()`
  ([what bulk insert asks](data-writes.md#what-it-asks--and-what-it-does-not)).
- **There is no `Supply.New(…)`.** An aggregate is made by its opener and by nothing else, so what the opener's `before:`
  sets is never left out ([RASK379](diagnostics.md#rask379)). What was done between `New` and `Save()` goes into the
  opener, and `FindOrCreate` takes `create: () => Supply.Create(…)`.
- **`Create`** is the aggregate's own public static opener — **a public `Create` is the entry**, and the only one. It
  maps a draft, `public static Task<Supply> Create(CreateRequest r) => Create<Supply>(r);`
  ([Create and Update from a draft](#create-and-update-from-a-draft)), or builds the aggregate by hand,
  `public static Task<Supply> Create(string note) => Create<Supply>(() => new Supply { Note = note });`. A
  `private static Supply Create(…)` is no entry any more ([RASK351](diagnostics.md#rask351); the quick-fix makes it
  the opener, same name and parameters, so no call site changes). An aggregate with no opener has no `Supply.Create`.
- **`Update`** is the aggregate's own `public void Update(…)` — the main edit, the one a form over the whole aggregate
  makes — written out, or the one-liner `public void Update(UpdateRequest r) => base.Update(r);`. A public `Update`
  always gets its entry `Supply.Update(id, version, …)`; there is no marker to say so.
- **`Delete`** is `public new void Delete() => base.Delete();` (or the same with checks before `base.Delete()`).
  `Supply.Delete(id, version)` exists only for an aggregate that declares it; without it calling it is a compile error.
- **Every other public step** — `Distribute`, `Close`, `Submit` — keeps its own name and gets its entry
  whatever the aggregate says: an aggregate that is never edited as a whole may still have steps.
- **Two shapes side by side.** `Supply.Update(id, version, …)` (the static extension entry, by the type's name) and
  `supply.Update(…)` (the aggregate's own method, on an instance) never meet: called by the type, the entry; on an
  instance, the method — which changes the aggregate in hand and saves nothing until `Save()`. From inside the
  aggregate a bare `Update(…)` is always the method.
- **A form names them too:** `Supply.CreateRequest`, `Supply.UpdateRequest`. A main edit named `Change` is
  [RASK138](diagnostics.md#rask138) — a suggestion, an error under `<RaskStrict>` — whose quick-fix renames the method,
  its entries, its request and every call (Fix all).

### Create and Update from a draft

An aggregate that is its fields — a category, a destination, a tank — needs no factory body and no edit written out. It
**opens** the operation with a public one-liner, and Rask maps the draft onto what the aggregate stores — at compile
time, in generated code, no reflection:

```csharp
public sealed partial class Truck : Aggregate<TruckId>
{
    public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);   // the entry X.Create(…)
    public void Update(UpdateRequest r) => base.Update(r);                   // the entry X.Update(id, version, …)
    public new void Delete() => base.Delete();                              // the entry X.Delete(id, version)

    public Plate Plate { get; private set; } = null!;     // record Plate(string Value) : Text(Value, MaxLength: 20)
    public int Axles { get; }
    public string? Note { get; private set; }
    public BelongsTo<Depot>? Depot { get; private set; }
    public HasMany<Wheel> Wheels { get; } = [];
}

var truck = await Truck.Create(new() { Plate = "ABC-123", Axles = 3, Note = "spare", Depot = depotId, Wheels = [new() { Pressure = 2.4m }] });
await Truck.Update(truck.Id, truck.Version, new() { Plate = "ABC-124", Axles = 3, Wheels = [new() { Pressure = 2.6m, Id = wheelId }] });
await Truck.Delete(truck.Id, truck.Version);
var fleet = await Truck.Create(rows);                    // IEnumerable<Truck.CreateRequest>: one of each, all in one save
```

The one-liners are `protected` members of `Aggregate<TId>` that the aggregate makes public: `Create<TSelf>(draft)`,
`Update(draft)` and `Delete()`. **Nothing opens by itself** — an aggregate that writes no `Create` opener has no `Truck.Create`, one without the `Update` opener has no `Truck.Update`, one without the `Delete` opener
has no `Truck.Delete`: calling it is a compile error. Each
opener **is the entry** — `Truck.Create(request)` runs as one write (its `[Authorize]`, the tenant, one
`Db.Transaction`, `Creating()` and `Saving()`, the save, the events) and hands back the saved aggregate — and
a form over its request, request binding and per-member refusals bind to it.

**The request is the only way in.** No overload lists its members as parameters: an optional parameter left out was
`null`, and wrote `null` over what the member starts at. `new()` names the request for you, a member holds the raw value
(`Plate = "ABC-123"`, `plate.Value` for a value object in hand; `Plate = plate` is an error whose quick-fix, "Take the value it
holds", writes it) and the rows are the request's own. A call written the old
way is [RASK381](diagnostics.md#rask381), whose quick-fix hands it the request (Fix all). What an update is called on stays
beside it: `Truck.Update(id, version, request)`, `Truck.Update(id, request)`, `Truck.Update(truck, request)`. An aggregate
that opens two creates of one parameter each — `Create(CreateRequest r)` beside `Create(FromFile r)` — names the request it
means: `Truck.Create(new Truck.CreateRequest { … })`.

`CreateRequest` and `UpdateRequest` are generated from the stored fields of every `partial` aggregate (nested types need
`partial`) — the default drafts, named by the one-liners above. A hand-written `Create` / `Update` whose parameter is
not that request keeps a request of its own per entry, as before; so does a hand-written opener with other parameters. A
parameter may be any value a request holds, a `Country`, a `Currency`, a `Culture` or a code among them: a member that is empty
until it is picked, and refused as required while it is, unless the parameter may be null. With one no request holds (a
`Stream`) the entry gets no request, and none of the stored members stands in for it: written, it is
[RASK383](diagnostics.md#rask383), which names the parameter.

#### Many at once: `Create(rows)`

Every create that is made of one draft takes many of them too, as Rails' `create([…])` does: the generated
`CreateRequest`, and a draft of the app's own.

```csharp
public sealed partial class Invoice : Aggregate<InvoiceId>
{
    public sealed record FromFile(string Number, DateOnly Issued, decimal Total);

    public static Task<Invoice> Create(FromFile r) => Create<Invoice>(r, before: i => i.Source = InvoiceSource.File);
}

Invoice one = await Invoice.Create(row);                   // the opener
IReadOnlyList<Invoice> all = await Invoice.Create(rows);   // the opener for each row, in one save
```

- **The opener runs for each row**, in order and never two at a time — its draft's rules, its `[Authorize]`, its `before:`
  or hand-built body, awaited or not — so one and many cannot differ. The rows are then saved by **one** `SaveChanges` in
  one transaction (the `Db.Transaction` in progress, when there is one): the tenant is stamped, `Saving()` and
  `Creating()` are asked, and each aggregate's events go out once, after the commit.
- **What comes back** is the saved aggregates in the order of the rows, their ids and versions set. No rows save nothing,
  open no transaction and give an empty list.
- **One refused row refuses the call**, and nothing is saved. `RowsRefused<TRow>` says which, for a loader to say the line:

  ```csharp
  catch (RowsRefused<Invoice.FromFile> refused)
  {
      foreach (var row in refused.Rows) Say($"Line {row.Index + 2}: {row.Refusal.Sentence}");   // Index counts from 0; the header is line 1
  }
  ```

  `Rows` holds **every** row that a rule asked in memory refuses — the draft's own `Rules()`, a value object, the opener,
  `Saving()`, `Creating()` — and every row that names another of the tenant's rows that is not there. What only the
  database refuses is met once every row has passed those: a taken `Unique` value then names every row that holds one (of
  two rows alike, the later), any other foreign key the rows of the statement the database refused. `Failures` says the
  same with each field under its row, `[17].Number`. A row's `Refusal` is whichever it was — an `UnprocessableContent`, a
  `Conflict`, a `NotFound`, a `Forbidden` — as an `IRefusal`: its `Sentence` and its `Failures`. What is wrong with the call
  and not with a row, roles the caller does not hold or a fault, ends it as it ends `Create(row)`, with its own type.
- **It is one write of the set.** One operation over many of ONE aggregate type counts as `UpdateWhere` does, `Invoice
  (set)`, so it needs no `manyAggregates:`; a second aggregate type in the same transaction still does
  ([one aggregate per transaction](#one-aggregate-per-transaction-manyaggregates)).
- **The rows do not see each other while they are made**: none is stored before the last opener has built, so a `before:`
  that reads the table (a next number, a count) finds none of the others. Let a `b.Numbered(…)` column count instead.
  What an opener does *after* its base `Create` finds the aggregate saved, as for one.
- **A lock an opener takes** with `Db.Lock(…)` makes its row save on its own, in the same transaction, so the lock is let
  go before the next row's opener asks for it. A `SemaphoreSlim` held across the base `Create` would wait for itself: take
  `Db.Lock`.
- **The name is the opener's**: `Driver.Register(DriverDraft d)` gives `Driver.Register(rows)`. An opener with a second
  parameter that must be given (`Create(draft, hours)`) has no many form, nor has one made of a single value
  (`Create(string name)` — its generated request has: `Create(IEnumerable<CreateRequest>)`). An aggregate that writes its
  own `Create` over a list of that draft keeps it: nothing is generated beside it.

#### A step on many at once: `Step(ids, …)`

Every step takes the ids of many as it takes the id of one, with the same arguments for each:

```csharp
await Fueling.MoveTo(id, tank);                  // the step
await Fueling.MoveTo(ids, tank);                 // the step on each of them, in one transaction: every one, or none
```

- **Each row is run as the step's own entry runs it** — loaded, its policy asked, the method called, its rules asked, saved —
  in the order of the ids. An id given twice is run once; no ids run nothing. A step that hands its aggregate back gives them
  all back, in that order.
- **One refused row refuses the call**, and nothing is saved. All of them are tried, and `RowsRefused<FuelingId>` names each one
  refused, by its place among the ids (`Index`, the first when one was given twice), its id (`Row`) and why (`Refusal`): gone
  meanwhile, not the caller's, not to be done now, not valid.
- **Pressed on a page**, each row is checked against what the page showed, as one row is: the reader is told once of those
  changed or deleted meanwhile, the page reads them again, and the next press is judged by them as they stand.
- **It is one write of the set**, so it needs no `manyAggregates:`. A loop of entries over one type inside
  `Db.Transaction(…, manyAggregates: "…")` is this one call.
- An aggregate that writes a static method of that name over a list of its ids keeps it: nothing is generated beside it.

**The mapping rules.** A draft member counts when it is a settable or `init` property or a positional record
parameter; a get-only computed member is ignored.

- **A field** — the draft's `Name` is the stored `Name` (exact name), of the same type or `T?` for `T` (a null for a
  required property is a refusal "required" under the member, never a silent drop).
- **A value object** — the draft holds the value object, or for a one-value one its value, made through its rules; a
  refusal lands under the member.
- **A `BelongsTo<Depot>?`** is taken as the id it holds — `DepotId? DepotId`, or `Depot` typed as the id.
- **Children with fields of their own** — `HasMany<Wheel>` — are an `IEnumerable<WheelRow>? Wheels` in a draft of your
  own: a generated `WheelRow` with the child's members to set, `new WheelRow { Pressure = 2.4m, Brand = "Bar" }`, each
  starting where the child does, and an optional `Id`. A member it leaves out keeps the child's initializer, or on a row
  that names a stored child what that child holds; one a new child may not be without is refused as required under its
  place. (The request has rows of its own, `Truck.CreateRequest.WheelsRow`, that work the same.) A create adds a child per row; an update **writes** them by `Id`
  — a row with a child's id writes its values onto that tracked child (so `changed` in the child's `Updating(changed)`
  sees exactly what moved), a row with none adds one, a child no row names is removed (its `Deleting()` asked), a
  `null` list leaves the children as they are. A refusal is under `Wheels[1].Pressure`. Only `base.Update(draft)`
  writes a whole child list ([RASK309](diagnostics.md#rask309)). `UpdateRequest.Of(id)` reads the request off the
  stored children, so `Ui.Form.Model(Model).OnSubmit(r => Truck.Update(id, r))` edits them with nothing written by hand.
- **Links** — a child that is only the other aggregate's key — are `IEnumerable<ActivityId>? ActivityIds`, written as a set.
- **A member the draft does not have is not written.** On an update it is left as stored. On a create it stays where the
  property's initializer puts it — `public bool Active { get; private set; } = true;` is saved `true` — and an optional one
  with no initializer is null. A required one with no initializer is [RASK354](diagnostics.md#rask354), a `bool` included;
  `null!`, `default` and an empty text only quiet the compiler and count as none.
- **A member the draft has is written, null too** — an optional member the draft carries as `null` is written `null`, over
  an initializer as over a stored value: the draft is the whole state of what it names, as a form posts it.
- **The generated `CreateRequest` starts where the aggregate does**: `new Truck.CreateRequest()` has `Active` true, and a
  form over it is drawn so. It takes the initializers it can say again — a constant, an enum member, a value object's
  `Create` or a constructor over constants, a `static readonly` value, a list of constants.
  An `UpdateRequest` starts at no initializer: it says what changes.
- **An `UpdateRequest` keeps what it does not say.** `Truck.Update(id, new() { Note = "washed" })` writes the note and leaves
  everything else as stored, whatever its type — a number, a value object, a reference, the children. What is set is written:
  `Note = null` clears it, and a required member set to nothing is refused under its name. `Wheels` nobody set keeps the
  wheels; `Wheels = []` lets them all go. A row that names a stored child by its `Id` keeps that child's other members:
  `Wheels = [new() { Id = wheelId, Pressure = 2.6m }]` leaves its `Brand`. The opener is handed the request with what is kept
  already in it, so a check in it reads `r.Axles` as it will be saved; the caller's request is not changed.
  A JSON body works the same: a member it leaves out is kept, one it names with `null` is cleared.
  `UpdateRequest.Of(id)` and a form set every member. One written in a page's call was not read off anything, so like any call
  with no version it is checked against [what the page showed](data.md#the-page-checks-what-it-showed): somebody's save since is
  told once, whichever member it changed, and nothing is written over. This is the generated `Update`'s: an `Update` you write with
  parameters of its own is handed what its request holds, nothing kept.
- **A create says all it must.** A request written in the call itself, `Truck.Create(new() { Plate = "ABC-123" })`, that
  leaves out a member which may not be null and starts at no value is a compile error
  ([RASK382](diagnostics.md#rask382)). So is the request of a step or an opener with parameters of its own that leaves out one
  whose parameter has no default. `Truck.CreateRequest Model = new();`, which a form fills in, is not.
- **Any other initializer** — `Clock.Now`, `Guid.NewGuid()`, a computed static, a `BelongsTo` — leaves the request's member
  empty, and **a member nothing set keeps the aggregate's own**: `new Truck.CreateRequest()` with no `OpenedOn` is saved with
  the initializer's day. One that was set is written, `null`, `false` and an empty text too — by code, by a form's control the
  reader emptied, by a JSON body that names it with `null` (a body that leaves it out sets nothing). A row added to a
  request's children follows the same rule. A required number, day or id is refused as required while it is empty, whatever
  its initializer: set it on the request. A form draws such a member empty, although a field left alone is saved as the
  aggregate starts it: set the member on the request where the reader should see the value. A `bool` would be drawn
  unticked, which reads as *no*, so there it is a warning ([RASK380](diagnostics.md#rask380)).
- **Never written by a draft**: the `Id` (except in a create whose key only the caller has — a `string`, or an integer
  `Configure` says is never generated — which is the draft's `Id`), the framework's columns, the `TenantId` (the tenant
  in flight's), a computed getter, a secret and a hashed value, and a member under an `[Authorize]` the principal is
  refused (the stored value stays, no error; the generated form and editor show it read-only —
  [who may write a member](data-writes.md#who-may-write-a-member)). A draft that names one is
  [RASK356](diagnostics.md#rask356).
- **Every rule is asked** as for a written write — the value objects as they are made, the bare columns' limits, `Saving()` and
  `Creating()`, the store's rules — and a refusal is under the draft member's field.

A draft that names a member the aggregate does not store is [RASK352](diagnostics.md#rask352), one whose type does not
map [RASK353](diagnostics.md#rask353), and a draft typed `object` or an interface, which no mapping can be generated
for, [RASK355](diagnostics.md#rask355).

**A hook between the mapping and the save: `before`.** `Create<T>(draft, before)` maps the draft, runs the callback on
the new aggregate, then saves — inside the same entry, so its `[Authorize]`, tenant and transaction already hold. The
callback is `Action<T>` or `Func<T, Task>`:

```csharp
public static Task<Note> Create(CreateRequest r) => Create<Note>(r, n => n.Author = Current.User.Id);
```

**A hand-built create: `Create<T>(() => …)`.** When the mapping is not the whole of it — or there is no draft at all —
the opener builds the aggregate itself, inside the entry's transaction, and the save follows. The build is a
`Func<T>` or a `Func<Task<T>>`; it is what a `private static` factory used to be, now the entry itself, with the same
name and parameters:

```csharp
public static Task<Supply> Create(string note) => Create<Supply>(() => new Supply { Note = note });
```

An Eszaf-like delivery note maps its draft by hand, then takes the supplies still unlinked:

```csharp
public static Task<DeliveryNote> Create(DeliveryNoteDraft d, int hours) => Create<DeliveryNote>(async () =>
{
    var note = await Built(d, Acting());                    // the hand-mapped draft
    note.Take(await Unlinked(note, hours));                 // then the supplies not yet on a note
    return note;
});
```

Call sites stay `await DeliveryNote.Create(draft, hours)`. Every overload runs as the
entry and returns the saved aggregate; **a public `Create` is the entry**, and a `private static` factory is no entry any
more ([RASK351](diagnostics.md#rask351) — its fix makes it the opener).

**An opener can say more.** Rask always calls the aggregate's own public `Delete()` — `X.Delete(id, version)`, the
editor and the row menu alike — so `public new void Delete() { …checks…; base.Delete(); }` runs on every delete. A bare
internal `Delete()` inside an aggregate that did not opt in binds to the protected base, which marks the aggregate; the
save then refuses, as it is not deletable.

**Migrating.** `IUpdatable`, `IDeletable` and `ISoftDeletes` are gone and bind to nothing: [RASK351](diagnostics.md#rask351)
flags them and its quick-fix (Fix all) removes the marker and writes the opener — for `ISoftDeletes` the
[archive](#archiving-archivedat) that replaced soft delete.

### Where each rule lives

Every rule has one home, and every write — an entry, a form, `Find → step → Save()`, `New → Save()` — asks it there.
The line between the homes is one principle: **every business rule lives in the aggregate's code** — its value
objects, its steps, its `Saving()`, `Creating()`, `Updating(changed)` and `Deleting()` — and **`Configure` holds only what the store enforces**:
uniqueness, existence, references, the column's shape, and the one cross-aggregate lock read under the save's own
transaction, [`LockedBy`](#a-row-closed-by-its-parent-lockedby), which is of the same family as a unique index (the
store answers it, with no race). A rule that depends on another aggregate's business state — a filed return holding
its transactions — is not a lock declared in `Configure` but state the held aggregate carries:
[`HeldBy`](#a-row-held-by-another-aggregate-heldby), set by its own step and asked by its own rules.

| The rule | Where it is written | When it is asked | Where its refusal lands |
|---|---|---|---|
| A value's own shape — a length, a range, a pattern | the [value object](#value-objects) (`record Litres(decimal Value) : Number(Value, Min: 1)`) | as it is made: `Litres.Create(…)`, a form field as it is committed | under that field (`Litres`, `Parts[1].Quantity`) |
| Rules across members of the aggregate | its `protected override async IAsyncEnumerable<Problem> Saving()` — and `Creating()` for a save that inserts it, `Updating(changed)` for one that changes a stored one, told what changes ([what every save asks](#what-every-save-asks)) | by every save, before anything is written; by a form's dry run as it is filled — every problem at once | under the member each `Problem.At(…)` names, or the whole form |
| Whether it may go | its `protected override async IAsyncEnumerable<Problem> Deleting()` | by every delete — `X.Delete(id, version)`, `x.Delete(); await x.Save();` — and an editor's Delete before it asks | under the member it names, or the whole form |
| Held by another aggregate's state — a filed return's transactions | a `HeldBy` the held aggregate carries, set by its own steps from the other's event, asked in its `Saving()` / `Updating(changed)` / `Deleting()` ([`HeldBy`](#a-row-held-by-another-aggregate-heldby)) | as any rule of the aggregate: by every save and delete | the whole form |
| What a delete announces | its generated `XDeleted` ([domain events](#domain-events)) | in the save that deletes it | — (raises events, refuses nothing) |
| What one step allows | the step itself: `throw new AlreadyClosed()` (a `Conflict` of its own) in `Close()`, `Update(…)` | when the step runs, in an entry or on the aggregate in hand | its sentence above the form (409) |
| Who may | `[Authorize]` — on the aggregate for every write, on a step or a factory for that one ([who may write it](#who-may-write-it)) | by every write — the entry, and the writes that are no entry: a save, `X.Update(id, x => …)`, `X.Delete(id)`; roles before anything is read, a policy of the aggregate itself | a `Forbidden` (403) |
| What only the store knows — a name taken, a row missing, a row still referenced | a value object saying `Unique<…>` ([data.md](data.md#unique-values)); a refused delete and a missing row say Rask's own sentence, nothing to write ([data.md](data.md#defaults-in-the-initializer-sentences-from-the-names)) — never a query in `Saving()`, which a second save could slip past | by the save (the database decides), and as queries by a dry run | under that field |
| That a row named is there — a reference, an id handed to a step | nothing: Rask's own "No such vehicle." ([what a missing reference says](data.md#what-a-missing-reference-says)) | by the save's foreign key, no query before it; an id an entry is handed by one query per aggregate before the step; a dry run asks both | under the reference (`Vehicle`), the parameter (`Products[2]`, `Parts[1].Tank`) |
| Closed by its parent's state, read under the save's lock — a note of a closed period | `b.LockedBy(…)` in `Configure` ([`LockedBy`](#a-row-closed-by-its-parent-lockedby)) | by every save and every set write, the parent read in the same transaction | under the parent field, or the whole form |

A thrown `Conflict` is for a step that cannot run at all — a precondition, the first refusal ends it; `Saving()`,
`Creating()` and `Updating(changed)` (an `UnprocessableContent`, 422) and `Deleting()` (an `InUse`, 409) tell every
problem at once, as a value object's do.

### An operation, run as one write

An aggregate's public methods are its **operations**, and each gets a static entry of the same name that runs it as
one write — the load, the method and the save in one `Db.Transaction`. The entries are C# 14 extension members
Rask writes beside the aggregate (`SupplyOperations`), so the aggregate needs no `partial`:

```csharp
[Authorize(Roles = Roles.Admin)]                                                            // every write, unless one says otherwise
public sealed class Supply : Aggregate<SupplyId>, IBelongsTo<Tenant>
{
    public new void Delete() => base.Delete();

    [Authorize(Roles = Roles.Buyer)]
    public static Task<Supply> Create(CompanyId company, SupplyDetails details, IReadOnlyList<SupplyPartSpec> parts) =>
        Create<Supply>(() => …);   // the opener
    public void Update(SupplyDetails details, IReadOnlyList<SupplyPartSpec> parts) { … }   // the main edit
    public void SetOpening(Opening opening) { … }                                           // a step of its own
    public bool IsOpen() => …;                                                              // a question: no entry
}

var supply = await Supply.Create(company, details, parts);   // the factory's entry: Create → Save(), the aggregate handed back
var saved = await Supply.Update(id, version, details, parts);   // the entry: Find(id, version) → Update → Save(), the saved aggregate handed back
await Supply.SetOpening(id, version, opening);              // and first: is the signed-in user an Admin?
await Supply.Delete(id, version);                           // the Delete opener: Find(id, version) → delete
if (await Current.IsAuthorized(supply, nameof(Supply.SetOpening))) { … }   // may the signed-in user run it?
```

- **What is an operation.** A public instance method declared on the aggregate, not generic, with no `ref`/`out`/`in`
  parameter, that returns `void`, `Task`, `ValueTask` or the aggregate itself (a fluent `Driver Update(…)`, or a `Task<Driver>`
  / `ValueTask<Driver>`). Its entry returns `Task` for the first three and `Task<Driver>` — the saved aggregate — for
  the rest; an `Update` entry always hands back the saved aggregate. A method that returns anything else
  (an `int`, a `bool`) answers a question and gets no entry; neither do `Saving`, `Creating`, `Updating`, `Deleting`, `On` or a
  method named like a write (`Create`, `Find`, `Delete`, `Save`, `Model`). `Update` gets its entry only on an
  [public `Update`](#crud-names-create-update-delete); every other step gets one whatever the aggregate says.
- **A `Create` opener** is a public static method that goes through the base `Create<Supply>(…)` — a draft, a
  draft with a `before` callback, or a build (`Func<Supply>` / `Func<Task<Supply>>`): `await Supply.Create(…)` asks the
  opener's `[Authorize]`, takes the tenant, then in one `Db.Transaction` builds the aggregate, asks `Creating()` and
  `Saving()`, saves it, raises its events, and hands back the saved aggregate. A public static method that returns the
  aggregate without going through the base `Create` would hand back an unsaved aggregate past the entry
  ([RASK173](diagnostics.md#rask173), an error with a quick-fix that makes it an opener). Who may run it is the
  `[Authorize]` on the opener, else the aggregate's.
- **A delete of its own.** An aggregate that opens `Delete` (`public new void Delete() => base.Delete();`) gets
  `await Supply.Delete(id, version)`: the roles of its `[Authorize]` asked — the one on `Deleting()`, else the aggregate's — then the aggregate loaded at that version, its policy asked of it, and
  deleted in one `Db.Transaction`, its `Deleting()` asked by the delete; a hidden
  `Supply.DryRunDelete(id, version)` tries it with nothing deleted, and `Authorize(supply, "Delete")[…]` shows the
  button only to someone it would let through. Called with
  no version, or with a `db:`, `Supply.Delete(id)` is still the generated write's.
- **`Authorize(supply, nameof(Supply.SetOpening))[…]`** draws what is inside only for someone the entry would let
  through, and `await Current.IsAuthorized(supply, nameof(Supply.SetOpening))` answers the same in code — the same rule,
  asked the same way, so hiding and refusing never disagree ([who may write it](#who-may-write-it)).
- **What the entry does**, in order: the roles of its `[Authorize]` are asked of the signed-in principal — any one of
  them admits, comma-separated — and anyone else is a `Forbidden` before anything is read; then
  `Find(id, version)` (a save since is refused as the form's whole-form failure), its policy asked of what was found,
  the method, and `Save()`, which asks the aggregate's [rules](#what-every-save-asks). A refusal
  anywhere — a stale version (`Stale`), a rule (`UnprocessableContent`), a `Conflict` the method throws — rolls the
  whole operation back and reaches the caller as that exception, which a form shows. The checked entry takes the `version`; the [unchecked one](#the-version-on-every-aggregate) does not.
- **The ids it is handed are asked first.** A parameter that is another aggregate's [typed id](#strongly-typed-ids) —
  `VehicleId vehicle`, `IReadOnlyList<ProductId> products`, the `TankId` of each row of a list — is asked before the step
  runs: one query per aggregate they name, through its tenant's filter and without archived rows, and a failure under the
  parameter for each that is not there (`Products[2]`, `Parts[1].Tank`), in the sentence a
  [missing reference](data.md#what-a-missing-reference-says) says. A null is not asked, nor a child's own id. The save
  does not ask again for an id found here, so an id the step writes into a reference costs that one query.
- **A stale version says why, when it can.** Refused because the version moved on, the entry runs the same step as a
  dry run on the aggregate as it now stands, saving nothing: when the step refuses there — a `Conflict` it throws,
  `Saving()`, `Creating()`, `Updating(changed)` or `Deleting()`, a store rule — that refusal is the answer ("This period is already closed."), a
  row deleted meanwhile says *Someone else deleted this in the meantime.*, and only a step that would go through keeps
  the concurrency refusal. So a step must be pure: it changes its own aggregate and calls nothing outside it
  ([optimistic concurrency](data.md#a-stale-save-says-why-when-the-step-itself-would-refuse)).
- **Tried, not done: `Supply.DryRunUpdate(id, version, …)`** (hidden; a factory's is `DryRunCreate(…)`) runs the
  operation on a fresh copy of the aggregate and asks the rules a save would — the changed bare columns' limits,
  `Saving()`, a `Conflict` or `NotFound` the method throws, a stale version — and hands back every `FieldFailure` under the field it
  names, empty when it would go through. With a null `version` it is tried on the aggregate as it now stands, which is what a
  form asks: its save compares the version. It asks what only the store would refuse too, as queries and never as a
  write: each unique value a new or changed column touches (one query per rule, none for a column the
  operation leaves as it was), each reference it sets to another tenant-scoped table
  ([the same-tenant check](multi-tenancy.md#a-reference-names-a-row-of-the-same-tenant), one query per table) — so "Már van
  ilyen név" is shown as the name is left — and, for `DryRunDelete`, a row that still points at the aggregate through
  a relationship the model maps (its `OnDelete(behavior, "…")` sentence, else the two types' names). Nothing is written, no version
  bumped, no event published, and a `Db.Lock` inside the rules is not taken. It is what a form over the operation asks while it is filled in, so the
  rules the form shows are the domain's own.
- **`[Authorize]` is read where the entry is generated**, so it costs nothing at run time. A step's is asked by its
  entry; the method called on an aggregate in hand is your own code and runs as written — but its `Save()` asks the
  aggregate's ([who may write it](#who-may-write-it)).
- **Two aggregates, or a row held while it runs:** `b.Operation(x => x.M, manyAggregates: "why")` runs the entry
  in `Db.Transaction(…, manyAggregates: "why")` ([one aggregate per transaction](#one-aggregate-per-transaction-manyaggregates));
  `forUpdate: true` reads the aggregate's row under an update lock before the load, and
  `forUpdate: s => s.Parts` the rows of that child collection — `UPDLOCK, HOLDLOCK` on SQL Server, `FOR UPDATE` on
  PostgreSQL, nothing more on SQLite, whose one writer serializes already — so a second operation on the same rows
  waits for the first to commit instead of being refused as stale. The reason is a constant, read where the entry is
  generated ([RASK172](diagnostics.md#rask172) says so when it is not). An operation a lambda cannot name —
  an aggregate that writes its own `Update(…)` beside the base's `Update(object)` makes `c => c.Update` a group of
  two (CS8917, CS1662) — is named by its entry's request instead: `b.Operation<GasRefundCase.UpdateRequest>(forUpdate: true)`,
  `b.Operation<Supply.MoveRequest>(manyAggregates: "why")`. A request
  names exactly one entry; the quick-fix on CS8917/CS1662 writes this form. In
  a static method of your own, `await id.Load(version, forUpdate: true)` does the same: generated on a typed id that
  one aggregate alone is keyed by, it loads the aggregate whole (`NotFound` when there is none, the
  stale-version refusal as `Find(id, version)`), and refuses a lock outside a `Db.Transaction`, which would hold
  nothing.
- **A job or an event handler, which read no version:** `await Supply.Update(id, details, parts)` — the same entry
  without the `version`, generated beside it for every aggregate — loads the aggregate as it now stands and
  runs the operation on that, its roles and rules asked as ever. It is the system actor's call (a rematch, an
  ingest), never a form's: a person changes what they read. An operation whose first parameter takes a number
  (`Book(int seats)`) gets none, since `Supply.Book(id, 3)` would read both ways — pass the version it loaded.
- **Inside the aggregate, a bare call is the method.** The entries are extension members, which a bare `Update(…)`
  written in `Supply` never reaches; `Supply.Update(id, version, …)` by the type's name is the entry, and saves
  another copy. An operation whose parameter is named `id`, `version` or `cancellationToken` gets no entry
  ([RASK171](diagnostics.md#rask171)).
- **Outside the aggregate, call the entry, not a context.** `db.Products.Add(Product.Place(…))` or `db.Update(product)`
  followed by `SaveChangesAsync()` writes the aggregate past its roles and its rules
  ([RASK133](diagnostics.md#rask133)); `await Product.Place(…)` and `await Product.Reprice(id, version, …)` are the
  same write through the aggregate, and a check that must go with it is a `Db.Transaction` around the operation.

### Who may write it

Who may write an aggregate is ASP.NET's own `[Authorize]` (`Microsoft.AspNetCore.Authorization`), as on a page or a
handler. On the aggregate it is the rule of **every write**; on a step or a factory, of that one, overriding the
aggregate's; `[AllowAnonymous]` opens one. Several `[Authorize]` must all be met, and the roles of one are any of them,
comma-separated. A catalog row every tenant reads but only an administrator changes says it once:

```csharp
[Authorize(Roles = Roles.Admin)]                    // Create, Update, Delete, every step, every save
public sealed partial class Supplier : Aggregate<SupplierId>
{
    public static Task<Supplier> Create(CreateRequest r) => Create<Supplier>(r);
    public void Update(UpdateRequest r) => base.Update(r);
    public new void Delete() => base.Delete();

    [Authorize(Roles = Roles.Customer)]             // …but a customer rates it
    public void Rate(Stars stars) { … }

    [Authorize(Roles = Roles.Owner)]                // …and only an owner deletes it
    protected override IAsyncEnumerable<Problem> Deleting() => AsyncEnumerable.Empty<Problem>();
}
```

| The write | The rule it asks |
|---|---|
| the generated entry `X.Create(…)` and a form over its request | the factory's (or `Creating()`'s), else the aggregate's |
| the generated entry `X.Create(rows)` | the same, for each row |
| an insert the app's own code makes: `Save()` of one it built, `X.Create(x)` | the aggregate's (not the factory's) |
| `X.Update(id, version, …)`, `X.Update(id, request)`, `X.Update(x, …)`, `X.Update(id, x => …)` | `Update`'s (or `Updating()`'s), else the aggregate's |
| `X.Delete(id, version)`, `X.Delete(x)`, `X.Delete(id)`, `x.Delete()` then `Save()` | `Deleting()`'s, else the aggregate's |
| a step's entry `X.Rate(id, version, …)` and a form over its request | the step's, else the aggregate's |
| `Save()` of an aggregate loaded by `X.Find(id)` and changed by its own methods | the aggregate's |

- **A factory's rule guards its entry.** `[Authorize(Roles = Roles.Admin)] public static Task<Fueling> Create(…)` refuses
  anyone else `Fueling.Create(…)` and its form — what a user calls. A job or an ingester runs with nobody signed in, so
  it creates through an opener of its own (`Fueling.Take(PumpRecord r)`) with no such rule; the aggregate's own `[Authorize]`, the rule of every write, is still asked. A step's rule works the same way: its entry
  asks it, a `Save()` after the step does not.
- **Inherited.** An `[Authorize]` on a class the aggregate derives from is its default; the aggregate's own wins over
  it. An interface cannot carry ASP.NET's `[Authorize]`, so a trait's default is an `AuthorizeAttribute` of the app's
  own that allows interfaces (`[AttributeUsage(AttributeTargets.Interface | AttributeTargets.Class)] sealed class
  CatalogOnly : AuthorizeAttribute;`).
- **Roles before anything is read.** A principal the roles do not admit is refused with a `Forbidden` before
  the row is loaded or anything is written.
- **A policy is asked of the aggregate.** `[Authorize(Policy = nameof(OwnsSupplier))]` is ASP.NET's resource-based
  authorization: `IAuthorizationService.AuthorizeAsync(user, supplier, policy)`, the supplier as it was loaded (a step,
  `Update`, a delete), as it was built (a factory), or as it is saved. Rask registers every
  `AuthorizationHandler<TRequirement>` and `AuthorizationHandler<TRequirement, TResource>` of the app, and a policy
  named after its requirement (made by its parameterless constructor), so nothing is registered by hand; a policy
  added by hand with `AddPolicy` still works, and one nothing registers is [RASK228](diagnostics.md#rask228).

```csharp
public sealed record OwnsSupplier : IAuthorizationRequirement;

public sealed class OwnsSupplierHandler : AuthorizationHandler<OwnsSupplier, Supplier>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, OwnsSupplier requirement, Supplier supplier)
    {
        if (supplier.OwnerId == User.Current?.Id) context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
```

- **Shown only to who may.** `Authorize(supplier, nameof(Supplier.Rate))[Ui.Button["Rate"]]` draws what is inside only
  for someone the write would let through — `Authorize<Supplier>(nameof(Supplier.Create))[…]` with no supplier yet,
  `Authorize(Roles.Admin)[…]` by roles alone — with `.NotSignedIn[…]`, `.Forbidden[…]` and `.Checking[…]` for the
  other outcomes; in code, `await Current.IsAuthorized(supplier, nameof(Supplier.Rate))`, or
  `principal.IsAuthorized(…)` for a principal in hand. They ask the very rule the write asks. A name no write of the
  aggregate takes is [RASK229](diagnostics.md#rask229).
- **An entry asks once.** The save an entry ends in does not ask again, so a step open to more than the aggregate's
  other writes (`Rate` above) stays open through its own entry — while `Find` → `Rate(…)` → `Save()` asks the
  aggregate's rule, as a save cannot tell which steps ran.
- **A dry run asks nothing.** `DryRun…` and a form's checks write nothing; the entry asks when it runs. A form over a
  write the roles do not admit is drawn with its controls disabled.
- **Not asked:** `BulkInsert` (a seed or a migration, [data-writes](data-writes.md#what-it-asks--and-what-it-does-not)),
  a row `FindOrCreate` makes of a shared aggregate, and the raw `DbContext`, which
  [RASK133](diagnostics.md#rask133) keeps out of app code.
- **A job has no principal**, so it is refused a write `[Authorize]` guards: run it as the user it acts for
  (`Current.UsePrincipal(…)`), or open the write it needs with `[AllowAnonymous]`.
- **On a method that is no write it is an error** — a question, `Save`, the `Deleting()` of an aggregate that cannot
  be deleted ([RASK214](diagnostics.md#rask214)).
- **The roles `Configure` named are gone.** `b.Operation(…, roles: …)`, `b.Writes(roles: …)`, `[WrittenBy]` and the
  generated `X.May…` no longer compile: say `[Authorize]` or `await Current.IsAuthorized(…)`. A second `b.Operation` argument given in place,
  where the roles once were, is [RASK227](diagnostics.md#rask227): name it `manyAggregates:`.

### Refusing an operation: a `Conflict` of its own

An operation that cannot go ahead throws a refusal of its own: a small sealed class deriving one of Rask's four
bases, each named by the HTTP status it answers — `Conflict` (409: the state says no), `NotFound` (404),
`Forbidden` (403) and `UnprocessableContent` (422: values under fields, which `Saving()` and a value object throw for
you). It says its `Sentence`; a form shows that above itself, a toast shows it on a click, an API caller gets it as
the problem's `detail`, and a test asserts the type.

```csharp
public void Ship(TrackingNumber tracking)
{
    if (Status != OrderStatus.Paid) throw new NotPaidYet(Status);
    (Status, Tracking) = (OrderStatus.Shipped, tracking);
}

public sealed class NotPaidYet(OrderStatus status) : Conflict
{
    public override string Sentence => $"A {status} order cannot ship.";
}

await Assert.ThrowsAsync<NotPaidYet>(() => Order.Ship(order, tracking));   // the test names what happened
```

- **The type is the name.** A refusal is named for what happened (`NotPaidYet`, `MonthClosed`), never for the step
  that refused, and a caller that wants to react to one catches that type. Rask's own are `Stale` (changed since it
  was read) and `InUse` (a delete `Deleting()` or a referencing row refuses), both `Conflict`s.
- **A value under a field is a rule, not a throw.** "An order ships after it is paid", about the date typed, is a
  `Problem.At(() => ShippedOn, …)` in `Saving()` or the value object's own rule: the form shows it under the field as it
  is typed, every problem at once ([what every save asks](#what-every-save-asks)).
- **Every problem of a step at once** is `UnprocessableContent.When(problems)`: it refuses with each `Problem` under its
  field, and lets the step go on when none holds. The step writes the problems as an `IEnumerable<Problem>` of its own,
  the way a `Saving()` does, and `throw UnprocessableContent.Of(problems)` is the same refusal for a step that has
  already decided:

  ```csharp
  public void Move(DateOnly from, DateOnly to)
  {
      UnprocessableContent.When(Problems(from, to));   // both problems at once, each under its field
      (From, To) = (from, to);
  }

  private IEnumerable<Problem> Problems(DateOnly from, DateOnly to)
  {
      if (to < from) yield return Problem.At(() => To, "To is before From.");
      if (from < Clock.Today) yield return Problem.At(() => From, "From is in the past.");
  }
  ```
- **A broken invariant is no refusal.** A refusal is for what the person at the screen can act on. A state the
  aggregate's own methods never let it reach is a programming error: throw `System.Diagnostics.UnreachableException`,
  which [RASK184](diagnostics.md#rask184) leaves alone, and it reaches the logs as the bug it is.
- **Nothing retries a refusal.** A job ends `Refused: <sentence>`, a durable handler is settled with it and logged, a
  migration's data step stops with it ([a refusal is shown](lifecycle.md#a-refusal-is-shown-conflict)).
- **Success says nothing.** An entry that went through returns; a page that wants a toast writes it after the await.
- A child row's own key, rather than its index, is `Problem.At(child)`'s to give, from a value object's rules.
- **A problem inside a list a value or an aggregate holds** names its path from the lambda, positions evaluated:
  `yield return Problem.At(() => LocalWells[i].Companies[j].DbId, Texts.NotThisPartners)` is under
  `LocalWells[2].Companies[0].DbId` — where the form shows that row's field. `Problem.At(member, …)` without a lambda
  keeps the member as written.

### Refusing in one line: `Conflict.When` and `UnprocessableContent.When`

A refusal that carries nothing but its sentence needs no class of its own. `Conflict.When(cond, sentence)` refuses the
request as a whole while `cond` holds, and lets the step go on otherwise; `UnprocessableContent.When(cond, () => field,
sentence)` refuses it under one field. Each is the refusal a thrown case is — nothing saved, a `409` or a `422` with
`errors`, the sentence above the form or under the field's input, a toast after a click — so the step reads as its rules:

```csharp
public void SetDays(DateOnly firstDay, DateOnly lastDay)
{
    Conflict.When(Closed, Texts.Closed);                                                     // the whole row: 409
    UnprocessableContent.When(lastDay < firstDay, () => lastDay, Texts.EndsBeforeStart);     // under LastDay: 422
    (FirstDay, LastDay) = (firstDay, lastDay);
}
```

- **The field is named as `Problem.At` names one.** A parameter or a local is capitalised (`() => lastDay` is
  `LastDay`, the field a [form over the operation](forms.md#an-entrys-request-and-uiformmodel) shows it under), a member keeps its
  name (`() => LastDay`), a row of a list is its path, positions evaluated (`() => parts[i].Quantity` is
  `Parts[2].Quantity`).
- **A `null` check narrows** as the `throw` did: both are `[DoesNotReturnIf(true)]`, so after
  `Conflict.When(vehicle is null, Texts.NoVehicle);` the compiler knows `vehicle` is set. A condition that declares a
  variable (`x is Foo f`) stays an `if` — only a `throw` leaves `f` assigned after it.
- **A test asserts the sentence**, since there is no type to name: `var refusal = await Assert.ThrowsAnyAsync<Conflict>(…);
  Assert.Equal(Texts.Closed, refusal.Sentence);`. A refusal a caller catches by its type (`catch (MonthClosed)`), or one
  that carries values (`NotPaidYet(status)`), stays a class.
- A blank sentence is a bug, refused with an `ArgumentException` even while the condition does not hold.
- [RASK373](diagnostics.md#rask373) points at `if (cond) throw new X();` over a class that says only its sentence, and
  its quick-fix (Fix all over the solution) writes the call and deletes the class once nothing uses it.

### Find, change, Save

When the change is the aggregate's own method, load it, call it, save it:

```csharp
var order = await Order.Find(id);     // NotFound when none: the not-found page and a 404, by itself
order.Ship("1Z999");
await order.Save();

await Order.Place("A-1001").Save();   // a new aggregate is inserted
```

It works the way Rails' and Laravel's models do: `Find` reads the row once and remembers what it read, and `Save()`
writes what changed since — it never reads the row again.

- **Read once.** `Find` loads the aggregate whole, through a context of its own, and hands it back detached with a
  snapshot of what it read. `Save()` compares with that snapshot and writes only the columns you changed — a column
  someone else changed meanwhile keeps their value — with no SELECT, however large the row. Every successful save
  takes a new snapshot, so the next `Save()` reads nothing either.
- **New is inserted with no read.** An aggregate your code made (`Order.Place(…)`, `new Order { … }`)
  and never saved is an INSERT. So an aggregate built — or deserialised — with the key of an EXISTING row is an
  insert too, refused by the key: `Find` it and change it instead.
- **Children are written by id.** A child you added is inserted, one you removed is deleted, one you changed is
  updated.
- **Changed underneath is refused, never written over.** The `Version` compared is the one `Find` read, so on an
  aggregate a save after someone else's — or after an archive, which bumps it — is refused with the
  whole-form `Stale` (a `Conflict`, 409). So is a save whose row, or a changed child's, has been deleted outright: nothing is
  silently re-inserted.
- **The domain is asked first** — the changed bare columns' limits, `Saving()`, `Creating()`, `Updating(changed)`, `Deleting()` — and a save
  it refuses is an `UnprocessableContent` (`Saving()`, `Creating()`, `Updating(changed)`) or an `InUse` (`Deleting()`) with nothing written, stamped or versioned
  ([what every save asks](#what-every-save-asks)).
- **The interceptors run** as for any write: times stamped, `Version` bumped, tenant checked, domain events
  published after the commit.
- **Nothing is held open.** `Find` takes no `db:` and returns the aggregate untracked, so it is safe to keep in a
  page field between `Find` and `Save`. Pass `db:` to `Save` to stage it in your own unit of work; its snapshot is
  taken when that context's `SaveChangesAsync` succeeds.
- **Delete what you found: `file.Delete(); await file.Save();`** — `var file = await QueuedFile.Find(id); if (file.Expired)
  { file.Delete(); await file.Save(); }`. `Delete()` marks it and the save deletes it, its `Deleting()` asked then.
  Like Rails' `record.destroy` and Laravel's `$model->delete()` it works from what `Find` read, with no
  read first: its row and its children are removed. The
  `Version` read is compared, so a row changed or deleted since is the same whole-form refusal; one never saved is
  `InvalidOperationException`. It takes `db:` like `Save`, and inside `Db.Transaction` it is written in the
  transaction — a rollback leaves the row and its children, and its events go out after the commit. The static
  `QueuedFile.Delete(id)` stays, and loads the row first.
- **Only to show it? Do not `Find` it.** A list, a detail page or a check reads the
  [read face](data.md#reading-the-read-face) (`Order.Where(…)`); an edit form is over `Order.UpdateRequest.Of(id)`, which reads it itself. `Find` is for changing
  the aggregate through its own methods.

`Order.Update(id, o => o.Ship("1Z999"))` does the same in one call when there is nothing to show in between.

### What every save asks

Every save — `Save()`, `Update(id, apply)`, an entry such as `Create(…)`, `Delete`, a `db:` context you save yourself — asks the
domain before anything is written. A rule is written once, on the aggregate, and holds however the row is changed:

```csharp
public sealed partial class Voyage : Aggregate<Guid>
{
    public static Task<Voyage> Create(CreateRequest r) => Create<Voyage>(r);
    public new void Delete() => base.Delete();

    private readonly List<Leg> _legs = [];

    public string Title { get; private set; } = "";      // a bare column: HasMaxLength(80) in Configure
    public bool Sealed { get; private set; }
    public IReadOnlyCollection<Leg> Legs => _legs;

    public void Seal() => Sealed = true;

    protected override async IAsyncEnumerable<Problem> Saving()          // every save: the aggregate's own rules, over its rows
    {
        if (Sealed && _legs.Count == 0) yield return Problem.At(Legs, "A sealed voyage needs a leg.");
    }

    protected override async IAsyncEnumerable<Problem> Creating()        // only a save that inserts it
    {
        if (Sealed) yield return Problem.At(() => Sealed, "A voyage is sealed after it is made.");
    }

    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)   // only a save that changes a stored one
    {
        if (changed.Has(() => Title) && Sealed)
            yield return Problem.At(() => Title, $"A sealed voyage keeps its title ({changed.Was(() => Title)}).");
    }

    protected override async IAsyncEnumerable<Problem> Deleting()        // a delete, in their place
    {
        if (Sealed) yield return Problem.Whole("A sealed voyage stays.");
    }
}
```

For every row the save adds or changes, in this order:

1. **Its bare columns** — a `string` or a `decimal` property with no value object around it, against what `Configure`
   says of its column: longer than `HasMaxLength(n)` is `Rules.TooLong(n)`, more digits before the point than
   `HasPrecision(p, s)` leaves is *"Enter at most p digits, s of them after the decimal point."*, and `null` in a NOT
   NULL text column is `Rules.Required`, each under the field. Every column of a new row, but of a stored row only the
   columns this save changes: a row stored before a limit was tightened still opens, and still saves for another
   field. Digits past the scale are not refused; the database rounds them as it stores. A value object's column is its
   value object's to say: it refused a bad value as it was made, so the save does not ask it again.
2. **Its hooks** — `Saving()` first, always; then `Creating()` when the save inserts the row, or `Updating(changed)`
   when it changes a stored one. The root's whenever anything in the aggregate changes, a removed row included, because
   a rule over the rows is the root's.

A deleted aggregate is asked its `Deleting()` instead. **The `-ing` hooks are the rules before a save, as the `-ed`
events (`VoyageCreated`, `VoyageUpdated`, `VoyageDeleted`) are what it did after.** They are overrides of Rask's bases —
`protected override async IAsyncEnumerable<Problem> Saving()` and the others — every problem yielded at once,
`Problem.At(member, "…")` or `Problem.Whole("…")`, so the aggregate needs no `partial` and nothing is found by name.
A rule asked on one path only goes in that path's hook, so no rule asks which path it is on.
**Why async, when a value object's `Rules()` is not:** a value object is pure — it knows only what it holds — while an
aggregate's rule may have to ask the store; one shape serves both, and a body that awaits nothing needs no `await`
(the compiler does not ask for one). One that awaits passes `Current.Cancellation`. **Whether a row
exists, is taken or is still referenced is the store's to say** — a value object saying `Unique<…>`, the foreign key's
own refusal for the rest — where no second save can slip between the question and the write; a
query in `Saving()` is for what cannot be said that way. A `Validate()` or `ValidateDelete()` found by its name is asked
no more: [RASK203](diagnostics.md#rask203), an error whose quick-fix makes it the override, its body kept (Fix all).
The old names `Rules()`, `ChangeRules()` and `DeletionRules()` on an aggregate or an entity are moved the same way, to
`Saving()`, `Updating(changed)` and `Deleting()`.

| The hook | Asked | On |
|---|---|---|
| `Saving()` | on every save that keeps the row, insert or change | an aggregate and each child entity |
| `Creating()` | after `Saving()`, only when the save inserts the row — an aggregate created, a child added | the same |
| `Updating(Changes changed)` | after `Saving()`, only when the save changes a stored row | the same |
| `Deleting()` | when the row goes: a delete, or a child the save lets go of | the same |

**What the save changes, told to `Updating(changed)`.** A rule that depends on the write — not on the state alone —
asks `changed`, which says what the save changes of the row:

| Asked of `changed` | Answers |
|---|---|
| `changed.Has(() => Quantity)` | whether the save changes that member |
| `changed.AnyExcept(() => HeldBy)`, `changed.AnyExcept(() => HeldBy, () => Lines)` | whether the save changes a member other than those |
| `changed.AnyExcept()` | whether the save changes anything |
| `changed.Was(() => Price)` | the value the member held before the save — ask `Has` first: a member the save leaves alone has no old value |

`IsNew` and `IsChanged(…)` are gone: a rule that was guarded by `if (IsNew)` goes in `Creating()`, one guarded by
`if (!IsNew)` in `Updating(changed)`, `IsChanged(() => X)` is `changed.Has(() => X)`, `IsChanged(except: () => X)` is
`changed.AnyExcept(() => X)` and `IsChanged()` is `changed.AnyExcept()`. RASK203's quick-fix does that mechanically;
[RASK230](diagnostics.md#rask230) is the error for an `IsNew` or `IsChanged` it cannot move.

A member is the row's own, written as `() => Member` (as `Problem.At(() => Title, …)` names one): a column,
a `BelongsTo` (`HeldBy`, not its column `HeldById`), a value object (`() => Total.Amount` asks about `Total`), or — of an
aggregate — a collection of children, changed when a row of it is added, changed or removed. A value set back to what
was read is no change; the key, `Version`, the stamps and the tenant are the save's own bookkeeping, never one.
`Was` reads a column or a value object, not a collection of children or a `BelongsTo`: those carry no old value, and
`Has` is what a rule asks of them. A child's `changed` names its own members.

What they refuse is ONE `UnprocessableContent` (422) — an `InUse` (409) for `Deleting()` — with every failure under the field a form over the entry names —
`Title`, `Legs`, `Legs[2].Port` — so a form that lets the exception through shows each message under its field. It is
asked first of every save step, so a refused save has been stamped and versioned by nothing: fix the value and
`Save()` again. A validation attribute or `IValidatableObject` on an aggregate is asked no more — it is the compile
error [RASK369](diagnostics.md#rask369) or [RASK370](diagnostics.md#rask370), whose quick-fixes move it into a value
object or `Saving()`. `BulkInsert` is not a
`Create`: it never asks `Create`'s roles, and its fast path (`SkipChangeTracking`) runs no interceptor, so it asks no
`Saving()` either ([what bulk insert asks](data-writes.md#what-it-asks--and-what-it-does-not)).

### A row closed by its parent: `LockedBy`

A delivery note of a closed period, a transaction of a filed return: the row stays as it was while the row it
belongs to says so. Declare it once in `Configure`, and every save holds to it — a page's, a job's, an import's:

```csharp
public static void Configure(EntityTypeBuilder<DeliveryNote> b) =>
    b.LockedBy(n => n.Period, (Period p) => p.Closed, Texts.PeriodClosed);

public static void Configure(EntityTypeBuilder<GasClaim> b) =>     // the words made from the parent
    b.LockedBy(c => c.Period, (Period p) => p.Closed, p => $"{p.Name} is closed.", LockRead.ForUpdate);
```

`n => n.Period` is the property holding the parent's key — a `BelongsTo<Period>`, a typed id, an `int`, a nullable one — and
`(Period p) => p.Closed` is translated to SQL, so it may reach further (`r => r.Filings.Any(f => f.UnfiledAt == null)`).
The save asks it with the rest of [what every save asks](#what-every-save-asks), one query per lock for all the rows
of the save:

- **The old and the new parent.** For a row the save adds, changes or deletes, the parent it was read with and the
  one it holds now are both read, so a row is moved neither out of a locked parent nor into one. A null key names no
  parent and locks nothing; a null set to a locked parent is refused.
- **A child's change locks through its root.** A line added to, changed on or removed from a note of a closed period
  is refused as the note would be: the aggregate is the unit the lock holds.
- **Under the parent field, or the whole row.** A new row, or one whose parent the save changes, is refused under
  that field (`Period`); any other write is refused about the row itself — the whole form for a root.
- **`LockRead.ForUpdate`** reads the parents with an update lock held to the end of the save — `UPDLOCK, HOLDLOCK` on
  SQL Server, `FOR UPDATE` on PostgreSQL, nothing on SQLite, whose one writer serializes the save already — so a
  "Close period" cannot slip in between the check and the write. The save runs in a transaction of its own when its
  caller opened none (inside `Db.Transaction`, it is that one). On a context whose execution strategy retries — Rask.SqlServer's
  and Rask.Postgres's by default — Rask's own writes (`order.Save()`, `X.Create`, `X.Update`, `X.Delete`, an operation's
  entry, an import) run the save inside the strategy with that transaction, so the locked read and the write commit
  together and a transient failure retries them together. A `SaveChanges` of your own on such a context opens none:
  put it in `Db.Transaction` for the lock to hold.

The parents are read past every query filter, so an archived closed period still holds its notes. A parent the
same save closes is judged as the database has it, before this save.

**Columns a lock lets through, and words for each write.** A filed return holds its transactions, but a claim may still
take one over by its refund columns; and "deleted" and "changed" want different sentences, which may name something
the parent holds:

```csharp
public static void Configure(EntityTypeBuilder<Transaction> b) =>
    b.LockedBy(t => t.RefundId, (Refund r) => r.Filings.Any(f => f.UnfiledAt == null),
            (r, write) => write.Kind == LockedWriteKind.Delete
                ? $"{r.Name} is filed at {r.Filings[0].Office}: it keeps its transactions."
                : $"{r.Name} is filed at {r.Filings[0].Office}: {write.Row.Litres} litres stay as filed.")
        .Except(t => t.RefundId, t => t.ForeignRefundId)    // a change to only these passes, under a filed refund too
        .Including(r => r.Filings);                         // loaded with each locked parent, for the words
```

- **`Except(columns)`** lets a change through when every column it touches is one of these — even the parent key, so a
  claim moves the transaction. An add, a delete, a change to any other column, and a change through a child are
  still refused.
- **The message `(parent, write)`** is told the write's `Kind` — `Add`, `Change`, `Delete` or `Move` (a new parent) —
  and its `Row`, as the save would write it.
- **`Including(p => p.Navigation)`** loads that navigation of each locked parent before the message reads it; without
  it the parent comes back as its own columns only.

### A row held by another aggregate: `HeldBy`

A transaction a filed gas-refund return claims stays as it was filed — but "filed" is the **return's** business state,
not the database's. So the held aggregate carries it as state of its own, changed only by its own steps, and its own
rules hold to it:

```csharp
public sealed partial class Transaction : Aggregate<TransactionId>
{
    public static Task<Transaction> Create(CreateRequest r) => Create<Transaction>(r);
    public new void Delete() => base.Delete();

    public decimal Litres { get; private set; }
    public BelongsTo<GasReturn>? HeldBy { get; private set; }

    public void Correct(decimal litres) => Litres = litres;
    public void HoldFor(GasReturnId filed) => HeldBy = filed;  // its own steps — and the only ones that touch HeldBy
    public void Release() => HeldBy = null;

    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
    {
        if (HeldBy is not null && changed.AnyExcept(() => HeldBy))
            yield return Problem.Whole("A filed return holds it: it cannot change.");
    }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        if (HeldBy is not null) yield return Problem.Whole("A filed return holds it: it cannot be deleted.");
    }

    // The return's step raises ReturnFiled; the transactions take hold in their own steps — another aggregate's
    // step, then its event, then this aggregate's own step, in a handler on the aggregate it changes.
    static Task On(ReturnFiled e) => Transaction.Where(t => e.Transactions.Contains(t.Id)).ForEach(t => t.HoldFor(e.Return));

    static Task On(ReturnWithdrawn e) => Transaction.Where(t => t.HeldBy == e.Return).ForEach(t => t.Release());
}
```

- **Every write holds to it**, whoever makes it — a page, a loader, a job: `Updating(changed)` refuses any change but
  `HoldFor`/`Release` themselves while the row is held, `Deleting()` refuses the delete, and a change through a
  child (`changed` counts `Lines`) is a change too.
- **A set write cannot skip it**: `X.UpdateWhere` on an aggregate that overrides `Saving()` or `Updating(changed)`, and `X.DeleteWhere` on
  one that overrides `Deleting()`, are refused and name the path that asks — `Where(…).ForEach(…)`, `Delete(id)`
  ([writes over many rows](data-writes.md#writes-over-many-rows)).
- **It reads as the domain says it**: `HeldBy` is a column a page can show and a query can filter
  (`Transaction.Where(t => t.HeldBy == null)`), with no join through the other aggregate's tables.
- **When to choose [`LockedBy`](#a-row-closed-by-its-parent-lockedby) instead**: the row's parent already says it
  (`Period.Closed`) and the lock must be read in the save's own transaction — a close racing a write. `LockedBy` is the
  parent shortcut the store enforces, `HeldBy` the general pattern: another aggregate's step, its event, this
  aggregate's own step.

### Behaviour-rich aggregates

An aggregate whose state moves through steps is the usual shape, not a special one. An order is placed, paid, shipped
or cancelled; an invoice is never deleted, it is voided, and a mistake is corrected by a credit note. Each step is an
operation, each refuses what it does not allow, and nothing else can change the aggregate:

```csharp
public enum OrderStatus { Placed, Paid, Shipped, Cancelled }

public sealed partial record OrderReference(string Value) : Text(Value, MaxLength: 40, Upper: true);
public sealed partial record TrackingNumber(string Value) : Text(Value, MaxLength: 60, Trim: true);

public sealed class Order : Aggregate<OrderId> // a factory, no Update or Delete opener: operations only
{
    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public OrderReference Reference { get; private set; }
    public OrderStatus Status { get; private set; }
    public TrackingNumber? Tracking { get; private set; }

    public static Task<Order> Place(OrderReference reference) =>                 // a public static returning the aggregate goes through the base Create: Order.Place(reference)
        Create<Order>(() => new Order { Reference = reference, Status = OrderStatus.Placed });

    public void Pay()
    {
        if (Status != OrderStatus.Placed) throw new WrongStatus(Status, "paid");
        Status = OrderStatus.Paid;
    }

    public void Ship(TrackingNumber tracking)
    {
        if (Status != OrderStatus.Paid) throw new WrongStatus(Status, "shipped");
        (Status, Tracking) = (OrderStatus.Shipped, tracking);
    }

    public void Cancel()
    {
        if (Status is not (OrderStatus.Placed or OrderStatus.Paid)) throw new WrongStatus(Status, "cancelled");
        Status = OrderStatus.Cancelled;
    }
}

public sealed class WrongStatus(OrderStatus status, string verb) : Conflict
{
    public override string Sentence => $"A {status} order cannot be {verb}.";
}
```

```csharp
var order = await Order.Place(OrderReference.Create("a-1001"));        // the factory decides what a new order is
await Order.Pay(order.Id, version);                                     // load whole, run the rule, save
await Order.Ship(order.Id, version, TrackingNumber.Create("1Z999"));    // a stale version is refused
```

A page binds each step to a form or a button — a form over `Order.ShipRequest` asks for the tracking number and shows
*A Placed order cannot ship.* at its top before anything is saved — and when a page shows the order between loading
and changing it, the same rules run through [`Find` and `Save`](#find-change-save).

- **Only the methods are callable.** The properties have private setters ([RASK084](diagnostics.md#rask084)), so
  nothing outside the aggregate sets `Status` without going through `Ship`. Each entry is one unit of work: the
  aggregate is loaded with its children, the method runs, the version is checked, and any events it
  [raises](#keeping-state-inside-the-aggregate) are saved in the same transaction.
- **A factory of its own and no `Update` opener mean nothing is mapped.** A [mapped `Create` or
  `Update`](#create-and-update-from-a-draft) sets each stored property directly, which is right for a category and
  wrong here: it could set `Status` without going through `Ship`. Writing `Place` instead of the `Create` opener, and
  leaving the `Update` opener out, means there is no `Update`. The forms of an aggregate like this are over its operations'
  requests ([an entry's request](forms.md#an-entrys-request-and-uiformmodel)).
- **No `Delete` opener means no `Delete`.** `Order.Delete(id)` is then a compile error. Retiring an order is `Cancel`,
  which keeps the row, its history and everything that refers to it.

### Time in the domain

Time in Rask is **always UTC**, and has one source: `Clock.Now`, now in UTC (a `DateTimeOffset` at offset 0).
`Clock.Today` is today's calendar day in the app's zone and `Clock.Zone` the zone itself
(`AddRask(timeZone: "Europe/Budapest")`, `c.TimeZone` on a `RaskApp`) — the zone people read time in, used only to
show a moment (`Format.Moment`, the `Ui` components), to take one in (`FromLocal`), and for a day. There is no
"wall-clock now". A test's `Clock.Fake(at: …)` freezes all of them, together with the audit stamps, the jobs' schedule
and `3.Days.Ago`; it freezes nothing that reads `DateTime.Now`.

```csharp
public void Stamp() => ModifiedAt = ModifiedMoment.Create(Clock.Now.UtcDateTime);   // not DateTime.Now
public string Shown => Format.Moment(ModifiedAt);                                   // not .ToLocalTime()
```

`DateTime.Now`, `Today`, `UtcNow`, `DateTimeOffset.Now`/`UtcNow` and `.ToLocalTime()` in domain code are
[RASK140](diagnostics.md#rask140), whose quick-fix writes the `Clock` read of the same type.

#### Moment and Day

There is one way to hold time in the domain: **a `Moment` for an instant** — when something happened, stored as UTC
on every database — **and a `Day` for a calendar day** — a due date, a birthday, a day a price list starts, with no
time of day and no zone. An aggregate, an entity, a value object, a domain event or a read model holds no bare
`DateTime` or `DateTimeOffset`.

Both are held as they are — `public Moment SignedAt { get; }`, `Moment.Now`, `new Moment(at)`, `public Day DueOn { get; }`,
`new Day(date)` — and an app names its own after what they are, with the rules its domain says:

```csharp
public sealed partial record FuelingMoment(DateTime Value) : Moment(Value, NotAfterNow: true);
public sealed partial record DueDay(DateOnly Value) : Day(Value);

public FuelingMoment FueledAt { get; private set; }
public DueDay Due { get; private set; }
public Moment SignedAt { get; private set; }   // no rules of its own: a Moment as it is
```

Every one has the same members — `Create`, `TryCreate`, `Parse`, `FromLocal` (a moment's), `Check`, ordering — and is
stored and sent the same way. The build writes them into the `partial` record, so one of the app's own that declares a
`Parse` (or a `TryParse`) itself hides `Moment`'s and gets the compiler's CS0108: mark it `new` (`public static new
FuelingMoment Parse(string text)`), or drop it and use the one the build writes: a `Moment` is the UTC instant (`timestamptz` on PostgreSQL, `datetime2` on SQL Server),
a `Day` a `date`. It is called a moment, not a timestamp, because SQL Server's `timestamp` is a row version and
PostgreSQL's `timestamp` is a wall-clock time without a zone.

**A moment is UTC; local time is for people and devices only.** Compute with `.Utc` (`b.At.Utc - a.At.Utc`, `<`, `>`),
group by `.Day` (the day in `Clock.Zone`), show with `Format.Moment(m)` / `Format.Day(m)`, and send a device its local
time with `.LocalIn(zone)`. A `Ui.DayAndTime` or `Ui.DatetimePicker` bound to a moment (or a UTC `DateTime`) shows it
in `Clock.Zone` and turns what is typed back into UTC by the rule below; an Excel export (`Rask.Xlsx`) writes a UTC
`DateTime` or `DateTimeOffset` cell in `Clock.Zone` too, the reader's view.

**A wall-clock time from outside becomes a moment where it comes in.** A pump, a tachograph or a CSV that writes its
local time without an offset is read at the boundary and made an instant there, never kept as it was written:

```csharp
var at = FuelingMoment.FromLocal(reading.LocalTime, pumpZone);   // the pump's own zone
var here = FuelingMoment.FromLocal(row.Time);                    // the app's, Clock.Zone
```

`FromLocal` follows one fixed rule for the two hours a year a wall time is not one instant — the rule SQL Server's
`AT TIME ZONE` follows, so a conversion done in SQL agrees with the app:

| Wall time | In Europe/Budapest | Becomes |
|---|---|---|
| shown twice, when summer time ends | `2026-10-25 02:30` | its **first** occurrence, still in summer time: `00:30Z` |
| skipped, when summer time begins | `2026-03-29 02:30` | **moved forward** by the jump: `03:30+02:00`, `01:30Z` |

The first occurrence is the earlier instant, so a reading made then is never later than it was. A moment made from
its instant — a UTC `DateTime`, a text with `Z` or an offset, a row read back — keeps it exactly, either side of the
change: the two `02:30`s of an October night are two moments, ordered as they happened.

Going back out: `.Utc` is the instant, `.Day` its day in `Clock.Zone`, `Format.Moment(m)` what a person reads, and
`.LocalIn(zone)` the wall clock of a zone — what a device that keeps its own local time is sent. `ToString()` writes the
instant as ISO 8601 with its `Z` (`2026-10-25T00:30:00Z`), which `Parse` reads back; `Parse` of a text without an
offset reads it on the clocks of `Clock.Zone`, as `FromLocal` does.

**On the wire and in JSON a moment is its instant.** The generated CQRS codec, the API client and System.Text.Json
(a job's stored command, an outbox message, persisted state, an API body) all write it as the UTC instant with its
`Z` — `"2026-10-25T00:30:00Z"` — so both `02:30`s of that October night arrive as the
moments they were. The value object generator gives `Moment` and each record declared from it its own
`[JsonConverter]` for that (System.Text.Json reads none off a base type); one the record names itself wins. Read, a
text with `Z` or an offset is the instant it names, and one without is the form written before moments travelled as
instants (a job stored then), a wall-clock time of `Clock.Zone`, read so. The object an older System.Text.Json wrote,
`{"value":…,"instant":…}`, is still read for one release, through its instant. What the UI shows — a picker, `Format.Moment` — is in `Clock.Zone`.

**Rask obeys the same rule.** The stamps it writes on every entity — `CreatedAt`, `UpdatedAt`, `ArchivedAt` — and the
times of its own tables (a job's `RunAt`, a session's `ExpiresAt`) are a `Moment`, held as it is:
`order.CreatedAt.Utc`, `order.CreatedAt.Day`, `Moment.Now`. An app's own moments derive from it, with the bounds its
domain says.

### Services stay outside the domain

The domain decides from the state it holds and what its caller hands it. A service it would need — a price list, an
exchange rate, the mail sender — is the caller's to use: pass what it answered into the operation
(`order.Price(sku, prices.Of(sku))`), or raise a [domain event](#keeping-state-inside-the-aggregate) and let its
handler use the service. `Current.Service<T>()` inside an aggregate, an entity or a value object is
[RASK141](diagnostics.md#rask141).

### Keeping state inside the aggregate

State changes only through the aggregate's own methods, which keeps its invariants and its domain events in one
place. The build holds that line:

- **No public setters** ([RASK084](diagnostics.md#rask084), an error). A public `set`, a hand-written public
  `init` or a public mutable field on an aggregate, an entity (or an abstract base the app puts between them) or a
  value object one of them holds is refused, with a lightbulb that makes it `private`. EF Core and the generated
  writes both work through private setters. A positional record's parameters are exempt, so
  `record Weight(decimal Value, string Unit)` is never reported.
- **No mutable collections of entities** ([RASK085](diagnostics.md#rask085)). A navigation to many
  entities is exposed read-only, over a private field EF Core maps, and changed through a method. The
  lightbulb rewrites it:

```csharp
public sealed class Order : Aggregate<Guid>
{
    private readonly List<OrderLine> _lines = [];

    public IReadOnlyCollection<OrderLine> Lines => _lines;

    public void AddLine(Guid productId, int quantity) => _lines.Add(OrderLine.For(productId, quantity));
}

public sealed class OrderLine : Entity<Guid>
{
    public Guid ProductId { get; private set; }
    public int Quantity { get; private set; }

    public static OrderLine For(Guid productId, int quantity) =>
        new() { ProductId = productId, Quantity = quantity };
}
```

**Rask gives the key where the entity is built.** Rask.Data's key convention leaves an integer key (or a typed id over one) to the database's identity and
marks every other key never generated; a `Guid` key, or a typed id over one, is given when the entity is constructed,
so its factory writes no `Id`. That is what lets a child with an id of its own be added
to a loaded aggregate and saved as an insert. An entity added with its key still at the default is refused at
the save, by name, rather than inserted with an empty key. A key you configured yourself
(`ValueGeneratedOnAdd()`, a database default) is left as you set it, and an integer key you marked
`ValueGeneratedNever()` is yours to assign like the rest: `0` is refused, and the aggregate takes its key
[in `Create(id, …)`](#create-and-update-from-a-draft).

**One aggregate refers to another by id.** `Order` holds a `Guid ProductId`, not a `Product`: each aggregate is
loaded and saved on its own, and a change that spans two follows from an event — or, as [the last resort](#changing-two-aggregates-together--the-last-resort), is saved with it in one transaction.

### Domain events

Two kinds of event say what happened to an aggregate, and one shape hears them all.

**Automatic — the lifecycle.** Every aggregate `X` has three events generated beside it, raised by every save that
writes it — a generated entry, Find → change → `Save`, a form, a dialog, `db.Remove(x)` — after its rules passed, stored
and published with the save, never on a rollback:

| Event | Raised when | Carries |
|---|---|---|
| `XCreated(XId Id)` | a save inserts it | its id — the store's own, when the store makes the key |
| `XUpdated(XId Id, Changes<X> Changed)` | a save really changes it — a member's value, or a child added, removed or changed | what changed, and what it was |
| `XDeleted(XId Id, XRead Was)` | a save deletes it | its row as it was: columns, value objects, children |

```csharp
static Task On(SupplyUpdated e) =>
    e.Changed.Has(s => s.InvoiceNumber)                       // what changed…
        ? Ledger.Rebook(e.Id, from: e.Changed.Was(s => s.InvoiceNumber))   // …and what it was
        : Task.CompletedTask;
```

- **Published only when something hears it.** The build knows every `On(E)` of the app and of what it references; a
  lifecycle event nothing handles is never made, never stored, and costs a save nothing.
- **`XUpdated` only for a real change.** A save that writes the same values, or only its own bookkeeping (version, stamps,
  tenant), raises none. `Changed.Has(s => s.Lines)` is true when a line was added, removed or changed; `Changed.Was(…)`
  reads a column, a value object or a collection of values as it was — a child collection carries no old value.
- **A bulk `ExecuteUpdate`/`ExecuteDelete` raises nothing**: no row is loaded, so nothing is known to have changed. A
  prune of an aggregate whose `XDeleted` is heard is refused at boot for that reason.
- **The names are the app's to take**: a type the app declares as `XCreated` keeps the name, and that one is not
  generated ([RASK202](diagnostics.md#rask202)).

**Custom — a business fact.** What the domain means is said by the aggregate, with `Raise(…)` inside an operation —
`Raise(new SupplyClosed(Id))` — under its own name, carrying the id and the small facts a handler needs, never the
aggregate itself ([RASK212](diagnostics.md#rask212)). An event a factory raises reads the id as it is then, so key the
aggregate [on the client](#choosing-the-key-a-typed-id-over-a-guid): a store-generated key is still `0` there
([RASK145](diagnostics.md#rask145)); `XCreated` waits for the store's key by itself.

**Hearing one — `On(E e)`, wherever it belongs:**

```csharp
public sealed class Tank : Aggregate<TankId>
{
    static Task On(SupplyCreated e) => Tank.Refill(e.Id);            // changes THIS aggregate, through its entry
}

public static class SupplyMail                                       // side effects: a plain static class
{
    static Task On(SupplyClosed e, IMailer mail) => mail.Send(…);    // services are parameters, resolved per call

    [Job(Lane = "nav")]                                              // long work: a job
    static Task On(SupplyDeleted e, INav nav, CancellationToken ct) => nav.Revoke(e.Id, ct);

    [Immediate]                                                      // in memory, after the commit
    static Task On(SupplyUpdated e, IPriceCache cache) => cache.Forget(e.Id);
}

public sealed partial class SupplyList : Component
{
    void On(SupplyClosed e) => StateHasChanged();                    // every open page that has it mounted
}
```

- **Durable by default.** A `static Task On(E e, …)` on an aggregate or a static class gets an [outbox](outbox.md) row in
  the transaction that raised `E`, and runs from there after the commit in a transaction of its own — exactly once for
  the database (the inbox), retried with backoff, dead-lettered and replayed from the dashboard; events of one aggregate
  reach it in the order raised. A call outside the database names `e`'s `DurableEvent.Current.MessageId` as its
  idempotency key.
- **`[Immediate]`** runs it in memory straight after the commit, for what can be rebuilt — a cache, a counter. It is
  lost if the process stops in between.
- **`[Job(Lane = …, TenantLane = …, LaneOf = …, UnlessWaiting = …, Uninterruptible = …)]`** hands it to a
  [job](jobs.md#an-event-handler-as-a-job): an import, a pull from a partner.
- **On a component**, an instance `On(E e)` (returning `void` or `Task`) is heard by every open page that has the
  component mounted, in that page's session.
- **On an aggregate it changes that aggregate**, through its entry, without a version (the aggregate as it now stands);
  another aggregate is changed by its own entry or `X.Where(where).ForEach(x => x.Step(…))`, never by a method called on
  an instance the handler loaded ([RASK205](diagnostics.md#rask205)). Write it so a second run is harmless.
- Its shape is checked at build ([RASK179](diagnostics.md#rask179)). `IEventHandler<T>`, `IDurableHandler<T>` and the
  `OnDelete()` hook are retired: a handler is `static Task On(E e, …)`, and a delete is heard as `On(XDeleted e)`.
- **State made *from* rows** — a running number, a total another table keeps — is declared rather than handled: a
  [`Projects(…)`](#declared-projections-projects) raises the event in the save that changed the rows, and
  [`Numbered(…)`](data-writes.md#a-running-number) keeps a running number with no event at all.
- **Live pages refresh by themselves**: a save of an aggregate a live query reads refetches it on every page reading it
  ([staying fresh](query.md#a-query)) — nothing to declare.
- **In a test**, `using var events = Events.Fake();` records what the saves raised — every lifecycle event too, heard or
  not — `events.Raised<SupplyClosed>().Once()`, and `await Events.Deliver()` runs the handlers, the durable ones inline
  ([testing](testing.md#asserting-what-was-published-eventsfake)).

**Compared:**

| | Rails | Laravel | Rask |
|---|---|---|---|
| lifecycle | callbacks `after_create/update/destroy` | model events `created/updated/deleted` | generated `XCreated`/`XUpdated`/`XDeleted` |
| custom | Wisper / RES gems | `event(new X)` | `Raise(new X(Id))` in an operation |
| subscribe | callbacks / subscribers | Listener, Observer, Subscriber (auto-discovered) | `static On(E, services)` anywhere |
| delivery | `after_commit` + job (can be lost) | `ShouldDispatchAfterCommit` + `ShouldQueue` (can be lost) | outbox, never lost |
| dedup / order | none | none | inbox by default, per-aggregate order |
| what changed | `saved_change_to_x?` | `wasChanged('x')` | `e.Changed.Has(s => s.X)` / `Was(…)` |
| live UI | Turbo `broadcasts_refreshes` | Echo broadcasting | automatic from the saves |
| test | `assert_enqueued_jobs` | `Event::fake` | `Events.Fake()` / `Events.Deliver()` |

## Forms over an aggregate's entries

**An entry's request.** Every entry of an aggregate declared `partial` — generated or written — has a request nested in
it, a member per parameter, and an overload that takes it: `Company.CreateRequest` → `Company.Create(request)`,
`Company.UpdateRequest` → `Company.Update(id, request)`, `Supply.DistributeRequest` → `Supply.Distribute(id, request)`.
`await Company.UpdateRequest.Of(id)` reads one off the stored record — each member from the property of its name, the
rest left empty, the version along, so a save made since of anything it holds is
[refused](forms.md#a-request-whose-record-was-saved-meanwhile) — and the entry refuses it exactly as it refuses its parameters, each refusal under
the member it names. A required number or id is a plain member held empty until set, and refused as required while
it is. That is what `Ui.Form.Model(…)` binds ([an entry's request and `Ui.Form.Model`](forms.md#an-entrys-request-and-uiformmodel)).

A form writes through an entry, and its fields are the members of that entry's request: what `Create` takes, empty; what
`Update` takes, filled from the stored product. The layout is the page's own markup — which fields, in what order, under which labels — and two forms
that ask for different things are two entries: a second `Create` overload, a step of their own.

```csharp
public sealed partial class Product : Aggregate<ProductId>
{
    public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
    public void Update(UpdateRequest r) => base.Update(r);
    public new void Delete() => base.Delete();

    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public ProductName Name { get; private set; } = null!;    // record ProductName(string Value) : Text(Value, MaxLength: 80)
    public Money Price { get; private set; }
    public string? Notes { get; private set; }
}
```

`Product` writes neither a `Create` nor an `Update`, so it gets both, [generated from what it
stores](#create-and-update-from-a-draft): `Product.Create(request)` and `Product.Update(id, version, request)`. A
create page binds the first:

```csharp
[Route("/products/create"), Over<ProductsPage>]
public sealed partial class ProductCreate : Component
{
    private readonly Product.CreateRequest Model = new();

    protected override Component Render() =>
        Ui.Dialog.Flyout()[
            Ui.Form.Model(Model).OnSubmit(r => Product.Create(r))[r => [
                Ui.Input.Bind(() => r.Name).Label("Name"),
                Ui.Input.Bind(() => r.Price).Label("Price"),
                Ui.Textarea.Bind(() => r.Notes).Label("Notes"),
                Ui.Button.Submit["Create"],
            ]]
        ];
}
```

An edit page binds the second, with the route's id — the fields start from the stored product, each read off the
property of its name, and the version it was read at rides along, so a save since of anything the form holds is refused:

```csharp
[Route("/products/{Id}/update"), Over<ProductsPage>]
public sealed partial class ProductUpdate : Component
{
    public ProductId Id { get; set; }

    private Query<Product.UpdateRequest> Model => Query(() => Product.UpdateRequest.Of(Id));

    protected override Component Render() =>
        Ui.Dialog.Flyout()[
            Ui.Form.Model(Model).OnSubmit(r => Product.Update(Id, r))[r => [
                Ui.Input.Bind(() => r.Name).Label("Name"),
                Ui.Input.Bind(() => r.Price).Label("Price"),
                Ui.Textarea.Bind(() => r.Notes).Label("Notes"),
                Ui.Button.Submit["Save"],
            ]]
        ];
}
```

- **The fields are generated, the layout is not.** The request — one member per parameter, a value object of one
  value held as that value, one of several values as a group (`r.Address.City`; Rask's `Money` and `Pricing` are one field each), a list of rows as rows
  (`r.Wheels[i].Pressure`, `r.Wheels.Add(new())`), a `BelongsTo` as the id a select picks — is a type Rask
  nests in the aggregate; what the page shows is markup the page writes.
- **Different forms, different entries.** A short "quick add" and a full create are two public `Create(…)`
  openers, each with its form ([several `Create`s](#crud-names-create-update-delete)); a form that edits one part is
  a step of its own (`Rename(…)`, `Reprice(…)`), whose form is over `Product.RepriceRequest`.
- **What the form must not carry is a parameter, or a step before the save.** The signed-in user, a parent from the
  route: `Create(ProjectId project, string title)` takes it as a parameter the page fills (`Model.Project = ProjectId`),
  never a field the reader edits; or the page calls a step on the aggregate in hand.
- **Every rule is the aggregate's.** As a field is committed, its value object's rules and the entry's dry run — the
  bare columns' limits, `Saving()`, `Unique`, the same-tenant reference check — are asked, each refusal under its field; on submit the
  entry runs, and a refusal is shown the same way. Nothing is checked twice by different code.

### What a form over an entry asks by itself

A form over an entry asks what the entry would ask, with nothing written on the form: each value object as its field
is committed, then the entry's dry run — the rules every save asks and the store's own.

```csharp
public sealed partial record DestinationName(string Value) : Text(Value, MinLength: 2, MaxLength: 255), Unique<Tenant>;

public sealed partial class Destination : Aggregate<DestinationId>
{
    public static Task<Destination> Create(CreateRequest r) => Create<Destination>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    public DestinationName Name { get; private set; }   // one index over (Name, TenantId)
}

Ui.Form.Model(Model).OnSubmit(r => Destination.Create(r))[r => [
    Ui.Input.Bind(() => r.Name),              // both rules, no step
    Ui.Button.Submit["Save"],
]]
```

**The value object's own rules.** A parameter whose value object holds ONE value and is
[declared from a base record](#declared-from-a-base-record) — `Text`, `Number`, `Integer`, `Day` or `Moment`, its base's
arguments and any `Rules()` of its own, or `: Value` with ONE positional member (`record Rank(int Value) : Value`) and
its `Rules()` — is a field of that value, made through the value object's `Create` as the field is committed, every
refusal under the field. The control is told what the value object declares (`maxlength`, `min`, the input's type)
through its generated `__Field`, so the form and the constructor cannot drift. A `public static Validate` on a value
object an aggregate holds is never asked — the build says so ([RASK132](diagnostics.md#rask132)) rather than let it
look like a rule that passed.

**A value object of several values is a group.** `Range`, or `record Opening(DateOnly? Date, decimal? Quantity) : Value`
with its own `Rules()`, is one field per member — `r.Opening.Date`, `r.Opening.Quantity` — made through its `Create`
with what the group holds, each `Problem` under the member it names: `Problem.At(Quantity, "Both or neither.")` is
under `Opening.Quantity` as the field is left, not only on save. A member it may not lack is required under its own
path; a nullable one (`Opening? opening`) left wholly empty is handed over as `null`, nothing in it required until one
is filled. A `Range` is one field: `Ui.Field.Bind(() => f.Km)` draws both ends under one label.

**Required follows the parameter's type.** No attribute is needed:

- a non-nullable **value object** (`DestinationName name`) is required: a text one is asked about `""` and `Text`
  answers that it is required, in the reader's language; one over a number or a day says the one sentence below
- a `Text` declared `Required: false` is not: an empty field is the value `""`
- a **nullable** value object (`DestinationName? alias`, a one-value struct as `NormPercent? discount`) is optional:
  an empty field (text: only blanks) is not put to the rule and is handed over as `null`
- a non-nullable **number, day, enum or id** (`int axles`, `DateOnly built`, `VehicleId vehicle`) is held empty until
  one is typed — never a `0` nobody chose — and refused as required when left so; a `bool` is never empty
- a plain **`string`** is the entry's to refuse — a NOT NULL column the save checks, or a `Conflict` the factory
  throws — told by the dry run under its field

The one sentence is the strings catalog's `ValidationRequired` — *This field is required.*, with the kit's built-in
translations — so it follows the reader's language, and [a catalog of your own](localization.md) can reword it. A
control bound to a field the form requires says `aria-required="true"`
([how a control knows](forms-validation.md#how-a-control-knows-a-field-is-required)). Nothing switches them off.

**The entry's dry run.** Once every field makes its value, the entry is tried (`Destination.DryRunCreate(…)`, nothing
written) as each field is committed and again on submit, and what it would be refused for is shown under its field —
a `Conflict` the step throws, the bare columns' limits and `Saving()` that
[every save asks](#what-every-save-asks), and what only the store refuses: a name a unique value finds taken,
an id no row of the tenant's has (the reference check). A field typed into is committed as it is left, unless it says
`.Live()`, `.Debounce(…)` or `.Defer()` ([bind timing](forms.md#bind-timing)).

**The aggregate's unique rules.** Hold the value as a value object saying [`Unique<…>`](data.md#unique-values): an index
declared in a helper method or an `IEntityTypeConfiguration`, a plain `IsUnique()`, and one on a row inside an aggregate
without the type are enforced by the save and not asked beforehand. The sentence shows under the field:

- over **exactly the index's columns**: a `Unique<Tenant>` value about the current tenant's rows — the tenant is the
  one in flight, never the form's to say — and a `Unique` value about **every tenant's rows**
  ([an index is what you write](multi-tenancy.md#an-index-is-what-you-write))
- an edit form does not collide with **the row it was filled from**: its dry run runs over that stored aggregate, as
  its save does
- the same indexes are asked as [by a dry run](data.md#the-database-decides-a-save-asks-nothing-first): an index
  filter other than its own columns being `NOT NULL` is skipped

It is a courtesy, never the rule: two people can pass it at the same moment, and the save — the index itself, which a
save never pre-queries — still refuses the second, shown the same way. A model you write
by hand ([`Form.Model(…)`](forms.md#binding-a-data-model)) gets none of this — write the rule on the field
(`.Validate(…)`) and let the save report the index.

**Attributes.** A field is told what its display attributes say — on the parameter of a written `Create` or step, and
on the property a [generated `Create` or `Update`](#create-and-update-from-a-draft) made the parameter from. A rule is
never an attribute: a validation attribute or `[DataType]` is [RASK369](diagnostics.md#rask369), and its quick-fix
moves the rule into a value object.

| Attribute | The form's control | Every save — so the entry and its dry run | The column |
| --- | --- | --- | --- |
| `[Editable(false)]` | a read-only input, which wires no write | – | – |
| `[UIHint]` | the kit control `Ui.Field.Bind` draws where one fits (`FieldHints.Switch`, `FieldHints.RadioGroup`, `FieldHints.MultilineText`) | – | – |
| `[Display]` | the label (`Name`), help text (`Description`) and placeholder (`Prompt`) `Ui.Field.Bind` and a `Ui.Field` holding a bound control draw — a `.Label(…)` still wins | the name a [missing reference](data.md#what-a-missing-reference-says) is called by | – |

**One name, written once.** `[Display(Name = "Jármű")]` on the parameter — else on the aggregate property of its name,
which the entry writes (`VehicleId vehicle` → `Vehicle`) — is copied onto the form's field, so
`Ui.Field.Bind(() => f.Vehicle)` is labelled "Jármű" with no `.Label(…)`, an id
that names no row says "Nincs ilyen jármű.", and the read face's column (`VehicleId` for a `BelongsTo<Vehicle>`) is
headed by it. A row's member and a value object's member are named by their own `[Display]` the same way. Rask's own
field messages ("This field is required.", a value object's refusals, a store rule's sentence) name no field: they are
shown under it.

`[Editable(false)]` keeps the reader from changing the field; it does not stop the aggregate's own method from changing
the property. The read face (`ProductRead`) carries `[Display]`, `[DisplayFormat]` and `[ScaffoldColumn]` from the
aggregate's property — a `BelongsTo`'s onto its key column — so a list's columns are named, written and shown as the property says
([ui-kit — columns from the row's members](ui-kit.md#columns-from-the-rows-members)).

### Moving off `IHasForm`

`IHasForm`, `IHasCreateForm` and `IHasUpdateForm` made a form model of every property an aggregate stored —
`ProductModel`, `Product.Create(model)`, `Product.Update(id, model)`, `Product.Model(id)`, `product.ToModel()`. They
make nothing now ([RASK207](diagnostics.md#rask207), whose quick-fix takes the trait off; an edit is the `Update` and `Create` openers):

| Before | After |
|---|---|
| `class Product : Aggregate<ProductId>, IHasForm` | `partial class Product : Aggregate<ProductId>` with `public static Task<Product> Create(CreateRequest r) => Create<Product>(r);` and `public void Update(UpdateRequest r) => base.Update(r);` — a Create and an Update mapped from what it stores |
| `private readonly ProductModel _p = new(); Form.Model(_p).OnSubmit(p => Product.Create(p))` | `private readonly Product.CreateRequest _p = new(); Form.Model(_p).OnSubmit(r => Product.Create(r))` |
| `_p = await Product.Model(id); Form.Model(_p).OnSubmit(p => Product.Update(id, p))` | `Query<Product.UpdateRequest> Model => Query(() => Product.UpdateRequest.Of(Id)); Form.Model(Model).OnSubmit(r => Product.Update(Id, r))` |
| `Product.Create(model, p => p.AssignTo(user))` | a parameter of a written `Create(…, UserId owner)`, or a step before `Save()` |
| `partial class ProductModel { public bool Notify { get; set; } }` | a parameter of a written `Create(…, bool notify)` / `Update(…)` |
| a command carrying `ProductModel` | a command carrying what the entry takes, its handler calling the entry |
| `Test.FormShows(new ProductModel { … })` | `Test.FormShows(new Product.CreateRequest { … })` or the entry itself |

## What a table carries

### Choosing what a table carries

A table carries what the class says. Each trait is a marker interface beside the base, read like a sentence —
`Company : Aggregate<CompanyId>, IBelongsTo<Tenant>` — with nothing to implement: the build reads it. The stamps are
not markers but properties the class declares ([below](#timestamps-by-declaration)). And every aggregate has a
`Version`, whatever it says ([below](#the-version-on-every-aggregate)). An aggregate that says nothing —
`Aggregate<Guid>` — has no timestamps, no entry `Update` and no `Delete`: its own columns, its `Version`, its read
face, the operations it opens, `X.Update(id, x => …)`, and [`Find` and `Save`](#find-change-save).

| the class says | what the table gets |
|---|---|
| `public Moment CreatedAt { get; }` / `UpdatedAt` | the column, stamped on save — [below](#timestamps-by-declaration) |
| `IBelongsTo<Tenant>` | a `TenantId` in the tenant's key type, a filter, a stamp and a foreign key to the tenant — see [Multi-tenancy](multi-tenancy.md). Its children belong to the same tenant at any depth; an aggregate that names a tenant's row says it too ([RASK238](diagnostics.md#rask238)). One read past the tenant is `X.Across("why")` ([one read across tenants](multi-tenancy.md#one-read-across-tenants-xacrossreason)) |

Archiving is no trait: the class declares `public Moment? ArchivedAt { get; }` and opens `Archive()` / `Restore()` — see [Archiving](#archiving-archivedat).

`IBelongsTo<Tenant>` names the app's tenant aggregate, the one that says `ITenant`, and the table keeps the tenant in
that aggregate's key: a `Guid?` for a `Guid` (or `string`) tenant, an `int?` or a `long?` for a numbered one, the
typed id for a typed one. The operations are not traits: `Create`, `Update` and `Delete` are each a public one-liner the aggregate writes
([above](#create-and-update-from-a-draft)). Without the `Delete` opener there is no `Delete` at all — calling it is a
compile error, and the editor and the row menu offer none — which is what a [behaviour-rich aggregate](#behaviour-rich-aggregates) wants.

```csharp
public sealed partial class Product : Aggregate<Guid>      // what rask new scaffolds
{
    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }
    public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
    public void Update(UpdateRequest r) => base.Update(r);
    public new void Delete() => base.Delete();                 // the row is removed
}

public sealed class Order : Aggregate<Guid>                // archive instead: the row is kept, read-only
{
    public Moment? ArchivedAt { get; }
    public new void Archive() => base.Archive();
    public new void Restore() => base.Restore();
}
public sealed class Invoice : Aggregate<Guid> { }   // behaviour-rich: no Update, no Delete
public sealed class Reading : Aggregate<Guid> { public Moment CreatedAt { get; } }   // append-only: no UpdatedAt
```

What the table does not carry, the generated types do not either. A `Reading` like the one above has
`CreatedAt` on its read face and nothing else of the framework's but its `Version`:
`Reading.OrderBy(r => r.UpdatedAt)` is a compile error, not a query that fails. `ArchivedAt` is on a read face
only for a table that declares one.

A child `Entity` declares only its stamps — `OrderLine : Entity<Guid>` with `CreatedAt` and `UpdatedAt` declared — and
may declare an `ArchivedAt` as an aggregate does. Tenancy, the version, the delete and the
entries are the aggregate's. A trait the class cannot carry is [RASK146](diagnostics.md#rask146), an error: an
aggregate's trait on a child, or `IBelongsTo<T>` of an aggregate other than the one that says `ITenant`.

#### The version on every aggregate

Every aggregate has a `Version`, an optimistic-concurrency token, with nothing to say. A new row starts at 1 and
every save that changes the row bumps it; a save from a stale copy is refused. The `IVersioned` marker is retired:
a migration adds the column to a table that had none and seeds its rows with 1. Rask's own plumbing tables (the
outbox, jobs, mail, sessions, passkeys, stored files, the cache, push subscribers) are Rask's, and know themselves.
An app table that is truly plumbing is not an aggregate, so it needs no marker either: `IInfrastructure` is no longer
public.

Every entry comes in two overloads:

```csharp
await Order.Ship(id, version, carrier);   // checked: refuses a stale save — what a form always uses
await Order.Ship(id, carrier);            // unchecked: loads the aggregate as it now stands and saves it
await Order.Delete(id, version);          // checked
await Order.Delete(id);                   // unchecked
```

A request read with `Order.UpdateRequest.Of(id)` carries the version, so a form is always checked. The one without a version is for a job
or an event handler, which read no version. A direct call without a version is unchecked: say so in the code that
makes it, since nothing refuses it when someone else saved first.

The version is a value of its own, `public RowVersion Version { get; }`: two versions are equal or one is later, and
nothing adds to one — Rask moves it on each save. Pass the one a row was read at (`order.Version`), never a number;
an `int` where a `RowVersion` is taken is CS1503, whose quick-fix writes `new RowVersion(n)`. It is stored as an `int`
column and sent as a number, so nothing about the schema or a message changes. **It is not SQL Server's `rowversion`**
(a `byte[]` the server writes): Rask's `RowVersion` is an ordinary `int` concurrency column, the same on SQLite,
SQL Server and PostgreSQL.

#### Timestamps by declaration

The declared property is the declaration. There is no marker to say:

```csharp
public Moment CreatedAt { get; }
public Moment UpdatedAt { get; }
```

They are get-only: Rask writes them through the backing field. `{ get; private set; }` still works, but
[RASK365](diagnostics.md#rask365) suggests `{ get; }`. Rask stamps `CreatedAt` when the row is added and `UpdatedAt`
on every save that changes the row; a save that changes nothing touches neither. Nothing is inherited from
`Entity<TId>`: a class that declares no stamp has no stamp column. It works on a child entity too.

Any accessibility works: `public`, `protected`, `internal` or `private`. A non-public stamp is stamped all the same,
but it cannot be queried or shown outside the class, and it is not on the read face. The type is `Moment`; a
declared `DateTime` stays accepted.

#### Every save is announced

A committed save of any aggregate outdates every open live query that reads it, in the whole process, across
sessions. There is nothing to declare: `IBroadcasts` is deleted ([RASK208](diagnostics.md#rask208), an error whose
quick-fix removes it).

#### Retired markers

| Before | After |
|---|---|
| `IVersioned` | nothing: every aggregate has a `Version` |
| `IHasTimestamps`, `IHasCreatedAt`, `IHasUpdatedAt` | `public Moment CreatedAt { get; }`, `public Moment UpdatedAt { get; }` |
| `IInfrastructure` | nothing: Rask knows its own plumbing, and an app's plumbing table is not an aggregate |
| `IBroadcasts` | nothing: every save is announced |
| `IHasForm`, `IHasCreateForm`, `IHasUpdateForm` | the `Create` and `Update` openers and their requests — [above](#moving-off-ihasform) |

[RASK365](diagnostics.md#rask365) is an error on `IVersioned`, `IHasTimestamps`, `IHasCreatedAt`, `IHasUpdatedAt` and `IInfrastructure`, and its
quick-fix (Fix all) removes the marker and declares the stamps it asked for. A stamp declared with a setter is an Info,
and the quick-fix makes it `{ get; }`.

#### History and the one in force

**One in force** keeps the history of a child and at most one of it in force — a return's filings, a period's
closings. The child says when one is, in its own `Configure`, and the aggregate that holds it says nothing; it puts
the next one in force and ends the last in one step:

```csharp
public sealed class Period : Aggregate<PeriodId>
{
    private readonly List<PeriodFiling> _filings = [];
    public IReadOnlyList<PeriodFiling> Filings => _filings;

    public void Close(Filer by) => _filings.Put(PeriodFiling.Of(by, Clock.Now), end: f => f.Unfile(by, Clock.Now));
    public void Reopen(Filer by) => _filings.End(f => f.Unfile(by, Clock.Now));
    public bool Closed => Filings.InForce() is not null;
}

public sealed class PeriodFiling : Entity<PeriodFilingId>
{
    public DateTime? UnfiledAt { get; private set; }
    static void Configure(EntityTypeBuilder<PeriodFiling> b) => b.InForceWhile(f => f.UnfiledAt == null, Texts.AlreadyFiled);
}
```

The rule is a unique index on the child's key to the aggregate whose collection holds it, over the rows in force only
— filtered on SQL Server, partial on PostgreSQL and SQLite — so of two saves that each file one, one commits and the
other is refused with an `UnprocessableContent` under the new child's row (`Filings[1].PeriodId`) carrying the
message; never a check-then-insert. `InForce()`, `Put(…)` and `End(…)` ask the same condition in memory, and
`InForce()` throws if it ever finds two.

### Archiving (ArchivedAt)

A row that must be **kept** — a lorry sold, a customer who left, a tenant that stopped paying — is archived, not
deleted. No marker says it: the class declares when it was archived, `public Moment? ArchivedAt { get; }`, on an
aggregate or a child, and that property is its table's `ArchivedAt` column. `Entity<TId>` has `protected Archive()` and
`Restore()`, which stamp and clear it; the class opens them when it wants them. An archived row is read-only and out of
the way, and restoring it brings it back as it was. Every delete is a real delete.

```csharp
public sealed class Lorry : Aggregate<Guid>, IBelongsTo<Haulier>
{
    private readonly List<Trailer> _trailers = [];
    public IReadOnlyList<Trailer> Trailers => _trailers;

    public Moment? ArchivedAt { get; }                 // the declaration: Rask stamps it, nothing else writes it
    public new void Archive() => base.Archive();          // opened: Lorry.Archive(id, version), the row's ⋯ menu
    public new void Restore() => base.Restore();

    public void Retire(string label) => _trailers.Single(t => t.Label == label).Archive();   // a child, by its aggregate
    public void Reuse(string label) => _trailers.Single(t => t.Label == label).Restore();
}

public sealed class Trailer : Entity<Guid>
{
    public string Label { get; private set; } = "";
    public Moment? ArchivedAt { get; }
    internal new void Archive() => base.Archive();        // opened to its aggregate alone
    internal new void Restore() => base.Restore();
}

await Lorry.Archive(id, version);    // generated, as Update is; Lorry.Archive(id) is judged as a delete is
await Lorry.Restore(id, version);
```

An aggregate root opens them `public new`; a child opens them `internal new`, because a child changes only through its
root — the aggregate is the transaction boundary.

`ArchivedAt` is recognised by its name and its type, `Moment`, at any accessibility. A `private` or `protected` one is
stamped, filtered and read-only all the same; it just cannot be queried or shown by app code outside the aggregate. One
with a private setter, `{ get; private set; }`, is recognised too.

**An aggregate** gets the generated `X.Archive(id, version)` and `X.Restore(id, version)`, strict at every call, and
`X.Archive(id)` / `X.Restore(id)`, which a row's ⋯ menu runs: pressed on a page they are judged as `X.Delete(id)` is, by what
the reader sees — a save since that changed what is shown is told once, the page reads the row again, and the next press goes
through — and in a job or an event handler they act on the row as it now stands. One pair for each of `Archive()` / `Restore()` it opens, which the entry calls; a class without an
`ArchivedAt` gets neither, and calling its `Archive()` throws. Who may run them: on a tenant's own aggregate (`IBelongsTo<…>`) the same `[Authorize]` as `Update`;
on a shared aggregate and on the tenant (`ITenant`) administrators only (`Role.Admin`).

- **Hidden from reads.** An archived row is not in `X.Where(…)`, `Select` or a read by id, nor in a picker
  (`Choices`, `ChoicePage`), so nothing new can pick it. `.Archived()` lists the archived rows alone, `.Archived(bool only)`
  is a list filter's switch, `.WithArchived()` both (`IgnoreQueryFilters()` now means `WithArchived()`).
  See [reading archived rows](data.md#archived-rows).
- **Still seen where it is already referenced.** The aggregate's own load (`X.Find`, an editor), a navigation from
  another row (an old record still names its archived target) and a picker's held value (`Choice(id)`, `page.Picked`)
  read it. It is deliberately no EF Core query filter: a filter on a navigation's target would drop the rows that
  point at it.
- **Read-only.** Every write to an archived aggregate — an operation, `Update`, `Delete`, a set write — is refused with
  `Archived`, a `Conflict` (409): "Archiválva — csak olvasható." in Hungarian. `Restore` is the one exception, and
  archiving an archived row is refused too. Its children are as read-only as it is, in its `Restore` too: a restore
  restores, and a change is the next write's.

**A child** is archived by its parent, in a method of the parent's own — `_trailers.Single(…).Archive()`, `.Restore()` —
so the aggregate's rules and its `[Authorize]` ask first; there is no admin entry for a child. `trailer.ArchivedAt` says
which it is: `lorry.Trailers.Where(t => t.ArchivedAt is null)` are the ones in use. Archiving a child already archived
changes nothing; archiving an aggregate already archived is refused. An archived child is
hidden from child pickers and read-face queries as an archived aggregate is.

**The list page.** `Ui.RowActions.Row(row)` — `row` is the generated read face, which implements `IArchivableRow` when the aggregate opens both `Archive()` and `Restore()` —
adds "Archiválás" / "Visszaállítás" to the row's ⋯ menu, each confirming, and only for whom `Archive` admits. The
filter is a `Ui.Switch` bound to a `[QueryParam] bool`:

```csharp
[QueryParam] public bool Archived { get; set; }

Query<List<LorryRead>> Lorries => Query(() => Lorry.Where(l => l.Plate != "").Archived(Archived).OrderBy(l => l.Plate));

protected override Component? Render() => [
    Ui.Filters[Ui.Switch.ShowsArchived(() => Archived)],
    Ui.Table[Ui.TableRows[(Lorries.Data ?? []).Select(l => Ui.TableRow.Key(l.Id)[
        Ui.TableCell[l.Plate],
        Ui.TableCell[Ui.RowActions.Edit(Routes.LorryUpdate(l.Id)).Row(l)]
    ])]],
];
```

The words are Rask's localisation strings with Hungarian defaults — `RowActionsArchive`, `RowActionsRestore`,
`ArchiveQuestion`, `RestoreQuestion`, `FilterArchived`, `ArchivedReadOnly` ([localization](localization.md)).

**The tenant.** When the app's `ITenant` aggregate declares an `ArchivedAt`, archiving a tenant closes the whole of it:
its users cannot sign in, a live session of theirs is signed out at its next request, and every write in it is refused,
whichever way it comes. Rask's tenant guard does it, so nothing is copied onto the rows and restoring the tenant brings
everything back exactly as before. See [an archived tenant](multi-tenancy.md#an-archived-tenant).

### Announcing a save

A save reads again every open page's query that reads what it wrote — the session that made it and every other: the
save is announced to the process once it commits, while a page is reading that aggregate, and to nothing otherwise.
Nothing is declared on the aggregate or in the component; see [queries](query.md#a-query). `IBroadcasts`, which once had to say it, is deleted
([RASK208](diagnostics.md#rask208)): every save is announced.

- **After the commit, never on a rollback** — the same rule the interceptors already follow.
- **It needs no session.** A background job's write announces itself too.
- **Who may see it**: nobody new — the refetch is the page's own query, under its own rules (tenant, permissions).

Like every subscription in Rask today, it reaches the process it was published in. Behind a load balancer, a page on
the other server catches up on its next refetch.

**Why a type argument and not an attribute.** The base is part of the type, so the generator reads it at
compile time and can never quietly miss it, and a trait in the wrong place is a compile error at the
declaration. Nothing is reflected over at run time, so a trimmed publish has the same shape as a debug build.

**The traits are the whole family.** Anything per-property or expression-shaped — a column name, an index, a value
converter, a length — stays in [`static Configure`](data.md#mapping-rules-the-conventions-dont-cover), which is where
it can actually be expressed.

#### Why the scaffold checks the version and archives nothing

The version is on every aggregate and a delete is opt-in: `rask new` opens `Delete`. They look symmetrical and are not.

A delete is a real delete, because hiding the row costs an ordinary application more than the recovery is worth. A
kept row still occupies its UNIQUE constraints, so deleting the account `a@b.com` and letting that person sign up again
would fail on a row nobody can see. "Delete my account" has to be able to mean delete. And Rask already ships real
recovery — [SQLite snapshots and Litestream](sqlite.md). A row that must stay as a record declares an
[`ArchivedAt`](#archiving-archivedat) on purpose, and is archived, not deleted.

The version check is automatic because **a lost delete is visible and a lost update is not**. A deleted row is
gone and somebody notices; two people editing one form both see "Saved" and the second silently erases the
first. The cost that would normally argue for turning it off — an unhandled concurrency exception — Rask already
absorbs: a stale save is a `Stale` about the whole form, which the form shows at its top.

#### An entity that knows its own time

`CreatedAt` and `UpdatedAt` — on a table that declares them — are normally the framework's, stamped by
Rask's auditing interceptor on save. An
entity in a package that does **not** own the `DbContext` cannot rely on that, and a column nobody stamped
reads as `0001-01-01` — which is not obviously wrong anywhere it is used. Rask's own file store found this the
hard way: an unstamped `CreatedAt` became a `Last-Modified` header and the cutoff of an orphan sweep.

So `Entity<TId>` has a `protected void Stamp(DateTime at)`, and the interceptor fills only what is still
unset. An entity that knows its own creation time says so; one that does not gets the framework's; neither can
end up at `0001-01-01`.

## The transaction boundary

**One aggregate, one transaction.** An operation's entry, `Save()` and every generated write load one aggregate
whole, change it and save it in one transaction — its children, its version check and its events with it. That is
the boundary the aggregate was drawn for — so app code does not write an aggregate on a `DbContext` of its own
(`db.Products.Add(p)`, `db.Update(order)`, `db.Remove(supply)`, then `SaveChangesAsync()`), which goes around the
factory, the operations, their roles and the save's rules; [RASK133](diagnostics.md#rask133) points at it, outside seeds,
migrations and tests. A change that seems to need two aggregates is decided in this order:

1. **Draw the boundary again.** Two things that must always change together are usually one aggregate: a part that
   never stands on its own is a [child](#children), not an aggregate of its own.
2. **Follow from an event.** The first aggregate raises what happened, and a handler runs the second one's operation
   after the commit — through the [outbox](outbox.md) by default, at least once and in its own transaction
   (`static Task On(E e)`; `[Immediate]` in memory for what can be lost):

   ```csharp
   public sealed record OrderPlaced(OrderId Order, StockItemId Stock, Quantity Quantity) : IEvent;

   public sealed partial class Order : Aggregate<OrderId>
   {
       public BelongsTo<StockItem> Stock { get; private set; }
       public Quantity Quantity { get; private set; }

       public void Confirm() => Raise(new OrderPlaced(Id, Stock.Id, Quantity));   // what happened, said once
   }

   public sealed partial class StockItem : Aggregate<StockItemId>
   {
       public void Reserve(Quantity quantity) { /* its own rules */ }

       static Task On(OrderPlaced e) => StockItem.Reserve(e.Stock, e.Quantity);   // a durable handler, on the aggregate it changes
   }
   ```

   The handler is one line on the aggregate it changes ([`On(E)`](#domain-events)): it decides nothing, it calls the
   operation that does. A refusal there is the second
   aggregate's to give, and the outbox retries the handler, so the operation it calls should be safe to run twice.
3. **The last resort: both in one save.** A check that must hold across two aggregates at the very moment of the
   write — and that no boundary and no event can carry — saves them together, below. It is the exception, so each
   use says why: `manyAggregates: "…"`.

### Changing two aggregates together — the last resort

> **Going.** One save is one aggregate, always: `Db.Transaction` over two aggregates, `manyAggregates:` and the batches
> of `Import` ([data-writes](data-writes.md)) are on their way out. Move each use to a domain event (the second aggregate's handler), a data step (a migration's change of the
> data) or a child (a part of the one aggregate); a later release removes both.

When neither a new boundary nor an event will do, the two entries run inside one `Db.Transaction`, and each joins it:

```csharp
var order = await Db.Transaction(async () =>
{
    await StockItem.Reserve(stock, quantity);              // its rules, its version check — refused rolls both back
    return await Order.Place(reference, stock, quantity);  // joins the same transaction
}, manyAggregates: "A reservation that followed from an event could sell the last unit twice");
```

Each entry still loads its own aggregate whole and asks its own rules; what changes is that both commit together or
neither does, and the events of both are published after that one commit. The reason is written where the decision
is made, so the next reader does not have to guess which invariant needed it — and a transaction that writes a
second aggregate without one is refused in a test ([below](#one-aggregate-per-transaction-manyaggregates)). An
operation that always needs it says so once, in its `Configure`: `b.Operation(x => x.M, manyAggregates: "why")`.

**Every write the block makes joins it**, with no parameter to pass: a factory's or an operation's entry, a set write
(`X.UpdateWhere(…)`, `X.DeleteWhere(…)`) and a `SaveChangesAsync()` on the app's own context alike — one connection,
one transaction, at the block's isolation. An entry's id is there for the rows added after it, a later read in the
block sees what it wrote, and the stamps, the `Version` bump, `LockedBy` and `Deleting()` apply as they do
outside. The one context that stays out is one whose connection its owner opened by hand
(`db.Database.OpenConnectionAsync()`) — it runs as it always did — so open none inside a block.

#### One aggregate per transaction: `manyAggregates:`

An aggregate is the transaction boundary. A `Db.Transaction` that writes a second one is a decision, so it says
why, where it is made:

```csharp
await Db.Transaction(async () =>
{
    await filling.Save();
    foreach (var withdrawal in withdrawals) await withdrawal.Save();
}, manyAggregates: "A filling and its withdrawals are only valid together");

builder.Services.AddRaskData(o => o.OneAggregatePerTransaction = AggregatePolicy.Throw);   // Off | Warn | Throw
```

- **What a second aggregate without a reason meets** is `RaskDataOptions.OneAggregatePerTransaction`: unset, the host
  decides — `Throw` on a Development host, `Off` on a Production one, `Warn` where no host says — or set it yourself:
  `Warn` (a warning in the log naming the aggregates, once per transaction), `Throw` — a `ManyAggregatesException`
  naming them (`Supply 42, Tank 7`), the transaction rolled back — or `Off`. **A `TestDatabase` runs at `Throw`**, so
  a test finds the transaction that owes a reason; a test's own `services:` can set it back.
- **A save outside any `Db.Transaction` is a transaction too**, and is counted alone: a `SaveChangesAsync()` that would
  write two aggregates is refused before it writes anything — `This save writes 2 aggregates — Widget …, Supplier …`.
  Wrap it in `Db.Transaction(() => db.SaveChangesAsync(), manyAggregates: "why")` where they belong together. A
  migration's data steps and a test's setup through `TestDatabase.Context` are not writes of the domain and are not
  counted.
- **What counts** is what the transaction's saves wrote, each aggregate once: a child counts as its aggregate (a
  changed `SupplyPart` is its `Supply`), the same aggregate saved twice is one, and two rows of one type are two.
  Rask's own tables — outbox, jobs, mail, sessions, passkeys, stored files, cache, push subscribers — are no aggregate
  of the app's and never count; an app table of the same kind is not an aggregate, so it never counts either. A
  [set write](data-writes.md#writes-over-many-rows) (`X.UpdateWhere`, `X.DeleteWhere`) counts once, as `Pairing (set)`,
  whatever rows it touched, and so does [`X.Create(rows)`](#many-at-once-createrows), one operation over many of one
  type; a batch of `X.Import` counts each row as the aggregate it is, so a batch of more than one is
  refused as any save of two is (the batch is going), and `X.Where(…).ForEach(…)` saves each aggregate on its own. A raw `ExecuteUpdate` and a `BulkInsert` are not saves and are not counted
  ([RASK187](diagnostics.md#rask187) points at the first). A save refused for another reason counts nothing.
- **Nested blocks are one transaction.** The outermost counts, and a nested `Db.Transaction(…, manyAggregates: …)`
  states the reason for all of it.
- **The build says it first.** [RASK178](diagnostics.md#rask178) points at a `Db.Transaction` whose work writes two
  aggregate types with no `manyAggregates:`, and its quick-fix writes `manyAggregates: "TODO: why"` for you to fill in.
- **A test asks it outright:** `Db.Record()` records every transaction that commits in the flow until disposed —
  `saves.Transactions` holds each one's aggregates and reason — and `saves.EachWroteOneAggregate()` fails on one that
  wrote more, reason or not:

  ```csharp
  using var saves = Db.Record();
  await DeliveryNote.Write(note, 0);
  saves.EachWroteOneAggregate();
  ```

#### After the commit: `AfterCommitFailures`

What a `Db.Transaction` announces runs once it has committed: its `[Immediate]` handlers and components, the data-changed notice
to the live pages, the outbox's wake-up. The work has happened by then, so a step that throws there does not make the
call fail:

```csharp
builder.Services.AddRaskData(o => o.AfterCommitFailures = AfterCommitFailure.Throw);   // Log (default) | Throw
```

- **`Log`** (the default): the error is logged, every step after it still runs, and the caller sees the committed
  work succeed — which it did.
- **`Throw`**: every step still runs, then the caller gets the failure — the exception itself, or an
  `AggregateException` when several threw. The work is committed all the same.
- A durable handler is not such a step: it runs from the outbox, retried until it succeeds.

`Update(id, apply)`, `Delete` and `Save()` also take `db:`, to **stage** their change on a context the caller already
holds and saves itself — a seed, a context of the app's own — rather than open one: `await Order.Update(orderId, o =>
o.Confirm(), db: db)`, then `db.SaveChangesAsync()`. One `SaveChangesAsync` is one transaction, so writes staged on one
context commit together, and the concurrency check is made at *that* save. An entry — `Create(…)`, an operation's —
takes no `db:`: inside `Db.Transaction` it joins the transaction instead.

### Declared projections: `Projects`

Some state is made *from* rows rather than kept on them: a fueling's sequence number per pistol, the company a vehicle
last fuelled for. Written as a save hook — an interceptor that looks at what changed and writes elsewhere after the
save — it runs outside the save's transaction, so a crash between the two leaves them disagreeing, and it hangs on
whichever aggregate happened to be saved. Declare it on the rows instead, and let the rows raise an event:

```csharp
public static void Configure(EntityTypeBuilder<Fueling> b) =>
    b.Projects(f => new { f.Moment, f.PistolId, f.Number },
               changed => new FuelingsToNumber(changed.Values(f => f.PistolId)));
```

- **What it watches:** a save that adds a `Fueling`, removes one, or changes a member `watched` names to another value
  — `f => f.Moment`, or several as `f => new { … }`. A change to anything else, or a member set to the value it held,
  raises nothing. Anything but the row's own members (`f => f.Number + 1`) is refused where it is declared.
- **Once per save:** `raise` gets every row the save changed as `ProjectedRows<Fueling>` — each a `ProjectedRow` with
  `Before` (a detached copy of what is stored, `null` for an added row) and `After` (the row as written, `null` for a
  removed one). `changed.Values(f => f.PistolId)` is every value a member holds on either side, each once: the pistol a
  fueling left as well as the one it went to. Return `null` to raise nothing for this save.
- **Raised as the aggregate's own event**, onto the first row the save changed: a [durable handler](outbox.md) of it —
  `static Task On(FuelingsToNumber e)` — has its outbox row written **in that same save**, so the projection's work is
  stored with the change or not at all; an `[Immediate]` handler hears it after the commit, and a rollback raises
  nothing. A retried save raises it once, and a `raise` that throws fails the save.
- **On an aggregate**, since its events ride on its rows: a `Projects` on a child or a plain entity is refused where it
  is declared. Declaring the same event again on the same type replaces the first declaration.
- Nothing is written to the database for it — no column, no SQL, no migration.

### A check and the writes it guards: `Db.Transaction`

A read face (`Pistol.Count`, `Tank.Any`) opens a context of its own, so a check made with one outside the write runs
outside the save it guards, and two requests can both see "free" and both take it. A check like that belongs in the
operation itself — its `Rules(…)` or a `Conflict` thrown on reading the read face runs in the entry's transaction. Where the check
and the write must still be put together by hand, `Db.Transaction` holds them — Laravel's `DB::transaction`, Rails'
`transaction(isolation:)`:

```csharp
await Db.Transaction(async () =>
{
    if (await Pistol.Count(p => ids.Contains(p.Id)) != ids.Count) return;   // runs in the same transaction
    await Tank.Update(id, t => t.Change(...));                              // joins it, with no db:
});                                                                         // provider default isolation

await Db.Transaction(async () => { ... }, isolation: IsolationLevel.Serializable);

var order = await Db.Transaction(async () => await Order.Create(reference));    // hands back a value
```

- **Everything without a `db:` joins.** `Find`, `Where`, `Any`, `Count`, the read faces, `Create`, `Update`,
  `Delete`, `Save`, child writes and the unique/store-rule checks each still open a context — on the
  transaction's connection, enlisted in it.
- **A `db:` you pass joins too**, or is refused — it never commits on its own beside the work. On the same
  connection string, and not opened before it was handed in, it is enlisted (so `db.SaveChangesAsync()` writes
  inside the transaction); on another database, in a transaction of its own, or with its connection already
  open, the call throws `InvalidOperationException`. The same goes for `db.BulkInsert(...)`. It stays yours:
  when the transaction ends — committed, rolled back or retried — it is out of it and back on its own connection,
  so the same `db` can go into the next `Db.Transaction` or save on its own.
- **Your own context joins at its first command.** A context of the app's own — from the factory `AddRaskData<T>(o => …)`
  registers or any whose options carry Rask's interceptors (`AddInterceptors(sp.GetServices<ISaveChangesInterceptor>())`,
  which a `RaskApp` and every documented hand-wired host already add) — is enlisted before the first thing it runs
  inside the block, even when it was created before it: a LINQ read, `SaveChangesAsync`, any command it sends. So its save does not wait on the locks the transaction's own reads took, a rollback
  takes its writes back, and a later `db: db` call finds it joined. It is handed back on its own connection like
  any `db:`. No `db.Database.BeginTransactionAsync()` inside the block — the context is already in one, and Rask
  refuses a second with an `InvalidOperationException` saying so; `Database.Migrate()` and `EnsureCreated()` are
  refused the same way, since schema work belongs outside the block (at startup).

  A context on another database, already in a transaction of its own, or whose connection you opened before the
  block runs as it always did, outside — and a `db:` call with it is refused as above.
  A context that joins as it opens still has the open reported to its connection interceptors, on the transaction's
  connection. Rask's SQL Server and SQLite interceptors send nothing then — that connection got its `SET`s and
  pragmas when it opened. A `ConnectionOpened` interceptor of your own that sets a connection up should skip it the
  same way: `if (eventData.Context?.Database.CurrentTransaction is not null) return;`.
- **A job or a mail queued inside is a row in the transaction.** `Jobs.Enqueue(...)` (with or without
  `.UnlessWaiting()`) and `Mail.Send(...)` write on its connection: no processor sees them before the commit,
  and a rollback leaves nothing to run or deliver. Their table must be in the same database; otherwise the
  enqueue throws rather than write outside.
- **Committed when the work completes; rolled back when it throws**, and the exception reaches you unchanged.
- **After the commit, never before:** domain events are published, the outbox is woken (its rows were written
  inside, so they commit or roll back with the work), and the session's queries are told what changed.
  A rollback announces nothing.
- **What Rask starts while the block is open runs outside it.** A render that a `StateHasChanged` asks for, a
  handler's repaint between its awaits, a query's fetch and a subscription's stream each read on a connection of
  their own, at the database's default isolation, and see only what is committed. They never take the
  transaction's locks, so a page's read cannot deadlock the work it repaints for. Reads that the block's own code
  makes are inside the transaction.
- **`isolation` is optional.** Omitted, none is sent and the database's default applies: read committed on SQL
  Server and PostgreSQL. SQLite is serializable and has one writer — a second `Db.Transaction` waits at its
  `BEGIN` for the first to commit, then sees what it wrote.
- **Serializable is what makes a check-then-write safe** on SQL Server and PostgreSQL. Two such transactions
  that both read the same rows and then write cannot both commit: SQL Server picks a deadlock victim (1205),
  PostgreSQL refuses one with a serialization failure (40001). Both are transient, so with retrying on (the
  default for both providers) the loser runs again from the top and sees the winner's row; with retrying off
  it throws.
- **On a retrying context the whole work may run again**, so keep side effects outside the database (an HTTP
  call, a cache write) out of it — or put them in a [durable handler](outbox.md). `Mail.Send` and `Jobs.Enqueue`
  are rows, so they are written once. What an attempt that rolled back did to the aggregates it saved is taken
  back — their remembered read, `Version`, domain events, and a key the database generated for a row that is gone —
  so an aggregate loaded or made before the block is saved by the retry as if the failed attempt had never run.
- **Nested `Db.Transaction` joins the outer one.** Same connection, same transaction, committed by the
  outermost. It is not a savepoint, and asking for a different `isolation` inside throws.
- **One connection, one thing at a time:** no `Task.WhenAll` over reads inside it — [RASK142](diagnostics.md#rask142)
  says so where it sees one.
- **What does not join:** the cache does not take part — `Cache.Remember` and `Cache.Forget` act at once and
  are not undone by a rollback. Nor does a context built without Rask's interceptors and never handed to a Rask call.

It works the same from a live event handler, an HTTP endpoint, a job and a test, on a `RaskApp` host and on
one wired by hand with `AddRaskData<TContext>()`.

## Testing a model

An operation's rule is asked of the aggregate itself — found, and its method called, with nothing saved — and
`Test.Refuses` says which field the refusal names:

```csharp
[Fact]
public async Task An_unpaid_order_does_not_ship()
{
    await using var database = await TestDatabase.Start<AppDbContext>();
    var order = await Order.Place(OrderReference.Create("PO-1"));   // the saved order

    Test.Refuses(() => order.Ship(TrackingNumber.Create("1Z999"))).Whole();
}
```

Every test gets a real database in one line — SQLite in memory, a database of the test's own, made
from the app's own context so the save runs exactly what it runs in production: the domain's rules, the interceptors,
the version check, the domain events:

```csharp
[Fact]
public async Task A_second_supply_of_one_delivery_note_is_refused()
{
    await using var database = await TestDatabase.Start<AppDbContext>();
    await Supply.Register(company, details, parts);

    (await Test.Refuses(() => Supply.Register(company, details, parts))).At("Details.Number");
}

[Fact]
public async Task Two_edits_from_one_version_keep_one()
{
    await using var database = await TestDatabase.Start<AppDbContext>();
    var supply = await Supply.Register(company, details, parts);
    var version = supply.Version;   // both forms were filled from the same version

    (await Test.Concurrently(
        () => Supply.Update(supply.Id, version, details, partsA),
        () => Supply.Update(supply.Id, version, details, partsB))).Whole();   // one kept, the other refused as stale
}
```

- **`TestDatabase.Start<AppDbContext>()`** — or `TestDatabase.Start()` for an app on Rask's own context — is a named
  shared-cache SQLite database in memory, kept alive for the test and let go when it is disposed. A database started
  inside a test binds the read faces and the entries for that test's own flow, so **tests run in parallel**, each on
  its own rows. The schema is made once per model and copied into each later database, so a start costs well under a
  millisecond.
- **The same answers as production.** It is configured through `UseRaskSqlite`, so text compares as the app's
  app's language says, a decimal orders as a number, `end - start` is a duration and `Db.Lock` holds — what
  the app writes is neutral ([code written for one database](data.md#code-written-for-one-database)), and Rask's own
  conformance suite proves each of those behaves the same on SQLite, SQL Server and PostgreSQL
  ([the conformance suite](data.md#the-conformance-suite)). An app's tests need no SQL Server of their own.
- **`Events.Fake()`** records what a save published; **`Test.Concurrently`** proves exactly one of two writers wins —
  a version check, a unique index, a `LockRead.ForUpdate` lock or a `Db.Lock`.

A test makes its data as the app does — through the aggregate's generated entries, the values written out
([testing](testing.md#test-data-written-out-through-the-apps-own-entries)).

[Testing the domain](testing.md#testing-the-domain) has all of it — fixtures shared by a class, what a save runs, the
fake clock, a signed-in user.
