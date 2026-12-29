# Rask diagnostics (RASK001–RASK151, RASK165–RASK169, RASK171–RASK199, RASK201–RASK203, RASK205, RASK207–RASK215, RASK227–RASK230, RASK238–RASK245, RASK260–RASK269, RASK295–RASK304, RASK308–RASK309, RASK316–RASK327, RASK331–RASK336, RASK349–RASK356, RASK361–RASK365, RASK367–RASK375, RASK377–RASK380)

Every Rask diagnostic, what triggers it, and how to fix it. Errors block the build; warnings don't
but flag a real problem; the hidden ones are informational, surfaced only as an IDE suggestion.

These come from the Rask source generator and analyzers (`Rask.Generators`). The generated chain
surface doesn't exist until a build runs, so if an ID below isn't recognised by your IDE yet,
build once.

Some diagnostics ship an **IDE quick-fix** (the lightbulb / `Ctrl`+`.`):

| ID | What the lightbulb does |
|----|-------------------------|
| **RASK001** | adds the `required` modifier |
| **RASK014** | rewrites `new Widget()` into the bare entry `Widget` |
| **RASK023** | appends `.Alt("")` to the chain |
| **RASK026** | deletes the redundant `StateHasChanged()` statement |
| **RASK071** | swaps ASP.NET's `[Route]` for Rask's own |
| **RASK084** | makes the accessor `private set` / `private init`, or the field `private` |
| **RASK085** | moves the collection into a `private readonly` field and exposes `IReadOnlyCollection<T>` (an aggregate's own children are RASK193's, whose fix declares a `HasMany<X>`) |
| **RASK092** | rewrites the unit to the form its count reads with (`2.Hour` → `2.Hours`) |
| **RASK093** | awaits the call (making the method `async`), or assigns it to a discard `_ =` |
| **RASK095** | adds the missing required steps right after the chain so far (or moves one taken too late) |
| **RASK096** | declares the event as a non-nullable `Callback` and fires it with `.Invoke(…)` |
| **RASK104** | turns the static field or get-only auto-property into an expression-bodied property (`static Component Empty => Div;`) |
| **RASK119** | deletes the redundant `StateHasChanged()` statement |
| **RASK121** | makes the `[JSInvokable]` method `public` |
| **RASK127** | rewrites `new KmRange(a, b)` into `KmRange.Create(a, b)`, and `km with { End = 5 }` into `KmRange.Create(km.Start, 5)` |
| **RASK129** | adds the missing `sealed` / `partial` to the value object's declaration |
| **RASK130** | declares a value object from the property's attributes (`[StringLength(200)]` → `public sealed partial record SupplierName(string Value) : Text(Value, MaxLength: 200);`), types the property as it, and takes off the attributes its base arguments now say |
| **RASK131** | rewrites `[DisplayName("X")]` as `[Display(Name = "X")]`, adding `using System.ComponentModel.DataAnnotations;` where it is missing |
| **RASK133** | calls the factory's generated entry: `await using var db = …; db.Add(Product.Place(n)); await db.SaveChangesAsync(t);` → `await Product.Place(n, cancellationToken: t);` |
| **RASK138** | renames a main edit named `Change` to `Update`, with its generated entries, `DryRun…`, `May…`, its request and every call (Fix all supported) |
| **RASK169** | moves a column's size from `Configure` into the value object — `b.Property(x => x.Driver).HasMaxLength(100)` over `DriverName(string Value) : Text(Value)` → `Text(Value, MaxLength: 100)`, `HasPrecision(18, 4)` → `Number(Value, Precision: 18, Scale: 4)`, a constant kept as the call wrote it — and deletes the call (Fix all supported) |
| **RASK173** | makes a public static method that returns the aggregate an opener: its body goes through the base `Create<X>(…)`, the return type becomes `Task<X>`, with `using System.Threading.Tasks;` where the file has none in scope (Fix all supported) |
| **RASK140** | reads Rask's `Clock` instead of the machine's: `DateTime.Now` and `DateTime.UtcNow` → `Clock.Now.UtcDateTime` (time is always UTC), `DateTime.Today` → `Clock.Today.ToDateTime(TimeOnly.MinValue)`, `x.ToLocalTime()` → `TimeZoneInfo.ConvertTimeFromUtc(x, Clock.Zone)` |
| **RASK147** | holds the member as a value object of Rask's — *Hold it as a Moment (an instant, always UTC: read .Utc, show with Format.Moment)* (`public DateTime FueledAt` → `public DeliveryFueledAt FueledAt`, with `public sealed partial record DeliveryFueledAt(DateTime Value) : Moment(Value);` written after the type) or *Hold it as a Day* (over a `DateOnly`), the `Day` offered first where the name says a day (`DueDate`, `PayDay`, `DeliveredOn`) |
| **RASK149** | deletes the aggregate's or the entity's empty `private X() { }`, with a comment on its line (Fix all supported) |
| **RASK150** | takes the made-up value off the required value object: no initializer on a private or init setter (RASKSUP004 answers CS8618), `= null!` on a public one |
| **RASK184** | none: name the refusal — a sealed class deriving `Conflict` with the sentence, thrown in place of the `InvalidOperationException`/`ArgumentException` |
| **RASK185** | moves the aggregate's load into the `Db.Transaction` block, as its first statement |
| **RASK186** | calls the operation's generated entry: `Supply.Update(id, s => s.Change(d), version: v)` → `Supply.Change(id, v, d)` |
| **RASK187** | calls the aggregate's own set write: `db.Pairings.Where(p => …).ExecuteDeleteAsync()` → `Pairing.DeleteWhere(p => …)`, `ExecuteUpdateAsync(s => …)` → `Pairing.UpdateWhere(p => …, s => …)` |
| **RASK192** | deletes the line that says what Rask does anyway — `.ToTable("fuelings")`, `.HasColumnName("pistol_id")` (or the name the app's `ColumnNames(n => n.CamelCase)` gives), `.HasDatabaseName("ix_fuelings_created_at")`, `[Table("fuelings")]`, a `b.Reference(x => x.Pistol).OnDelete(DeleteBehavior.NoAction);` (statement and all), an `OnDelete`/`HasMaxLength`/`HasPrecision`/`IsRequired()`/`HasKey(x => x.Id)`/`ValueGeneratedNever()`/`IsConcurrencyToken()`/`HasConversion` equal to the default, a tenant's aggregate's `HasIndex(x => x.TenantId)`, a lone `HasIndex(x => x.Vehicle)` over a `BelongsTo` — and a statement left saying nothing with it; Fix all does a whole document, project or solution |
| **RASK193** | declares the children as one `HasMany<X>`: `private readonly List<Pistol> _pistols = []; public IReadOnlyList<Pistol> Pistols => _pistols;` → `public HasMany<Pistol> Pistols { get; } = [];`, and `_pistols.Add(p)` / `_pistols.AddRange(ps)` in the aggregate → `Pistols.Add(p)` / `Pistols.Add(ps)` |
| **RASK194** | declares a `partial` or setter-less `BelongsTo` as `public BelongsTo<X>? X { get; private set; }` (Fix all supported) |
| **RASK269**, **RASK196** | declares the reference as one `BelongsTo<X>`: `public VehicleId? VehicleId { get; private set; }` (and a hand-written `Vehicle` navigation beside it) → `public BelongsTo<Vehicle>? Vehicle { get; private set; }`, and every use follows — `Vehicle = id`, `x.Vehicle?.Id`, `Where(x => x.Vehicle == id)`, the index and column name the reference's, the `HasOne…HasForeignKey` line gone or `Reference(x => x.Vehicle).OnDelete(…)` (Fix all converts a whole app) |
| **RASK199** | replaces a `= null!` (or `= default!`) by what is true: deleted on a Rask domain member (`public ChipValidity Valid { get; private set; }`); elsewhere *Make it 'required'* (`public required string Plate { get; init; }`), *Make it nullable* (`string?`), *Make it a positional record* (`public sealed record ExportRow(string Plate, string Company);`, every `new ExportRow { … }` rewritten), or on an options class *Start it as ""* / *Start it as []* (Fix all for each but the record) |
| **RASK197** | puts the tenant column first in the index: `HasIndex(x => x.Name)` → `HasIndex(x => new { x.TenantId, x.Name })`, an anonymous type gets `TenantId` prepended, a list of names gets `"TenantId"` before them (Fix all supported) |
| **RASK201** | declares the children the one way: `public HasMany<Chip> Chips { get; } = new();` (or `= new HasMany<Chip>()`, or `public partial HasMany<Chip> Chips { get; }`) → `public HasMany<Chip> Chips { get; } = [];` (Fix all supported) |
| **RASK365** | takes a retired storage marker off: `IVersioned` and `IInfrastructure` removed; `IHasTimestamps` / `IHasCreatedAt` / `IHasUpdatedAt` removed and `public Moment CreatedAt { get; }` / `UpdatedAt { get; }` declared where the class has none; a stamp's setter taken off, `{ get; private set; }` → `{ get; }` (Fix all supported) |
| **RASK207** | takes a retired form trait off: `IHasForm` / `IHasCreateForm` / `IHasUpdateForm` taken off the class (Fix all supported) |
| **RASK203** | makes a retired rule method the hook Rask asks: `Rules()` / `Validate()` → `protected override async IAsyncEnumerable<Problem> Saving()`, `ChangeRules()` → `Updating(Changes changed)` with its `IsChanged(…)` asked of `changed`, `DeletionRules()` / `ValidateDelete()` → `Deleting()`, the body kept; a `Rules()` that asks `IsNew` or `IsChanged(…)` split into `Saving()`, `Creating()` and `Updating(changed)` where that is mechanical (Fix all supported) |
| **RASK238** | adds `IBelongsTo<Tenant>` after the last base type, naming the referenced aggregate's tenant: `Distribution : Aggregate<DistributionId>` → `Distribution : Aggregate<DistributionId>, IBelongsTo<Tenant>` (Fix all supported) |
| **RASK375** | adds `IBelongsTo<Tenant>` after the last base type, naming the app's one tenant aggregate (the one that says `ITenant`): `User : Aggregate<UserId>, IUser` → `User : Aggregate<UserId>, IUser, IBelongsTo<Tenant>`. Offered only when the project has exactly one (Fix all supported) |
| **RASK239** | deletes a key written by hand: `new() { Id = OrderId.Create(), Reference = r }` → `new() { Reference = r }`, `new Line { Id = Uuid.Create() }` → `new Line()`, a statement `Id = …;` removed (Fix all supported) |
| **RASK241** | drops the segment's constraint: `[Route("/drivers/{id:guid}")]` → `[Route("/drivers/{id}")]` (Fix all supported) |
| **RASK242** | drops the name a segment or a query key is read under anyway: `[RouteParam("Id")]` (and a bare `[RouteParam]`, CS7036) goes, `[QueryParam("dir")]` → `[QueryParam]` (Fix all supported) |
| **RASK243** | goes to the route by its own `Go()`: `Go.To(Routes.DriversPage(…))` → `Routes.DriversPage(…).Go()` (Fix all supported) |
| **RASK260** | extracts the read into a query: `await Driver.Where(d => d.Active).Count()` in `Render` → `DriverCount.Data`, and `private Query<int> DriverCount => Query(() => Driver.Where(d => d.Active).Count());` before the member |
| **RASK261** | writes through the entry: `driver.Rename(name);` → `await Driver.Rename(driver.Id, driver.Version, name);` (the version only when the entry takes one; in an async method or lambda) |
| **RASK263** | deletes the `On(E)` and says it on the query: `Statuses => Query(() => board.Statuses())` → `Statuses => Query(() => board.Statuses()).On<PumpBoardChanged>()` |
| **RASK296** | makes the property the getter and drops the line: `public BelongsTo<Pistol> CountedAt { get; private set; }` + `b.Computed(f => f.CountedAt, f => f.ModifiedPistol ?? f.Pistol);` → `public BelongsTo<Pistol> CountedAt => ModifiedPistol ?? Pistol;` — the same column, no migration |
| **RASK298** | deletes an empty dead catch — `try { await Company.Delete(id); Toast.Success("…"); } catch (KeyNotFoundException) { }` → `await Company.Delete(id); Toast.Success("…");`, the try kept when it has another catch or a `finally` — and catches `NotFound` where the catch has a body (Fix all supported) |
| **RASK299** | reads the row by its id off the read face: `await Driver.Where(d => d.Id == id).First()` → `await Driver.Single(id)`, `(await Driver.Where(d => d.Id == id)).SingleOrDefault()` → `await Driver.SingleOrDefault(id)` (Fix all supported) |
| **RASK300** | compares the navigation: `t.ProviderId == id` → `t.Provider == id` (Fix all supported) |
| **RASK301** | drops the `.Value`: `d.Name.Value.Contains(typed)` → `d.Name.Contains(typed)`, `OrderBy(d => d.Name.Value)` → `OrderBy(d => d.Name)` (Fix all supported) |
| **RASK303** | writes the initializer and deletes the line: `b.Default(x => x.Limit, 10000);` → `= 10000;` on the property (`b.Default(x => x.At, () => Clock.Now)` → `= Clock.Now.UtcDateTime` on a `DateTime`; C#'s own default, a value object, or a value the property cannot hold: the line just goes); deletes `b.WhenReferenced("…");`, `b.WhenMissing("…");` and `….WhenMissing("…")` in a chain (the whole line when nothing is left, else just the call); Fix all does a whole document, project or solution |
| **RASK308** | compares with null: `t.Provider == default` → `t.Provider == null` |
| **RASK325** | adds `Unique<Tenant>` (or `Unique`) to the value object and deletes the line: `b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();` → `record DriverName(string Value) : Text(Value), Unique<Tenant>;`, the line gone — an index over one property (and the tenant) holding the app's own one-value value object only |
| **RASK326** | reads the id with `?.`: `f.Vehicle.Id` → `f.Vehicle?.Id` (Fix all supported: document, project, solution) |
| **RASK332** | takes the service as a constructor parameter: `Current.Service<PumpTalk>().AtPump(id)` → `pumpTalk.AtPump(id)`, and the component's primary constructor gains `PumpTalk pumpTalk` (one already there of that type is used as named); offered on the render path only |
| **RASK336** | makes a field built only from constructor parameters, and assigned nowhere else, read-only: `private InvoiceAttachment _attachment = new(uploads);` → `private readonly InvoiceAttachment _attachment = new(uploads);` |
| **RASK349** | handles a job with its own interface: `ICommandHandler<SendReceipt>` → `IJobHandler<SendReceipt>` (`ICommandHandler<AtPump, bool>` → `IJobHandler<AtPump, bool>`), adding `using Rask.Jobs;` when it is missing; deletes a retired `[LocalOnly]` (Fix all supported); a renamed name (`Dispatcher` → `Events`, `IDispatcher` → `IEvents`, `AddRaskCqrs` → `AddRaskEvents`, `using Rask.Cqrs;` deleted) is the renamed-API fix's, on the compiler's error |
| **RASK351** | removes the retired `IUpdatable` / `IDeletable` and writes the opener in its place — `public void Update(UpdateRequest r) => base.Update(r);`, `public new void Delete() => base.Delete();`, `public static Task<X> Create(CreateRequest r) => Create<X>(r);` for an aggregate that relied on the default Create (an existing public `Delete()` gets `new`); turns `ISoftDeletes` into `public Moment? ArchivedAt { get; }` with the `Archive()` / `Restore()` openers, adds `partial` where a request opener is written, and makes a `private static` factory the public opener — same name and parameters, `public static Task<X> Create(…) => Create<X>(() => …)`; a file with no `System.Threading.Tasks` in scope (a project without implicit usings) gets the `using` too (Fix all supported: every shape in one pass) |
| **RASK361** | declares the aggregate `partial`, so the `CreateRequest` / `UpdateRequest` its opener takes is generated into it (Fix all supported) |
| **RASK364** | rewrites the menu item that said `.SignOut()` as `Ui.MenuItem.Icon(Ui.IconName.ArrowRightStartOnRectangle).OnClick(() => User.SignOut())["Kijelentkezés"]`, keeping words it already had |
| **RASK368** | writes `Moment` in place of Rask's retired `Timestamp` — `public Timestamp CreatedAt` → `public Moment CreatedAt`, `Timestamp.Now` → `Moment.Now` (Fix all supported) |
| **RASK369** | declares a value object from the property's validation attributes (`[Required, StringLength(200)] string? Name` → `SupplierName Name` beside `record SupplierName(string Value) : Text(Value, MaxLength: 200)`); takes a `[Required]` off (`[Required] CompanyId? Company` → `CompanyId Company`) or a `[DataType]` (Fix all supported) |
| **RASK370** | `IValidatableObject` → `IRules`, `Validate(ValidationContext)` → `public async IAsyncEnumerable<Problem> Rules()` (on an aggregate or entity: `protected override … Saving()`), `new ValidationResult("…", [nameof(X)])` → `Problem.At(X, "…")` (Fix all supported) |
| **CS0117** on `X.MayY` | the generated `MayY` is gone: writes `await Current.IsAuthorized<X>(nameof(X.Y))` where an `await` can be written (Fix all supported) |
| **CS8917** / **CS1662** in `b.Operation(c => c.Update, …)` | a group no lambda can name (the aggregate's own `Update(…)` beside the base's `Update(object)`): writes the request form `b.Operation<X.UpdateRequest>(…)`, the other arguments kept (Fix all supported) |
| **RASK372** | rewrites `builder.Services.AddRask(…)` as `builder.AddRask(…)`, every argument kept |
| **RASK377** | writes the culture member for a tag: `AddRask(culture: "hu")` → `AddRask(culture: Culture.Hu)`, `c.SupportedCultures.Add("en-gb")` → `Culture.EnGB`, adding `using Rask.Values;` where it is missing (Fix all supported) |
| **RASK378** | carries the version through a projected row: `record DriverRow(int Id, string Name)` → `record DriverRow(int Id, RowVersion Version, string Name)` and `new DriverRow(d.Id, d.Name)` → `new DriverRow(d.Id, d.Version, d.Name)`, adding `using Rask.Values;` where it is missing — offered when the query reads that one aggregate and every `new DriverRow(…)` is a projection |
| **RASK379** | writes the entry where the save follows at once: `var x = X.New(r); await x.Save();` → `var x = await X.Create(r);`, and `db.AddRange(rows.Select(r => X.New(r))); await db.SaveChangesAsync();` → `await X.Create(rows);` on a context the method made for it alone (Fix all supported) |
| **RASK381** | hands the entry its request: `Product.Create(ProductName.Create("Tea"), price, note: "x")` → `Product.Create(new() { Name = "Tea", Price = price.Value, Note = "x" })`, an update's id and version kept beside it, rows written in place as the request's own, a parameter left out still left out, comments kept; and `new StampRow("paid")` → `new StampRow { Text = "paid" }` (Fix all supported) |
| **RASK373** | says the refusal in one line: `if (closed) throw new PeriodClosed();` → `Conflict.When(closed, Texts.Closed);`, `if (lastDay < firstDay) throw new EndsBeforeStart();` → `UnprocessableContent.When(lastDay < firstDay, () => lastDay, Texts.EndsBeforeStart);`, and deletes the class (its file too, when nothing else is left in it) once nothing uses it (Fix all: document, project, solution) |
| **RASK384** | awaits without it: `await Save().ConfigureAwait(false)` → `await Save()` (Fix all supported) |
| **RASK385** | returns the children from the content function: `Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name)]` → `Ui.Form.Model(Model)[r => [Ui.Input.Bind(() => r.Name)]]` — the model's name is written `r` only where that is certainly the same object, and stays as it was anywhere else (Fix all supported) |

These are delivered by `Rask.Generators.CodeFixes`, packed alongside the analyzers in the
`Rask.Server` / `Rask.Wasm` packages — no extra reference needed.

A fix is offered only when the rewrite means exactly what you wrote. **RASK014's is withheld when the
construction has arguments or an object initializer**: a chain sets each property by name in its own
step, so moving positional constructor arguments across would compile and mean something else — and an
object initializer is only legal after `new`. In those cases the error stands with its message, which
already spells out the chain to write.

Every RASK diagnostic reports under the single category **`Rask`**, so one `.editorconfig` line covers
the family:

```ini
dotnet_analyzer_diagnostic.category-Rask.severity = warning
```

| ID | Severity | Summary |
|----|----------|---------|
| [RASK001](#rask001) | Hidden | Property is a required chain step |
| [RASK002](#rask002) | Warning | `required` property cannot be honored by the chain |
| [RASK003](#rask003) | Error | Malformed route template |
| [RASK004](#rask004) | Error | Route segment has no matching property |
| [RASK006](#rask006) | Error | `[QueryParam]` applied to a path-segment property |
| [RASK007](#rask007) | Error | `[ParentRoute]` cycle |
| [RASK008](#rask008) | Error | `[RouteParam]` without a matching path segment |
| [RASK009](#rask009) | Error | `[RouteParam]` on a non-routed class |
| [RASK010](#rask010) | Error | `[QueryParam]` on a non-routed class |
| [RASK011](#rask011) | Error | Route/query param type must implement `IParsable<T>` |
| [RASK012](#rask012) | Error | Multiple `[NotFound]` components |
| [RASK013](#rask013) | Error | `[NotFound]` cannot be combined with `[Route]` |
| [RASK014](#rask014) | Error | Components must be built through a chain |
| [RASK015](#rask015) | Error | Orphan scoped-CSS file |
| [RASK016](#rask016) | Error | Ambiguous scoped-CSS match |
| [RASK017](#rask017) | Error | Orphan scoped-TS file |
| [RASK018](#rask018) | Error | Ambiguous scoped-TS match |
| [RASK019](#rask019) | Error | `<head>` is a framework-managed slot |
| [RASK020](#rask020) | Warning | Scoped-TS simple-name collision |
| [RASK021](#rask021) | Warning | Root component must not render the page shell |
| [RASK022](#rask022) | Error | List item is missing a `Key` |
| [RASK023](#rask023) | Warning | `Img` is missing `Alt` text |
| [RASK024](#rask024) | Warning | `UseAuthentication()` must precede `MapRask()` |
| [RASK026](#rask026) | Warning | Redundant `StateHasChanged` in a Rask callback |
| [RASK028](#rask028) | Error | Ambiguous job handler (more than one handler for a job) |
| [RASK029](#rask029) | Warning | Handler cannot be registered (open generic, no public constructor, or unnameable) |
| [RASK031](#rask031) | Warning | Two pages resolve to the same route |
| [RASK033](#rask033) | Warning | Hardcoded path for internal navigation instead of the generated route URL |
| [RASK035](#rask035) | Warning | Background job type cannot be registered |
| [RASK036](#rask036) | Warning | A chain-entry host must be `partial` |
| [RASK037](#rask037) | Warning | `using` alias is hidden by a chain entry |
| [RASK038](#rask038) | Error | Chain does not set a required property |
| [RASK039](#rask039) | Warning | Chain is split across statements, so its required properties can't be checked |
| [RASK040](#rask040) | Warning | Two components share a simple name, so neither can have a chain entry |
| [RASK041](#rask041) | Warning | The chain surface's shared pending-bit budget is exhausted |
| [RASK043](#rask043) | Warning | Markup is written outside a component, a test or a mail |
| [RASK044](#rask044) | Warning | Chain sets the same property twice |
| [RASK045](#rask045) | Warning | Component built by a chain is assigned to afterwards |
| [RASK051](#rask051) | Error | Translation catalog is malformed |
| [RASK052](#rask052) | Warning | Translation catalog disagrees with the neutral catalog |
| [RASK053](#rask053) | Error | An `[OffThread]` call has no wire encoding |
| [RASK055](#rask055) | Error | Scoped JavaScript is no longer supported |
| [RASK060](#rask060) | Warning | `AddRask` is called twice on the same service collection |
| [RASK071](#rask071) | Error | ASP.NET route attribute on a Rask component |
| [RASK072](#rask072) | Warning | Entity `Configure` method will not be called |
| [RASK073](#rask073) | Warning | Strongly-typed id has no usable value |
| [RASK074](#rask074) | Warning | More than one user type |
| [RASK084](#rask084) | Error | Model state can be changed from outside the type |
| [RASK085](#rask085) | Warning | Entity exposes a mutable collection of entities |
| [RASK087](#rask087) | Error | Aggregate reaches across a boundary instead of holding an id |
| [RASK089](#rask089) | Warning | Id looks like a reference but no navigation was inferred |
| [RASK090](#rask090) | Warning | Two entities want one DbContext set name, so neither is generated |
| [RASK092](#rask092) | Warning | A unit reads wrong for its count (`2.Hour`, `1.Hours`) |
| [RASK093](#rask093) | Error | An awaitable result is dropped, so the call never runs |
| [RASK094](#rask094) | Warning | A scoped TypeScript export gets no typed method on its component |
| [RASK095](#rask095) | Error | A chain skips a required step |
| [RASK096](#rask096) | Error | An event is declared as a delegate, so its chain setter is unreachable |
| [RASK097](#rask097) | Error | A route helper's name collides with a nested `Routes` class |
| [RASK098](#rask098) | Warning | A web API member is missing from a browser `<RaskBrowserTargets>` names |
| [RASK099](#rask099) | Warning | A `<RaskBrowserTargets>` entry is not `<browser> >= <version>` |
| [RASK101](#rask101) | Error | An authorization attribute on a job handler is not one Rask reads |
| [RASK103](#rask103) | Error | A constructor-built value object holds a value object of several values |
| [RASK104](#rask104) | Warning | A static member keeps a component built from a chain entry, sharing one render's slot across pages |
| [RASK105](#rask105) | Error | A value object compares by reference |
| [RASK106](#rask106) | Error | A key of several columns cannot be built, or an aggregate's form cannot carry a row keyed by one |
| [RASK107](#rask107) | Error | An aggregate or a child entity is made with `new` outside the type that guards it |
| [RASK108](#rask108) | Warning | A read face's collection of the rows that point at it would take a name already used |
| [RASK109](#rask109) | Warning | A call to an `[Authorize]` component method cannot be checked where it is written |
| [RASK110](#rask110) | Error | More than one class implements `IRaskModel` |
| [RASK111](#rask111) | Warning | A collection of value objects with no list behind it is a NULL column |
| [RASK112](#rask112) | Error | A relationship configured in `Configure` has no free name for its read navigation |
| [RASK113](#rask113) | Error | More than one aggregate says `ITenant` or `IUser` |
| [RASK114](#rask114) | Error | The tenant's or the user's key cannot be the current one |
| [RASK115](#rask115) | Warning | Tenant-scoped tables and no tenant aggregate |
| [RASK116](#rask116) | Warning (off unless `<RaskStrict>`) | Test is not named as a sentence |
| [RASK117](#rask117) | Error | A cached fragment holds something interactive |
| [RASK118](#rask118) | Warning | A chain step is called on a component type outside a component |
| [RASK119](#rask119) | Warning | Redundant `StateHasChanged` in `OnMount`/`OnUpdated` |
| [RASK120](#rask120) | Warning | An event callback captures a `for` loop's variable |
| [RASK121](#rask121) | Warning | A `[JSInvokable]` method is not `public` |
| [RASK122](#rask122) | Warning | The signed-in user is kept without following `IUserProvider.Changed` |
| [RASK123](#rask123) | Error | An `[OffThread]` method cannot run in a Web Worker |
| [RASK126](#rask126) | Warning | Lazy-loading proxies on a context that does not allow lazy loading |
| [RASK127](#rask127) | Error | A value object declared from a base record is made past its rules |
| [RASK128](#rask128) | Warning | A column is configured differently from its value object |
| [RASK129](#rask129) | Error | A value object declared from a base record is not `sealed partial` |
| [RASK130](#rask130) | Info | An aggregate stores a bare value where a value object would hold its rules |
| [RASK131](#rask131) | Warning | A property is named by `[DisplayName]`, which Rask never reads |
| [RASK132](#rask132) | Warning | A value object's `Validate` is never asked: declare it from a base record |
| [RASK133](#rask133) | Info | An aggregate is written on a DbContext around its own operations |
| [RASK134](#rask134) | Error | Markup is written in a component |
| [RASK135](#rask135) | Warning | A query compares a `BelongsTo` with another reference |
| [RASK138](#rask138) | Info (Error under `<RaskStrict>`) | A form's write is not named `Create` or `Update` |
| [RASK140](#rask140) | Info | Domain code reads the machine's clock |
| [RASK141](#rask141) | Info | Domain code looks up a service |
| [RASK142](#rask142) | Info | Database work run side by side inside a transaction |
| [RASK143](#rask143) | Info | `[Key]` on an aggregate or an entity |
| [RASK145](#rask145) | Warning (Error under `<RaskStrict>`) | An event reads a key the database has not produced yet |
| [RASK146](#rask146) | Error | A trait the class cannot carry |
| [RASK147](#rask147) | Warning (Error under `<RaskStrict>`) | The domain holds a bare `DateTime` |
| [RASK149](#rask149) | Info | A constructor Rask does not need |
| [RASK150](#rask150) | Warning | A required value object starts from a placeholder |
| [RASK151](#rask151) | Warning | One value object is stored at different sizes |
| [RASK165](#rask165) | Warning | A configuration call the generators read is written where they cannot see it |
| [RASK166](#rask166) | Info | A property only its constructors set can be `{ get; }` |
| [RASK167](#rask167) | Warning (Error under `<RaskStrict>`) | A moment of the app's own clock is written into a column kept as UTC |
| [RASK168](#rask168) | Error | A query compares a secret |
| [RASK169](#rask169) | Warning | A column's size belongs in its value object |
| [RASK171](#rask171) | Warning | An operation's parameter takes a name its generated entry needs |
| [RASK172](#rask172) | Error | How an operation runs is written where its generated entry cannot read it |
| [RASK173](#rask173) | Error · quick-fix | A static method hands back an aggregate it has not saved |
| [RASK176](#rask176) | Error | An event carries a password or a secret |
| [RASK177](#rask177) | Info | Code written for one database |
| [RASK178](#rask178) | Info | A transaction writes two aggregates without saying why |
| [RASK179](#rask179) | Error | An `On` is not an event handler |
| [RASK180](#rask180) | Error | Children are changed outside their aggregate |
| [RASK184](#rask184) | Info | An aggregate refuses with an exception no form can show |
| [RASK185](#rask185) | Info | An aggregate is loaded outside the transaction that changes it |
| [RASK186](#rask186) | Info | An update runs an operation that has a generated entry |
| [RASK187](#rask187) | Info | A raw ExecuteUpdate or ExecuteDelete writes an aggregate's rows |
| [RASK191](#rask191) | Error | An event handler cannot be registered |
| [RASK192](#rask192) | Info | The configuration says what Rask's conventions already say |
| [RASK193](#rask193) | Info (Error under `<RaskStrict>`) | A child list exposed by hand |
| [RASK194](#rask194) | Error | A `BelongsTo` cannot be mapped |
| [RASK195](#rask195) | Error | A `BelongsTo` is loaded with the aggregate that holds it |
| [RASK196](#rask196) | Info | Another aggregate's plain key held by hand |
| [RASK197](#rask197) | Retired | Was: a `NoOverlap` rule leaving the tenant out; the number stays unused |
| [RASK198](#rask198) | Warning (Error under `<RaskStrict>`) | A factory leaves a member unset |
| [RASK199](#rask199) | Warning (Error under `<RaskStrict>`) | A member starts as `null!` |
| [RASK201](#rask201) | Info (Error under `<RaskStrict>`) | A `HasMany` not declared with `= []` |
| [RASK202](#rask202) | Info | A type takes the name of an aggregate's lifecycle event |
| [RASK203](#rask203) | Error · quick-fix | A rule method Rask no longer asks: `Rules()`, `ChangeRules()`, `DeletionRules()`, `Validate()`, `ValidateDelete()` |
| [RASK205](#rask205) | Error | An event handler changes another aggregate itself |
| [RASK207](#rask207) | Error | A form trait that makes nothing any more |
| [RASK208](#rask208) | Error | `IBroadcasts` is retired |
| [RASK209](#rask209) | Info (Error under `<RaskStrict>`) | Raw SQL in app code |
| [RASK210](#rask210) | Warning | An event in `events.manifest` is gone, and its rows may still wait |
| [RASK211](#rask211) | Info | An event is not in `events.manifest` |
| [RASK212](#rask212) | Warning (Error under `<RaskStrict>`) | An event carries an aggregate or an entity |
| [RASK213](#rask213) | Info (Error under `<RaskStrict>`) | A migration sends hand-written SQL |
| [RASK214](#rask214) | Error | A rule is given to a write the aggregate does not have, so nothing asks it |
| [RASK215](#rask215) | Warning | A call to an `[Uninterruptible]` method is not waited for at shutdown |
| [RASK227](#rask227) | Error | An operation's `manyAggregates` argument is given in place |
| [RASK228](#rask228) | Error | An aggregate's `[Authorize]` names a policy nothing registers |
| [RASK229](#rask229) | Error | An authorization check names no write of the aggregate |
| [RASK230](#rask230) | Error | `IsNew` and `IsChanged(…)` are retired: the hooks say which save it is |
| [RASK238](#rask238) | Error | An aggregate names a tenant's aggregate but belongs to no tenant |
| [RASK239](#rask239) | Error · quick-fix | An entity's key is written by hand |
| [RASK240](#rask240) | Error · quick-fix | The user is not `partial` |
| [RASK241](#rask241) | Error · quick-fix | Route segment carries a constraint |
| [RASK242](#rask242) | Error · quick-fix | Route or query name repeats the property's |
| [RASK243](#rask243) | Error · quick-fix | A route is gone to by its own `Go()` |
| [RASK244](#rask244) | Info | Two properties are the ends of one range |
| [RASK245](#rask245) | Error | A sortable column is given nothing to order by |
| [RASK260](#rask260) | Error · quick-fix | Data is read in `Render` |
| [RASK261](#rask261) | Error · quick-fix | A component runs an aggregate's method |
| [RASK262](#rask262) | Error | A query writes |
| [RASK263](#rask263) | Error · quick-fix | An `On` only reloads a query |
| [RASK264](#rask264) | Error | A query or command reads a local |
| [RASK265](#rask265) | Error | A query listens for what is not an event |
| [RASK267](#rask267) | Error | A row whose `TenantId` is required is written inside `Tenant.None()` |
| [RASK268](#rask268) | Error | A page over a list has an address outside the list's |
| [RASK269](#rask269) | Error · quick-fix | Another aggregate's or its child's typed id stored by hand |
| [RASK295](#rask295) | Error | A computed reference cannot be computed by the database |
| [RASK296](#rask296) | Info · quick-fix | A computed reference declared with `Computed(…)` |
| [RASK297](#rask297) | Error | A query reads a getter whose body no query can hold |
| [RASK298](#rask298) | Warning (Error under `<RaskStrict>`) · quick-fix | A catch Rask's reads and writes never reach |
| [RASK299](#rask299) | Info · quick-fix | A row read by its id through a filter |
| [RASK300](#rask300) | Info · quick-fix | A read face's id column compared where its navigation says the same |
| [RASK301](#rask301) | Info · quick-fix | A query reads `.Value` where the value object says it |
| [RASK302](#rask302) | Error | A `HasOne` or `BelongsToThrough` cannot be read: no path, two, or a setter |
| [RASK303](#rask303) | Warning · quick-fix | A `Configure` line something else says |
| [RASK304](#rask304) | Info | An initializer the database cannot default to |
| [RASK308](#rask308) | Error · quick-fix | A read face's navigation compared with the default id |
| [RASK309](#rask309) | Error | A child list is written by hand |
| [RASK316](#rask316) | Error | A query reads a member of a code |
| [RASK317](#rask317) | Error | A code is not declared as Rask writes one |
| [RASK318](#rask318) | Error | Two values of a code are stored as the same value |
| [RASK319](#rask319) | Error | A `HasMany` of another aggregate |
| [RASK320](#rask320) | Error | An entity is the part of more than one parent |
| [RASK321](#rask321) | Error | A delete cascades across aggregates |
| [RASK322](#rask322) | Error | A static method of one aggregate writes another |
| [RASK323](#rask323) | Error | A unique value's or exclusive range's type arguments do not say its key |
| [RASK324](#rask324) | Error | A unique value's or exclusive range's condition is no index filter |
| [RASK325](#rask325) | Warning · quick-fix | A unique index is declared through the builder |
| [RASK326](#rask326) | Warning · quick-fix | The Id of an optional reference is read without proof it is set |
| [RASK327](#rask327) | Error | A unique value's or exclusive range's condition or refusal reads another entity |
| [RASK331](#rask331) | Error | A component is handed a `DbContext` |
| [RASK332](#rask332) | Info · quick-fix | A component resolves a server-only service (Error under `wasm`, `auto`) |
| [RASK333](#rask333) | Info | A component holds the service container (Error under `wasm`, `auto`) |
| [RASK334](#rask334) | Info | A frozen call takes a value that cannot travel (Error under `wasm`, `auto`) |
| [RASK335](#rask335) | Info | A frozen call takes a delegate (Error under `wasm`, `auto`) |
| [RASK336](#rask336) | Error · quick-fix | A component field cannot move with the page (under `auto` only) |
| [RASK337](#rask337) | Error · quick-fix | A form is over its entry's request |
| [RASK349](#rask349) | Error · quick-fix | Rask.Cqrs is retired |
| [RASK350](#rask350) | Warning | An `[OffThread]` method is taken as a delegate |
| [RASK351](#rask351) | Error · quick-fix | A retired `IUpdatable` / `IDeletable` / `ISoftDeletes` marker, or a private factory |
| [RASK352](#rask352) | Error | A draft names a member the aggregate does not store |
| [RASK353](#rask353) | Error | A draft member's type does not map |
| [RASK354](#rask354) | Error | A create draft leaves out a required stored member |
| [RASK355](#rask355) | Error | A draft's type is unknown |
| [RASK356](#rask356) | Error | A draft names something a draft never writes |
| [RASK361](#rask361) | Error · quick-fix | A request opener on an aggregate that is not partial |
| [RASK362](#rask362) | Error | `Ui.AppFrame` is retired |
| [RASK363](#rask363) | Error | `ClearsOnDelete()` on a reference that cannot be empty |
| [RASK364](#rask364) | Error · quick-fix | A menu item's `.SignOut()` is retired |
| [RASK365](#rask365) | Error | A retired storage marker: the property is the declaration |
| [RASK367](#rask367) | Warning | A constructor asks for an interface nothing registers |
| [RASK368](#rask368) | Error · quick-fix | `Timestamp` is `Moment` now |
| [RASK369](#rask369) | Error · quick-fix | A validation attribute Rask no longer asks |
| [RASK370](#rask370) | Error · quick-fix | `IValidatableObject`, which Rask no longer asks |
| [RASK371](#rask371) | Error | The app's own classes ask for each other |
| [RASK372](#rask372) | Warning · quick-fix | `AddRask` on the host builder's `Services` |
| [RASK373](#rask373) | Info · quick-fix | A refusal class that says nothing but its sentence |
| [RASK374](#rask374) | Error | A tenant scope can outlive the work it was opened for |
| [RASK375](#rask375) | Error · quick-fix | An aggregate keeps a tenant key but belongs to no tenant |
| [RASK377](#rask377) | Error · quick-fix | A culture written as its tag where Rask takes a `Culture` |
| [RASK378](#rask378) | Warning · quick-fix | A page's write keyed by a projected row is not checked against what the page showed |
| [RASK379](#rask379) | Error · quick-fix | `X.New(…)` is gone |
| [RASK380](#rask380) | Warning | A box is drawn unticked where the aggregate may start it ticked |
| [RASK381](#rask381) | Error · quick-fix | An entry takes its request, not the request's members as parameters |
| [RASK382](#rask382) | Error | A request leaves out a member its entry may not be called without |
| [RASK383](#rask383) | Error | The request of an entry is not generated, as the entry takes a value no request holds |
| [RASK384](#rask384) | Warning | A component's state is changed after `ConfigureAwait(false)` |
| [RASK385](#rask385) | Error · quick-fix | A form is given children it does not draw |

**Retired, never recycled:** RASK005, RASK025, RASK027, RASK030, RASK032, RASK034, RASK042, RASK046, RASK047, RASK048,
RASK049, RASK050, RASK054, RASK056, RASK057, RASK058, RASK059, RASK061, RASK062, RASK063, RASK064, RASK065, RASK066, RASK067, RASK068, RASK069, RASK070,
RASK075, RASK076, RASK077, RASK078, RASK079, RASK080, RASK081, RASK082, RASK083, RASK086, RASK088, RASK091, RASK100, RASK102, RASK124, RASK125, RASK136, RASK137, RASK139, RASK144, RASK148, RASK170, RASK174, RASK175, RASK181, RASK182, RASK183, RASK189,
RASK190, RASK200, RASK204, RASK206, RASK222, RASK223, RASK224, RASK280–RASK286 (Rask's own HTTP API layer, removed), RASK357
(folded into RASK351), the islands build's
RASKISLAND001–019, the npm front-end build's RASKSPA001–005 and RASKSPA007, and the FluentValidation integration's
RASKVAL001–002. Each guarded a mistake that can no
longer be written; a suppression that names one is dead and can be deleted.

---

## RASK001
**Property is a required chain step** · Hidden

A non-nullable reference-type property with no initializer becomes a **required step** — one the chain
must take before it produces a component at all. A property the router fills — a path segment of reference type,
`[RouteParam]`, or a `[QueryParam]` of any type — is not: an absent query parameter is its initializer or its type's
default ([routing](routing.md#route-and-query-parameters)). This is informational: the generator already enforces
it through the chain's type, but the property isn't marked `required` at the language level.

```csharp
public sealed partial class Badge : Component
{
    public string Label { get; set; }   // RASK001 suggestion: add `required`
}
```

**Fix (optional):** add `required` for language-level enforcement (**quick-fix available** — the IDE
lightbulb inserts it), or make the property nullable
(`string? Label`) if it should be optional. HTML-attribute props are intentionally declared nullable
to stay ergonomic. See [what becomes a step](getting-started.md#6-why-homepage-already-chains-the-generated-surface).

## RASK002
**`required` property cannot be honored by the chain** · Warning

A property is marked `required`, but the chain can't set it. This fires in exactly one
shape: the component has **both** a dependency-injected constructor **and** a parameterless
constructor, **and** the `required` property carries a member initializer. The entry then builds
the component with `new C()`, but an initializer-carrying property is not one the steps can
set, so nothing ever assigns it and the consumer build fails with `CS9035`.

> A DI constructor with **no** parameterless constructor is fine: the entry builds the component
> with `ActivatorUtilities.CreateInstance` (which runs your DI constructor, so injected services are
> set) and the steps assign afterwards — so a `required` property with no member initializer
> is honored. RASK002 does **not** fire in that case.

**Fix:** remove the member initializer so the `required` property becomes a chain step,
**or** remove `required`. Framework services (`RouteState`, `HttpClient`, `IJSRuntime`)
should come through the constructor, never as settable properties.

## RASK003
**Malformed route template** · Error

A `[Route("...")]` template can't be parsed (unbalanced braces, empty segment, illegal constraint).

**Fix:** correct the template, e.g. `[Route("/users/{id}")]`.

## RASK004
**Route segment has no matching property** · Error

A `{segment}` in the route has no public settable property of its name to bind to. A segment fills the property it
names with no attribute — `[Route("/drivers/{Id}")]` fills `Id` — and its type is what the segment must be.

**Fix:** add the property: `public required DriverId Id { get; init; }`. A property named otherwise says which segment
it reads: `[RouteParam("id")] public DriverId DriverId { get; init; }`.

## RASK006
**`[QueryParam]` applied to a path-segment property** · Error

A property is bound by a `{path}` segment **and** marked `[QueryParam]`. A value can't come from both.

**Fix:** take `[QueryParam]` off — the segment of its name fills it; reserve `[QueryParam]` for query-string values.

## RASK007
**`[ParentRoute]` cycle** · Error

`[ParentRoute(typeof(...))]` links form a cycle, so no root can be established.

**Fix:** break the cycle so the parent chain terminates at a top-level route.

## RASK008
**`[RouteParam]` without a matching path segment** · Error

A property is `[RouteParam]` but no `{segment}` in the template (or an ancestor's, via
`[ParentRoute]`) matches its name.

**Fix:** add the segment to the template, or rename the property/segment to match.

## RASK009
**`[RouteParam]` on a non-routed class** · Error

`[RouteParam]` sits on a class that isn't a valid route target (no `[Route]`, not reachable via
`[ParentRoute]`).

**Fix:** add `[Route]` to the class, or remove the attribute.

## RASK010
**`[QueryParam]` on a non-routed class** · Error

As RASK009, for `[QueryParam]`. Query binding only applies to routed pages.

**Fix:** add `[Route]`, or remove `[QueryParam]`.

## RASK011
**Route/query param type must implement `IParsable<T>`** · Error

A path segment's or a `[QueryParam]` property's type can't be parsed from a URL string. Bound types must
be `string`, an enum (read by its member's name in camelCase: `?dir=descending`; a word it does not know leaves the
property its initializer) or implement `System.IParsable<T>` (every built-in numeric, `Guid`, `DateOnly`, `DateTime`,
`bool` and typed id qualify), and a `[QueryParam]` may be a `DateRange` (`?days=2026-11-01/2026-11-30`, never a path
segment). A `[QueryParam]` may also be a list of such a type —
`T[]`, `IReadOnlyList<T>`, `IReadOnlyCollection<T>` or `IEnumerable<T>` with a non-nullable `T`, read from its
key repeated with brackets, `drivers[]=a&drivers[]=b` ([routing](routing.md#a-list-is-the-key-repeated-with-)); any
other collection, and a list bound to a path segment, raises it.

**Fix:** use a parsable type — an enum for a closed set of words, a typed id for a record.

## RASK012
**Multiple `[NotFound]` components** · Error

More than one `[NotFound]` catch-all page exists in the assembly; only one is allowed.

**Fix:** keep a single `[NotFound]` page and remove the duplicate.

## RASK013
**`[NotFound]` cannot be combined with `[Route]`** · Error

A class carries both `[NotFound]` and `[Route]`. `[NotFound]` is the catch-all and matches no
specific path.

**Fix:** remove `[Route]` from the not-found page.

## RASK014
**Components must be built through a chain** · Error

`new SomeComponent()` was used outside `Rask.Core`. Components are built by naming them and chaining
onto them, which is what routes the first step through `GetOrCreate` — the identity the runtime
reconciles across renders — and what wires keys, children, and DI consistently. `new` skips all of it,
and can also produce a component whose required properties were never set.

```csharp
// ✗ new HTMLDivElement()
// ✓ Div.Class("panel")[ ... ]
```

**Fix:** name it and chain onto it — `Counter.Start(3)`, or `Counter` alone when it needs nothing. An element
is named by its tag, not its type: the message and the quick fix turn `new HTMLDivElement()` into `Div`, and a
type several tags share (`new HTMLElement()`) gets no quick fix, since only you know whether it was an `Em` or a
`Section`. In
test files that deliberately construct components directly, opt out per file with
`#pragma warning disable RASK014`.

## RASK015
**Orphan scoped-CSS file** · Error

A `{Name}.css` sibling has no matching `Component` subclass named `{Name}` in the same folder, so it
can't be scoped to anything.

**Fix:** rename the file to match its component, move it next to the right component, or exclude it
with `<RaskScopedCssAutoInclude>false</RaskScopedCssAutoInclude>` if it's a global stylesheet.
`bin/`, `obj/`, `node_modules/` and `wwwroot/` are already excluded, so a global stylesheet under
`wwwroot/` — the placement [js-interop.md](js-interop.md#scoped-css) recommends — never trips this.

## RASK016
**Ambiguous scoped-CSS match** · Error

A `{Name}.css` file matches more than one component class named `{Name}` (e.g. two `Card` types in
different namespaces but the same folder).

**Fix:** disambiguate by moving one component/file so each `.css` has exactly one match.

## RASK017
**Orphan scoped-TS file** · Error

As RASK015, for a `{Name}.ts` sibling with no matching component.

**Fix:** rename/move the file, or opt the file out of auto-inclusion with
`<RaskScopedTsAutoInclude>false</RaskScopedTsAutoInclude>`.

## RASK018
**Ambiguous scoped-TS match** · Error

As RASK016, for `{Name}.ts` matching multiple component classes.

**Fix:** disambiguate so each `.ts` file maps to one component.

## RASK019
**`<head>` is a framework-managed slot** · Error

Children were passed to `Head[…]`. Rask collects, dedupes, and splices head content itself, so the
`<head>` element doesn't take children.

**Fix:** override `protected override Component? HeadAssets => ...` on any component and return your
`Title`/`Meta`/`Link`/`Script` — a single tag, or a collection expression like
`HeadAssets => [Title["..."], Meta.Name("description").Content("...")]`. See [the head guide](getting-started.md).

## RASK020
**Scoped-TS simple-name collision** · Warning

Two or more components with scoped TypeScript share the same simple type name. The browser-side
namespace key `window.Rask["Name"]` is shared, and the last registration silently wins.

**Fix:** rename one component, move it to a differently-named sibling, or expose its exports under a
sub-namespace inside the TypeScript file. Promote to an error with
`<WarningsAsErrors>RASK020</WarningsAsErrors>`.

## RASK021
**Root component must not render the page shell** · Warning

The root `TApp` renders into `<body>` — Rask emits the doctype, `<html>`, `<head>` and `<body>` around
whatever it returns. A root that builds them itself nests a second document *inside* the body, which
the HTML parser silently unwraps: the page keeps rendering, and quietly loses the nested tags'
attributes. Nothing fails, so this warning is the only signal there is.

```csharp
// ✗ RASK021 — the root builds the document
protected override Component? Render() =>
    [Doctype, Html.Lang("en")[Head, Body[Router]]];

// ✓ the root renders the body's content
protected override Component? Render() => Router;
```

**Fix:** return the body's content (usually `Router`) and move the shell's pieces to the overrides
that own them — `<head>` content to `Head`, `<html lang>` to `HtmlLang`, `<html dir>` to `HtmlDir`, `<body class>` to `BodyClass`,
and a genuinely custom document to `Shell(head, body)`, which receives the framework's `<head>` and the
rendered body as parameters. Do **not** add a runtime `<script>`; it's auto-appended to `<body>`.
`Doctype`/`Html`/`Head`/`Body` stay ordinary tag components for documents you build by hand
(`ToHtml()`, an email body) — they have just left the app-authoring path. See
[the document and the `HeadAssets` override](getting-started.md#7-the-document-and-the-headassets-override).

## RASK022
**List item is missing a `Key`** · Error (a plain element row: Warning)

A Rask component appears in a sibling-list context (a `.Select`/`.SelectMany` projection, or `.Add`
in a loop) without a `Key`. Keyless items reconcile **by position**, which loses focus and input state
and emits untrusted structural diffs on insert/remove/move.

For a **component row** — anything that renders itself (it overrides `Render()`: your own row or card,
a `Ui.*` part that draws its own markup) — position also decides which instance is reused, so the row's own state and
its own handlers follow the slot rather than the item. That position is its order among the components
of its type the same `Render()` writes. A row inserted at the top hands every row below it the state of
the row above; and an event already on its way — a click on "Delete" on the second row, sent just as the
first row was removed — runs on whichever record sits second **now**, deleting the wrong row (#1243).
Nothing about the handler moved, so the runtime cannot tell, and the build refuses the shape: **a
component row without a `Key` is an error**. A plain HTML element row (`Li[…]`) has no instance of its
own for an event to reach by mistake, so it stays a warning.

Both chain spellings are recognised — `Li[…]` and `Li.Class("c")[…]`. The chain went unreported until
#704, when the only surface this checked was a factory call: the check matched a method named after the
component, and a chain has none.

```csharp
// ✗ RASK022 (error) — the row component is reused by position
orders.Select(o => OrderRow.Order(o))
// ✓ the instance, its state and its events stay with the record
orders.Select(o => OrderRow.Order(o).Key(o.Id))

// ✗ RASK022 (warning) — items.Select(i => Li[ i.Name ])
// ✓ items.Select(i => Li.Key(i.Id)[ i.Name ])
```

**Fix:** add a stable `.Key(row.Id)` — an entity id, never the loop index (an index is the position
again). A list that is meant to be positional (a demo of exactly this, a benchmark) keeps building under
`#pragma warning disable RASK022` with a comment saying why. See [keyed lists](getting-started.md) and
the [live-rendering architecture](architecture/live-rendering.md) for why identity beats position.

## RASK023
**`Img` is missing `Alt` text** · Warning

An `Img` is built without naming `Alt`. Without a text alternative, screen readers fall back to
announcing the file name (or nothing), failing [WCAG 1.1.1](https://www.w3.org/WAI/WCAG21/Understanding/non-text-content).

Both chain spellings are recognised — `Img.Src("/x")` and the bare `Img`. **The chain went unreported
until #704**, when the only surface this checked was a factory call: it matched a static method named
`Img`, and on a chain the outermost call is the `Src` setter — so an accessibility check that the docs'
own examples should have tripped never fired at all.

```csharp
// ✗ Img.Src("/logo.png")
// ✓ Img.Src("/logo.png").Alt("Rask logo")
// ✓ Img.Src("/divider.png").Alt("")   // decorative: empty alt hides it from assistive tech
```

**Fix:** add a meaningful `.Alt(…)`, or the empty string `.Alt("")` for a purely decorative image so
assistive technology skips it (**quick-fix available** — the IDE lightbulb appends `.Alt("")`, which you
then fill in for informative images). See [accessibility](accessibility.md).

## RASK024
**`UseAuthentication()` must precede `MapRask()`** · Warning

`app.MapRask<App>()` is wired before `app.UseAuthentication()`. Rask seeds the live session from
`HttpContext.User` during the initial GET render and the WebSocket upgrade — if the authentication
middleware runs *after* `MapRask`, the principal is empty at that point and every `[Authorize]` page
challenges.

```csharp
// ✗ app.MapRask<App>();
//   app.UseAuthentication();
// ✓ app.UseAuthentication();   // populates HttpContext.User on GET + WS upgrade
//   app.UseAuthorization();
//   app.MapRask<App>();
```

**Fix:** call `app.UseAuthentication()` (and `app.UseAuthorization()`) before `app.MapRask()`. The
warning fires only when both calls are present and `UseAuthentication` is positioned after `MapRask`;
an app with no authentication middleware is left alone. See [authentication](authentication.md).

## RASK026
**Redundant `StateHasChanged` in a Rask callback** · Warning

Rask re-renders the component that *owns* an event/binding callback automatically after the callback
runs — including when a child control raised it (the framework re-renders the delegate's owner, captured
from the lambda's `this`) and after a two-way bound write (the binding re-renders its authoring
component). So calling your own `StateHasChanged()` from inside `OnChange`/`OnClick`/`OnInput`/`OnAnySubmit`/…
or the `AfterBind` hook is dead weight. The tell-tale anti-pattern is reaching for
`.AfterBind(_ => StateHasChanged())` to make derived UI refresh.

```csharp
// ✗ redundant — the framework re-renders this component after OnChange runs:
Select.Of<string>().Value(_pick).OnChange(v => { _pick = v; StateHasChanged(); })
// ✓ just update state; the render is automatic:
Select.Of<string>().Value(_pick).OnChange(v => _pick = v)

// ✗ AfterBind only to force a re-render of a sibling readout:
RadioGroup(() => model.Plan, options, AfterBind: _ => StateHasChanged())
// ✓ a two-way write already re-renders the binding's owner — derived UI updates on its own:
RadioGroup(() => model.Plan, options)
```

**Fix:** remove the `StateHasChanged()` call. If derived UI still isn't updating, the problem is the
*owner* of the callback or binding (write the lambda where it captures the right `this`, or bind the
model the consumer reads), not the render count. The warning fires only for a self-call
(`StateHasChanged()` / `this.StateHasChanged()`) lexically inside a Rask callback; a `StateHasChanged` in
a lifecycle hook (that is [RASK119](#rask119)'s), async loop, or event subscription
(`feed.Updated += StateHasChanged`), or a call on a *different* component, is left alone. Suppressible like any
analyzer.

## RASK028
**Ambiguous job handler** · Error

A job (`IJob`) has **exactly one** `IJobHandler<TJob>`: the [job processor](jobs.md) runs it, so two handlers for the
same job would make it non-deterministic. The generator reports this on each competing handler.

```csharp
public sealed record SendReceipt(int Order) : IJob;
public sealed class MailReceipt : IJobHandler<SendReceipt> { /* ... */ }   // ✗ RASK028
public sealed class PrintReceipt : IJobHandler<SendReceipt> { /* ... */ }  // ✗ RASK028
```

**Fix:** keep a single handler for the job type (merge the logic, or split into two distinct job types). Events are
exempt — an `IEvent` may have any number of handlers.

## RASK029
**Handler cannot be registered** · Warning

A discovered job or event handler can't be registered in DI, so it is skipped: a job of its type finds no handler, and an
event of its type never reaches it. The causes are an **open generic** handler (its type parameters can't be closed at
registration time), a handler with **no public constructor** (the container can't build it), and a handler the
generated registry can't **name** — one declared `file`-local, or `private`/`protected` at any level of its containing
chain. That last group used to emit code that didn't compile (CS0234 / CS0122) instead of being skipped.

```csharp
public sealed record SendReceipt(int Order) : IJob;
public sealed class ReceiptHandler : IJobHandler<SendReceipt>
{
    private ReceiptHandler() { }                                          // ✗ RASK029: no public ctor
    public Task Handle(SendReceipt job) => Task.CompletedTask;
}
```

**Fix:** give the handler a public constructor, make it a closed (non-generic) type, or raise its
accessibility to at least `internal` and move it out of a `file`-local declaration.

## RASK031
**Two pages resolve to the same route** · Warning

Two different top-level pages resolve to the same route, so both match the same URL and which one renders
is arbitrary. Templates are compared the way the **runtime router** matches them, not by raw string — so
these all collide: `/Products` ↔ `/products` (literals match case-insensitively), `/products` ↔
`products/` (surrounding slashes trimmed), and `/item/{Id}` ↔ `/item/{Slug}`
(the router ignores parameter names). The check covers pages **without** a
`[ParentRoute]` (whose template is the full path); parent-composed paths are not resolved here, so
nested-route collisions are not flagged (the check under-reports rather than risk a false positive).

```csharp
[Route("/products")] public sealed partial class ProductList : Component { }   // first — canonical
[Route("/Products")] public sealed partial class ProductGrid : Component { }   // ✗ RASK031: same URL as ProductList
```

A warning, not an error — a collision is a real bug, but the app still runs (it just picks arbitrarily),
so upgrading Rask never hard-breaks a build that compiled before.

**Fix:** give one page a distinct route, or merge the two. Reported on every colliding page after the
first (ordered by fully-qualified name), naming the page it collides with.

## RASK033
**Hardcoded path for internal navigation instead of the generated route URL** · Warning

Rask generates a type-safe route helper — `Routes.<Page>()` — for every page's **primary** `[Route]`
(see [Routing → type-safe URLs](routing.md)). Using the raw path string for internal navigation bypasses
that safety: rename or remove the `[Route]` and the string becomes a silent dead link that still compiles,
whereas `Routes.<Page>()` becomes a compile error you fix immediately. The analyzer flags a string literal
passed to internal navigation — `Go.To("…")` or any `RouteUrl` slot (`NavLink.Href(…)`,
`Ui.NavlistItem.Href(…)`, via the `string → RouteUrl` implicit conversion) — **only** when
the path maps to a generated parameterless route helper.

It deliberately leaves alone:
- **External URLs** — `https://…`, or anything wrapped in `RouteUrl.External("…")`.
- **Parameterised routes** — `/users/42` needs `Routes.UserPage("42")`, which can't be reconstructed from a
  bare literal.
- **Secondary `[Route]` templates** — the helper formats a page's *first* template only, so a literal like
  `/todos/new` on a page whose primary route is `todos` has no `Routes.*()` equivalent and is not flagged.

```csharp
[Route("todos")] public sealed partial class TodosPage : Component { /* … */ }

Go.To("/todos");                    // ✗ RASK033 — use Routes.TodosPage()
NavLink.Href("/todos")["Todos"];    // ✗ RASK033 — string → RouteUrl conversion

Routes.TodosPage().Go();             // ✓ type-safe; a renamed route is a compile error
Go.To("/todos/new");                // ✓ secondary template — no helper, left alone
A.Href("https://example.com")["Docs"];   // ✓ external — untouched
```

**Fix:** call the generated `Routes.<Page>()` (with arguments for any route/query params). For a genuinely
dynamic or external target, use `RouteUrl.External("…")`, or suppress with `#pragma warning disable RASK033`
/ `.editorconfig` (`dotnet_diagnostic.RASK033.severity = none`).

## RASK035
**Background job type cannot be registered** · Warning

A type implementing `IJob` was found, but the generated registry can't map its stored
name to its CLR type — so it is skipped. Enqueuing it still writes a row; the processor then fails to
rehydrate it, records `No registered job type '…'`, and retries until `MaxAttempts` before dead-lettering.
Before this diagnostic existed the type was skipped **silently**, which is exactly what made the failure
hard to place: the job looked queued, then quietly stopped.

The reasons, all about reconstructing a runtime `Type.FullName` from a name the generated file can write:

| Shape | Why |
|-------|-----|
| **Generic** — `record Reindex<T> : IJob` | A closed generic's `FullName` carries assembly-qualified type arguments, so no static key matches. |
| **Nested in a generic** — `class Outer<T> { record Job : IJob; }` | Naming it would leak `T` into the generated file. |
| **`file`-local** — `file record Job : IJob;` | Invisible outside its own file, and its `FullName` carries a synthesized `<file>F0__` segment. |
| **Inaccessible** — `private`/`protected` at any level of its containing chain | The generated registry lives in the same assembly but a different file, so it can't name the type. |

An **abstract** base carrying the marker is skipped without a warning — modelling a hierarchy that way is
normal, and its concrete derivatives register as usual.

```csharp
public class Outer<T>
{
    public sealed record Reindex(int Id) : IJob;           // ✗ RASK035: nested inside the generic type 'Outer'
}

public static class SearchJobs
{
    public sealed record Reindex(int Id) : IJob;           // ✓ nested in a non-generic type is fine
}
```

**Fix:** move the type out of the generic (or `file`-local, or inaccessible) declaration, and make it
non-generic — nesting inside a plain `static class` is the usual way to keep jobs grouped. Suppress with
`#pragma warning disable RASK035` / `.editorconfig` (`dotnet_diagnostic.RASK035.severity = none`) only if
you never enqueue that type.

## RASK036
**A chain-entry host must be `partial`** · Warning

Rask's own components (`Div`, `Span`, …) get their entries from `Rask.Core.RaskMarkup`, which
`Component` derives from — so every component inherits them. **Your** components cannot ride there: a
source generator can only add members to types in the compilation it is running in, and `RaskMarkup`
lives in a referenced assembly. So the entry for each of your components is injected into every *other*
component of yours, which needs a `partial` to inject it into:

```csharp
public sealed class Dashboard : Component        // ✗ RASK036 — no partial to inject into
{
    protected override Component? Render() => Div[SalesCard];   // CS0103: 'SalesCard' not found
}

public sealed partial class Dashboard : Component   // ✓
{
    protected override Component? Render() => Div[SalesCard];
}
```

The same goes for the other two places markup is written: a test (`: ComponentTest`) and a mail (`: Mail`) are
hosts too — any class whose base chain reaches `RaskMarkup` is — so each is declared `partial` for the app's
entries to be written into it. Any other class writes no markup at all ([RASK043](#rask043)).

```csharp
public sealed class HomePageTests : ComponentTest { … }           // ✗ RASK036 — HomePage cannot be injected
public sealed partial class HomePageTests : ComponentTest { … }   // ✓
```

A **nested** host is injected into as well — the generated file re-opens each enclosing type as a
`partial` around it — so every one of them has to be `partial` too. When one is not, this is the warning
you get, naming the nested component that loses its entries:

```csharp
public partial class RouterTests                     // ✓ — enclosing type is partial too
{
    private sealed partial class CounterPage : Component
    {
        protected override Component? Render() => Div["…"];
    }
}
```

The framework's own tags reach a nested component by *inheritance*, where nesting is irrelevant. A
**referenced library's** entries can only be injected — so a nested component whose enclosing chain is
not `partial` would silently lose them, which is what this reports instead.

**Fix:** add `partial`. Suppress with `#pragma warning disable RASK036` / `.editorconfig`
(`dotnet_diagnostic.RASK036.severity = none`) if you never name a component unqualified inside that type.

## RASK037
**`using` alias is hidden by a chain entry** · Warning

Every component type contributes a chain **entry** — a member named after itself,
inherited by every component (`Div`, `Card`, `Line`). Inside a component body a member beats a
`using` alias in simple-name lookup, so an alias that shares an entry's name quietly stops meaning
what it says:

```csharp
using B = Acme.Benchmarks;               // ✗ RASK037 — the <b> tag's entry wins

public sealed partial class Report : Component
{
    protected override Component? Render() =>
        Div[B.Summary.Render()];         // CS1061: 'B' does not contain a definition for 'Summary'
}
```

The compiler's own message is **CS1061** at the *use*, naming a `B` nobody wrote and pointing nowhere
near the alias. It is also unreachable by a quick-fix: by the time the error exists the alias has
already lost the lookup. RASK037 reports it at the alias instead, before it is ever used.

The analyzer flags an alias only when an entry actually claims the name — either on a component
declared in the same file, or (for a `global using` alias) on `Component` itself. Aliases in files
that declare no component are left alone.

**Fix:** rename the alias to something no tag or component uses (`using Bench = Acme.Benchmarks;`).
The two-letter tag names are the ones that bite: `A`, `B`, `I`, `P`, `Td`, `Tr`. Suppress with
`#pragma warning disable RASK037` / `.editorconfig` (`dotnet_diagnostic.RASK037.severity = none`) if
the alias is only ever used outside a component body.

## RASK038
**Chain does not set a required property** · Error

A non-nullable property with no member initializer is **required** — see [RASK001](#rask001). Most
required properties are enforced by the chain's own type: they are steps the component does not exist
until you take. This analyzer covers what that cannot reach — a chain the compiler cannot follow end to
end (see [RASK039](#rask039)), where the property is set by a setter somewhere along the way and leaving
it out compiles cleanly, rendering with a `null` it was never supposed to hold.

```csharp
public sealed partial class Card : Component
{
    public string Title { get; set; }          // required: non-nullable, no initializer
    public string? Note  { get; set; }         // optional
}

Card.Note("later")                             // ✗ RASK038 — 'Title' is never set
Card.Title("Q3").Note("later")                 // ✓
```

Order does not matter, and child indexing (`Card.Title("Q3")[…]`) is part of the same expression.

Properties **declared in your own compilation** are read straight off the syntax, where the member
initializer is right there. A property from a **referenced assembly** cannot be: an initializer
compiles into the constructor and leaves no trace in metadata, so `string Title` and
`string Title = ""` are the same symbol from outside. The owning assembly therefore publishes the
answer — the chain generator emits one
`[assembly: RaskRequiredProperties("Lib.Card", "Title")]` per component with such a
property — and this analyzer reads it back. A library built by an older Rask, or by no Rask at all,
publishes nothing, and its properties are then counted only when they carry the language's `required`
modifier, which metadata does preserve.

**Fix:** add the setter to the chain, or — if the property really is optional — give it a nullable
type or a member initializer, which is what marks it optional for both surfaces. Suppress with
`#pragma warning disable RASK038` / `.editorconfig` (`dotnet_diagnostic.RASK038.severity = none`).

## RASK039
**Chain is split across statements, so its required properties can't be checked** · Warning

[RASK038](#rask038) is only sound while the chain is a single expression. Store it in a local or a
field and the remaining setters can be applied anywhere — in a branch, a loop, another method — so
claiming a property is missing would be a guess. Rask reports the gap in the analysis instead of a
wrong answer:

```csharp
var card = Card.Note("later");          // ✗ RASK039 — 'Title' may or may not be set below
if (highlight) card = card.Title("!");  //   …and here it depends on a runtime value
return card;
```

The warning only appears when something is still missing at the end of the visible chain: a stored
chain that is already complete says nothing.

**Fix:** keep the chain in one expression, or set the required properties before storing it.
Suppress with `#pragma warning disable RASK039` / `.editorconfig`
(`dotnet_diagnostic.RASK039.severity = none`) if you assemble components across statements by design.

## RASK040
**Two components share a simple name, so neither can have a chain entry** · Warning

A member name has no namespace, so the two do not separate the way the types themselves do. An
entry is keyed by **simple name**: it is a single member named after its type (an element's after its tag), and one name can only
stand for one type.

```csharp
namespace Features.Products { public sealed partial class Card : Component { } }   // ✗ RASK040
namespace Features.Orders   { public sealed partial class Card : Component { } }   // ✗ RASK040
```

Neither component gets an entry, because choosing which type `Card` means is the author's decision,
not the generator's. Both types still compile and nothing else breaks — you just cannot write
`Card` bare.

**A referenced library's component does not collide with yours.** When your app declares a
`NotFoundPage` and a library it references (Rask.Dashboard's console pages, say) publishes one too,
**your own component gets the entry** — no RASK040 — and the library's stays reachable qualified, through
its assembly's entry host: `global::RaskEntriesRask_Dashboard.NotFoundPage`. One step further out the
same order holds: a test project that references your app sees the app's `NotFoundPage`, because the
app reaches the library and already won the name there. RASK040 is left for the clashes nothing
orders: two components of **one** compilation (above), or two referenced libraries that do not reach
each other — then neither library's component is bare. Two of your own still keep the name from a
library: neither of them has the entry, and the library's does not slip in under it.

**Fix:** for two of your own components, rename one of them (`ProductCard` / `OrderCard`); for two
unrelated libraries, build the one you mean through its entry host. Suppress with
`#pragma warning disable RASK040` / `.editorconfig` (`dotnet_diagnostic.RASK040.severity = none`) if
you are happy to build both with `new` from inside Rask.Core.

## RASK041
**The chain surface's shared pending-bit budget is exhausted** · Warning

This one is for people *changing Rask itself*, not for app code. A chain writes only the properties
it names, so a chain entry marks its folding properties **pending** and resets whatever is still
pending when the parent's `Render()` returns — that is what makes `Div.Id("x")` on one render and a
bare `Div` on the next drop the `id`. The pending bits are split so a
component compiled against one `Rask.Core` cannot collide with a shared property added in a later
one: the shared `Element`/`Component` surface owns the low 32 (`BuilderRuntime.OwnPendingBit`), each
component's own properties get the rest.

Those 32 are handed out in ordinal **name** order, which is the trap: adding one folding property too
many to `Element` does not push *itself* off the end — it pushes whichever alphabetically-later
property was last (`Title`, `TabIndex`) onto the eager reset path, which reports that property changed
on every render and defeats the render cache for it. Nothing fails to compile and no test goes red,
which is why the generator counts them.

**Fix:** raise `Rask.Core.BuilderRuntime.OwnPendingBit` and the generator's mirrored `OwnPendingBit`
constant **together** (they are a wire format between an app and the Rask it was built against), or
make the new property non-folding. The budget was raised 16 → 32 when the global attributes landed
(#693) and the shared surface reached 19 folding properties; because a component compiled against the
old value numbered its own properties from 16, everything must be rebuilt against the new pair.

## RASK043
**Markup is written outside a component, a test or a mail** · Warning

The chain's entries — the framework's tags, the project's own components and every referenced component
library's — are *inherited members* of three kinds of class: a **component** (`: Component`), a **test**
(`: ComponentTest`, from Rask.Testing) and a **mail** (`: Mail`, from Rask.Mail). Markup is written only there.
In any other class — a static helper, a fixture, a job handler — the simple name binds to the component
**type** (CS0119) or, for an element, whose type is named after its DOM interface (`HTMLDivElement`), to nothing
at all (CS0103). Neither compiler error says why; RASK043 does:

```csharp
namespace Shop.Parts;

internal static class Spinners
{
    public static Component Loading() => Div.Class("spinner")["…"];   // ✗ RASK043 — CS0103
}
```

```text
Markup is written in a component, a test or a mail: make 'Shop.Parts.Spinners' one (class Spinners : Component, partial class Spinners : ComponentTest, or partial class Spinners : Mail) — 'Div' is a chain entry only there, so this does not compile (CS0119 when it names a type, CS0103 when nothing does)
```

**Fix:** make the helper a component — then every other component of yours names it by its entry, `Loading`:

```csharp
namespace Shop.Parts;

public sealed partial class Loading : Component   // ✓
{
    protected override Component? Render() => Div.Class("spinner")["…"];
}
```

Markup in a test goes into a `partial class … : ComponentTest`, and an email's into a `partial class … : Mail`
([mail](mail.md)); both are declared `partial`, like a component, so Rask can write the app's entries into them
([RASK036](#rask036)).

The compiler's own report is **CS0119** ("'Div' is a type, which is not valid in the given context"),
often with a **CS0021** on the `[…]` that would have carried the children, or a **CS0120** in a static
context — none of which mentions Rask or what fixes it. A component's own chain written outside one —
`OrderReceipt.OrderId(…)` — is [RASK118](#rask118). Suppress with
`#pragma warning disable RASK043` / `.editorconfig`
(`dotnet_diagnostic.RASK043.severity = none`).

## CS0108 (a member hides a chain entry)

Not a Rask diagnostic, and — since RASKSUP001 — not something you have to answer. Because every
component contributes an entry named after itself, and the HTML/SVG tags land on `RaskMarkup` which
every component inherits, an ordinary member that happens to share a tag's name **hides** one:

```csharp
public sealed partial class ConfirmDialog : Component
{
    public Component? Footer { get; set; }        // vs the <footer> entry
    private Component Section(string t) => …;     // vs the <section> entry
    public sealed record Line(int X, int Y);      // vs the SVG <line> entry
    public required string Label { get; set; }    // vs the <label> entry
}
```

None of these needs a `new`. Inside that component the name is its own member; the element is still one word
away — **`Markup.Footer`**, `Markup.Label` — because every tag is also a static member of `Rask.Markup`.
**`RASKSUP001` suppresses CS0108 whenever the hidden member is a chain
entry** — a member named after the component it builds, declared on the markup surface. There are
about 170 such names (`Title`, `Label`, `Form`, `Data`, `Filter`, `Marker`, `Address`, `B`…), and a
framework should not spend a keyword of your source per accidental collision with one of them.

The suppression is deliberately narrow, so the warning keeps its meaning:

```csharp
public class Panel : Component { public int Count => 1; }
public class Wide : Panel { public int Count => 2; }   // ✗ CS0108 still fires — Count is nobody's tag
```

Hiding a real member of your own base type is an ordinary hiding mistake and still warns, inside a
component or outside one. Only entries are silenced. Generic components (`HTMLFormElement<T>`, `HTMLSelectElement<T>`,
`HTMLInputElement<T>`) open the chain through a `RaskSeed_*` field rather than a member typed as the component; both
shapes are recognised.

> **`dotnet format` does not honour `DiagnosticSuppressor`s.** It surfaces the diagnostic itself and
> fails on any warning-severity report, so a gate built on it sees CS0108 even where the compiler has
> already agreed to ignore it — measured on this repository: zero from the Release build, 200 from the
> same tree's format verify pass. Rask's own `.editorconfig` therefore sets
> `dotnet_diagnostic.CS0108.severity = none` for its own source. **Your project needs no such setting**:
> RASKSUP001 is what answers CS0108 for you, and it keeps the genuine case. Set the same severity only
> if you run `dotnet format` under warnings-as-errors yourself. This also replaces the old CS0108
> quick-fix, which inserted the `new` for you and is now removed.

The related `using`-alias collision cannot be fixed this way — it surfaces as a hard CS1061 after the
alias has already lost the lookup, which is what [RASK037](#rask037) exists for.

---

## RASK044
**Chain sets the same property twice** · Warning

A setter writes its property and hands the component back, so a chain that names one twice simply
overwrites it. The last call wins, the earlier one has no effect, and the compiler is perfectly happy —
which is why this needs saying out loud.

```csharp
Card.Title("Coffee").Note("Dark roast").Title("Tea")   // ✗ RASK044 — renders "Tea"
Card.Title("Coffee").Note("Dark roast")                // ✓
```

Two writes to one property are always either a merge artefact or a copied line that was not adjusted.
Nothing about the shape is legitimate: if the value really is conditional, compute it once and pass it.

```csharp
Card.Title(featured ? "Coffee" : "Tea")                // ✓
```

**Reported once per chain**, naming the property, not once per extra call.

**`Validate` is the one step that adds.** `.Validate(a).Validate(b)` runs `a`, then `b` if `a` let the
value through, so a repeated `Validate` is not reported. **Neither is a repeated class step:**
`.Class("w-full").Class("mb-8")` renders `w-full mb-8`, and a kit's `ContainerClass`, `InputClass` and the
other `…Class` steps join the same way.

Two *separate* chains are not a duplicate — `Div[Card.Title("a"), Card.Title("b")]` is two components
that each name `Title` once, which is ordinary markup.

**Why an analyzer and not the type.** The chain already makes some mistakes unwritable: a required
property cannot be omitted, and `Bind` and `Value` cannot both be used, because each step returns a type
that offers only what is still legal. Extending that to *every* setter would mean one state per subset of
the surface — 2^n over roughly ninety properties — where the required-property machinery pays 2^k over
the few that are required. So this one is reported rather than prevented.

Silence it per line with `#pragma warning disable RASK044`, or per project in `.editorconfig`
(`dotnet_diagnostic.RASK044.severity = none`).

## RASK045
**Component built by a chain is assigned to afterwards** · Warning

A chain states everything a component was given, in one expression, where the reader of the call site
can see it. An assignment after the chain has ended is invisible from there, and nothing reconciles the
two — a chain step and a later write to the same property simply disagree, and the write wins.

```csharp
Card c = Card.Note("a");
c.Note = "b";                       // ✗ RASK045 — the chain says "a", the reader has to find this line

Card.Note("b")                      // ✓ one expression, one answer
```

Only a component a **chain** produced is held to this. One built any other way — `new`, a factory, a
field the component assigned itself — is not reported: the surface it came through is what decides, and
only a chain promises to be the whole story.

It has to be an analyzer rather than a property of the type. A chain's receiver is the component itself,
which is what keeps the chain out of the way at every call site that wants the component (a property
typed as a particular component, a strongly-typed children collection, a test asserting on the result).
So the result is an ordinary component with ordinary settable properties, and nothing in the type system
is left to forbid the write.

**Fix:** move the assignment into the chain — every property a chain can reach has a step of the same
name. Suppress with `#pragma warning disable RASK045` / `.editorconfig`
(`dotnet_diagnostic.RASK045.severity = none`) where a component genuinely has to be completed later,
or where the property setter itself is what is under test.

**Scope.** It reports a local whose initializer is a chain that named at least one step, including one
closed by the children indexer. An *unqualified* entry with no steps at all — `var c = Card;` — is not
reported: unqualified entries bind to a per-host forwarder, which carries nothing that distinguishes it
from a hand-written property returning a component, and guessing there would put a warning on correct
code. A chain that named a step is where the two answers actually disagree.

---

## RASK051

**Translation catalog is malformed** · Error

A translation catalog is a JSON object whose values are text or further objects, named
`Resources/{Family}.{culture}.json`. This fires when one cannot be read, or when it describes strings
that would fail at runtime.

```jsonc
// Resources/Strings.en.json
{
  "Greeting": "Hello, {name}!",
  "Home": { "Title": "Dashboard" }
}
```

The reported cause names the file and the problem:

| Cause | Why it is an error |
|---|---|
| a JSON syntax error, a duplicate key, a value that is not text or an object | nothing can be generated |
| a key that is not a usable C# identifier | the member it would generate cannot be written |
| an unclosed `{`, a stray `}`, a mix of `{0}` and `{name}` | the message cannot be turned into a format string |
| a translation whose **placeholder set** differs from the neutral catalog's | `string.Format` throws `FormatException` the first time that string renders — in that one language only |
| no catalog for the neutral language | nothing defines which keys exist |

The placeholder rule is about the *set*, not the order: other languages reorder arguments, and naming
placeholders is what makes that safe.

```jsonc
// Resources/Strings.hu.json — fine, the same names in a different order
{ "M": "{b} majd {a}" }

// ✗ RASK051 — {nev} is not {name}, so this would throw when a Hungarian visitor sees it
{ "Greeting": "Szia, {nev}!" }
```

### Plural sets

A key whose text depends on a count is written as an object carrying `$plural`:

```jsonc
{ "Cart": { "$plural": "count", "one": "{count} item", "other": "{count} items" } }
```

RASK051 also fires when such a set cannot produce correct grammar:

| Cause | Why |
|---|---|
| Rask does not carry that language's plural rules | applying English rules would produce text that reads as broken to a native speaker, and nothing at runtime would say so |
| the language's **residual** form is missing | it is the arm every unmatched count lands on |
| a form the language never selects (`few` in English) | that text could never be shown |
| a form that is not a CLDR category at all | it is a typo |
| the key is a plural set in one language and a single string in another | they generate different members |

**The residual is not always `other`.** Polish integers never select `other` — CLDR routes the residual
to `many` — so a Polish catalog supplies `one`/`few`/`many` and requiring `other` there would mean
writing text no visitor could ever see.

```jsonc
// Resources/Strings.pl.json — complete, and correctly has no "other"
{ "Cart": { "$plural": "n", "one": "{n} plik", "few": "{n} pliki", "many": "{n} plików" } }
```

**Fix:** correct the file the message names. A JSON file in `Resources/` that is *not* a catalog needs
no action — one without a culture tag in its name is ignored.

## RASK052

**Translation catalog disagrees with the neutral catalog** · Warning

The neutral catalog defines which keys exist; a translation supplies their text. This fires when a
translation is missing a key, or carries one the neutral catalog does not define.

```jsonc
// Resources/Strings.en.json
{ "Save": "Save", "Cancel": "Cancel" }

// Resources/Strings.hu.json
{ "Save": "Mentés" }        // ⚠ RASK052 — no translation for 'Cancel'
```

A missing translation is a **warning**, not an error, because a partly translated app is the normal
state of every real project: the neutral text is used until it is filled in, so the page works. The
opposite case — a key only a translation has — is also a warning: it generates nothing and is almost
always a rename that was applied to one file.

A plural set is checked the same way: a translation missing a category **its own language**
distinguishes is reported, and the residual form carries the page until it is filled in.

```jsonc
// Resources/Strings.ru.json — ⚠ RASK052, Russian also distinguishes "few"
{ "Cart": { "$plural": "n", "one": "{n} файл", "many": "{n} файлов" } }
```

**Fix:** add the key, or delete it. To gate a release on complete translations, promote it:

```ini
# .editorconfig
dotnet_diagnostic.RASK052.severity = error
```

Or silence it while translation is in progress with `= none`.

## RASK053

**An `[OffThread]` call has no wire encoding** · Error

An [`[OffThread]`](spa.md#work-off-the-pages-thread) call reaches its Web Worker by being *encoded*, and Rask generates
that encoder at compile time rather than discovering it by reflection — which is what lets it publish clean under the
WASM/AOT trimmer. The cost of that choice is that the set of shapes a carried parameter or a result may take is fixed,
and a shape outside it has to be reported now rather than failing on the wire.

```csharp
[OffThread]
public static Task<int> Count(ISheet sheet) => …;       // ✗ RASK053 — an interface names no single concrete type

[OffThread]
public static Task<int> Count(SheetRows rows) => …;     // ✓ a concrete type has one shape, so both sides agree on it
```

A server-rendered app (no `Client/`) sends no `[OffThread]` call to a worker, so it builds no codec and meets no RASK053.

**Supported shapes.** `bool`, the numeric types, `char`, `string`, `Guid`, `DateTime`,
`DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `Uri`, enums (encoded as their number, so
renaming a member does not break the wire), `byte[]` (base64), `Nullable<T>` of any of those, arrays
and `List`/`IReadOnlyList`/`IEnumerable`/`ICollection`/`IList` of them, `Dictionary` keyed by `string`,
and records, record structs or classes composed of the same. A composite needs either a public constructor whose
parameters all match properties — which every positional record has — or a public parameterless
constructor with settable properties. A one-value [value object](domain.md#value-objects)
(`record DriverName(string Value) : Text(Value, MaxLength: 1000)`) and a record struct of one value
(`record struct VehicleId(int Value)`) travel as that value — see [the wire codecs](cqrs.md#wire-codecs-and-rask053).

**Not supported, and why.** An interface or abstract type names no single thing to construct.
`object` has no shape at all. An open generic has no single wire shape. A type that refers back to
itself has no finite encoding. A dictionary keyed by anything but `string` has no key encoding, because
a JSON object's keys are strings. A `IRaskFile` is allowed only as a *direct* property of the message:
a file is addressed by its index in the multipart body, written where the property sits in the JSON, so
one nested inside a list or a sub-object would have nowhere to be addressed from and its bytes would be
dropped.

**Fix:** give the property a concrete, supported type — or, if the message is never sent anywhere,
mark it `[LocalOnly]`:

```csharp
// A job payload, a domain event, a command only another handler publishes: never on the wire, so
// never encoded, so free to carry whatever its handler finds convenient.
[LocalOnly]
public sealed record RebuildIndex(IComparer<string> Order) : ICommand;
```

`[LocalOnly]` on an **interface** marks every message implementing it, which is how `Rask.Jobs`'
`IJob` keeps a whole family of in-process messages out of the wire vocabulary at once.

> This diagnostic only fires for an `[OffThread]` message or in a project that references a remote transport (an
> assembly marked `[assembly: RaskCqrsTransport]`). An app using `Rask.Cqrs` purely in-process generates no codecs, so none of these
> constraints apply to its messages.

## RASK055

**Scoped JavaScript is no longer supported** · Error

A `.js` file sits beside a component of the same name. Scoped component assets are TypeScript, and
Rask neither compiles nor registers a `.js` sibling.

```
Features/Counter.cs
Features/Counter.js     ✗ RASK055
Features/Counter.ts     ✓
```

**Fix:** rename the file. TypeScript is a superset of JavaScript, so an existing ES module is already
valid TypeScript — the body needs no change, and `tsgo` compiles it before the browser sees it. Add
type annotations at whatever pace suits you.

**Why this is an error and not a quiet skip.** A scoped script that stops being registered does not
fail. `window.Rask["Counter"]` simply has no methods on it, so every call from C# resolves to nothing
and the component renders a control that does nothing — with no error at build time, none at
startup, and none in the console. There is no useful place for that to surface later, so it surfaces
here.

**It fires only for a real scoped asset.** The rule is "a `.js` beside a non-abstract, non-generic
`Component` subclass of that name" — exactly the set of files that worked as scoped JavaScript
before. A `Helpers.js` next to an ordinary static `Helpers.cs`, or any vendored script, is somebody
else's file and is left alone.

> Files under `wwwroot/`, `Resources/` and `Browser/` are outside the scoped-asset convention
> entirely and are never considered. A plain site-wide script belongs in `wwwroot` and is linked from
> your `Head`, exactly as before.

## RASK060

**`AddRask` is called twice on the same service collection** · Warning

A second `AddRask` does not add to the first. Its options are registered with `TryAddSingleton`, which
keeps the registration already there — so everything the later call configures is discarded, while the
call itself compiles and reads exactly as though it worked.

The visible casualty is `configureCulture`. The second call builds a fresh `RaskCultureOptions`, runs
your callback over it, and then loses the registration race, so an app that named its languages ships
with **none**. It is worse than a plain no-op: `AddRaskCulture` still flips the process-wide
`RaskCulture.IsEnabled`, so culture negotiation turns on over an empty catalog.

```csharp
// ✗ builder.AddRask();
//   builder.AddRask(configureCulture: c => c.SupportedCultures.Add(Culture.Hu));   // silently dropped

// ✓ builder.AddRask(configureCulture: c =>
//   {
//       c.SupportedCultures.Add(Culture.En);   // the first entry is the default
//       c.SupportedCultures.Add(Culture.Hu);
//   });
```

**Fix:** pass every option to a single `AddRask` call. The warning fires only for two calls **in the
same method body on the same receiver as written**, so a test file that builds one `ServiceCollection`
per case — or a method configuring two collections side by side — is left alone. See
[configuration](configuration.md) and [localization](localization.md).

## RASK071

**ASP.NET route attribute on a Rask component** · Error

Rask's route attribute and ASP.NET's share the short name `Route` and differ only by namespace. In a
server project that already has `using Microsoft.AspNetCore.Mvc;` — or in a file written by someone
arriving from Blazor, where the attribute is `Microsoft.AspNetCore.Components.RouteAttribute` — the
wrong one is one completion away, and nothing downstream notices:

- MVC reads its attribute only while building the controller application model, and a `Component` is
  never scanned.
- Blazor's is read by a renderer this framework does not run.
- Rask's `RoutesGenerator` matches on the full name, so it sees nothing to register.

The build is green and the page is simply absent from the route table. The first sign of it is a 404
in a browser, which is why this is an Error rather than a warning you could scroll past.

```csharp
using Rask.Core;
using Microsoft.AspNetCore.Mvc;

// ✗ RASK071 — binds to MVC's attribute; this page is never registered
[Route("/orders")]
public sealed partial class Orders : Component
{
    protected override Component? Render() => Div["orders"];
}
```

**Fix:** apply `Rask.Core.Routing.RouteAttribute` instead (**quick-fix available** — "Use Rask's
`[Route]`").

The quick-fix rewrites only the attribute's **name**. It adds no `using` and removes none, and it
writes the name qualified wherever the short form would bind back to ASP.NET's attribute or be
ambiguous — so on the file above, with `using Microsoft.AspNetCore.Mvc;` still present, the lightbulb
produces:

```csharp
[Rask.Core.Routing.Route("/orders")]       // qualified: a bare `Route` would still be MVC's
```

Tidying the imports by hand gives the shorter spelling:

```csharp
using Rask.Core;
using Rask.Core.Routing;                   // MVC's import dropped

[Route("/orders")]                         // Rask's — the page registers
public sealed partial class Orders : Component
{
    protected override Component? Render() => Div["orders"];
}
```

The lightbulb is **withheld** where carrying the arguments over would not compile: MVC's attribute
also has settable `Name` and `Order`, which Rask's does not, and an alias may bake its template in
and take no arguments at all. Rewriting those would answer RASK071 with a CS0117 or CS7036, so the
attribute is left for you to move over deliberately.

A page carrying **both** attributes is left alone. It registers correctly through Rask's, so the
ASP.NET one is inert rather than harmful, and failing a build that is producing the right route
table would be the worse outcome.

This does not fire on ordinary classes. A Rask server project is an ASP.NET project and may hold
genuine controllers; `[Route]` on one of those is correct and is never reported.

---
## RASK072

**Entity `Configure` method will not be called** · Warning

An entity maps itself: Rask's model generator calls a static `Configure` on every `Entity<TId>` that
declares one, for the rules that are that entity's own. The method is matched **by signature**, not by
name alone — so one that is an instance method, is private, or takes something other than
`EntityTypeBuilder<TSelf>` is simply not found.

Without this warning the build stays green, the table is created from conventions alone, and the
missing index or length turns up in production.

```csharp
public sealed class Product : Aggregate<Guid>
{
    public string Sku { get; private set; } = "";

    // ✗ RASK072 — an instance method; the generator emits `Product.Configure(...)`
    public void Configure(EntityTypeBuilder<Product> builder) =>
        builder.HasIndex(p => p.Sku).IsUnique();
}
```

**Fix:** declare it exactly as the generator calls it — `public static`, returning `void`, taking this
entity's own builder:

```csharp
public static void Configure(EntityTypeBuilder<Product> builder) =>
    builder.HasIndex(p => p.Sku).IsUnique();
```

`internal static` works too — the generated registry is emitted into the same assembly. The type
argument must be the entity itself: `EntityTypeBuilder<SomethingElse>` configures another table and is
reported rather than called.

An entity with no `Configure` at all is not reported. It is mapped by convention, which is the common
case and the intended one.

---

## RASK073

**Strongly-typed id has no usable value** · Warning

A strongly-typed id — `Aggregate<ProductId>` rather than `Aggregate<Guid>` — is stored as its underlying value
through a generated `ValueConverter`. Building one needs two things the generator can see: a single
public property holding the value, and a public constructor taking that value back.

```csharp
// ✗ RASK073 — two public properties, so which one is the stored value is ambiguous
public readonly record struct ProductId(Guid Value, string Label);
```

**Fix:** give the id one value and a matching constructor. A positional record struct is the shortest
form and gives value equality for free:

```csharp
public readonly record struct ProductId(Guid Value);
```

The conversion is then registered once for the type, in `ConfigureConventions`, so **every** property
of that type is converted — the key, a foreign key on another entity, and a nullable one — without any
of them being named individually.

This is a Warning rather than an Error because the rest of the assembly still builds, but the model
does not: EF Core refuses a key type it cannot map, and its own message names the property rather than
the reason. That is what this replaces.

Ids that need no converter are not reported. Anything the provider already maps — `Guid`, `int`,
`long`, `string` — is left alone.

---

## RASK074

**More than one user type** · Warning

Rask ships no user class. The user type is the one aggregate in your project that says `IUser`, found at compile time:
the build generates the account into it (RASK240) and names it to the accounts by a generated `[ModuleInitializer]` —
which is what lets `AddRaskAuth()` and `modelBuilder.AddRaskAuth()` take no type argument.

That needs there to be *one*. With two, picking either would map one users table and silently strand the other,
and the app would look wired until the first sign-in.

```csharp
public sealed partial class User : Aggregate<UserId>, IUser { }

// ✗ RASK074 — which of these is the user?
public sealed partial class LegacyUser : Aggregate<Guid>, IUser { }
```

**Fix:** keep one. A second user-shaped type does not need `IUser` to be mapped — it is an aggregate like any other,
and if it is genuinely a second account store it belongs behind its own `AddRaskAuth<TContext, TUser, TKey>()` call
rather than the convention.

Auth is left unwired when this fires, rather than half-wired against a guess.

Declaring **no** user type is not reported: an app with no accounts is a legitimate app, and the auth
battery simply does not wire.

---

## RASK084

**Model state can be changed from outside the type** · Error

An aggregate, an entity and every value object they hold change only through their own methods, so their
rules and their domain events stay in one place. A public setter lets any caller skip those methods. Nothing
in Rask needs one: EF Core materialises through private setters, and a generated `Create` or `Update` writes through
them too. So it is an error, not a hint.

Checked: every class deriving from `Rask.Data.Entity<TId>` (and so every `Aggregate<TId>`), including your own
abstract bases between them, and every value object one of them holds. A value object carries no marker: it
is any composite (a class, record or struct) that an entity holds and that is not itself an entity, so it is
found through the entity that holds it.

Reported, at the accessor or the field:

- a property `set` accessor that is public (`{ get; set; }` on a public property);
- a public `init` accessor you wrote yourself;
- a public instance field that is neither `readonly` nor `const`.

```csharp
public sealed class Product : Aggregate<Guid>
{
    public string Name { get; set; } = "";            // ✗ RASK084: 'Product.Name' has a public setter
    public int Stock;                                  // ✗ RASK084: a public field that is not readonly
    public Address Warehouse { get; private set; } = new();
}

public sealed record Address
{
    public string City { get; init; } = "";           // ✗ RASK084: a public init accessor
}
```

**Fix:** make the member private, change the state through the type's own methods, and create it in a
static factory (**quick-fix available**: `set` → `private set`, `init` → `private init`, a public field →
`private`):

```csharp
public sealed class Product : Aggregate<Guid>
{
    public string Name { get; private set; } = "";    // ✓
    public int Stock { get; private set; }             // ✓

    public static Product Create(string name) => new() { Name = name };

    public void Rename(string name) => Name = name;    // ✓ the aggregate changes itself
}
```

`private`, `protected` and `internal` accessors are all fine, and `protected set` is the natural choice on an
abstract base whose derived entities write the property. Members inherited from `Entity<TId>` and
`Aggregate<TId>` (`Id`, `CreatedAt`, `UpdatedAt`, `Version`, `ArchivedAt`) are never reported, and neither is
an `override`: it cannot narrow what it overrides, so the base declaration is where it is reported.

**Positional records are exempt.** The properties a positional record parameter declares get public
`init` accessors from the compiler, and that is exactly the immutable value object:

```csharp
public sealed record Money(decimal Amount, string Currency);          // ✓ not reported
public readonly record struct Weight(decimal Grams);                  // ✓ not reported
public record struct Height(decimal Centimetres);                     // ✗ RASK084: a real set
```

A positional parameter of a record struct that is not `readonly` gets a real `set`, so it is reported at
the parameter; declare it `readonly record struct`. The quick-fix is not offered where `private` would not
compile (a `required` or `abstract` property, an accessor whose sibling already has a modifier such as
`{ private get; set; }`, or a setter an interface you implement demands), and the error stays for you to
resolve by hand.

---

## RASK085

**Entity exposes a mutable collection of entities** · Warning

A private setter does not protect a list: `parcel.Notes.Add(note)` changes the parcel without calling any
of its methods. Reported for a publicly readable property of an entity whose type is a mutable collection
(it implements `ICollection<T>`: `List<T>`, `IList<T>`, `ICollection<T>`, `HashSet<T>`, `ISet<T>`,
`Collection<T>`) of other **entities**. A collection of strings or of value objects is not a navigation
and is not reported; neither are `ReadOnlyCollection<T>`, `HasMany<T>` and the immutable collections.

**An aggregate's own children are not RASK085's.** A collection of entities that are not aggregates, held by an
aggregate, is [RASK193](#rask193)'s, which asks for one `HasMany<X>` — the private list behind a read-only view this
fix writes is exactly the shape RASK193 reports, so the two never speak about one property. RASK085 is left with the
collections `HasMany<X>` does not hold: a child entity's own list, and a list of other aggregates (which
[RASK087](#rask087) also asks you to hold by id).

```csharp
public sealed class Order : Aggregate<Guid>
{
    public HasMany<OrderLine> Lines { get; } = [];                 // ✓ the order's children: HasMany (RASK193)
}

public sealed class OrderLine : Entity<Guid>
{
    public List<Part> Parts { get; private set; } = new();         // ⚠ RASK085
}

public sealed class Part : Entity<Guid> { /* … */ }
```

**Fix:** keep the collection in a private readonly field, expose `IReadOnlyCollection<T>`,
`IReadOnlyList<T>` or `IEnumerable<T>`, and add to it through the entity's own methods (**quick-fix available**: it
writes the field and the read-only property, and points this instance's own references (`Parts`, `this.Parts`
in an instance member) at the field. An access through a lambda parameter such as `Configure`'s
`b.HasMany(l => l.Parts)`, another instance's `other.Parts` and `nameof(Parts)` keep naming the property;
references outside the type are yours to move onto a method):

```csharp
public sealed class OrderLine : Entity<Guid>
{
    private readonly List<Part> _parts = [];

    public IReadOnlyCollection<Part> Parts => _parts;             // ✓

    public void Fit(Part part) => _parts.Add(part);                // ✓ the line changes itself
}
```

EF Core maps this with no configuration: it finds the `_parts` backing field by naming convention and
reads and writes the navigation through it, so `Include(l => l.Parts)` and parts added through `Fit` both
round-trip. Keep the field named `_` plus the camel-cased property name. On an aggregate's children the same shape is
RASK193's, and its fix declares `public HasMany<X> Xs { get; } = [];` instead.

## RASK087

**Aggregate reaches across a boundary instead of holding an id** · Error

An aggregate is a consistency boundary, and **the border is what one aggregate can see of another**. An
aggregate may hold another's *id* and nothing else: that is what makes crossing a boundary by accident
impossible, because there is nothing to walk.

A property whose type is another **`Aggregate<TId>`** — one of them, or a collection of them — is that border
failing. That type has its own version, its own archiving and its own reads and writes, so a form post on
this one must never add to it and must never delete from it.

```csharp
public sealed class Order : Aggregate<Guid>
{
    private readonly List<Shipment> _shipments = [];

    public Customer Customer { get; private set; }                  // ✗ RASK087: Customer is an Aggregate
    public IReadOnlyCollection<Shipment> Shipments => _shipments;   // ✗ RASK087: Shipment is an Aggregate
}
```

**Fix, when it really is part of the order** — derive it from `Entity<TId>`, and it becomes a child that *is*
loaded, saved and deleted with its root ([data guide](domain.md#children)):

```csharp
public sealed class OrderLine : Entity<Guid>   // ✓ a part: no version, no archiving of its own, no writes of its own
{
    public string Product { get; private set; } = "";
}
```

**Fix, when it is its own aggregate** — hold a reference, which stores the id and nothing else
([`BelongsTo`](domain.md#another-aggregate-belongsto)), on whichever side owns it: a single reference becomes a column on
*this* aggregate, and a collection becomes a column on the *other* one.

```csharp
public sealed class Order : Aggregate<Guid>
{
    public BelongsTo<Customer> Customer { get; private set; }   // ✓ one customer: its id, CustomerId, lives here
}

public sealed class Shipment : Aggregate<Guid>
{
    public BelongsTo<Order> Order { get; private set; }         // ✓ many shipments: the id lives there
}
```

**Fix, when the shipments belong to the order and go with it** — keep the reference on the shipment
(`public BelongsTo<Order>? Order { get; private set; }`), read them as a query (`Shipment.Where(s => s.Order == id)`), and
delete them from the order's `OrderDeleted` event — a durable handler on `Shipment`
([aggregate boundaries](domain.md#aggregate-boundaries)).

**Nothing is lost.** The join you wanted is on the read face, where there are no borders, and it is inferred
from exactly that id — so it is still one expression:

```csharp
await Order.Where(o => o.Customer.Country == "HU");
await Shipment.Where(s => s.Order.Status == OrderStatus.Open);
```

It is an error rather than a warning because the alternative is worse than either fix: a navigation that
*looks* like a child, renders like one, and silently is not saved with its parent — or, worse, one that a
`SaveChanges` drags across a boundary that other code owns.

---

## RASK089

**Id looks like a reference but no navigation was inferred** · Warning

An aggregate references another by id and never by navigation — that is the border, and it is what stops a
write crossing one by accident ([data guide](data.md)). The join you lose on the write side comes back on the
read side: Rask infers a navigation on the generated read face from each `{X}Id` whose type is the key of an
aggregate `X`, so `Order.CustomerId` gives you `OrderRead.Customer`.

Inference is by name and by key type, both. A property that matches an aggregate's name but not its key type,
or that matches two aggregates at once, produces no navigation at all — and the only symptom would be a join
the author expected and never got.

A typed id settles it by its type first: a type of the app's own that is exactly one entity's key — an aggregate's or
a child's — points there, whatever the property is called, so a `FromVirtualTankId` of type `VirtualTankId` reaches
the `VirtualTank` child and never the `Tank` aggregate its name ends in. A name whose entity has another key falls
through to the next rule (a child entity, a longer suffix) before anything is reported.

```csharp
public sealed class Customer : Aggregate<Guid> { }

public sealed class Order : Aggregate<Guid>
{
    public Guid CustomerId { get; private set; }   // ✓ OrderRead.Customer

    // ⚠ RASK089: names Customer, but Customer's key is Guid
    public int BillingCustomerId { get; private set; }
}
```

**Fix:** give the id the aggregate's own key type, so the navigation appears:

```csharp
public Guid BillingCustomerId { get; private set; }   // ✓ OrderRead.BillingCustomer
```

Or rename it, if it was never meant to point at a `Customer` — an id that matches no aggregate is an ordinary
column and says nothing:

```csharp
public int BillingReference { get; private set; }     // ✓ just an int
```

The second case is ambiguity: two aggregates whose names both end where the property does — `Customer` and
`KeyCustomer` against a `PrimeKeyCustomerId`. Rask refuses to guess; rename the property so one match is
longest.

---

## RASK090

**Two entities want one DbContext set name, so neither is generated** · Warning

Every mapped entity gets a named set on `DbContext` beside the `Set<T>()` that always worked — `db.Orders`,
`db.OrderLines` — from one documented rule:

| Type name ends with | Set name | Example |
|---|---|---|
| `s`, `x`, `z`, `ch`, `sh` | `+ es` | `Address` → `db.Addresses` |
| a consonant then `y` | `y` → `ies` | `Category` → `db.Categories` |
| anything else | `+ s` | `Order` → `db.Orders` |

Nothing cleverer, on purpose: an irregular-plural dictionary would be right more often and wrong
unpredictably, and a name you cannot guess from the type is worse than one you can. A `Person` becomes
`db.Persons` and a `Quiz` becomes `db.Quizes` — both wrong as English, both exactly what the table above
says, and that is the trade.

The rule cannot serve two entities that land on the same name, so Rask generates **neither** accessor rather
than picking a winner or inventing a name nobody could predict:

```csharp
namespace Shop      { public sealed class Order : Aggregate<Guid> { } }
namespace Warehouse { public sealed class Order : Aggregate<Guid> { } }   // ⚠ RASK090: both want db.Orders
```

The same applies to a name `DbContext` already declares — `db.Models`, say — because a member on the type
itself always wins over an extension member, so the accessor would compile and quietly mean something else.

**Fix:** rename one of the entities, or reach them explicitly, which is unambiguous and always available:

```csharp
db.Set<Shop.Order>()
db.Set<Warehouse.Order>()
```

---

## RASK103

**A constructor-built value object holds a value object of several values** · Error

A value object of several values is stored as an EF Core **complex type**, and EF Core binds a constructor
parameter to a **column** — never to a complex type. So a value object whose every constructor takes one cannot
be built when a row is read, and EF Core refuses the whole model when the app starts (*No suitable constructor
was found … Cannot bind 'Label'*). The build says it first, at the parameter:

```csharp
public sealed record Label(string Code, int Copies);            // several values: a complex type

public sealed record Route(Label Label, string Carrier);        // ✗ RASK103, on `Label`

public sealed class Parcel : Aggregate<Guid>
{
    public Route Route { get; private set; } = …;
}
```

> 'Route' is built through its constructor and holds 'Label', a value object of several values; EF Core cannot
> bind it. Give 'Route' a private parameterless constructor and private setters.

What it names: a record, a record struct or a class whose constructors ALL take a value object of several values
(nullable or not, a class or a struct), wherever the mapping reaches it — on the aggregate, inside another value
object, or on a row inside the aggregate. It is reported once, however many places hold it.

**Not reported**, because EF Core builds them: a value object built through its members; one with a constructor
that does not take it; a record that keeps its constructor and adds a private parameterless one; and a holder of
**one-value** value objects only (`record Terms(Sku Early, int Days)`) — those are columns, and bind. A property
marked `[NotMapped]` and a type no aggregate holds are not looked at.

**Fix:** let EF Core build it through its members.

```csharp
public sealed class Route
{
    private Route() { }

    public Label Label { get; private set; }
    public string Carrier { get; private set; } = "";

    public static Route Of(Label label, string carrier) => new() { Label = label, Carrier = carrier };
}
```

A record that should stay one keeps its positional constructor and gains a private parameterless one:
`public sealed record Route(Label Label, string Carrier) { private Route() : this(null!, "") { } }`.

---

## RASK104

**A static member keeps a component built from a chain entry** · Warning

An entry (`Div`, `Ui.Button`, `Card.Note("a")`) built during a render is a **positional slot** of the component
being rendered, handed back to it on its next render. A static initializer runs once — during whichever render
first touches the type — so the static keeps that one page's slot and shares it with every page after it. The
next entry of the same type built at that position redraws the shared instance with its own attributes, for the
rest of the process. Which page wins depends on request order, so it shows in one process and not the next.

```csharp
public sealed partial class Panel : Component
{
    private static readonly Component Empty = Div;               // ⚠ RASK104
    public static Component Spacer { get; } = Div.Class("gap");  // ⚠ RASK104

    protected override Component? Render() => Items.Count == 0 ? Empty : List;
}
```

> 'Empty' is static and keeps 'Div', built once by whichever render touched it first — that render's slot, then
> shared by every page. Build it per call instead: 'static Component Empty => …'.

What it names: a `static` field or `static` auto-property, in any type, whose type holds a component (a
component, an array of them, or a generic over one) and whose initializer builds a chain — an entry, or steps and
indexers on one, anywhere in the expression it evaluates.

**Not reported:** a static method or an expression-bodied property (`static Component Empty => Div;`) — each
call builds a fresh entry in the render that calls it; an instance field; and an entry inside a lambda the
initializer stores (`static readonly Func<Component> Make = () => Div;`), which runs later.

**Fix:** build it per read (**quick-fix available** for a `static readonly` field of one variable and a get-only
auto-property):

```csharp
private static Component Empty => Div;
public static Component Spacer => Div.Class("gap");
```

## RASK105

**A value object compares by reference** · Error

What an aggregate holds that is not an entity is a [value object](domain.md#value-objects): it is its values, so two
with the same values are the same. A `record` or a `record struct` compares that way as written. A plain class
compares by reference, so the app's own code would find two equal amounts different — EF Core still saves it right,
which is why nothing else would notice.

```csharp
public sealed class Money                       // ✗ RASK105: compares by reference
{
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = "";
}

public sealed class Order : Aggregate<Guid>
{
    public Money Total { get; private set; }
}
```

**Fix:** make it a record (or a record struct):

```csharp
public sealed record Money(decimal Amount, string Currency);   // ✓
```

A strongly-typed id another aggregate is keyed by is a column, not a value object, and is never reported.

---

## RASK106

**A key of several columns cannot be built** · Error

`Entity<(DeliveryNote, Transaction)>` keys a child row by the aggregates it joins. Rask generates a `DeliveryNoteId`
and a `TransactionId` of those aggregates' own key types, and an `Id` that is the two values together — so the class
must be `partial`, each part must have a name, and nothing else may hold those names. A grandchild names the child
that holds it — `Entity<(ReportColumn, int TotalColumnId)>` — and gets one generated property per part of that
child's key (`ReportColumnReportId`, `ReportColumnColumnId`). See
[A key of several columns](domain.md#a-key-of-several-columns).

```csharp
public sealed class DeliveryNoteTransaction : Entity<(DeliveryNote, Transaction)> { }   // ✗ RASK106: not partial
public sealed partial class DeliveryNoteLine : Entity<(DeliveryNote, int)> { }           // ✗ RASK106: the int has no name
public sealed partial class Pairing : Aggregate<(DeliveryNote, Transaction)> { }         // ✗ RASK106: a root
```

> 'DeliveryNoteLine' has a key of several columns, but its key part 'int' has no name; name it — 'int LineNo' — and
> declare that property

Reported when:

- the class is not `partial`, or is nested in another type;
- a value part has no name (`int` rather than `int LineNo`), or the entity declares no property of that name and
  type — a value part is the entity's own `public int LineNo { get; private set; }`;
- an aggregate or entity part is given a name — its columns are always named after it (`{Aggregate}Id`);
- the entity already declares `Id`, or a name an aggregate or entity part generates;
- an entity part's own key cannot be built;
- the entity is an **aggregate root** — a key of several columns is for a child its aggregate holds.

**Fix:** declare the class `partial`, name each value part and declare its property. A child keyed this way is
written through a method of the aggregate that holds it — a generated `Create` or `Update` does not guess at it
([link tables and child rows on the form](domain.md#link-tables-and-child-rows-on-the-form)):

```csharp
public sealed class Report : Aggregate<int>, IBelongsTo<Tenant>
{
    private readonly List<ReportColumn> _layout = [];

    public IReadOnlyList<ReportColumn> Layout => _layout;

    public void Lay(IEnumerable<(int ColumnId, int[] Totals)> layout)
    {
        _layout.Clear();
        _layout.AddRange(layout.Select(static c => ReportColumn.For(c.ColumnId, c.Totals)));
    }
}

await Report.Update(id, r => r.Lay([(1, [100, 101]), (2, [])]));   // matched by key: insert, update, delete
```

---

## RASK107

**An aggregate or a child entity is made with `new` outside the type that guards it** · Error

An aggregate keeps its invariants by being born in one place: a member of its own type — its `Create` opener, whether it
builds the aggregate itself or maps a [draft](domain.md#create-and-update-from-a-draft). A child is made by its own type or by the entity that holds it. This is
what a `private` parameterless constructor used to say, so that constructor need not be written.

```csharp
public sealed class Order : Aggregate<Guid>
{
    public string Reference { get; private set; } = "";

    public static Order Place(string reference) => new() { Reference = reference };   // ✓
}

var order = new Order();                       // ✗ RASK107
var order = Order.Place("A-1");                // ✓ then: await order.Save();
```

> 'Order' is an aggregate, so it is made only inside 'Order' — make it through 'Order.Place(…)' instead of 'new'

The message names the static factories the call site can reach — every static method of the type that returns it,
or a `Task` or `ValueTask` of it, the generated `Create` included — or, with none, says one belongs on the type.
Inside the type every `new` is allowed: its members, its other `partial` parts, the types nested in it. Tests are
analyzed too: a test makes an aggregate through its factory, as the app does.
The empty private constructor that used to say this is [RASK149](#rask149)'s, and can go.

Generated code is not analyzed — the generated writes start from `new Order()` on purpose — and EF Core builds a
row through reflection, so loading is never affected.

---

## RASK108

**A read face's collection of the rows that point at it would take a name already used** · Warning

Every navigation the read face infers from an id gives its target the rows that point there, named after the
referencing type and whatever the id says before the target's name: `Distribution.FromFuelingId` gives
`FuelingRead.DistributionsFrom` ([the rows that point here](data.md#the-rows-that-point-here)). When another id
would give it the same name, the first in source order keeps it and the other adds its own words
(`ReportColumnColumnId` and `TotalColumnId` to a `CatalogColumn` give `ReportColumnTotals` and
`ReportColumnTotalsTotal`). When the target's face already uses the name — a column, a navigation, a collection —
or the other's own words are taken too, or two ids say nothing apart (a `FuelingId` on two `Distribution` types),
the collection is left out rather than renamed by a guess, and this warning names the clash. The build stays green, and
the forward navigation (`DistributionRead.FromFueling`) is still there.

```csharp
public sealed class Fueling : Aggregate<string>
{
    public int DistributionsFrom { get; private set; }      // a column of that name
}

public sealed class Distribution : Aggregate<string>
{
    public string FromFuelingId { get; private set; } = "";   // ⚠ RASK108
}
```

```text
FuelingRead does not get 'DistributionsFrom': the name is already a column of Fueling. Rename the id (Distribution.FromFuelingId) or the column.
```

**Fix:** rename one side. Renaming the id (`SourceFuelingId` gives `DistributionsSource`) changes its column, so
keep the column with `[Column("FromFuelingId")]` on an existing table; renaming the target's member works the same
way. Two ids that cannot be told apart are reported on both, each naming the other.

---

## RASK109

**A call to an `[Authorize]` component method cannot be checked where it is written** · Warning

A component method with `[Authorize]` is checked wherever it is called ([handlers](authentication.md#authorize-on-an-event-handler)):
a method group handed to a callback at run time, and every direct call — the one inside `.OnClick(() => Remove(id))`
too — by an interceptor the build writes. An interceptor cannot be written for a generic method or a method of a
generic component, a call through `base`, a method whose signature names a private type, or a call inside an
expression tree; such a call would run the method unchecked, and this warning names it.

A type another source generator makes — a Rask.Data read face (`CompanyRead`), an entry's request (`Product.CreateRequest`), a strongly-typed
id — is named exactly as the method's own file names it. One case cannot be: a nullable parameter of a non-Rask
generated type (`CompanyId?`), which generated code cannot tell from a nullable struct; that call is reported here.

```csharp
public sealed class TrailersPage : Component
{
    protected override Component? Render() => Button.OnClick(() => Remove<int>(3))["Remove"];   // ⚠ RASK109

    [Authorize(Roles = "admin")]
    private void Remove<T>(T id) { }
}
```

```text
The call to 'App.TrailersPage.Remove<T>(T)' is not checked against its [Authorize] because it is generic — hand the method to the callback as a method group, or check the person before calling it
```

**Fix:** make the method non-generic, or hand it over as a method group (`.OnClick(Remove)`), which is checked at run
time. A call through `base` is checked by calling the method directly. For a nullable generated type, take the
parameter non-nullable or pass the method group.

---

## RASK326

**The Id of an optional reference is read without proof it is set** · Warning · quick-fix

The typed `Id` of a `BelongsTo<X>?` throws when the reference is not set. A read that nothing proves set — no `?.`, no
`is not null` / `!= null` branch, no `!`, no pattern — is reported: it is the exception waiting for the first row with no
reference. "Proves" is the compiler's own nullable flow analysis, so a project with nullable annotations off reports nothing.

```csharp
VehicleId id = fueling.Vehicle.Id;                                 // ⚠ RASK326 — throws for a fueling with no vehicle
VehicleId? id = fueling.Vehicle?.Id;                               // ✓ null for none
VehicleId? id = fueling.Vehicle is not null ? fueling.Vehicle.Id : null;   // ✓ proved set
```

**Fix:** read it with `?.` (**quick-fix available**, Fix all supported across documents, projects and the solution). The
read becomes nullable (`VehicleId?`); where a call site needs the id, prove the reference set instead.

## RASK351

**A retired `IUpdatable` / `IDeletable` / `ISoftDeletes` marker, or a private factory** · Error · quick-fix

`IUpdatable`, `IDeletable`, `IDeletes` and `ISoftDeletes` are gone. They bind to nothing now (matched by name, so an old
class still parses), and an aggregate opens each operation with a public one-liner over the base's protected member —
`Create`, `Update`, `Delete` ([Create and Update from a draft](domain.md#create-and-update-from-a-draft)). Soft delete is
gone with `ISoftDeletes`: every `Delete` is a real delete, and a row that must be kept is
[archived](domain.md#archiving-archivedat). This is reported for `IUpdatable`, `IDeletable` or `ISoftDeletes` in a base
list, on a root or a child, and for a `private static` factory: a public `Create` is the entry — the only one — so a
private method that returns the aggregate, which used to get a generated entry of its name, gets none now (one id for
every retired shape, so one Fix-all pass moves an app; it was RASK357). A private builder the opener calls itself —
`Create<Supply>(() => Built(note))` — is a helper and is not flagged.

```csharp
public sealed class Product : Aggregate<Guid>, IUpdatable, IDeletable                  // ⛔ RASK351
public sealed class Order : Aggregate<Guid>, ISoftDeletes { }                          // ⛔ RASK351

public sealed partial class Product : Aggregate<Guid>                                  // ✓
{
    public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
    public void Update(UpdateRequest r) => base.Update(r);
    public new void Delete() => base.Delete();
}

public sealed partial class Order : Aggregate<Guid>                                    // ✓ kept, read-only, out of lists
{
    public static Task<Order> Create(CreateRequest r) => Create<Order>(r);
    public Moment? ArchivedAt { get; }
    public new void Archive() => base.Archive();
    public new void Restore() => base.Restore();
}
```

**Fix:** (**quick-fix available**, **Fix all** supported — the migration aid) it removes the marker and writes the
opener: `IDeletable` becomes `public new void Delete() => base.Delete();` (an existing public `Delete()` gets `new`),
`IUpdatable` with no public `Update` becomes `public void Update(UpdateRequest r) => base.Update(r);`, an aggregate that
relied on the default `Create` gets `public static Task<X> Create(CreateRequest r) => Create<X>(r);`, `ISoftDeletes`
becomes the archive — `public Moment? ArchivedAt { get; }` with `public new void Archive() => base.Archive();` and
`Restore()` on a root, `internal new` ones on a child (what the class declares of them already is kept) — and `partial` is
added where a request opener is written. The fix archives rather than deletes, so no row a soft delete kept is lost:
rename the `DeletedAt` column to `ArchivedAt` in the migration (`rask db add`), and rows deleted before are archived, still
hidden. A call site of `X.Delete(…)` on a former soft-deleting aggregate no longer compiles: it is `X.Archive(…)` now, or
open a real `Delete`.

A private factory becomes the public opener: `public`, `Task<X>` as the return type, and the body wrapped in the base
`Create<X>(() => …)` (`async () => …` where it awaits); an `[Authorize]` on it stays, where it guards the entry, and a
target-typed `new()` it returns is given its type (`new Supply()`), so the build lambda binds one overload alone.

```csharp
private static Supply Create(string note) => new() { Note = note };                      // ⛔ RASK351
public static Task<Supply> Create(string note) => Create<Supply>(() => new Supply { Note = note });   // ✓
```

An aggregate that carried **no** marker and no factory lost its default `Create` too, and nothing flags it: the compile
error at its `X.Create(…)` call sites is the signal — write the `Create` opener. A bare `Delete()` inside an aggregate that
did not opt in binds to the protected base: it marks the aggregate, and the save then refuses (not deletable).

## RASK352

**A draft names a member the aggregate does not store** · Error

A `Create` / `Update` opener maps its draft onto what the aggregate stores, by name
([the mapping rules](domain.md#create-and-update-from-a-draft)). A settable member of the draft that no stored member
answers to is a typo or a field that was renamed, and would be dropped silently, so the build stops on the draft member.

```csharp
public sealed record CreateTruck(string Plate, int Wheels);                   // ⛔ RASK352: Truck stores no Wheels (Axles)
public static Task<Truck> Create(CreateTruck d) => Create<Truck>(d);
```

**Fix:** rename the draft member to the stored one, or drop it.

## RASK353

**A draft member's type does not map** · Error

The draft's member and the stored one must be the same type, or `T?` for `T`; a value object may be held by the draft as
itself or, for a one-value one, as its value; a `BelongsTo<X>` is the id; a `HasMany` is rows; a link list is ids. Any
other pairing has no mapping, so the build stops on the draft member.

```csharp
public sealed record CreateTruck(string Plate, string Axles);                 // ⛔ RASK353: Axles is an int
```

Children come only as rows of the generated `{Child}Row` (`IEnumerable<WheelRow>? Wheels`): a list of a row type of the
app's own is not mapped — a deliberate limit of the first version — and the message names the generated row to use. A
`CreateRequest` / `UpdateRequest` handed to the base that cannot be generated (a stored member no request holds, a name a
hand-written `Create` / `Update` keeps for its own request, a stored member named like an entry's parameter) is this
error too, at the call, so no draft reaches the base unmapped.

```text
'Truck.Create' hands its write a draft that cannot be mapped: its member 'Wheels' is IEnumerable<WheelSpec>?, which does
not map onto Truck.Wheels — a draft takes children as rows of the generated WheelRow: declare it
'IEnumerable<WheelRow>? Wheels' (rows of a type of the app's own are not mapped)
```

**Fix:** give the draft member the stored type (or the value object, or the id, or the generated rows).

## RASK354

**A create draft leaves out a required stored member** · Error

A create must give a value for every stored member that cannot be null, unless the member starts at one: a property's
initializer (`public bool Active { get; private set; } = true;`) is its value when the draft leaves it out. A member with
neither would be saved as the type's nothing — a `false` or a `0` nobody said — so the build stops at the opener. `null!`,
`default` and an empty text (`""`, `string.Empty`) only quiet the compiler and are no value. On an update a member the draft
does not have is left as it is.

```csharp
public Plate Plate { get; private set; } = null!;
public bool Active { get; private set; } = true;

public sealed record CreateTruck(int Axles);                                  // ⛔ RASK354: Plate is required; Active starts true
```

**Fix:** add the member to the draft, start the property at a value, or make the stored one optional (`string?`). A value
that is the type's own default is one when you say it: `public bool Urgent { get; private set; } = false;`. The .NET
analyzers call that initializer needless (CA1805); on a stored property of an aggregate or its child Rask suppresses it
(**RASKSUP006**), as there it says something, and CA1805 still speaks everywhere else.

## RASK355

**A draft's type is unknown** · Error

The mapping is generated at compile time from the draft's members, so the draft's static type must be a concrete
record, class or struct. A draft typed `object` or an interface names no members to map.

```csharp
public static Task<Truck> Create(object d) => Create<Truck>(d);               // ⛔ RASK355
public static Task<Truck> Create(CreateRequest d) => Create<Truck>(d);        // ✓
```

**Fix:** take the concrete draft type in the opener.

## RASK356

**A draft names something a draft never writes** · Error

A draft never writes the `Id` (except a create whose key only the caller has), the `TenantId`, a framework column
(`CreatedAt`, `UpdatedAt`, `Version`, `ArchivedAt`), a secret or hashed value, or a computed (get-only) property. A draft
member that names one would be ignored, so the build stops on it.

```csharp
public sealed record UpdateTruck(string Plate, DateTimeOffset UpdatedAt);     // ⛔ RASK356: stamped by the save
```

**Fix:** drop the member; for a secret, take the plain value in a step of its own.

## RASK357

**Retired**, folded into [RASK351](#rask351): an app moves off every retired write shape in one Fix-all pass, so a
private factory is reported, and made the public opener, under the same id as the retired markers.

## RASK361

**A request opener on an aggregate that is not partial** · Error · quick-fix

```text
'Truck.Create' takes the generated CreateRequest, which is nested in Truck, but Truck is not declared partial, so it is
never written — declare it 'partial class Truck'
```

`CreateRequest` and `UpdateRequest` are generated from what the aggregate stores, nested in it, as a part of the partial
class the generator writes — for every partial aggregate, whether an opener takes them yet or not, unless a hand-written
`Create` / `Update` keeps a request of that name for its own parameters. An opener that takes one on an aggregate not
declared `partial` names a type that is never written; this says so instead of a bare CS0246.

```csharp
public sealed class Truck : Aggregate<Guid>                                    // ⛔ RASK361 at the opener
{
    public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);
}
public sealed partial class Truck : Aggregate<Guid> { … }                      // ✓
```

**Fix:** (**quick-fix available**, **Fix all** supported) it adds `partial` to the class.
## RASK349

**Rask.Cqrs is retired** · Error · quick-fix

Rask.Cqrs is retired, and code written against it no longer compiles. Where the compiler alone would say only that a
name does not exist (CS0103, CS0234, CS0246, CS0117, CS1061), this error names what replaces the
shape it found. Each shape is matched once its name binds to nothing, so a type or attribute of the app's own with the
same name is never reported.

| Shape | What replaces it |
|---|---|
| a job handled as a command: `ICommandHandler<SendReceipt>` over an `IJob` | `IJobHandler<SendReceipt>` (**quick-fix**) |
| `IQuery<T>`, `ICommand`, `ICommand<T>`, `IQueryHandler<,>`, `ICommandHandler<…>` in a base list | a read is a `Query(() => …)` at the call site or a read face; a write is the aggregate's entry or `Command(() => …)`; an outside caller uses a minimal API |
| `Dispatcher.Query(…)` / `Dispatcher.Send(…)`, the same on an `IDispatcher` | the same |
| `IPipelineBehavior<,>`, `o.AddBehavior<…>()`, `o.AddOpenBehavior(…)` | nothing: there is no request pipeline — delete them |
| `IRequestValidator<T>`, `IRemoteRequestValidator` | the rule on the value object, the aggregate's `Rules()`, or a unique index |
| `[assembly: RaskCqrsTransport]` | a minimal API (`MapGet`, `MapPost`), called with an `HttpClient` |
| `[LocalOnly]` | nothing: every message is local — the attribute is deleted (**quick-fix**) |
| `[OffThread]` on a type | `[OffThread]` on a static method that returns a `Task` |
| `Dispatcher`, `IDispatcher`, `CqrsRegistry`, `CqrsOptions`, `AddRaskCqrs` | `Events`, `IEvents`, `EventRegistry`, `EventOptions`, `AddRaskEvents` (**quick-fix** on the compiler's error) |
| `using Rask.Cqrs;`, `Rask.Cqrs.IEvent` | nothing: the events are in `Rask`, which every app imports; `Rask.IEvent` (`DurableEvent` is `Rask.Outbox`'s) (**quick-fix** on CS0234) |
| `c.Cqrs.Off()` on a WebAssembly host | nothing: events are always on — delete the line |

```csharp
public sealed record SendReceipt(int Order) : IJob;

public sealed class SendReceiptHandler : ICommandHandler<SendReceipt>   // ✗ RASK349
{
    public Task Handle(SendReceipt command) => …;
}

public sealed class SendReceiptHandler : IJobHandler<SendReceipt>       // ✓
{
    public Task Handle(SendReceipt job) => …;
}

var order = await Dispatcher.Query(new GetOrder(id));                   // ✗ RASK349
Query<Order?> Order => Query(() => Orders.Find(id));                    // ✓
```

**Fix:** write what the message names. For a job handled as a command the **quick-fix** writes `IJobHandler<TJob>` (or
`IJobHandler<TJob, TResult>`) and adds `using Rask.Jobs;` when the file has none; for `[LocalOnly]` it deletes the
attribute. Both support Fix all. A renamed name is put right by the renamed-API quick-fix on the compiler's own error
(CS0103, CS0246, CS1061, CS0234), and Fix all migrates a whole solution. The full before → after list is in
[upgrading.md](upgrading.md).

## RASKVAL001

**Retired.** It said two `AbstractValidator<T>` were written for one model. Rask no longer discovers FluentValidation
validators: a model's rules are its value objects and its `Rules()` ([RASK369](#rask369), [RASK370](#rask370)).

## RASKVAL002

**Retired** with RASKVAL001: no validator is built for a model any more.

## RASK092

**A unit reads wrong for its count** · Warning · quick-fix

Durations and sizes are written the way they are said — `3.Seconds`, `1.Hour`, `50.Megabytes` — and every
whole-number unit has a singular and a plural with the same value. Both compile; only one reads.

```csharp
await Task.Delay(2.Second);        // ⚠ RASK092: '2.Second' reads wrong — write '2.Seconds'
o.MaxFileSize = 1.Megabytes;       // ⚠ RASK092: '1.Megabytes' reads wrong — write '1.Megabyte'
```

It looks only at a literal count: `count.Hours` has nothing to read, and a fraction (`1.5.Hours`) has no
singular.

**Fix:** take the lightbulb, which writes the form that matches the count:

```csharp
await Task.Delay(2.Seconds);
o.MaxFileSize = 1.Megabyte;
```

## RASK093

**An awaitable result is dropped** · Error · quick-fix

A call that hands back something awaitable has not run when it returns — awaiting it is what runs it.
Rask's timing steps are built this way, so nothing is queued, stored or written until the `await`:

```csharp
void Register(User user)
{
    Mail.To(user.Email).Send(new WelcomeMail(user));   // ❌ RASK093: does nothing
    Jobs.Enqueue(new SendOnboardingTips(user.Id)).In(24.Hours);   // ❌ RASK093: does nothing
}
```

Inside an `async` method the compiler already refuses this (CS4014, an error under
warnings-as-errors). This rule covers the half it leaves open: anywhere that is not async, where the same
line compiles clean, sends no mail, queues no job and reports nothing at all.

**The one that bites hardest is an event handler.** Every event prop takes either a plain `Action` or a
`Func<Task>`, so a lambda whose body is a builder binds to `Action` — the value is discarded, and the line
looks exactly like the one that works:

```csharp
Button.OnClick(() => Mail.Send(email))["Send"]          // ❌ RASK093: binds to Action, sends nothing
Button.OnClick(async () => await Mail.Send(email))["Send"]   // ✅ what you meant
```

It fires on any awaitable — Rask's builders, a `Task`, a `ValueTask`, one of your own — and on all three
shapes that drop a value:

```csharp
Mail.Send(email);                      // ❌ a statement
void Register() => Mail.Send(email);   // ❌ an expression body returning void
El.OnClick(() => Mail.Send(email));    // ❌ a lambda bound to a void delegate
```

**Fix:** take the lightbulb, which offers the two honest intentions.

*Await it* — you meant to wait. A `void` method becomes `async Task`, because `async void` swallows the
exception and takes the process down with it:

```csharp
async Task Register(User user)
{
    await Mail.To(user.Email).Send(new WelcomeMail(user));
    await Jobs.Enqueue(new SendOnboardingTips(user.Id)).In(24.Hours);
}
```

*Discard it* — you meant to let it run unwatched, which is what a fire-and-forget continuation is:

```csharp
_ = Task.Run(() => Drain(queue));
```

The discard is not a way to silence the rule; it is the rule's point. Unwatched work is a real choice, and
`_ =` is how C# writes it down so the next reader can see it was one.

A builder held in a variable is left alone, because awaiting it later is a legitimate shape:

```csharp
var sending = Mail.Send(email).In(24.Hours);
await sending;
```


## RASK094

**A scoped TypeScript export gets no typed method** · Warning

Every exported function — `export function`, or an arrow in an `export const` — and every `export class` in a
component's scoped `.ts` becomes a typed private member
of that component — `export function width(el: HTMLElement): number` is `await Width(_box)` — see
[Calling your script from C#](js-interop.md#calling-your-script-from-c). An export that cannot is left
out, the rest still generate, and this names it with the reason:

```ts
export function pairs(): [number, string][] { … }   // ⚠ RASK094: 'pairs' … it returns a tuple inside other data
export const PI = 3.14;                              // ⚠ RASK094: 'PI' … it is a value, not a function
```

The reasons, and what to write instead:

| Reason | Fix |
|---|---|
| The component is not `partial` | `public sealed partial class Card : Component` |
| A type with no C# counterpart — a tuple inside other data, a tuple with an optional or rest element, an intersection, a generic, `Map` | Return an exported `interface` instead; it becomes a nested record. A tuple on its own (`[number, string]`) is fine: it becomes `(double, string)` |
| A value (`export const PI = 3.14`) | Nothing to call — export a function that returns it. A function in a const (`export const f = (x: number) => …`) is fine |
| An inline object type (`(): { x: number }`) | Name it: `export interface Point { x: number }` |
| An element (`HTMLElement`) as a return value | Elements only go *in*; return what you need from one (its size, its text) |
| A callback that returns a value, or takes more than two arguments | A C# callback only runs; pass one object for many values |
| Overloads | Keep one signature — optional parameters cover most |
| A name the component already declares, or an interface of the same C# name (`Viewport` / `viewport()`) | Rename one of them |

A name the component only *inherits* is not a clash: `export function stop()` becomes `Stop()` and hides the
SVG `<stop>` entry inside that component, where `Markup.Stop` still reaches the tag.

The string call still works for anything left out: `js.InvokeAsync<T>("Rask.Card.pairs")`.

## RASK095

**A chain skips a required step** · Error · quick-fix

A non-nullable property with no initializer is a **required step** ([RASK001](#rask001)): the chain is not
the component until every one is taken. The chain's type already enforces that, but the compiler says so
in the names of generated types nobody wrote — and a half-built chain used as a **child** is not a compile
error at all: the children indexer takes it and it throws while rendering. This says what is missing, in
the chain's own words, at the same place:

```csharp
public sealed partial class Card : Component
{
    public string Title { get; set; }          // required
    public string Body  { get; set; }          // required
    public string? Note { get; set; }          // optional
}

Card.Note("x")            // ❌ RASK095: 'Card' needs 'Title' and 'Body' before anything else — write Card.Title(…).Body(…).Note(…)
return Card.Title("Q3");  // ❌ RASK095: 'Card' needs 'Body' — write Card.Title(…).Body(…)
Div[Card]                 // ❌ RASK095: 'Card' needs 'Title' and 'Body' — write Card.Title(…).Body(…)
```

Before, the same three lines read `CS1929 'RaskSeed_Card' does not contain a definition for 'Note'`,
`CS0029 Cannot implicitly convert type 'RaskPending_Card_Title' to 'Component'`, and — for the child —
nothing until the page threw.

The required steps can come in any order and `Key` can go anywhere; a chain stored in a local
(`var card = Card;`) is left alone until it is used as something other than itself.

**Fix:** take the missing steps first (**quick-fix available** — the lightbulb inserts them right after the
chain so far, with a placeholder for you to replace: `""` for a string, `default` for a value type,
`default!` otherwise; a required step the chain takes *later* is moved up with its own argument instead,
since the finished component has no setter for it):

```csharp
Card.Note("x")                  →  Card.Title("").Body("").Note("x")
Card.Note("x").Title("Q3")      →  Card.Title("Q3").Body("").Note("x")
```

The fix is not offered when a missing step is overloaded or generic, where a placeholder would be
ambiguous. A form control's bare entry (`Input`, owing `Bind` *or* `Value`) is not reported: its openings are
alternatives, not a list of steps to take. Nor is a call to an opening written onto the seed that does not bind: the compiler's error
on the call is the one that explains it.

## RASK096

**An event is declared as a delegate** · Error · quick-fix

Every event on a component is a `Callback`, `Callback<T>` or `Callback<T1, T2>` — a struct, not a delegate.
That is what keeps its chain step reachable: the chain receives on the component, so `Editor.OnSave(fn)`
has to fall through member lookup to the generated setter, and a delegate-typed property is *invocable* —
lookup stops at it and the call binds as an invocation of the property (CS1593).

```csharp
public sealed partial class Editor : Component
{
    public Action<Order>? OnSave { get; set; }        // ❌ RASK096: Declare 'OnSave' as Callback<Order>, not Action<Order>
    public Func<Order, Task>? OnSubmit { get; set; }  // ❌ RASK096: Declare 'OnSubmit' as Callback<Order>, not Func<Order, Task>
    public Func<Order, Component>? Row { get; set; }  // ✓ a template, not an event
    public Func<Order, bool>? Filter { get; set; }    // ✓ a selector
}
```

It reports a public settable property of a component whose type is `Action`, `Action<T>`,
`Action<T1, T2>`, or a `Func` of up to two arguments returning a bare `Task` or `ValueTask`. A delegate
that returns anything else is a template or a selector and is left alone, as is one with more than two
arguments (no `Callback` takes them — pass one object).

**Fix:** declare it non-nullable — an unset `Callback` is an empty slot whose `Invoke` does nothing — and
fire it with `await OnSave.Invoke(order)` (**quick-fix available** — the lightbulb rewrites the type and,
inside the same type declaration, `OnSave?.Invoke(x)` / `OnSave(x)` to `OnSave.Invoke(x)`, adding `await`
where the statement is in an `async` method or lambda):

```csharp
public Callback<Order> OnSave { get; set; }

async Task Save() => await OnSave.Invoke(order);
```

A caller's handler is unchanged: `Editor.OnSave(o => …)` and `Editor.OnSave(async o => …)` both bind.
Null checks (`OnSave != null`) are not rewritten — use `OnSave.HasValue`, or just call `Invoke`.

## RASK097

**Route helper name collides** · Error

The project has one `Routes` class, and pages that share a type name nest under the folders that tell them
apart — `Features.Admin.HomePage` becomes `Routes.Admin.HomePage()`. A page whose own type name is one of
those folder names would need `Routes.Admin()` *and* the class `Routes.Admin` side by side, which C# does not
allow (CS0102), so the generator reports this instead of emitting code that cannot compile. The same holds
for a helper or nested class that would share its enclosing class's name (CS0542).

```csharp
namespace MyApp.Features.Admin    { [Route("/admin")]    public sealed partial class HomePage : Component { } }
namespace MyApp.Features.Shop     { [Route("/shop")]     public sealed partial class HomePage : Component { } }
namespace MyApp.Features.Settings { [Route("/settings")] public sealed partial class Admin : Component { } }
// ❌ RASK097: The route helper for 'MyApp.Features.Settings.Admin' cannot be generated as 'MyApp.Routes.Admin()' …
```

**Fix:** rename the page (`AdminSettingsPage`) or the folder, or give the clashing pages distinct type names
so they stay flat.

## RASK098

**Web API member is missing from a supported browser** · Warning

Opt-in. A project that sets `<RaskBrowserTargets>` names the oldest browser of each engine it supports, and
every call to a generated web API member (Rask.Web's globals and objects, an element ref's MDN members) is checked
against MDN's browser-compat data for it: a member a named browser never shipped, or shipped only in a later
version, is reported where it is called. Unset, nothing is checked.

```xml
<PropertyGroup>
  <RaskBrowserTargets>safari >= 16; firefox >= 115</RaskBrowserTargets>
</PropertyGroup>
```

```csharp
var device = await Navigator.Usb.RequestDevice(new() { Filters = [] });
// ⚠️ RASK098: 'RequestDevice' is not in Safari >= 16 (never shipped), Firefox >= 115 (never shipped) …

if (await Navigator.Usb.IsSupported)
{
    var device = await Navigator.Usb.RequestDevice(new() { Filters = [] });   // ✅ asked first
    await device.Open();                                                     // ✅ reached from a guarded object
}
```

A call is not reported inside the body of an `if` whose condition awaits an `IsSupported` (alone or with `&&`),
on the right of `await X.IsSupported && …`, in the true branch of `await X.IsSupported ? … : …`, or after an
early exit `if (!await X.IsSupported) return;` in the same block. Any `IsSupported` counts, so what a guarded
object hands back needs no guard of its own. A check stored in a variable first is not followed: write it in the
condition, or `#pragma warning disable RASK098` around the call.

The browsers are `chrome`, `edge` (Chromium's version numbers), `firefox` and `safari`; mobile data counts for its
engine where only the mobile browser ships a member. Entries are separated by `;` or `,`.

**Fix:** guard the call with `IsSupported` and give that browser another path, or raise the target.

## RASK099

**Supported browser not understood** · Warning

An entry of `<RaskBrowserTargets>` that is not a known browser, `>=`, and a dotted version number is reported
once per build, since it would otherwise check nothing.

```xml
<RaskBrowserTargets>safari >= 16; opera 90</RaskBrowserTargets>
<!-- ⚠️ RASK099: <RaskBrowserTargets> entry 'opera 90' is not '<browser> >= <version>' … -->
```

**Fix:** write `chrome`, `edge`, `firefox` or `safari`, then `>=`, then the version: `safari >= 16`.

## RASK101

**Authorization attribute is not read** · Error

Who may see a job's work on the bell is read off its handler at compile time: `[Authorize]` and `[AllowAnonymous]` on
the handler class or a base class ([jobs.md](jobs.md)). An attribute that derives from `AuthorizeAttribute`, or implements
`IAuthorizeData`, sets its roles and policy in code the build cannot run, and an attribute on the `Handle` method is
never looked at. Either would leave the work shown while reading as protected, so both are refused.

```csharp
public sealed class AdminOnlyAttribute : AuthorizeAttribute
{
    public AdminOnlyAttribute() => Roles = "admin";
}

[AdminOnly]                                          // ✗ RASK101 — derives from AuthorizeAttribute
public sealed class PurgeLogsHandler : IJobHandler<PurgeLogs>
{
    [Authorize(Roles = "admin")]                     // ✗ RASK101 — on Handle, not on the class
    public Task Handle(PurgeLogs job) => /* … */;
}

[Authorize(Roles = "admin")]                         // ✅
public sealed class PurgeLogsHandler : IJobHandler<PurgeLogs> { /* … */ }
```

**Fix:** write `[Authorize(Roles = …, Policy = …)]` on the handler class itself. To share one rule between
handlers, name a policy (`[Authorize(Policy = "admin")]`) or put the `[Authorize]` on a common base class.

## Build errors from MSBuild

These come from Rask's other build targets rather than from an analyzer, so they have no severity to configure
and no quick-fix.

| Code | What happened | Fix |
| --- | --- | --- |
| `RASKLANG001` | The project pins a `<LangVersion>` below C# 15 (`14`, `13.0`, `ISO-2`, …). Rask's generated code — the per-page `Url()`/`Go()` extension members among it — needs C# 15. | Remove `<LangVersion>` (.NET 11 defaults to C# 15) or set it to `15`, `latest` or `preview`. |
| `RASKSPA006` | A host references more than one WebAssembly client. | A host serves one client — give each its own host. |
| `RASKSPA008` | The WebAssembly client reported no target framework, so its bundle cannot be located. | Give the client project a `<TargetFramework>`. |
| `RASKSPA009` | The WebAssembly client targets several frameworks. | Give it exactly one, such as `net11.0-browser`. |
| `RASKDOM001` | Contributors only: the MDN snapshot could not be turned into element types. | The message names the member that collides. |
| `RASKDOM002` | Contributors only: an event name has a part the emitter cannot split into words. | Add the word to `DomEventEmitter.Words`. |

## RASK110

**More than one class implements `IRaskModel`** · Error

An app's model-wide rules — a string length, constraint names, what a delete does — live in
[one class implementing `IRaskModel`](data.md#app-wide-model-rules-one-iraskmodel), which the source generator finds
and names to the model registry. With two in one project there is no telling which rules the schema is built under,
so neither is applied and the build stops.

```csharp
public sealed class AppModel : IRaskModel { … }
public sealed class LegacyModel : IRaskModel { … }   // ✗ RASK110
```

```text
'global::Shop.AppModel' and 'global::Shop.LegacyModel' both implement IRaskModel, so Rask cannot tell which rules this app's model is built under; keep one and move the other's rules into it
```

**Fix:** move the rules of one into the other and delete it. Two assemblies that each bring one are refused at start,
naming both.

---

## RASK111

**A collection of value objects with no list behind it is a NULL column** · Warning

A [collection of value objects](domain.md#collections-of-values) is one JSON column, `NOT NULL` where the property is
non-nullable. EF Core reads and writes that column through an `IList<T>`, so the property needs one behind it. A get-only
`IReadOnlyList<T>` auto-property has none: its backing field is the same read-only view. Rask then maps it the old way,
as an owned collection, and EF Core makes that column NULL whatever the model says.

```csharp
public sealed class ReturnFiling : Aggregate<int>
{
    public IReadOnlyList<FiledFile> Files { get; private set; } = new List<FiledFile>();   // ⚠ RASK111
}
```

```text
'Files' on 'ReturnFiling' has no list behind it, so its JSON column is NULL whatever its nullability; hold it in a List<FiledFile> field behind the read-only view, or declare it List<FiledFile>
```

**Fix:** put a list behind the view, or make the property the list:

```csharp
private readonly List<FiledFile> _files = [];
public IReadOnlyList<FiledFile> Files => _files;                    // NOT NULL

public List<FiledFile> Files { get; private set; } = [];            // NOT NULL
```

A collection of plain values (`IReadOnlyList<string>`) is a primitive collection, which needs no list behind it and is
never reported.

---

## RASK112

**A relationship configured in `Configure` has no free name for its read navigation** · Error

A relationship the entity's own `Configure` declares — `b.HasOne<Provider>().WithMany().HasForeignKey(c => c.TransactionTypeId)`
— gives the read face a navigation to the configured target
([configured relationships](data.md#configured-relationships-win)). It is named after the id when the id ends in the
target's last word (`ForeignTaxProductCategoryId` → `ForeignTaxProductCategory`), after the target otherwise
(`TransactionTypeId` → `Provider`), and takes the other name when its own is held. When both are already a column, a
collection or another relationship's navigation — or two ids with no `Id` to name themselves by point at one target —
it gets no navigation, and the build stops rather than leave the join out without a word.

```csharp
public sealed class Note : Aggregate<int>
{
    public int Owner { get; private set; }
    public int Editor { get; private set; }

    public static void Configure(EntityTypeBuilder<Note> b)
    {
        b.HasOne<User>().WithMany().HasForeignKey(n => n.Owner);    // ✗ RASK112
        b.HasOne<User>().WithMany().HasForeignKey(n => n.Editor);   // ✗ RASK112
    }
}
```

```text
The relationship configured on 'Note.Owner' gets no navigation on 'NoteRead': 'User' is already taken by a member or another relationship. Rename the id, or what holds the name.
```

**Fix:** name the ids `OwnerId` and `EditorId` (keep the columns with `HasColumnName("Owner")`), which gives
`NoteRead.Owner` and `NoteRead.Editor`; or rename the member that already holds the name.

## RASK113

**More than one aggregate says `ITenant` or `IUser`** · Error

`Tenant.Current` and `User.Current` are found from the aggregate that says `ITenant` or `IUser`, which needs there to be
one, and typed as its read face ([your tenant row](multi-tenancy.md#your-tenant-row-tenantcurrent)). With two, either
answer would be a guess at which row the work is for, so nothing is generated and the build stops.

```csharp
public sealed class Tenant : Aggregate<int>, ITenant { }    // ✗ RASK113
public sealed class Partner : Aggregate<int>, ITenant { }   // ✗ RASK113
```

```text
'global::Shop.Partner' and 'global::Shop.Tenant' both say ITenant, so Rask cannot tell which one is this app's tenant, and neither gets a generated Tenant.Current. Say ITenant on one of them.
```

**Fix:** keep the interface on the aggregate that IS the tenant.

## RASK114

**The tenant's or the user's key cannot be the current one** · Error

The framework carries the current tenant and user as a `Guid` and reads the row back by the key that `Guid` stands for:
a `Guid`, a `string` holding one, the `int` or `long` it carries (`Tenant.Use(42)`), or a typed id holding a `Guid`, an
`int` or a `long` (`Aggregate<TenantId>`). The marked type must be an aggregate with one such key. The tenant's key must
also be the one its tables keep in `TenantId` — a table that says `IBelongsTo<Tenant>` keeps the tenant's key, so this is
a `TenantId` the table declares in another type: a `Guid` (or `string`) tenant for `Guid?` columns, the same number type
for number columns, the same typed id for a typed tenant (`TenantId? TenantId`) — or a filter and the row would name
different tenants.

```csharp
public sealed class Tenant : Aggregate<Guid>, ITenant { }                         // ✗ RASK114
public sealed class Invoice : Aggregate<int>, IBelongsTo<Tenant>
{
    public int? TenantId { get; private set; }                                    //   keeps its tenant as int
}
```

```text
'Tenant' says ITenant, but its key is Guid and 'Invoice' keeps its tenant as int; give the tenant the key its tables keep, or the tables the tenant's
```

A typed tenant holds its tables to the id itself, so a `Guid? TenantId` beside it is the same error:

```text
'Tenant' says ITenant, but its key is TenantId and 'Invoice' keeps its tenant as Guid; give the tables the tenant's key: TenantId? TenantId, or leave it to IBelongsTo<Tenant>
```

**Fix:** key the tenant like its tables (`Aggregate<int>` here), or declare the tables' `TenantId` in the tenant's key —
or leave it out, and `IBelongsTo<Tenant>` gives them the tenant's.

## RASK115

**Tenant-scoped tables and no tenant aggregate** · Warning

A project with tables that belong to a tenant (`IBelongsTo<Tenant>`) and no aggregate that says `ITenant` has no
`Tenant.Current`. `Tenant.Current` is the app's own tenant row, generated once one aggregate says `ITenant`; the
framework's own readers keep the tenant's `Guid`, and an app reads the row.

```csharp
public sealed class Tenant : Aggregate<int> { }
public sealed class Invoice : Aggregate<int>, IBelongsTo<Tenant> { }   // ⚠ RASK115
```

```text
'Invoice' says IBelongsTo<Tenant>, but no aggregate in this project says ITenant, so there is no Tenant.Current. Say it on the tenant aggregate: public sealed class Tenant : Aggregate<…>, ITenant.
```

**Fix:** say `ITenant` on the tenant aggregate. A project whose tenant lives in another assembly (a feature library)
silences it with `<NoWarn>$(NoWarn);RASK115</NoWarn>`.

## RASK116

**Test is not named as a sentence** · Warning (off unless the app sets `<RaskStrict>`)

A test's name is what the runner prints when it fails, so it says what the test proves: at least three words joined
by underscores, most of them lower-case prose, and none of the scaffolding words `Should`, `Given`, `When`, `Then`,
`Test`, `Returns`, `Throws`. Names the test is about (`Cart`, `OnMount`) keep their casing and stay the minority. It
checks every xUnit `[Fact]`/`[Theory]`, NUnit `[Test]`/`[TestCase]`/`[TestCaseSource]` and MSTest `[TestMethod]`.

The rule ships switched off. [`<RaskStrict>`](code-analysis.md#strict-mode-for-your-app-raskstrict) turns it on in an
app's test projects; `dotnet_diagnostic.RASK116.severity = warning` in an `.editorconfig` turns it on anywhere.

```csharp
[Fact] public void AddItem() { }                        // ⚠ RASK116
[Fact] public void Should_add_the_item() { }            // ⚠ RASK116 — scaffolding word "Should"
[Fact] public void Add_puts_the_item_in_the_cart() { }  // ✓
```

```text
'AddItem' does not read as a sentence: fewer than three words — name it after what it proves, like Remember_loads_once_then_serves_from_the_cache
```

**Fix:** rename the test after what it proves.

## RASK117

**A cached fragment holds something interactive** · Error

[`Cached`](cached-fragments.md) stores the markup it drew and serves it to every later request as plain HTML. An
event handler (`OnClick`, `OnSubmit`, any `On…` step), a binding (`Bind`) or an element reference (`Ref`) written into
its children would reach the next visitor dead — nothing would be listening.

```csharp
Cached.Name("cart")[
    Button.OnClick(AddToCart)["Add"]          // ✗ RASK117
]
```

```text
'OnClick' inside Cached[ … ] would be served to later visitors as static HTML, where nothing answers it; move it outside the cached fragment
```

**Fix:** keep only static markup inside the fragment and put the interactive part next to it:

```csharp
Div[
    Cached.Name("cart-summary")[CartSummary],
    Button.OnClick(AddToCart)["Add"]
]
```

The analyzer sees what is written in the fragment's own children. A handler inside a component the fragment wraps is
refused at run time instead, by the first render that would store it, with the same advice.

## RASK118

**A chain step is called on a component type outside a component** · Warning

A component is built from its **chain entry** — the member named after it — and entries are members of a
component, a test (`: ComponentTest`) and a mail (`: Mail`). In any other class (a job handler, a domain-event
handler, a static helper) the name binds to the component **type**, so the first step reads as an instance
member asked of a type and the compiler says **CS0120** ("An object reference is required for the non-static
field, method, or property"), which reads like a `static` problem and names neither Rask nor the fix:

```csharp
namespace Shop.Orders;

public sealed class SendReceipt(Order order) : IJobHandler<ReceiptDue>
{
    public Task Handle(ReceiptDue job) => Mail.Send(Mail.Message
        .To(order.Email)
        .Subject("Your receipt")
        .Html(OrderReceipt.OrderId(order.Id).ToHtml()));   // ✗ RASK118 — CS0120
}
```

```text
Markup is written in a component, a test or a mail: make 'Shop.Orders.SendReceipt' one (class SendReceipt : Component, partial class SendReceipt : ComponentTest, or partial class SendReceipt : Mail) — 'OrderReceipt.OrderId' asks the component type 'OrderReceipt' for its step 'OrderId', so this does not compile (CS0120)
```

**Fix:** move the markup into a mail, and let the handler send it — an email's body is written in a
`partial class … : Mail` ([mail](mail.md)), where `OrderReceipt` is an entry as it is in a component:

```csharp
namespace Shop.Orders;

public sealed partial class ReceiptMail(Order order) : Mail   // ✓
{
    protected override string Subject => "Your receipt";
    protected override Component Body() => OrderReceipt.OrderId(order.Id);
}

public sealed class SendReceipt(Order order) : IJobHandler<ReceiptDue>
{
    public Task Handle(ReceiptDue job) => Mail.To(order.Email).Send(new ReceiptMail(order));
}
```

Markup that is not a mail goes into a component, or into a test's `partial class … : ComponentTest`. A static
member reached through the type (a static factory, a constant) and `nameof(OrderReceipt.OrderId)` are legal and
never reported. Suppress with `#pragma warning disable RASK118` / `.editorconfig`
(`dotnet_diagnostic.RASK118.severity = none`).

## RASK119

**Redundant `StateHasChanged` in `OnMount`/`OnUpdated`** · Warning

`OnMount` and `OnUpdated` run in the render walk, *before* the component renders: what a hook with no `await` sets
is drawn by that render. A hook that awaits is rendered again after each `await` and once more when it completes.
So a `StateHasChanged()` that no `await` follows asks for a render that is already coming. Rask's counterpart of
Blazor's BL0012 ([RASK026](#rask026) is the same mistake inside an event callback).

```csharp
protected override async Task OnMount()
{
    _orders = await Order.Where(o => o.Open).ToList();
    StateHasChanged();                    // ⚠ RASK119
}
```

```text
StateHasChanged is redundant here — Rask renders this component after 'OnMount' returns, and no await follows the call; remove it
```

**Not reported:** a call with an `await` still to come — before one, or inside a loop that awaits — which can paint
an intermediate state; a call inside a lambda or a local function (a timer, an event subscription), which runs on its
own schedule; a call on another component; and `OnFirstRender`/`OnRendered`, which are not rendered again when they
finish without yielding, so a call there can be needed.

**Fix:** delete the call (**quick-fix available**).

## RASK120

**An event callback captures a `for` loop's variable** · Warning

A `for` loop has **one** variable for all its passes — unlike `foreach`, whose variable is fresh per pass — and a
lambda captures the variable, not its value. An event callback runs when the event fires, long after the loop has
finished, so every row's handler sees the value the loop ended on: here every button removes the item at
`_items.Count`, which throws. Rask's counterpart of Blazor's BL0014.

```csharp
for (var i = 0; i < _items.Count; i++)
{
    rows.Add(Button.OnClick(() => _items.RemoveAt(i))["Remove"]);   // ⚠ RASK120
}
```

```text
The 'OnClick' callback reads 'i', the for loop's variable: it runs after the loop has moved on, so it sees the last value, not this pass's; copy it into a local inside the loop ('var item = i;') or loop with foreach
```

**Not reported:** a lambda that is not handed to a callback step (`On…`, `AfterBind`) — a LINQ `Where` runs on the
spot and reads the right value; a variable the loop's increment does not write; and a `foreach` variable.

**Fix:** copy the value into a local declared inside the loop, or build the rows from the items themselves:

```csharp
for (var i = 0; i < _items.Count; i++)
{
    var row = i;
    rows.Add(Button.OnClick(() => _items.RemoveAt(row))["Remove"]);
}

// or, with nothing to copy:
Ul[_items.Select(item => Li.Key(item.Id)[Button.OnClick(() => _items.Remove(item))["Remove"]])]
```

## RASK121

**A `[JSInvokable]` method is not `public`** · Warning

Both hosts answer the browser's `DotNet.invokeMethodAsync` through `Microsoft.JSInterop`'s dispatcher, which looks
only at **public** methods. A private, protected or internal `[JSInvokable]` compiles, and the browser's call to it
then fails as "not found". Rask's counterpart of Blazor's BL0015, for the projects that one does not reach — a
WebAssembly app and a library on `Rask` alone. A project that sees the ASP.NET components (a Server app) already has
BL0015 from the framework, so RASK121 stays quiet there and a method is never reported twice.

```csharp
internal static class ScannerInterop
{
    [JSInvokable("RaskScanned")]
    private static Task Scanned(int id, string code) => …;   // ⚠ RASK121
}
```

```text
'Scanned' is [JSInvokable] but not public: the browser's call reaches only public methods, so it fails at run time; make it public
```

**Fix:** make the method `public` (**quick-fix available**). The class around it can stay `internal`: the dispatcher
looks at every type of the assembly, and only the method has to be public.

## RASK122

**The signed-in user is kept without following `IUserProvider.Changed`** · Warning

`IUserProvider.Current` is who is signed in **now**. A copy of it in a field or property — or of something read from
it, a name, a role check — is who was signed in when the copy was taken. Signing in, out or as someone else changes
the provider and raises `Changed`; a type that keeps the copy without listening goes on showing the old user. Rask's
counterpart of Blazor's BL0013.

```csharp
public sealed partial class Greeting(IUserProvider users) : Component
{
    private string? _name;

    protected override async Task OnMount() => _name = users.Current.Identity?.Name;   // ⚠ RASK122

    protected override Component? Render() => P["Hello, ", _name];
}
```

```text
'_name' keeps IUserProvider.Current, but 'Greeting' never subscribes to IUserProvider.Changed, so it goes on showing whoever was signed in when it was read; read 'Current' where it is used, or subscribe to 'Changed' and read it again
```

**Not reported:** reading `users.Current` where it is used (`Render`, a handler) and a copy in a local; a lambda kept
in a field, which reads it again each time it runs; a type that subscribes to `IUserProvider.Changed` anywhere; and a
type that is an `IUserProvider` itself.

**Fix:** read it where it is shown — or, for a gate, use [`Authorize`](authentication.md), which follows `Changed`
for you:

```csharp
protected override Component? Render() => P["Hello, ", users.Current.Identity?.Name];
```

A copy that has to be kept is refreshed from `Changed` (subscribe in `OnMount`, unsubscribe in `OnUnmount`):

```csharp
protected override async Task OnMount()
{
    _name = users.Current.Identity?.Name;
    users.Changed += OnUserChanged;
}

protected override async Task OnUnmount() => users.Changed -= OnUserChanged;

private void OnUserChanged(object? sender, EventArgs e)
{
    _name = users.Current.Identity?.Name;
    StateHasChanged();
}
```

## RASK123

**An `[OffThread]` method cannot run in a Web Worker** · Error

In a browser app a call to an [`[OffThread]`](cqrs.md#off-the-pages-thread--offthread) method runs in a Web Worker
beside the page: a second .NET runtime with nothing of the page — no DOM, no `IJSRuntime`, no `ElementRef`, no
`Rask.Ui` service, no signed-in user, nothing Program.cs registered. The call is intercepted where it is written and
its arguments cross in the generated wire encoding. So what would only fail once the worker ran the method — or what
no interceptor can reach — is reported here:

```csharp
public sealed class Sheets
{
    [OffThread]
    public Task<int> Count(byte[] file) => …;                       // ✗ RASK123 — not static: the worker has no instance

    [OffThread]
    public static int Rows(byte[] file) => …;                       // ✗ RASK123 — returns int, not Task or Task<T>

    [OffThread]
    public static Task<int> Read(byte[] file, IJSRuntime js) => …;  // ✗ RASK123 — IJSRuntime exists only on the page
}
```

```text
'Demo.Sheets.Read(byte[], Microsoft.JSInterop.IJSRuntime)' is [OffThread], so it runs in a Web Worker beside the page, but its parameter 'js' is 'Microsoft.JSInterop.IJSRuntime', which exists only on the page — pass what the method needs, and do the page's part with its result
```

The other shapes it reports: a generic method, a private one (the generated call cannot reach it), an extension
method, a `ref`/`out`/`in` parameter, a `CancellationToken` that is not the one last parameter, `[Authorize]` on
the method (the worker has no signed-in user), `[Uninterruptible]` on it (a call takes one interceptor), and a call
written inside an expression tree.

**Fix:** a static method that returns `Task` or `Task<T>`, reachable from the project (internal or public), whose
parameters are what it works on — a carried value, the worker's own `HttpClient` or `ILogger<T>`, and a last
`CancellationToken`. Do the page's part (a toast, a focus, a download) with the result, after the `await`, and check
who may do it on the page before the call. Work that does not need to leave the page's thread does not need
`[OffThread]`. An argument or a result with no wire encoding is [RASK053](#rask053).

## RASK126

**Lazy-loading proxies on a context that does not allow lazy loading** · Warning

Rask.Data switches lazy loading off (`ChangeTracker.LazyLoadingEnabled = false`) on every context its interceptors
reach: a navigation read in a loop, in a component's render or in a form's validation is a query nobody wrote — N+1,
and invisible in the code. `UseLazyLoadingProxies()` on such a context still builds the proxies, which then load
nothing: the navigation reads null or empty, which looks like missing data.

```csharp
services.AddDbContextFactory<AppDbContext>((sp, o) => o
    .UseRaskSqlite(sp)
    .UseLazyLoadingProxies()                                   // ✗ RASK126
    .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
```

**Fix:** say what a read needs — `Include`, a projection, a read face — and drop the proxies. If the app really wants
lazy loading (discouraged), opt in on the same options, and the warning goes:

```csharp
    .UseLazyLoadingProxies()
    .AllowLazyLoading()                                        // the explicit opt-in, Rask.Data
```

See [data access](data-access.md#lazy-loading-is-off).

## RASK127

**A value object declared from a base record is made past its rules** · Error · quick-fix

A value object declared from `Value`, `Text`, `Number`, `Integer`, `Day` or `Range` is made through its generated
`Create`, `TryCreate` or `CreateOptional`, which check the rules it declares and name the field a refusal belongs to.
`new KmRange(…)` throws without that field, and a `with` copies a value past its rules — its copy constructor asks
none. Inside the value object's own type both are allowed, and tests are analyzed like any other code; EF Core loads
stored values without asking the rules and is not affected. An entity's expression-bodied getter that is a `new(…)` —
`public Litres Total => new(Parts.Sum(p => p.Litres.Value));` — is allowed too: a query reads it as its body
([a getter in a query](data.md#a-getter-in-a-query-is-its-body)), where `Create` would be a method no database runs.

```csharp
public sealed partial record KmRange(int Start, int End) : Range(Start, End, Strict: true);

var km = new KmRange(10, 20);              // ✗ RASK127
var longer = km with { End = 30 };         // ✗ RASK127
var made = KmRange.Create(10, 20, "Km");   // ✓ — a refusal is shown under Km.End
```

**Fix:** call `KmRange.Create(…)` (**quick-fix available** — the lightbulb rewrites `new KmRange(a, b)`, or a
target-typed `new(a, b)`, into `KmRange.Create(a, b)`, and `km with { End = 30 }` into `KmRange.Create(km.Start, 30)`.
A `with` gets the fix only when every member it sets is a positional one and the copied value is a name, so reading
it once per member changes nothing; a `new` with an object initializer gets none).

## RASK128

**A column is configured differently from its value object** · Warning

A value object declared from `Text` or `Number` gives its column the length, precision and scale it declares. An
attribute on the property — `[MaxLength]`, `[StringLength]`, `[Precision]` — wins over that, and the entity's own
`Configure` runs after both and still wins, so an attribute or a `HasMaxLength`, `HasPrecision` or `HasColumnType`
that says otherwise leaves the column and the rule disagreeing: a value the rule accepts does not fit, or the column
keeps decimals the rule refuses. Only constant arguments are compared, on both sides — the value object's base
arguments (`MaxLength: 100` or `MaxLength: Limits.Name`) and the call's or the attribute's — so the warning is never a
guess; a length computed at run time is not checked.

```csharp
public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 1000);

[MaxLength(200)] public DriverName Driver { get; private set; }  // ⚠ RASK128 — the rule allows 1000
builder.Property(d => d.Driver).HasMaxLength(200);             // ⚠ RASK128 — the same, from Configure
builder.Property(d => d.Fuel).HasColumnType("decimal(18,4)");  // ⚠ RASK128 on a Number(Value, Scale: 2, Precision: 9)
```

**Fix:** change the value object's declaration, which the rule and the column then both follow, or drop the
attribute or the call.

## RASK129

**A value object declared from a base record is not `sealed partial`** · Error · quick-fix

Rask writes the other half of a record deriving from `Value`, `Text`, `Number`, `Integer`, `Day` or `Range` — `Create`,
`TryCreate`, `CreateOptional`, and the column facets — so the record has to be `partial`; it is the value itself,
never a base for another, so it has to be `sealed`. A type it is nested in has to be `partial` too. Nothing is
generated until it is.

```csharp
public record DriverName(string Value) : Text(Value, MaxLength: 1000);                 // ✗ RASK129
public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 1000);  // ✓
```

**Fix:** declare it `sealed partial` (**quick-fix available** — the lightbulb adds whichever is missing).

## RASK130

**An aggregate stores a bare value where a value object would hold its rules** · Info (Warning under `<RaskStrict>`) · quick-fix

A public property of an aggregate or entity typed `string`, a number, `DateOnly`, `TimeOnly` or `Guid` (nullable or
not) holds whatever it is given, and every place that sets it has to remember the rules. A `DateTime` or
`DateTimeOffset` is [RASK147](#rask147)'s instead — one report, one fix, a `Moment` or a `Day` — wherever the app has
`Rask.Values` to hold it; only a project without them gets RASK130 for one. A value object declared from a [base record](domain.md#declared-from-a-base-record) checks them as it is made,
gives its column its length and a bound input its `maxlength`. The framework's own members (`Id`, `Version`,
`CreatedAt`, `UpdatedAt`, `ArchivedAt`, `TenantId`) are not reported, nor a `bool`, an enum, a strongly-typed id, a
value object, a collection, or a property computed from others.

A suggestion by default, so it never fails a build; an app that sets `<RaskStrict>` gets it as a warning
(`rask-strict.globalconfig`) — under `<RaskStrict>errors</RaskStrict>` too, where it stays a warning and does not fail
the build: moving a model onto value objects is done one aggregate at a time.

```csharp
public sealed class Delivery : Aggregate<Guid>
{
    public string Driver { get; private set; } = "";               // ℹ RASK130
    public DriverName Mate { get; private set; }          // ✓ — public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 100);
}
```

**Fix:** declare a value object for the property and store that (**quick-fix available** — "Declare a value object
from its rules"). The lightbulb names the record after the type and the property, declares it from the base for what
the property holds — `Text` for a `string`, `Number` for a `decimal`, `Integer` for an `int` or a `long`, `Day` for a
`DateOnly` — with the arguments the attributes already written on it say, types the property as it, and takes those
attributes off the property:

```csharp
// before
[StringLength(200)] public string Name { get; private set; } = "";

// after
public SupplierName Name { get; private set; } = null!;
public sealed partial record SupplierName(string Value) : Text(Value, MaxLength: 200, Required: false);
```

`[StringLength]`, `[MaxLength]` and `[MinLength]` become `MaxLength`/`MinLength`; `[Range]` becomes `Min`/`Max`. A
text no attribute says must be filled (`[Required]`, a minimum length) gets `Required: false`, so it still accepts an
empty one; a `[Required]` comes off and makes an optional property a required value object; an optional property
otherwise becomes an optional value object. The fix is not offered where the value object would not say what was
written: a type no base record holds, a name already taken, two attributes that disagree, an attribute in another
file, or a DataAnnotations attribute no argument carries (`[EmailAddress]`, one with its own `ErrorMessage`). The same
fix answers [RASK369](#rask369).

**A `Guid` is a reference, not a value.** No base record holds one, so a bare `Guid` — the id of another row, the
signed-in user's — is told to take a [strongly-typed id](domain.md#strongly-typed-ids) instead, and the quick-fix is
not offered: `public readonly partial record struct AccountId(Guid Value);`, held as `public AccountId? Account { get;
private set; }` and made with `new AccountId(id)`. A typed id over the key of an aggregate keyed by a bare `Guid` —
a `User : Aggregate<Guid>, IUser` — is how another aggregate names it.

To keep a bare value on purpose, set `dotnet_diagnostic.RASK130.severity = none` for the file or the project.

## RASK131

**A property is named by `[DisplayName]`, which Rask never reads** · Warning

Rask has ONE way to name a field for its readers — a control's label, a `Ui.Filters` chip, a column header, the `{0}`
of a message and a Rask.Data model's generated server checks — and it is `[Display(Name = …)]` from
`System.ComponentModel.DataAnnotations`, through its `ResourceType` for a translated name. `System.ComponentModel.DisplayNameAttribute` (or a subclass
of it) is read by none of them, so a property carrying only that one is shown by its member name. Reported in any
project that references Rask, on any property.

```csharp
public sealed class SignUp
{
    [Required, DisplayName("Given name")] public string? First { get; set; }         // ⚠ RASK131 — "The First field is required."
    [Required, Display(Name = "Given name")] public string? Given { get; set; }      // ✓ — "The Given name field is required."
}
```

**Fix:** write `[Display(Name = …)]` instead (**quick-fix available** — the lightbulb rewrites `[DisplayName("X")]`
as `[Display(Name = "X")]`, adds `using System.ComponentModel.DataAnnotations;` where the file lacks it, and drops
`using System.ComponentModel;` when nothing else in the file uses it; it is withheld for a subclass of
`DisplayNameAttribute`, whose name is built however that subclass builds it).

---

## RASK132

**A value object's `Validate` is never asked: declare it from a base record** · Warning

A value object states its rules in its constructor: one [declared from a base record](domain.md#declared-from-a-base-record)
— `Text`, `Number`, `Integer`, `Day`, `Range`, or `Value` with its own `Rules()` — is checked as it is made, and a
form over the aggregate's entry asks the same rules
[with nothing written on the field](domain.md#what-a-form-over-an-entry-asks-by-itself). A `public static Validate`
beside the value it holds was the earlier way to say it, and nothing reads it any more: no form asks it, and
neither does any entry, generated or written. A rule that is never asked looks exactly like one
that was asked and passed, so a one-value value object an aggregate holds, not declared from a base record, with a
static `Validate` of any shape, is reported on that method with the declaration that would hold its rule:

```csharp
public readonly record struct DriverName(string Value)
{
    public static IEnumerable<string> Validate(string value) => Rules.Text(value, 100);   // ⚠ RASK132
}
```

> 'DriverName.Validate(string)' on value object 'DriverName' is never asked: no form and no generated write runs a
> value object's Validate, only the rules of one declared from a Rask base record — declare it 'public sealed
> partial record DriverName(string Value) : Text(Value, …);' with its rules as the base's arguments, or ': Value'
> with them in 'protected override IEnumerable<Problem> Rules()', and make it with 'DriverName.Create(…)'

**Fix:** declare it from the base that takes what it holds — `Text` for a `string`, `Number` for a `decimal`,
`Integer` for a `long`, `Day` for a `DateOnly` — with the rules as arguments, and move a rule no argument says into
`Rules()`; anything else derives from `Value`. Then make it with `X.Create(…)` ([RASK127](#rask127) points at each
`new X(…)` left behind):

```csharp
// before
public readonly record struct DriverName(string Value)
{
    public static IEnumerable<string> Validate(string value) => Rules.Text(value, 100);
}
Driver = new DriverName(name);

// after
public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 100);
Driver = DriverName.Create(name, nameof(Driver));
```

A rule that awaits something — a lookup — is not a value's: it belongs on the field (`.Validate(async v => …)`), on
the form, or in the value object's `Unique<…>`, which a form over the aggregate's entry asks by itself.

**Not reported:** a value object declared from a base record, whatever else it declares; an instance `Validate`, or
one that implements an interface (`IValidatableObject`); a value object of several values; and any type that is
not a value object held by an aggregate — so a static method a hand-written form names on a field
(`.Validate(Rules.Destination)`) is left alone; a value object's own rule is its generated `X.Check`.

RASK102 said a `Validate` was not the shape of a rule while that convention was read; it is retired with it.

## RASK133

**An aggregate is written on a DbContext around its own operations** · Info (Warning under `<RaskStrict>`) · quick-fix

App code hands an aggregate to a `DbContext` — `db.Products.Add(p)`, `db.Update(order)`, `db.Remove(supply)`, their
`Range` and `Async` forms — and the same method saves the context (`SaveChanges`, `SaveChangesAsync`). That write goes
around everything the aggregate was drawn for: its [factory and operations](domain.md#operations-what-the-aggregate-does),
the roles their generated entries ask, and [the rules every save asks](domain.md#what-every-save-asks) of a `Find` and
`Save()`. The aggregate is [the transaction boundary](domain.md#the-transaction-boundary), so the write goes through it:

```csharp
db.Products.Add(Product.Place(name, price));     // ℹ RASK133
await db.SaveChangesAsync();

await Product.Place(name, price);                 // ✓ the factory's generated entry: roles, rules, one transaction
await Order.Ship(id, version, tracking);          // ✓ an operation's entry, in place of db.Update(order)
await Supply.Delete(id, version);                 // ✓ in place of db.Remove(supply)
await Db.Transaction(async () =>                  // ✓ a check and the writes it guards, by hand
{
    var order = await Order.Find(id, version);
    order.Ship(tracking);
    await order.Save();
});
```

Not reported: a context that only stages a write for its caller to save (no `SaveChanges` in the same method — a
generated write's `db:` works that way); a write of an entity that is not an aggregate; a seed (a method or a type
whose name says `Seed`, the work of `UseSeeding`/`UseAsyncSeeding`; `HasData` writes no `Add`); a migration (a
`Migrations` folder, a `Migration` or a `ModelSnapshot`); a test (a `*.Tests` assembly, a method or a class with a
test attribute); and generated code, Rask's own generated entries among it.

**Fix:** call the generated entry the message names — the factory's `X.Register(…)`, the operation's
`X.M(id, version, …)`, `X.Delete(id, version)` — or `Find`, the operation and `Save()` inside `Db.Transaction`. The
**quick-fix** is offered where the rewrite is mechanical: `db.Add(X.F(…))` followed at once by
`await db.SaveChangesAsync(…)` on a context local the method uses for nothing else, where `F` is a factory with a
generated entry. It calls `await X.F(…, cancellationToken: …)` — the token passed by name, which is what binds the
call to the entry rather than to the factory — and drops the context. A suggestion by default; a warning under
`<RaskStrict>`.

**Inside `Db.Transaction` too.** An entry called inside `Db.Transaction(…)` runs in no transaction of its own: it
[joins the block's](domain.md#changing-two-aggregates-together--the-last-resort) — the same connection and transaction
as what the work saves on its own `db` — so the rewrite keeps a load of several writes atomic. Its id is there for the
rows added after it, it counts toward [`manyAggregates:`](domain.md#one-aggregate-per-transaction-manyaggregates), and
its notices go out once the block commits, never on a rollback:

```csharp
await Db.Transaction(async () =>
{
    var load = await HayLoad.Deliver(meadow, bales);              // ✓ joins the block's transaction
    db.AddRange(tags.Select(tag => HayBale.Of(load, tag)));       // the id is there already
    await db.SaveChangesAsync();
}, manyAggregates: "A load and its bales are only valid together");
```

## RASK140

**Domain code reads the machine's clock** · Info (Warning under `<RaskStrict>`) · quick-fix

`DateTime.Now`, `DateTime.Today`, `DateTime.UtcNow`, `DateTimeOffset.Now`, `DateTimeOffset.UtcNow` or `.ToLocalTime()`
inside an aggregate, an entity or a value object declared from a [base record](domain.md#declared-from-a-base-record)
(and any type nested in one). The machine's clock is not the app's: a test's `Clock.Fake(at: …)` does not freeze it,
and its zone is the server's — a container's is UTC — not the one the app named with `AddRask(timeZone: …)` or
`c.TimeZone`. Rask's [`Clock`](domain.md#time-in-the-domain) is both.

```csharp
public sealed class Delivery : Aggregate<Guid>
{
    public DateTime Stamped { get; private set; }

    public void Stamp() => Stamped = DateTime.Now;        // ℹ RASK140
    public void Stamp2() => Stamped = Clock.Now.UtcDateTime;  // ✓ now, in UTC as all time is, frozen by Clock.Fake
}
```

**Fix:** read `Clock` (**quick-fix available** — every replacement keeps the expression's type: `DateTime.Now` →
`Clock.Now.UtcDateTime` (time is always UTC), `DateTime.Today` → `Clock.Today.ToDateTime(TimeOnly.MinValue)` (and `DateOnly.FromDateTime(DateTime.Today)` → `Clock.Today`),
`DateTime.UtcNow` → `Clock.Now.UtcDateTime`, `DateTimeOffset.Now`/`UtcNow` → `Clock.Now`, `x.ToLocalTime()` →
`TimeZoneInfo.ConvertTimeFromUtc(x, Clock.Zone)` and, on a `DateTimeOffset`, `TimeZoneInfo.ConvertTime(x, Clock.Zone)`;
`Clock` is written `global::Rask.Clock` where `using Rask;` is missing; a conditional `x?.ToLocalTime()` gets no fix).
`DateTime.Now` was the machine's local time; `Clock.Now` is UTC, and a moment is shown locally with `Format.Moment`. Code outside
the domain — a page, a handler, a job — is not reported. A suggestion by default; a warning under `<RaskStrict>`.

## RASK141

**Domain code looks up a service** · Info (Warning under `<RaskStrict>`)

`Current.Service<T>()` inside an aggregate, an entity or a value object declared from a base record. The domain
decides from the state it holds and what its caller hands it: a service it reaches for itself is a dependency no
caller can see, one a test has to stand a whole scope up for, and one that throws outside a scope.

```csharp
public sealed class Order : Aggregate<Guid>
{
    public void Price(Sku sku) => Total = Current.Service<IPrices>().Of(sku);   // ℹ RASK141
    public void Price(Sku sku, Money price) => Total = price;                   // ✓ the caller looked it up
}
```

**Fix:** hand what the operation needs in as a parameter — the caller (a page, a handler) has the service — or
raise a domain event and let its handler use the service. No quick-fix: which of the two is the app's call.

## RASK142

**Database work run side by side inside a transaction** · Info (Warning under `<RaskStrict>`)

`Task.WhenAll` inside the work of a [`Db.Transaction(…)`](domain.md#a-check-and-the-writes-it-guards-dbtransaction)
over database work: an entity's generated reads and writes (`Order.Find`, `Tank.Count`, `order.Save()` …), a
Rask.Data call or an EF Core one — in the `WhenAll`'s arguments, a method handed on (`ids.Select(Tank.Find)`), or the
initializer of a local it names. The transaction's work runs on its one connection, which takes one command at a
time, so EF Core refuses the second command at run time ("a second operation was started on this context").
A `WhenAll` over anything else — HTTP calls, say — is not reported, nor one outside a transaction.

```csharp
await Db.Transaction(async () =>
{
    await Task.WhenAll(Tank.Count(), Pistol.Count());      // ℹ RASK142
    var tanks = await Tank.Count();                         // ✓ one after the other
    var pistols = await Pistol.Count();
});
```

**Fix:** await the reads one after the other. No quick-fix: what the code does with the results decides the shape.

## RASK143

**`[Key]` on an aggregate or an entity** · Info (Warning under `<RaskStrict>`)

`System.ComponentModel.DataAnnotations.KeyAttribute` on a member of a type that derives from `Entity<TId>` (an
aggregate included). Its key is the `Id` it inherits, and every generated read, write and route finds a row by it;
EF Core honours the attribute and keys the table on the marked member too.

```csharp
public sealed class Order : Aggregate<Guid>
{
    [Key] public OrderNumber Number { get; private set; }   // ℹ RASK143
}
```

**Fix:** remove the attribute. A value that may not repeat is a value object saying so of itself
(`record OrderNumber(string Value) : Text(Value), Unique<Tenant>;`, see
[unique values](data.md#unique-values)); a child keyed by the pair of
aggregates it joins is [a key of several columns](domain.md#a-key-of-several-columns).

## RASK144

**Retired.** It said a `[Compare]` named no property. Rask no longer asks `[Compare]` or any other validation attribute
([RASK369](#rask369)); two members that must agree are a rule of the model's `Rules()`.

## RASK145

**An event reads a key the database has not produced yet** · Warning (Error under `<RaskStrict>`)

`Raise(new OrderPlaced(Id))` takes the value `Id` holds when it runs. An integer key — `Aggregate<int>`, `Entity<long>`,
a typed id over an `int` or a `long` — is the database's identity: EF Core keeps a temporary value in its own entry
until the insert, so the entity's `Id` is still `0`, and the event the handlers are handed after the commit carries `0`
for good. A key the entity makes itself is there from the start.

Reported where the entity is certainly new, so an operation on a stored aggregate, whose `Id` is its row's, never is:

- `Id` (or `this.Id`) read in the aggregate's **constructor**;
- `x.Id` of a **local the same method made** — `var x = new T(…)`, `T x = new() { … }`, or a static factory of `T`
  (`var line = OrderLine.For(…)`): the aggregate a factory builds, or a child an operation adds.

The key is the database's when it is an integer the entity's own `Configure` does not mark
`b.Property(x => x.Id).ValueGeneratedNever()`, or any key it marks `ValueGeneratedOnAdd()`. An instance method a factory
calls (`order.Open()` raising with `Id`) is not followed, since it runs on stored aggregates too.

```csharp
public sealed class Order : Aggregate<int>
{
    public static Order Place(string reference)
    {
        var order = new Order { Reference = reference };
        order.Raise(new OrderPlaced(order.Id));      // ⚠ RASK145 — order.Id is 0 until the insert
        return order;
    }
}
```

> The event raised in 'Order' reads 'order.Id', which the database produces only on insert: raised before the first
> save, it carries 0 — give 'Order' a client-generated key (a typed id over a Guid, made with Create())

**Fix:** key the entity on the client — a typed id over a `Guid`, which Rask gives where the entity is constructed (a
time-ordered version-7 `Guid`, so the primary-key index stays append-only), [the default Rask recommends](domain.md#choosing-the-key-a-typed-id-over-a-guid):

```csharp
public sealed class Order : Aggregate<OrderId>   // OrderId(Guid Value): generated
{
    public static Order Place(string reference)
    {
        var order = new Order { Reference = reference };
        order.Raise(new OrderPlaced(order.Id));      // ✓ the id is the row's from the start
        return order;
    }
}
```

A table that must stay numbered by the database (an existing schema) raises the event from an operation that runs once
the row is stored, or names the row by something the code already holds.

## RASK146

**A trait the class cannot carry** · Error

A trait is a marker interface on the class, read like a sentence — `Company : Aggregate<CompanyId>, IBelongsTo<Tenant>`
— and the build reads it. The compiler takes any interface on any class, so the shapes the old
type-argument traits refused (`Entity<TId, Versioned>` did not compile) are this error:

- an aggregate root's trait on a child entity: `IBelongsTo<T>` (a child declares the stamps it keeps, may declare an
  `ArchivedAt`, and belongs to its root's tenant);
- `IBelongsTo<T>` naming an aggregate other than the one that says `ITenant`.

```csharp
public sealed class Tenant : Aggregate<int>, ITenant { }
public sealed class Branch : Aggregate<int> { }
public sealed class Invoice : Aggregate<int>, IBelongsTo<Branch> { }   // ✗ RASK146
```

```text
'Invoice' says IBelongsTo<Branch>, but 'Tenant' is the app's tenant, the aggregate that says ITenant; say IBelongsTo<Tenant>
```

**Fix:** say the trait where it belongs — on the aggregate, once, and `IBelongsTo<T>` of the app's tenant.

## RASK147

**The domain holds a bare `DateTime`** · Warning (Error under `<RaskStrict>`) · quick-fix

Rask holds time one way: a [`Moment`](domain.md#moment-and-day) for an instant — stored as UTC on every database —
and a `Day` for a calendar day. A bare `DateTime` or `DateTimeOffset` says neither which it is nor which clock it was
read on (the app's wall clock, UTC, the machine's), and PostgreSQL refuses a `DateTime` that is not UTC only when the
row is saved. Reported for the state of an aggregate, an entity, a value object, a domain event (an `IEvent`) or a read
model (an `IReadModel`): an auto-property, a property with a setter, a record's positional member, a field — nullable or
not. A property computed from others, a static member and a constant are not. No name and no namespace is exempt:
Rask's own stamps (`CreatedAt`, `UpdatedAt`, `ArchivedAt`) and tables (jobs, the outbox, mail, sessions, the cache, stored
files) hold their times as a `Moment`, as an app's do.

```csharp
public sealed class Delivery : Aggregate<DeliveryId>
{
    public DateTime FueledAt { get; private set; }     // ⚠ RASK147
    public DateTime? DueDate { get; private set; }     // ⚠ RASK147
}
```

> 'FueledAt' in 'Delivery' is a bare DateTime — hold an instant as a Moment and a calendar day as a Day

**Fix:** a value object of Rask's, which the quick-fix declares and types the member as — the reads and writes of the
member are then the compiler's to name:

```csharp
public sealed partial record DeliveryFueledAt(DateTime Value) : Moment(Value);
public sealed partial record DeliveryDueDate(DateOnly Value) : Day(Value);

public DeliveryFueledAt FueledAt { get; private set; }
public DeliveryDueDate? DueDate { get; private set; }
```

A moment is always UTC: the code computes with `FueledAt.Utc`, groups by `FueledAt.Day` (the day in `Clock.Zone`) and
shows it with `Format.Moment(FueledAt)`. A wall-clock time from outside — a pump's local time without an offset, a time
typed into a form — becomes a moment where it comes in: `DeliveryFueledAt.FromLocal(reading.LocalTime, pumpZone)`. On PostgreSQL a bare `DateTime` left on an aggregate or an
entity is also refused as the model is built ([data.md](data.md#dates-and-moments-what-each-database-keeps)).

## RASK149

**A constructor Rask does not need** · Info

An aggregate or an entity [declares no constructor](domain.md#aggregates-entities-and-value-objects). The empty `private X() { }` that used to
keep `new X()` out of the code outside the type is [RASK107](#rask107)'s job now — `new Chip()` outside `Chip` is an
error — and EF Core materialises a row through the implicit parameterless constructor just as it did through the
private one.

```csharp
public sealed class Chip : Aggregate<Guid>
{
    private Chip() { }                             // ℹ RASK149 — delete it

    public string Name { get; private set; } = "";

    public static Chip For(string name) => new() { Name = name };
}
```

> 'Chip' is an aggregate, and its empty private constructor is one Rask does not need — 'new Chip()' outside it is RASK107 already, and EF Core builds it without one; delete it

**Fix:** delete the line (**quick-fix available**, Fix all included — a comment on the line goes with it).

Only the constructor that does nothing is reported: no parameters, an empty body, no `: this(…)` or `: base(…)`, no
attribute, and no other constructor beside it — deleting the parameterless one next to one that takes arguments
would leave the type with none EF Core can use. A value object is not an
entity: a plain-class one keeps its private constructor, since no rule guards its `new`.

## RASK150

**A required value object starts from a placeholder** · Warning

A value object made only of numbers, flags or enum values (`= TankCapacity.Create(10000)`) is not reported: it is the
column's default ([data.md](data.md#defaults-in-the-initializer-sentences-from-the-names)). A text placeholder is.

A non-nullable value-object property of an aggregate or an entity — declared from one of Rask's base records — with
an initializer that makes a value. The initializer is what every new row holds before anything sets it, so it is
what the save's rules are asked about when a path forgets to set it, and what an edit form then reads back (the field
says `Unknown`): a made-up value passing as a real one. A nullable property, a get-only one (a constant of the type), one with no initializer or `null!`, and any type that is not an entity are left
alone.

```csharp
public sealed class Delivery : Aggregate<Guid>
{
    public DriverName Driver { get; private set; } = DriverName.Create("Unknown");   // ⚠ RASK150
    public DriverName? Mate { get; private set; }                                     // ✓ optional
    public Litres Fuel { get; private set; }                                          // ✓ no value until its factory gives one
}
```

> 'Driver' on 'Delivery' starts as a made-up 'DriverName': the rules are asked about it as though someone gave it —
> leave it without an initializer and set it in the factory

**Fix:** take the initializer off and set it where the aggregate is made (its factory, or the generated
`Delivery.Create(…)`, which takes it as a required parameter); a create form then starts the field empty, and required. No `= null!` is needed: on a private or
init setter Rask suppresses CS8618 (RASKSUP004, EF Core fills the member on a load) and [RASK198](#rask198) checks every
factory sets it. The quick-fix deletes the initializer, or writes `= null!` on a public setter.
A placeholder that stands for "none" — `Opening Start = Opening.None` over `Opening(DateTime? Date, decimal? Quantity)`
— is an optional value: declare it `Opening? Start` with no initializer. A row with every one of its columns `NULL`
loads it as `null` ([domain.md](domain.md#declared-from-a-base-record)).

## RASK151

**One value object is stored at different sizes** · Warning

Every column of a value object takes the length, precision and scale it declares ([value objects](domain.md#declared-from-a-base-record)).
When its columns are given different ones — a `HasMaxLength` of 100 on one property and of 200 on another, or one
sized in `Configure` beside one left at the value object's own size — they hold different values: a name that fits one
does not fit the other, and the one rule the value object asks cannot say both.

```csharp
public sealed partial record DriverName(string Value) : Text(Value);

b.Property(d => d.Driver).HasMaxLength(100);   // ⚠ RASK151 — stored as a length of 100 here…
t.Property(t => t.Driver).HasMaxLength(200);   // ⚠ RASK151 — …and as a length of 200 there
```

It reads every property of the value object's type that an entity or a value object of several values holds, and each
`Property(x => x.M).HasMaxLength(n)` / `.HasPrecision(p, s)` on one, with constant sizes; a value object with a size
that is not constant, or an attribute (`[MaxLength]`, RASK128's), is left alone. Reported at the end of the build.

**Fix:** declare a value object for each size — `DriverName(string Value) : Text(Value, MaxLength: 100)` and
`CoDriverName(string Value) : Text(Value, MaxLength: 200)` — and drop the calls. No quick-fix: which column is which
value is the app's to say.

## RASK165

**A configuration call the generators read is written where they cannot see it** · Warning

The generated writes and read face exist before any EF model is built, so two calls are read from the
source of the entity's own static `Configure`, as written there: `KeepEmpty(c => c.Member)` (an empty text kept as
`''`), `Json(c => c.Member)`
(a value object kept whole in one JSON column, which the read face then leaves out). Written anywhere else — a
helper method, another class, `OnModelCreating`, an `IEntityTypeConfiguration` — or called as a static method, with
the member in a variable rather than a lambda, the call still configures
the column, but the generated code acts as if it were never made: an emptied text is stored as `NULL`.

```csharp
public static void Configure(EntityTypeBuilder<Company> b)
{
    b.KeepEmpty(c => c.VatNumber);                       // ✓
    Texts.KeepAll(b);                                    // the helper's KeepEmpty: ⚠ RASK165
}
```

**Fix:** write the call directly in the entity's own static `Configure`, the member as a lambda.

## RASK166

**A property only its constructors set can be `{ get; }`** · Info (also under `<RaskStrict>`)

On an aggregate or an entity, `{ get; private set; }` says a business step of the type changes the value, and
`{ get; }` says nothing does after it is built. A `{ get; private set; }` that nothing in the type assigns — no method,
no factory's object initializer, no partial half or generated code, only its constructors setting their own — has a
setter that says something the type never does.

```csharp
public sealed class Destination : Aggregate<DestinationId>
{
    public DestinationName Name { get; private set; }   // ℹ RASK166: no step of its own sets it
    public bool Closed { get; private set; }             // ✓ Close() sets it

    public void Close() => Closed = true;
}
```

Rask maps `{ get; }` through the compiler's backing field: EF Core loads, saves and change-tracks it there, a generated
form write reaches it through an `[UnsafeAccessor]`, and the column is the one the setter had — no migration. A type
with a nested type is left alone, since the nested type could reach the setter too.

**Fix:** declare it `{ get; }`. The quick-fix removes `private set;`, and **Fix all** converts a whole document,
project or solution. The other way round is the compiler's own error: assigning a `{ get; }` property in a method or in
a factory's object initializer is **CS0200** — give it `private set`, since a step of the type now changes it.

## RASK167

**A moment of the app's own clock is written into a column kept as UTC** · Warning (Error under `<RaskStrict>`)

In an app that keeps its moments as the wall clock (`AddRask(timeZone: …, storedTimes: StoredTimes.Local)`,
[the two modes](data.md#how-moments-are-stored-utc-or-the-wall-clock)), `b.Property(x => x.At).StoredInUtc()` marks a
column whose values really ARRIVE as UTC from an external source — a tachograph's card download, whose activity times
are UTC by regulation. Everything the app makes itself — `Clock.Now`, a time a person typed, a wall time read off a file
— is stored as its other moments are, on the wall clock. A write into a marked member whose value reads the app's own
clock (`Clock.Now`, or the machine's `DateTime.UtcNow`/`Now`) is flagged:

```csharp
public sealed class CardActivity : Aggregate<CardActivityId>
{
    public ActivityAt StartedAt { get; private set; }     // from the card: UTC
    public ActivityAt LoadedAt { get; private set; }      // when this app loaded it: the app's own clock

    public static void Configure(EntityTypeBuilder<CardActivity> b) => b.Property(a => a.StartedAt).StoredInUtc();

    public void Load(DateTime utcOnTheCard)
    {
        StartedAt = ActivityAt.Create(utcOnTheCard);           // ✓ an external UTC time
        LoadedAt = ActivityAt.Create(Clock.Now.UtcDateTime);   // ✓ an unmarked column, stored on the wall clock
        StartedAt = ActivityAt.Create(Clock.Now.UtcDateTime);  // ⚠ RASK167
    }
}
```

The marks are gathered over the whole compilation, so the warning is reported as the build ends (an editor's live
analysis may not show it). **Fix:** keep the app's own moment in a column that is not marked, or take the mark off a
column the app fills itself.

## RASK168

**A query compares a secret** · Error

A value object declared from `Secret` ([secrets](secrets.md)) is stored as its Data Protection ciphertext, and every
write of the same text makes a different one. A query that compares one — `==`, `!=`, an ordering, `Equals`,
`CompareTo`, `Contains` — inside a LINQ lambda is translated into SQL that compares ciphertexts, and silently finds
nothing:

```csharp
public sealed partial record PartnerKey(string Value) : Secret;

db.Set<Partner>().Where(p => p.ApiKey == key);              // ⛔ RASK168
db.Set<Partner>().Where(p => keys.Contains(p.ApiKey!));     // ⛔ RASK168
db.Set<Partner>().Where(p => p.ApiKey != null);             // ✓ whether a row holds one
partner.ApiKey == key;                                       // ✓ in memory, on a loaded row
```

**Fix:** find the row by another column and compare in memory — or, for a key the app finds a row by, keep it as a
`Rask.Auth.SecretToken`, whose stored hash is the same every time: `Where(k => k.Token == SecretToken.Of(presented))`.

## RASK169

**A column's size belongs in its value object** · Warning

A value object declared from `Text` or `Number` states its length, precision and scale once, and everything reads them
from there: every column of it (`nvarchar(100)`, `decimal(18,4)` — no `HasMaxLength`/`HasPrecision` anywhere), its
`Create`/`TryCreate`/`Check` (a text too long, a number with too many decimals, refused in the reader's language), and
the input a form binds to it (`maxlength="100"`, `step="0.0001"`). A `HasMaxLength` or `HasPrecision` in `Configure`
says the size for one column and leaves the rule accepting what that column cannot hold.

```csharp
public sealed partial record DriverName(string Value) : Text(Value);
public sealed partial record Quantity(decimal Value) : Number(Value, Min: 0);

b.Property(d => d.Driver).HasMaxLength(100);      // ⚠ RASK169 — declare MaxLength: 100 in 'DriverName'
b.Property(d => d.Amount).HasPrecision(18, 4);    // ⚠ RASK169 — declare Precision: 18, Scale: 4 in 'Quantity'

// after the fix
public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 100);
public sealed partial record Quantity(decimal Value) : Number(Value, Precision: 18, Scale: 4, Min: 0);
```

It is reported only where every column of the value object is given that same size — so the move changes no column
and no migration follows — and only for a size the value object does not declare: one it declares differently is
[RASK128](#rask128), one it declares the same is [RASK192](#rask192)'s to delete, and columns sized differently are
[RASK151](#rask151). `HasPrecision(p)` without a scale is left where it is. Reported at the end of the build.

**Fix:** declare the size in the value object and delete the call (**quick-fix available**: it writes the size into the
base record's arguments — as the constant the call wrote, `MaxLength: Limits.Name`, where the value object can see it —
and takes the call out of its chain, the statement with it when nothing else is left; **Fix all** does a document, a
project or a solution).

## RASK171

**An operation's parameter takes a name its generated entry needs** · Warning

The entry of an operation takes `id`, `version` and `cancellationToken` around the method's own parameters. An
operation whose parameter has one of those names would make the entry ambiguous, so it gets none.

```csharp
public void Bump(int version) => Level = version;   // ⚠ RASK171: no Tag.Bump(id, version, …)
```

**Fix:** rename the parameter.

## RASK172

**How an operation runs is written where its generated entry cannot read it** · Error

`b.Operation(x => x.M, manyAggregates: "…", forUpdate: …)` is read from the aggregate's own static `Configure` where the
entry is generated. Written in a helper, another class, `OnModelCreating` or an `IEntityTypeConfiguration`, called as a
static method, with the operation in a variable, or with a reason that is no constant, the entry would neither lock the
rows nor say why it writes a second aggregate, so the build stops. A reason that is no constant leaves no entry at all.

```csharp
private static readonly string Why = "A supply books its tank";
public static void Configure(EntityTypeBuilder<Supply> b)
{
    b.Operation(s => s.Book, manyAggregates: "A supply books its tank");   // ✓ a const string
    b.Operation(s => s.Close, manyAggregates: Why);                        // ⛔ RASK172 — not a constant
}
```

An operation named by its request — `b.Operation<Supply.CloseRequest>(forUpdate: true)` — is held to the same, and the
request must be one of the aggregate's: the generated `{Operation}Request`, or a request of your own that one public
method takes; any other type is RASK172 too ("its request names no operation"). So is a request Rask does not write — an
operation that takes something no request holds (a `Stream`), or an aggregate that is not `partial` — with the parameter named.

**Fix:** write the call directly in the aggregate's own static `Configure`, the operation as a lambda (or its request)
and the reason as a `const string` or a literal. Who may run it is its `[Authorize]` ([who may write](domain.md#who-may-write-it)).

## RASK173

**A static method hands back an aggregate it has not saved** · Error · quick-fix

```text
'Supply.Create' is a public static method that returns a Supply without going through the base Create, so its caller
gets one nothing saved — make it the opener, 'Create<Supply>(() => …)', and 'Supply.Create(…)' builds, checks and saves
it in one write
```

It fires on a static method the caller can see (public, internal, protected) that returns the aggregate, or a `Task` of
it; a private one is [RASK351](#rask351). **A public `Create` is the entry** — the only one. It goes through the base `Create<X>(…)`, which runs it as one write
(the opener's `[Authorize]`, the tenant, one `Db.Transaction`, `Creating()` and `Saving()`, the save, the events) and hands
back the *saved* aggregate. A public static method that returns the aggregate some other way would hand back an unsaved
one, past every rule of the entry, so it is refused.

```csharp
public static Supply Create(CompanyId company, SupplyDetails details) => …;        // ⛔ RASK173: an unsaved aggregate
public static Task<Supply> Create(CompanyId company, SupplyDetails details) =>
    Create<Supply>(() => …);                                                        // ✓ var supply = await Supply.Create(…)
```

**Fix:** make it an opener — its body goes through the base `Create<X>(…)` and it returns `Task<X>` (the quick-fix does;
**Fix all** does a document, a project or the solution). A private helper that builds the aggregate for an opener stays.

## RASK134

**Markup is written in a component** · Error

Code that is not a component used to reach the chain entries by **deriving from `Rask.Core.RaskMarkup`** or
**carrying `[RaskMarkup]`**. Both are retired. Markup is written in a component (`: Component`), a test
(`: ComponentTest`, from Rask.Testing) or a mail (`: Mail`, from Rask.Mail) — each gets every entry: the
framework's tags, the project's own components and every referenced component library's:

```csharp
namespace Shop.Tests.Features.Home;

public sealed partial class HomePageTests : RaskMarkup   // ✗ RASK134
{
    [Fact]
    public void Home_page_greets_the_visitor() =>
        Assert.Contains("Hello, Rask!", Rendered.Render(() => HomePage).Html);
}
```

```text
Markup is written in a component, a test or a mail: make 'HomePageTests' one (class HomePageTests : Component, partial class HomePageTests : ComponentTest, or partial class HomePageTests : Mail) — ': RaskMarkup' no longer makes a markup host
```

```csharp
namespace Shop.Tests.Features.Home;

public sealed partial class HomePageTests : ComponentTest   // ✓
{
    [Fact]
    public void Home_page_greets_the_visitor() =>
        Assert.Contains("Hello, Rask!", Render(HomePage).Html);
}
```

A static helper or a job handler that built markup becomes a component, or a mail it sends
([RASK043](#rask043), [RASK118](#rask118)).

The `[RaskMarkup]` attribute no longer exists, so on its own it is CS0246, which does not say what replaced it;
this does. `RaskMarkup` stays as the base `Component`, `ComponentTest` and `Mail` derive from, and is not
reported in Rask.Core, a friend assembly of it, or Rask's own packages.

**Fix:** derive from `Component`, `ComponentTest` or `Mail` in its place, declared `partial`.

## RASK135

**A query compares a `BelongsTo` with another reference** · Warning

In a query of an aggregate a `BelongsTo` is read as its column only where it is compared with an id, or with `null`:
the typed id's generated `==` keeps the id an id, which the query takes as a parameter of the column's type. Compared with
another reference — `other.Vehicle`, a cast `(BelongsTo<Vehicle>)id` — the other side reaches the query as an object no
database holds, and the query fails when it runs.

```csharp
db.Set<Fueling>().Where(f => f.Vehicle == other.Vehicle);     // ⚠ RASK135
var id = other.Vehicle?.Id;
db.Set<Fueling>().Where(f => f.Vehicle == id);                // ✓ WHERE vehicle_id = @id
db.Set<Fueling>().Where(f => f.Vehicle == null);              // ✓ WHERE vehicle_id IS NULL
db.Set<Fueling>().Where(f => id == f.Vehicle);                // ✓ either side first, == and !=
```

Two references of the query's own rows are two columns — `q.Where(f => others.Any(o => o.Vehicle == f.Vehicle))` — and
nothing is reported; outside a query two references compare as their ids do, and nothing is reported either.

**Fix:** compare with the id the other reference holds, read before the query.

## RASK136

**Retired.** It said an `IUpdatable` aggregate had no `Update` and none could be generated. `IUpdatable` is gone: an
aggregate opens its edit with `public void Update(UpdateRequest r) => base.Update(r);` or writes its own public
`Update(…)`, and a draft the mapping cannot carry is [RASK352](#rask352)–[RASK356](#rask356).

## RASK137

**Retired.** It said a public `Update(…)` had no entry as the aggregate did not say `IUpdatable`. A public `Update(…)`
always gets its entry `X.Update(id, version, …)` now; there is no marker to forget.

## RASK138

**A main edit is not named `Update`** · Info (Error under `<RaskStrict>`)

An aggregate's writes carry the CRUD names Rails and Laravel use: `Create`, the main edit `Update`, the removal `Delete`. A
main edit named `Change` is reported.

```csharp
public void Change(SupplyDetails details) => …;        // ℹ RASK138: name it Update
```

**Fix:** the quick-fix renames the method, its generated entries (`Supply.Change`, `DryRunChange`, `MayChange`), its request
(`Supply.ChangeRequest`) and every call. Fix all renames every aggregate at once.

## RASK139

**Retired.** It said a `Rules(InlineValidator<T>)` was not the in-type FluentValidation convention. Rask no longer reads
FluentValidation rules: a single value's rule is its value object's, a rule over several members the type's `Rules()`.

## RASK181

**Retired** with RASK139: no FluentValidation rule is read, on a value object or anywhere else.

## RASK182

**Retired** with RASK139: a column's length and precision come from the value object or `Configure` alone
([RASK128](#rask128)).

## RASK183

**Retired** with RASK139: a value object states its rules in one place, its `Rules()` override.

## RASK176

**A password or a secret is sent back** · Error

A `Password` or a `Secret` value object comes in: a form brings it to the server, and an aggregate stores it as a hash
or as ciphertext ([passwords and secrets](domain.md#passwords-and-secrets-password-and-secret)). An event (`IEvent`) is
written outward — to every page that hears it, the outbox, a log — so it may not hold one, at any depth.

```csharp
public sealed record SignIn(ContactEmail Email, SignInPassword Password);                    // ✓ it comes in
public sealed record PasswordChanged(Guid User, SignInPassword Password) : IEvent;           // ⛔ RASK176
```

**Fix:** leave the password or the secret out of the event; send what its handlers need instead (the user, a flag such
as whether a key is stored).

## RASK177

**Code written for one database** · Info (Warning under `<RaskStrict>`)

App code that only one database understands: an API of the SQL Server, PostgreSQL or SQLite provider or of its
driver (`IncludeProperties`, `IsClustered`, `SqlException`, `PostgresException`, `SqliteConnection`, …),
`EF.Functions.*` and SQL in the model (`HasColumnType`, `SetContainerColumnType`, `UseCollation`,
`HasDefaultValueSql`, `HasComputedColumnSql` and `HasFilter` given SQL, `ToSqlQuery`). Raw SQL is [RASK209](#rask209), its own id so
`<RaskStrict>` can refuse it outright. An app's tests run on SQLite
in memory ([testing](testing.md)), and Rask proves what it translates behaves the same on SQLite, SQL Server and
PostgreSQL; code written for one of them is outside that proof — green on the database the tests run on, different
on the one production runs on.

```csharp
b.Property(s => s.Price).HasColumnType("decimal(18, 9)");                     // ℹ RASK177
public sealed partial record UnitPrice(decimal Value) : Number(Value, Scale: 9); // ✓ the scale on every database

db.Drivers.OrderBy(d => EF.Functions.Collate(d.Name, "Hungarian_100_CI_AS"));  // ℹ RASK177
db.Drivers.OrderBy(d => d.Name);                                               // ✓ in the app's language, on every database

```

**Fix:** the message names the neutral form. `EF.Functions.Like` → `Contains`/`StartsWith`/`EndsWith`;
`EF.Functions.Collate` and `UseCollation` → nothing where a query sorts (a bare `OrderBy` is in the app's language), and `x.Loosely()` where it searches case and accents aside;
`EF.Functions.DateDiff*` → `end - start`; `HasColumnType` → the value object's `Scale`/`MaxLength`, or `HasPrecision`
/ `HasMaxLength`; `HasColumnType("date")` on a `DateTime` → a `DateOnly`, or a `Day` value object
(`record InvoiceDay(DateOnly Value) : Day(Value)`), both `date` on SQL Server and PostgreSQL, so no migration; `SetContainerColumnType` → nothing (Rask keeps a JSON column `nvarchar(max)` on SQL Server at every level); `HasDefaultValueSql` → [the property's initializer](data.md#computed-columns-defaults-and-filtered-indexes-in-c) (`b.StoredDefault(…)` for a value the value object refuses, `= Clock.Now` for `GETUTCDATE()` — a `CURRENT_TIMESTAMP` local-time default has no Rask form: time is stored as UTC);
`HasComputedColumnSql` → `b.Computed(…)`; `HasFilter` → `HasIndex(…).Where(x => …)`; `IncludeProperties` →
`.Covering(…)`; a driver's exception → `Unique<…>` on the value object and the
message on `OnDelete(…)`, which every database turns into the same `InUse` (a delete) or `UnprocessableContent` (a duplicate).

**Not reported:** a migration — a type derived from `Migration` or `ModelSnapshot`, or any file under a `Migrations`
folder — and generated code, which are written for the database they migrate; and **the call that selects the
provider**, `UseSqlServer`, `UseAzureSql`, `UseAzureSynapse`, `UseNpgsql` or `UseSqlite` on a
`DbContextOptionsBuilder`, with everything in its arguments: that is the one place an app names its database
(`UseRaskDatabase(sp)` names none, and reads it from `Rask:Database:Provider`). Rask's own packages are compiled apart
from the app, so their provider code is not seen. A suggestion by default; a warning under `<RaskStrict>`, so an error
at `<RaskStrict>errors</RaskStrict>`. No quick-fix: each replacement is a different shape.

## RASK178

**A transaction writes two aggregates without saying why** · Info (Warning under `<RaskStrict>`)

A [`Db.Transaction(…)`](domain.md#a-check-and-the-writes-it-guards-dbtransaction) whose work — nested lambdas
included — writes two different aggregates and states no `manyAggregates:` reason. A write is a generated one: an
aggregate's `Create`, `Update` or `Delete`, an instance's `Save()` or `Delete()`, or an operation's entry (the static
`Supply.Change(id, version, …)` beside the method `Change`, or the factory entry `Supply.Register(…)`). Reads (`Find`,
`Where`, `Count`, `Any`, `Model`, the dry runs) are not writes. An aggregate is the transaction boundary: two
committed together is a decision, and the reason is written where it is made. At run time
`RaskDataOptions.OneAggregatePerTransaction` meets the same transaction (a warning in the log, or a
`ManyAggregatesException` under `AggregatePolicy.Throw`, which a `TestDatabase` runs at).

```csharp
await Db.Transaction(async () =>                                              // ℹ RASK178
{
    await filling.Save();
    await withdrawal.Save();
});

await Db.Transaction(async () =>                                              // ✓ the reason, written down
{
    await filling.Save();
    await withdrawal.Save();
}, manyAggregates: "The IBC filling and its withdrawals are only valid together");
```

**Fix:** write one aggregate per transaction — the other through a domain event (`static Task On(E e)`) — or state
why they are only valid together. **Quick-fix:** inserts `manyAggregates: "TODO: why"` right after the work, named in
its own position, so an isolation passed after it still binds (`Db.Transaction(work, manyAggregates: "TODO: why",
IsolationLevel.Serializable)`); the placeholder is yours to replace.

**Not reported:** one aggregate type written twice — the analyzer cannot tell two rows apart; the run-time check
counts them by key — and a write in a method the work calls, which the analyzer does not follow.

## RASK179

**An `On` is not an event handler** · Error

A method named `On` is how an event is heard ([domain events](domain.md#domain-events)). On an aggregate or a static class
it is `static`, returns `Task`, and takes the event first; any parameters after it are services, resolved per call, and
a `CancellationToken`. On a component it is an instance `On(E e)` returning `void` or `Task`.

```csharp
Task On(DriverChipsChanged e) => …;                          // ✗ RASK179: is not static
static void On(DriverChipsChanged e) { … }                   // ✗ RASK179: returns 'void', not Task
static Task On(string code) => …;                            // ✗ RASK179: takes 'string', which is not an IEvent
static Task On(DriverChipsChanged e, int n) => …;            // ✗ RASK179: takes 'int' after the event, which no service is
[Immediate, Job] static Task On(DriverChipsChanged e) => …;  // ✗ RASK179: is both [Immediate] and [Job]
static Task On(DriverChipsChanged e, IMatcher m) => m.Rematch(e.Driver);   // ✓
```

It is static because nothing is loaded when it runs: it loads — or updates — what the event names.

It answers `Task` even when its body is one write that answers more — `=> Fueling.Update(id, …)` is a `Task<Fueling>` —
so CA1859 ("use the concrete return type") would ask for the very return type this rule refuses. Rask's analyzers
suppress CA1859 on a handler of exactly this shape (`RASKSUP003`), and on nothing else.

**Fix:** give it that shape, or name a method that is not an event handler something else. An `On(…)` on an aggregate
that takes no event and answers no `Task` — a factory `static Firkin On(string shelf, …)` — is not taken for a handler,
nor is an `On` of anything but an event on a static class or a component.

## RASK180

**Children are changed outside their aggregate** · Error

A [`HasMany<TChild>`](domain.md#children) is read by everyone and changed only by the aggregate that declares it, in its
own methods, where its rules are. C# has no access level for "only my holder", so its mutators — `Add` (one child or
several), `Remove`, `RemoveAll` and `Clear` — are public and this error says it instead; a cast to
`ICollection<T>` (or handing it to an `ICollection<T>` parameter) is the same door by another name, and is held to the
same rule. A call is allowed when its receiver is the property (or field) of the type the call is written in — or of a
type it is nested in: `Parts.Add(part)`, `this.Parts.Remove(p)`, `other.Parts.Add(p)` between two of the same
aggregate, and `Parts.Add` handed over as a delegate. Children held in a local or returned from a method cannot be
traced to their aggregate, so they are refused even inside it. A collection expression with children in it that starts
the property adds them too: `Parts { get; } = [SupplyPart.Spare()]` (or `Parts = [spare]` in a constructor) is the
aggregate's own, and `new Supply { Parts = [part] }` through an `init` from another type is refused. One no property
holds — an argument, a local, an expected value in a test — is no aggregate's children, and the empty `[]` changes
nothing. Reading them — `Count`, an index, a `foreach`, LINQ, an
`IReadOnlyList<T>` — is anyone's.

```csharp
public sealed class Supply : Aggregate<SupplyId>
{
    public HasMany<SupplyPart> Parts { get; } = [];
    public void Take(SupplyPart part) => Parts.Add(part);   // ✓ the aggregate's own method
}

supply.Parts.Add(part);                                      // ✗ RASK180, from a page or a handler
((ICollection<SupplyPart>)supply.Parts).Add(part);           // ✗ RASK180
new Supply { Parts = [part] };                               // ✗ RASK180, through an init outside Supply
supply.Take(part);                                           // ✓
```

**Fix:** call the aggregate's method that changes the children, or write one.

## RASK184

**An aggregate refuses with an exception no form can show** · Info (Warning under `<RaskStrict>`)

`throw new InvalidOperationException(…)` or `throw new ArgumentException(…)` inside an aggregate or an entity (and any
type nested in one). A rule that says no is a sentence for the person at the screen, and a form shows a
[refusal of its own](domain.md#refusing-an-operation-a-conflict-of-its-own) — a `Conflict` the aggregate declares —
above the form; those two exceptions are a
failed request instead — an error toast that says nothing useful, or an error page. Only those two exact types are
reported: `ArgumentNullException`, `ArgumentOutOfRangeException` and the other subclasses guard against a caller's
mistake, not a rule.

A refusal is for what the person at the screen can act on — change a field, pick another row, try later. A broken
invariant is not one: a state the aggregate's own methods never let it reach is a programming error, and it throws
`System.Diagnostics.UnreachableException`, which RASK184 does not report. It reaches the logs and the error page as the
bug it is, not as a sentence above a form.

```csharp
public void Ship()
{
    if (Lines.Count == 0) throw new InvalidOperationException("Nothing to ship.");   // ℹ RASK184
    if (Lines.Count == 0) throw new NothingToShip();                                // ✓ shown above the form
    if (Shipped && ShippedAt is null)                                               // ✓ not reported: a bug, not a rule
        throw new UnreachableException("Ship() always stamps ShippedAt.");
}

public sealed class NothingToShip : Conflict
{
    public override string Sentence => "Nothing to ship.";
}
```

**Fix:** name the refusal: a sealed class deriving `Conflict` (namespace `Rask`) whose `Sentence` is the message,
thrown in its place — the test then asserts that type. A refusal about a value under a field is a `Problem.At(…)` in
`Saving()` or the value object's rule instead, and a step's several at once `UnprocessableContent.When(problems)`. There is no quick-fix: the name is the app's to choose. A suggestion by
default; a warning under `<RaskStrict>`.

## RASK185

**An aggregate is loaded outside the transaction that changes it** · Info (Warning under `<RaskStrict>`) · quick-fix

The work of a [`Db.Transaction(…)`](domain.md#a-check-and-the-writes-it-guards-dbtransaction) uses an aggregate held
in a local declared before the block. That read was not part of the transaction: the isolation the block asks for
does not cover it, so a check the work makes on the copy is a check on what was there before the transaction began —
and on a retrying context the work runs again on the same copy, which — every aggregate having a Version — is a conflict no
retry gets past. Loaded inside the block, every attempt reads what it changes. A local the work assigns itself is not
reported, nor an aggregate a parameter hands in, nor a nested block's (it joins the outer one).

```csharp
var supply = (await Supply.Find(id))!;                     // ℹ RASK185 where the block uses it
await Db.Transaction(async () =>
{
    supply.Distribute(rows);
    await supply.Save();
});

await Db.Transaction(async () =>
{
    var supply = (await Supply.Find(id))!;                 // ✓ read inside the transaction
    supply.Distribute(rows);
    await supply.Save();
});
```

**Fix:** load it inside the block (**quick-fix available** — the declaration moves to the top of the work, and an
expression-bodied work becomes a block, a `return` when it returns a value). The fix is offered when the declaration
declares only that local, sits before the transaction in the same block, and nothing outside the work reads the local;
a load that awaits needs an `async` work. A suggestion by default; a warning under `<RaskStrict>`.

## RASK186

**An update runs an operation that has a generated entry** · Info (Warning under `<RaskStrict>`) · quick-fix

`X.Update(id, x => x.M(…))` where `M` is an [operation](domain.md#an-operation-run-as-one-write) of a `partial`
aggregate, which has a generated entry `X.M(id, version, …)`. The entry loads, runs and saves in one transaction just
as the update does — and also asks the roles the aggregate's `Configure` names for the operation, which the update
does not. It is the call the operation's form makes, so code and form go through the same door.

```csharp
await Supply.Update(id, s => s.Change(details), version: read);   // ℹ RASK186
await Supply.Change(id, read, details);                           // ✓ its roles asked
```

Reported only when the rewrite means the same: the lambda does nothing but call the operation on the aggregate it is
handed, with arguments that do not read it; no `db:` is given; the version given is an `int` (the checked entry takes
no `null`) or none (the unchecked one); and the updated aggregate the update hands back is not used.

**Fix:** call the entry (**quick-fix available** — the id, the version, the operation's arguments and a
`cancellationToken:` in that order). A suggestion by default; a warning under `<RaskStrict>`.

## RASK187

**A raw ExecuteUpdate or ExecuteDelete writes an aggregate's rows** · Info (Warning under `<RaskStrict>`) · quick-fix

EF Core's `ExecuteUpdate`/`ExecuteDelete` over the rows of an aggregate. Every aggregate has its own
[set write](data-writes.md#writes-over-many-rows) — `X.UpdateWhere(…)`, `X.DeleteWhere(…)` — the same one statement, which
also stamps `UpdatedAt` and bumps `Version`, asks the aggregate's `LockedBy`, refuses a delete its `ValidateDelete()`
would have to ask row by row, counts toward [one aggregate per transaction](domain.md#one-aggregate-per-transaction-manyaggregates)
and tells the live pages showing the rows. The raw statement does none of it.

```csharp
await db.Pairings.Where(p => p.Pump == pumpId).ExecuteDeleteAsync();                    // ℹ RASK187
await Pairing.DeleteWhere(p => p.Pump == pumpId);                                       // ✓
await Period.UpdateWhere(p => p.Id == id, s => s.SetProperty(p => p.Closed, true));     // ✓ for ExecuteUpdateAsync
```

A table that is no aggregate (a plain entity, Rask's own outbox or cache) is not reported. A test reports it too: there,
a state the aggregate would never make is setup, written with `Rask.Testing.Data`'s
[`database.Arrange<T>(…)` / `database.ArrangeGone<T>(…)`](testing.md#a-state-the-aggregate-would-not-make-databasearrange--databasearrangegone)
— one statement, every tenant, no stamp, lock or notice — which RASK187 does not report:

```csharp
await db.Periods.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Closed, true));   // ℹ RASK187 in a test
await database.Arrange<Period>(p => p.Id == id, set => set.SetProperty(p => p.Closed, true));          // ✓ setup, said so
```

**Fix:** call the aggregate's own (**quick-fix available** for the awaitable form on a `DbSet`, straight —
`_ => true` — or behind one `Where`; the synchronous form, and a query composed further, are reported without one).
The rewrite runs on a context of the aggregate's own, not the one the raw call named — and inside `Db.Transaction(…)`
that context joins the block's transaction, so `await Pairing.DeleteWhere(…)` followed by `db.AddRange(…)` and
`db.SaveChangesAsync()` commits once or not at all, at the block's isolation. A suggestion by default; a warning under
`<RaskStrict>`.

## RASK191

**An event handler cannot be registered** · Error

Rask registers an `On(E e)` from a `file` class beside its type, reaching the method through an `[UnsafeAccessor]`,
which is what lets it stay private — nothing needs `partial`. That needs a non-generic type declared directly in a
namespace.

```csharp
public sealed class Fleet
{
    public sealed class Fueling : Aggregate<int>       // ✗ RASK191: it is nested in another type
    {
        static Task On(DriverChipsChanged e) => …;
    }
}
```

**Fix:** declare the aggregate at namespace level, not generic.

## RASK192

**The configuration says what Rask's conventions already say** · Info

Rask [names every table, column and constraint itself](data.md#names-rasks-own-in-postgresqls-style) —
`fuelings`, `pistol_id`, `ix_fuelings_created_at`. A name stated in an entity's configuration that is exactly that name
changes nothing, and is one more line to keep in step with the model; the IDE shows it faded, as unneeded.

```csharp
b.ToTable("fuelings");                                                  // ✗ RASK192: Fueling's table anyway
b.Property(x => x.PistolId).HasColumnName("pistol_id");                 // ✗ RASK192
b.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_fuelings_created_at"); // ✗ RASK192
b.HasOne<Pistol>().WithMany().HasForeignKey(x => x.PistolId)
    .HasConstraintName("fk_fuelings_pistol_id");                         // ✗ RASK192
b.ToTable("Fueling");                                                   // ✓ a name that is not Rask's
```

It compares `ToTable`, `HasColumnName` (a property, a value object's member, or a `BelongsTo`, whose column is its key's:
`Vehicle` → `vehicle_id`), `HasDatabaseName` (an index, `uq_` when it is unique), `HasName` (a primary or alternate key),
`HasConstraintName` (a foreign key held by the entity being configured), and `[Table]`/`[Column]`, each with Rask's own
name for it — on an entity's own table (not a hierarchy's derived type, not an owned type), against the table the same
method names when it names one.

A project that states its own rule is held to that rule instead: `c.TableNames(t => t.Class)` (or `t.Plural`,
`t.SnakeCase`, `t.CamelCase`, `t.SnakeCasePlural`, `t.AsDeclared` — the class name, where no context declares a `DbSet`)
and `c.ColumnNames(n => n.CamelCase)` (or `n.SnakeCase`, `n.AsDeclared`). A `ToTable("Fueling")`, a
`HasColumnName("countedAt")` or a `[Column("countedAt")]` the rule gives anyway is reported the same way. A rule written as
anything but `t => t.Member` (a switch, a call), or stated twice differently, names nothing this can read, and then
nothing is reported; with any rule of the app's — `ConstraintNames` too — no constraint name (`HasDatabaseName`,
`HasName`, `HasConstraintName`) is reported, since those follow the app's tables and columns.

```csharp
c.ColumnNames(n => n.CamelCase);                                            // in the app's IRaskModel
b.Property(x => x.CountedAt).HasColumnName("countedAt");                  // ✗ RASK192
b.Property(x => x.Company).HasColumnName("companyId");                    // ✗ RASK192: a BelongsTo's key
b.Property(x => x.Company).HasColumnName("company");                      // ✓ not the rule's name
```

It reports the other defaults Rask (or EF Core) applies too — each only where the line is provably equal to the
default, and only where the call can come out without changing the chain (a step that hands back what it was called
on, or the last step of a statement):

| Restated | Reported when | Left alone when |
|---|---|---|
| `b.Reference(x => x.Y).OnDelete(…)` | the behavior is what a `BelongsTo` does by itself: `NoAction`, or the `others:` of the app's `c.DeleteBehavior(…)` / `c.DeleteBehavior(others: …)` — for a reference that can be null too | another behavior; `OnDelete(behavior, "sentence")`, which says a sentence; a reference whose aggregate holds a collection of the entity (its dependents, which cascade); a `DeleteBehavior(…)` the analyzer cannot read |
| `OnDelete(…)` | a child's key to its aggregate (`b.HasMany(x => x.Lines).WithOne()`, or `HasOne(…).WithMany(o => o.Lines)` from the child) says the children rule — `Cascade`, or the `children:` of the app's `c.DeleteBehavior(…)`; any other key (`HasOne<T>().WithMany().HasForeignKey(x => x.TId)`) says the `others:` rule, or with none EF Core's own: `Cascade` for a key that cannot be null, `ClientSetNull` for one that can | another behavior; a `DeleteBehavior(…)` whose arguments are not `DeleteBehavior.X` constants (or two that differ); a one-to-one; a principal that holds a collection of the dependent the line does not name; no `HasForeignKey` to read and no `others:` rule; any other step in the chain (`IsRequired`, `HasPrincipalKey`) |
| `HasMaxLength(n)` / `HasPrecision(p[, s])` | the property holds a `Text`/`Number` value object declaring that `MaxLength` / `Precision` (and `Scale`, `0` when it declares none) | another size; a `[MaxLength]`, `[StringLength]` or `[Precision]` on the property (the column follows it, not the value object); a size that is not a constant |
| `IsRequired()` | the property cannot be null: a value type that is not `T?`, or a reference type not annotated `?` in a nullable context | `IsRequired(false)`; a `T?` or `string?` property; a generic one |
| `HasKey(x => x.Id)` | a whole statement, on a Rask entity's own table, whose key is not composite | any other member; a `[Key]`, `[PrimaryKey]` or `[Keyless]` in the hierarchy; a chain going on (`.HasName("…")`) |
| `ValueGeneratedNever()` | on the `Id` of an entity keyed by a `Guid`, a `string`, or a typed id over one — Rask leaves such a key to the entity | an `int`/`long` key or a typed id over one (Rask makes those identity columns); a default, generator or identity stated in the same method |
| `IsConcurrencyToken()` | on an aggregate's `Version` (every aggregate has one) | any other property |
| `HasConversion(v => v.Value, v => new X(v))` | the property is a typed id or a one-value value object (`Text`, `Number`, `Integer`, `Value`) | another conversion; a nullable typed id; a moment, a day or a secret, which Rask stores its own way; a comparer passed with it |
| `HasIndex(x => x.TenantId)` / `HasIndex("TenantId")` | a whole statement, on an aggregate that says `IBelongsTo<T>` — Rask [indexes every tenant's aggregate by its tenant](multi-tenancy.md#every-tenant-table-is-indexed-by-its-tenant), under the same name | a chain going on (`.IsUnique()`, `.HasFilter(…)`, `.HasDatabaseName(…)`) or a named index (`HasIndex(x => x.TenantId, "…")`); another index or key of the same method, or an `[Index]` on the class, that starts with `TenantId` — Rask counts that one and adds nothing, so the line is the only index over the tenant alone; a child |
| `HasIndex(x => x.Vehicle)` | a whole statement, over a `BelongsTo` of the entity — Rask [indexes every reference's column](domain.md#another-aggregate-belongsto), with or without EF Core's `ForeignKeyIndexConvention`, under the same name | a chain going on (`.IsUnique()`, `.HasFilter(…)`, `.HasDatabaseName(…)`) or a named index; another index or key of the same method, or an `[Index]` on the class, that starts with the reference — Rask counts that one and adds nothing; a computed reference (`Pistol => ModifiedPistol ?? OriginalPistol`), which is no foreign key |

A relationship line — `b.HasOne<Tank>().WithMany().HasForeignKey(x => x.TankId)` — is **not** reported: Rask infers the
navigation for the [read face](data.md#what-the-read-face-is) only, so in the write model that line is the foreign key
constraint, and deleting it would drop it.

**Fix:** delete it — the quick fix does, taking the call out of its chain (`.HasColumnName("pistol_id").HasMaxLength(9)`
→ `.HasMaxLength(9)`, `.HasMany(x => x.Lines).WithOne().OnDelete(DeleteBehavior.Cascade)` → `.HasMany(x => x.Lines).WithOne()`)
and a statement left saying nothing with it (`b.HasKey(x => x.Id);`, `b.Property(x => x.Version).IsConcurrencyToken();`,
`b.Reference(x => x.Pistol);` once its `OnDelete` is out — the `BelongsTo` maps the same relationship by itself);
**Fix all** does every one at once.

## RASK193

**A child list exposed by hand** · Info (Error under `<RaskStrict>`) · quick-fix

An aggregate holds its children (entities that are not aggregates) by hand: a private `List<X>` field behind an
`IReadOnlyList<X>`, `IReadOnlyCollection<X>` or `IEnumerable<X>` view, or a public mutable collection of them —
`List<X>`, `ICollection<X>`, `IList<X>`, `HashSet<X>`, `Collection<X>`, anything [RASK085](#rask085) calls mutable,
which leaves an aggregate's children to this rule so each is reported once. That is
two members for one thing, and only the view is guarded — the field is changed by any method of the aggregate with no
rule seeing it, and a public list by anyone. One [`HasMany<X>`](domain.md#children) is the list and the view at once:
everyone reads it, only the aggregate changes it ([RASK180](#rask180)), and its generated `Update` makes the rows of a form into
children. EF Core maps it as it mapped the field — the navigation keeps its name, the child its foreign key — so the
move is **no migration**. A list of another aggregate's rows is not reported (that is [RASK087](#rask087)'s), and
neither is an entity's own list of its own children.

```csharp
public sealed class Rack : Aggregate<RackId>
{
    private readonly List<Pistol> _pistols = [];
    public IReadOnlyList<Pistol> Pistols => _pistols;        // ℹ RASK193
    public void Hang(Pistol p) => _pistols.Add(p);
}

public sealed class Rack : Aggregate<RackId>
{
    public HasMany<Pistol> Pistols { get; } = [];            // ✓
    public void Hang(Pistol p) => Pistols.Add(p);
}
```

**Fix:** declare `public HasMany<X> Xs { get; } = [];` and change the children through it (**quick-fix available**:
it removes the field, declares the property, and renames the field's uses in the aggregate to the property, an
`AddRange` becoming `Add`; it is withheld where the list is used in a way `HasMany` has no member for — `Insert`, `Sort`,
an index written, a `List<X>` parameter, `RemoveAll` given a method group — is assigned anew, or is a set (`HashSet<X>`,
`ISet<X>`), whose refusal of a second equal element `HasMany` would not keep). Where the children's
order is the data, add `b.InOrder(r => r.Pistols)` to the aggregate's `Configure` — that one is a migration, a
`Position` column.

## RASK194

**A `BelongsTo` cannot be mapped** · Error · quick-fix

`public BelongsTo<Vehicle>? Vehicle { get; private set; }` is mapped by Rask as the column `VehicleId` — of `Vehicle`'s
key type, nullable exactly when the reference is — and as a relationship that never cascades
([another aggregate: `BelongsTo`](domain.md#another-aggregate-belongsto)). It is reported, and nothing is registered,
when:

- the property is `partial` (the retired form), has neither a setter nor a backing field of its own (a getter with a block body, or only an `init`), or is static — a `{ get; }` auto-property its constructors set is fine, written back through its backing field, and an expression-bodied getter is a reference the database computes ([RASK295](#rask295));
- the class is no entity, is generic, or is nested where generated code cannot see it;
- the target is no entity — an aggregate, or a child of another aggregate ([a child of another
  aggregate](domain.md#a-child-of-another-aggregate)), is what a reference names;
- the target is the tenant, which `IBelongsTo<Tenant>` keeps;
- a child refers to the root that holds it, or an aggregate to a child it holds itself — each reaches the other already;
- the entity already has a member named like the column (`VehicleId`) — remove it, the `BelongsTo` is mapped to that column.

An aggregate with a generated `Create` or `Update` may declare one: the entry takes it as the id it holds,
`VehicleId? vehicle`, and a form over it holds that id ([Create and Update from a draft](domain.md#create-and-update-from-a-draft)).

```csharp
public sealed class Fueling : Aggregate<FuelingId>
{
    public partial BelongsTo<Vehicle>? Vehicle { get; }           // ✗ RASK194: partial
    public BelongsTo<Vehicle>? Vehicle { get; }                   // ✗ RASK194: no setter
    public BelongsTo<Vehicle>? Vehicle { get; private set; }      // ✓ mapped to VehicleId
}
```

**Fix:** declare it as the message says (**quick-fix available** for a `partial` or setter-less reference: it declares
it `{ get; private set; }`; Fix all does every one).

## RASK195

**A `BelongsTo` is loaded with the aggregate that holds it** · Error

A `BelongsTo<T>` is another aggregate's, never loaded, tracked or saved as part of this one: EF Core maps its id and no
navigation. `Include(f => f.Vehicle)` or `ThenInclude(…)` over one on an EF Core query of the write model would fail when
it runs — and would bring the other aggregate into this one's context.

```csharp
var rows = await db.Fuelings.Include(f => f.Vehicle).ToListAsync();   // ✗ RASK195
var rows = await Fueling.Include(f => f.Vehicle);                     // ✓ the read face's navigation
```

**Fix:** read the other aggregate from its read face: `X.Include(…)` on the generated query.

## RASK196

**Another aggregate's plain key held by hand** · Info

An entity holds the key of another aggregate keyed by a plain `int`, `Guid` or `string` — `public int? DriverId { get;
private set; }`, perhaps beside a hand-written `Driver` navigation and the `HasOne<Driver>().WithMany().HasForeignKey(…)`
that configures it — where one `BelongsTo` says the same with nothing to configure. A plain key names its aggregate only
by a convention, so this is a suggestion; the aggregate is found as the read face finds it: a relationship `Configure`
writes out by its `HasOne<T>()` (when the id ends in the target's last word, so the read face keeps its navigation's
name), any other id by its name — exactly, or the longest aggregate name it ends in. Not reported for the row's own id, a
key part, the tenant's `TenantId`, or a child's id of the root that holds it. A **typed** id names its aggregate by its
type, and storing one is the error [RASK269](#rask269); both share the quick-fix below.

```csharp
public sealed class Fueling : Aggregate<FuelingId>
{
    public int? DriverId { get; private set; }                    // ℹ RASK196
}

public sealed class Fueling : Aggregate<FuelingId>
{
    public BelongsTo<Driver>? Driver { get; private set; }        // ✓ the same column
}
```

**Fix:** declare the reference (**quick-fix available**, and **Fix all converts a whole app in one pass**). It replaces
the id with `public BelongsTo<X>? X { get; private set; }` — optional when the id was nullable — and makes every use of the
id across the solution follow:

| Was | Becomes |
|---|---|
| `VehicleId = id;`, `new Fueling { VehicleId = id }` | `Vehicle = id;` — a plain key: `Vehicle = BelongsTo.Of<Vehicle, int>(id);` |
| `x.VehicleId == id`, `!= null` (in a query too) | `x.Vehicle == id`, `!= null` |
| any other read of `x.VehicleId` | `x.Vehicle?.Id` (`x.Vehicle.Id` for a required one) |
| `b.Property(x => x.VehicleId).HasColumnName("vehicleId")`, `b.HasIndex(x => new { x.PumpId, x.VehicleId })` | `b.Property(x => x.Vehicle)…`, `b.HasIndex(x => new { x.Pump, x.Vehicle })` |
| `b.HasOne<Vehicle>().WithMany().HasForeignKey(x => x.VehicleId);` (or `.OnDelete(NoAction)`), `b.HasIndex(x => x.VehicleId);` | gone: Rask maps both |
| `b.HasOne<Vehicle>().WithMany().HasForeignKey(x => x.VehicleId).OnDelete(DeleteBehavior.SetNull);` | `b.Reference(x => x.Vehicle).OnDelete(DeleteBehavior.SetNull);` |
| a hand-written `Vehicle` navigation | gone |

It is withheld when a use could not keep its meaning: the id read in a query other than in a comparison (a `Select`, an
`OrderBy`), a plain key compared in a query, `nameof(VehicleId)`, a compound assignment, a plain optional key assigned a
nullable value, an id carrying attributes, an initializer, a body or a non-private setter, a navigation used elsewhere, or
a class partial across files. The move is no migration: the column, its index and its foreign key stay; a required
relationship that cascaded by EF Core's default becomes `NoAction` unless `Reference(…).OnDelete(Cascade)` says otherwise.

## RASK197

**Retired** — the number stays unused.

It reported a `NoOverlap` rule on a tenant's aggregate that left the tenant out. `b.NoOverlap(…)` is gone: a range says
its rule of itself, `Exclusive<…>`, and the tenant is a type argument — none means across tenants, on purpose
([data.md](data.md#non-overlapping-ranges), [multi-tenancy.md](multi-tenancy.md#an-index-is-what-you-write)). The compiler's
CS1061 at an old `b.NoOverlap(…)` call has a quick-fix that writes the `Exclusive<…>` for you, where the key can say it.

## RASK198

**A factory leaves a member unset** · Warning (Error under `<RaskStrict>`)

A non-nullable member of an aggregate, an entity or a value object that is a class (a plain class an
entity holds as a complex type) with a `private` or `init` setter and no initializer has its value
from two places only: EF Core, when a row is loaded, and the type's factories, when one is made. Rask suppresses CS8618
on it (**RASKSUP004**), so the compiler no longer asks — and this rule checks the second place instead: every static
method of the type that answers the type and makes one with an object initializer (`new() { … }`, `new Chip { … }`)
sets every such member, in the initializer, as `chip.Member = …` on the local it is held in before the return, or in a
method of the type called on that local.

```csharp
public sealed class Chip : Aggregate<ChipId>
{
    public ChipCode Code { get; private set; }
    public ChipValidity Valid { get; private set; }

    public static Chip For(ChipCode code) => new() { Code = code };   // ⚠ RASK198
}
```

> Chip.For leaves Valid unset

**Fix:** set it where the aggregate is made: `new() { Code = code, Valid = ChipValidity.Create(from, to) }`. An
optional member is declared nullable (`ChipValidity?`), which no factory has to set.

The rule stays silent rather than guess: a factory whose new instance is handed to another method, that makes two, that
returns something else, or that calls a constructor taking arguments is not read. A navigation (another aggregate or
entity, or a collection of them), a `[NotMapped]` member, a computed or `required` one and generated code are not
looked at.

## RASK199

**A member starts as `null!`** · Warning (Error under `<RaskStrict>`)

`= null!` (or `= default!`) on a property or a field says a value is there when it is not. Reported everywhere in
the app's own code, a component's included; generated code is not.

**On a component** a non-nullable prop with no initializer is a *required* chain step ([RASK001](#rask001)), so the fix
depends on who fills it. A `[RouteParam]`, `[QueryParam]` or `[SkipFactory]` prop loses its `= null!`: the router (or
the component) fills it, Rask answers its CS8618, and the chain keeps a router-filled one an optional step. Any other
prop is offered *Make it nullable* — `public string? Heading { get; set; }`, an optional step — or written bare by hand,
which makes it a required one.

```csharp
public Loader Loader { get; set; } = null!;   // ⚠ RASK199 → public Loader Loader { get; set; }
public string Heading { get; set; } = null!;               // ⚠ RASK199 → public string? Heading { get; set; }
```

**On a Rask domain member it says nothing at all.** A non-nullable member of an aggregate, an entity or a value-object
class with a `private` or `init` setter: EF Core fills it on a load, Rask suppresses CS8618 on it (**RASKSUP004**), and
[RASK198](#rask198) checks every factory sets it. So is a property typed as one of Rask's value records on any class —
a form over the model starts it empty and does not submit it unset ([forms-validation.md](forms-validation.md)), and
`required` would break the form's `new()` while `?` would make the field optional.

**Nor on a member that is set before anything reads it**: one every constructor sets in its own body, and one a test's
or a benchmark's setup sets — xUnit's `IAsyncLifetime.InitializeAsync`, BenchmarkDotNet's `[GlobalSetup]` /
`[IterationSetup]`, NUnit's `[SetUp]` / `[OneTimeSetUp]`, MSTest's `[TestInitialize]`. RASKSUP004 suppresses CS8618 on
the setup's, and the fix deletes the `= null!` on all of them.

```csharp
public sealed class Chip : Aggregate<ChipId>
{
    public ChipValidity Valid { get; private set; } = null!;   // ⚠ RASK199
}
```

> 'Valid' on 'Chip' needs no '= null!': EF Core loads it and every factory sets it (RASK198) — remove it

**Fix:** delete it (**quick-fix available**, Fix all included): `public ChipValidity Valid { get; private set; }`.

**Anywhere else nothing is suppressed**, and the lightbulb offers what is true instead:

```csharp
public sealed class ExportRow                          // ⚠ RASK199 on each member
{
    public string Plate { get; set; } = null!;
    public string Company { get; init; } = null!;
}

public sealed record ExportRow(string Plate, string Company);   // ✓ Make it a positional record
public required string Plate { get; init; }                     // ✓ Make it 'required'
public string? Plate { get; set; }                              // ✓ Make it nullable
```

- **Make it a positional record** — offered for a plain holder of data (no base class, interface, attribute, method or
  documentation comment; only public `get; set;`/`get; init;` auto-properties), and only when the whole solution can be
  rewritten: every `new ExportRow { … }` (or `new() { … }`) sets every member and becomes `new ExportRow(p, c)`, no
  member is written after the object is made, and the class is a type argument of nothing but a collection or a task
  (`DbSet<X>`, `Get<X>()` or `Deserialize<X>()` may need its parameterless constructor). One class at a time.
- **Make it 'required'** — where the setter is as visible as the type (`required` needs that); not offered for a
  `private set` on a public type.
- **Make it nullable** — always, for a member that may be read before it is set.
- **An options class** (named `…Options`, built by the configuration binder through its parameterless constructor) is
  told to take a real default: *Start it as ""* for a text, *Start it as []* for a list, an array or a set; any other
  type is only reported.

## RASK201

**A `HasMany` not declared with `= []`** · Info (Error under `<RaskStrict>`) · quick-fix

An aggregate's children have one declaration — `public HasMany<Chip> Chips { get; } = [];`, plain C#
([children](domain.md#children)) — and this reports the other ways of saying it: `= new()`, `= new HasMany<Chip>()`, and
a `partial HasMany<Chip> Chips { get; }` with no other half (the partial form, which no generator completes, and which no
longer compiles on its own). All of them are the same property over the same backing field, so EF Core maps them alike:
the move is **no migration** and changes nothing that loads, tracks or saves the children. A `HasMany` with a setter, a
body, a collection initializer (`new() { chip }`) or a collection expression with children in it is not reported.

```csharp
public sealed class Table : Aggregate<TableId>
{
    public HasMany<Chip> Chips { get; } = new();           // ℹ RASK201
    public partial HasMany<Chip> Stacks { get; }           // ℹ RASK201
}

public sealed class Table : Aggregate<TableId>
{
    public HasMany<Chip> Chips { get; } = [];              // ✓ the one way
}
```

**Fix:** declare it `{ get; } = [];` (**quick-fix available**: it writes `= []` in place of the initializer, or after
`{ get; }` with `partial` taken off; **Fix all** does a document, a project or the solution).

## RASK202

**A type takes the name of an aggregate's lifecycle event** · Info

Rask generates `XCreated(XId Id)`, `XUpdated(XId Id, Changes<X> Changed)` and `XDeleted(XId Id, XRead Was)` beside every
aggregate `X` ([domain events](domain.md#domain-events)). A type the app declares under one of those names in the same
namespace keeps it, and that lifecycle event is not generated — so no save raises it, and the app's own type is raised
only where the app raises it.

**Fix:** rename the app's type, or keep it knowingly.

## RASK203

**A rule method Rask no longer asks** · Error · quick-fix

An aggregate's and an entity's rules are hooks named as the lifecycle events are, `-ing` before the save as `XCreated`,
`XUpdated` and `XDeleted` are what it did after ([what every save asks](domain.md#what-every-save-asks)):
`Saving()` on every save that keeps the row, `Creating()` only when the save inserts it, `Updating(Changes changed)` only
when it changes a stored one — told what changes — and `Deleting()` when it goes. A rule method under an older name —
`Rules()`, `ChangeRules()`, `DeletionRules()`, or the `Validate()` / `ValidateDelete()` Rask once found by name — is asked
no more, so one left behind would be a rule that silently stopped holding; the build stops instead.

```csharp
public sealed class Voyage : Aggregate<Guid>
{
    protected override async IAsyncEnumerable<Problem> Rules() { … }          // ⛔ RASK203 — Saving()
    protected override async IAsyncEnumerable<Problem> ChangeRules() { … }    // ⛔ RASK203 — Updating(Changes changed)
    protected override async IAsyncEnumerable<Problem> DeletionRules() { … }  // ⛔ RASK203 — Deleting()
    private IEnumerable<Problem> Validate() { … }                             // ⛔ RASK203 — Saving()
}

public sealed class Voyage : Aggregate<Guid>
{
    protected override async IAsyncEnumerable<Problem> Saving() { … }                    // ✓ every save
    protected override async IAsyncEnumerable<Problem> Creating() { … }                  // ✓ an insert
    protected override async IAsyncEnumerable<Problem> Updating(Changes changed) { … }   // ✓ a change: changed.Has(() => Seats)
    protected override async IAsyncEnumerable<Problem> Deleting() { … }                  // ✓ a delete
}
```

A child entity has the same four hooks. All are async, sync body or not: an entity's rule may ask the store, and one that
awaits nothing needs no `await`. A value object's `Rules()` keeps its name and stays synchronous — it is pure and has no
lifecycle. A rule that only asks whether a row exists, is taken or is referenced belongs in `Configure` as a store rule
(`IsUnique`; a missing or referenced row is Rask's own sentence).

**Fix:** make it the hook (**quick-fix available**: the signature becomes `protected override async
IAsyncEnumerable<Problem> Saving()` / `Updating(Changes changed)` / `Deleting()`, the body kept as written; a
`ChangeRules()`'s `IsChanged(() => X)` becomes `changed.Has(() => X)` and `IsChanged(except: …)` `changed.AnyExcept(…)`; a
`Rules()` that asks `IsNew` or `IsChanged(…)` in top-level `if`s is split — `if (IsNew)` into `Creating()`, `if (!IsNew)`
into `Updating(changed)`, `if (IsChanged(…))` into both. What it cannot move mechanically stays in `Saving()`, for
[RASK230](#rask230). **Fix all** does a document, a project or the solution).

## RASK205

**An event handler changes another aggregate itself** · Error

An `On(E)` changes at most its own aggregate; another one is changed by its own operation's entry, which loads it, asks
its rules and saves it alone, in its own transaction.

```csharp
static async Task On(SupplyClosed e, …)
{
    var tank = await Tank.Find(e.Tank);
    tank.Refill(e.Quantity);                         // ✗ RASK205
}
static Task On(SupplyClosed e) => Tank.Refill(e.Tank, e.Quantity);   // ✓ the entry
static Task On(ExclusionAsked e) =>
    Transaction.Where(t => e.Transactions.Contains(t.Id)).ForEach(t => t.Exclude(e.On));   // ✓ ForEach's own step
```

The step `X.Where(where).ForEach(x => x.Step(…))` runs on the instance `ForEach` loaded — the lambda's parameter — is
let through: `ForEach` is the entry, which loads each one, asks its rules and saves it on its own
([data-writes.md](data-writes.md#changing-many-aggregates-foreach)). A step called on anything else inside that lambda — an
aggregate the handler was handed or loaded itself — is still RASK205.

**Fix:** call the other aggregate's entry or `X.Where(where).ForEach(x => x.Step(…))`, or move the handler onto that
aggregate.

## RASK207

**A form trait that makes nothing any more** · Error · quick-fix

`IHasForm`, `IHasCreateForm` and `IHasUpdateForm` made a form model of every property an aggregate stored —
`ProductModel`, `Product.Create(model)`, `Product.Update(id, model)`, `Product.Model(id)`, `product.ToModel()`. None of
that is generated any more: a form fills in an entry's request and its layout is the page's markup —
over `Product.CreateRequest`, or `Product.UpdateRequest.Of(id)` ([forms over an aggregate's entries](domain.md#forms-over-an-aggregates-entries)) —
and an aggregate opens `Create` and `Update` with one-liners that
[map from what it stores](domain.md#create-and-update-from-a-draft).

```csharp
public sealed class Product : Aggregate<ProductId>, IHasForm      // ⛔ RASK207
public sealed partial class Product : Aggregate<ProductId>    // ✓ with the Create and Update openers
```

**Fix:** take the trait off (**quick-fix available**: it takes the trait off; **Fix all** does a document, a project or the solution). Then write the `Create` and `Update` openers and move each page to its
entry — the table in [moving off `IHasForm`](domain.md#moving-off-ihasform).

## RASK208

**`IBroadcasts` is retired** · Error · quick-fix

A committed save of any aggregate announces itself process-wide — to every page whose live query reads the aggregate it
wrote, in every session, and to nothing when no page does ([staying fresh](query.md#a-query)) — so there is nothing to
declare. The interface is gone from Rask.Data, so the name binds to nothing (CS0246 beside this); it is matched as
written. Announcing costs a save no measurable time and 0.06–1.5 KB of allocation (`SaveAnnounceBenchmarks`).

**Fix:** **quick-fix available**: it removes `IBroadcasts` from the base list.

## RASK209

**Raw SQL in app code** · Info (Error under `<RaskStrict>`)

App code that hands the database SQL of its own: `FromSql`/`FromSqlRaw`/`FromSqlInterpolated`, `ExecuteSql*`,
`SqlQuery`/`SqlQueryRaw`, and `MigrationBuilder.Sql` outside a migration. SQL is written for one database and is outside
what Rask translates and proves on SQLite, SQL Server and PostgreSQL alike — the app's tests on SQLite in memory pass
it, and production may not. Under `<RaskStrict>` it is an error: a strict app sends no SQL of its own.

```csharp
var open = await db.Notes.FromSqlRaw("SELECT * FROM Notes WHERE Gone IS NULL").ToListAsync(); // ℹ RASK209
var open = await Note.Where(n => n.Gone == null);                                            // ✓ LINQ, every database

await db.Database.ExecuteSqlRawAsync("UPDATE Tanks SET Closed = 1 WHERE Id = {0}", id);       // ℹ RASK209
await Tank.Close(id, version);                                                               // ✓ through the aggregate

await db.Database.ExecuteSqlRawAsync("EXEC sp_getapplock @Resource = 'pump'");               // ℹ RASK209
await using var turn = await Db.Lock("pump").For(30.Seconds);                                // ✓ held on every database
```

**Fix:** the message names the Rask way for the call. A read → a LINQ query over the model (the read face,
`X.Where(…)`); a write → a change through the aggregate (its operation or `Save()`), or
[`X.UpdateWhere`/`X.DeleteWhere`](data-writes.md#writes-over-many-rows) for a set; `sp_getapplock` →
[`Db.Lock(name)`](domain.md#a-check-and-the-writes-it-guards-dbtransaction); `UPDLOCK`/`HOLDLOCK`/`FOR UPDATE` →
`X.Where(…).ForUpdate()` inside `Db.Transaction`; a data move that belongs to a schema change → a migration's
[data step](data-writes.md#moving-data-in-c-with-bdata), `b.Data(…)`, in C#.

**Not reported:** what [RASK177](#rask177) leaves out — a migration, a file under a `Migrations` folder, generated code,
and the call that selects the provider. A migration's own SQL is [RASK213](#rask213). A suggestion by default (raw SQL
was RASK177 until it got its own id; a `#pragma warning disable RASK177` around one is now dead); an error under
`<RaskStrict>`. No quick-fix: each replacement is a different shape.

## RASK210

**An event in `events.manifest` is gone, and its rows may still wait** · Warning

The outbox stores an event under its stable name — its [`[Event("…")]`](outbox.md#stable-event-names), or its full type
name — and reads it back by that name. A project that keeps an `events.manifest` (one name per line, committed beside
the `.csproj`) lists every name it has stored; a listed name no event answers to any more is reported on its line.
Deleting or renaming the type strands every row still waiting under the old name: each fails until it dead-letters,
exactly what TA's `FuelingsToNumber` did.

```text
# events.manifest
Supplies.SupplyOpened
supply.closed
Tank.FuelingsToNumber        ⚠ RASK210 — no event is stored as 'Tank.FuelingsToNumber' any more
```

**Fix:**

- **Renamed** — put the old name on the new type: `[Event("Tank.FuelingsToNumber")] public sealed record NumberFuelings(…) : IEvent;`.
- **Deleted** — keep an event of that name with a no-op handler until the outbox holds no row of it (the dashboard's
  outbox page shows them), then delete the type, the handler and the line:

```csharp
[Event("Tank.FuelingsToNumber")]
public sealed record FuelingsToNumber : IEvent;                 // retired: drains what still waits

public static class DrainFuelingsToNumber
{
    static Task On(FuelingsToNumber e) => Task.CompletedTask;
}
```

## RASK211

**An event is not in `events.manifest`** · Info

With an `events.manifest` in the project, each event whose stored name it does not list is reported with the line to
add, so its later deletion is caught by [RASK210](#rask210). Start a manifest by adding an empty `events.manifest`
beside the `.csproj` — Rask's build reads it when it exists, and checks nothing when it does not — then add the lines
this names.

## RASK212

**An event carries an aggregate or an entity** · Warning (Error under `<RaskStrict>`)

An event is stored as JSON in the outbox in the transaction that raised it, and handed to its handlers later —
retried, perhaps after the row has changed again. An aggregate or entity in it is a copy frozen at the raise, written
out with everything it holds (children, secrets), once per handler. A property (or positional parameter) whose type is
an aggregate, an entity, or a list of them is reported.

```csharp
public sealed record OrderPlaced(Order Order) : IEvent;                  // ⚠ RASK212
public sealed record OrderPlaced(OrderId Order, Money Total) : IEvent;   // ✓ the id and the facts
```

**Fix:** carry the id and the small facts the handler needs that the row will not hold any more; the handler loads the
rest. A deletion's event carries the row's read face (`XDeleted(XId Id, XRead Was)`), since the row is gone.

## RASK213

**A migration sends hand-written SQL** · Info (Error under `<RaskStrict>`)

`migrationBuilder.Sql(…)` in a migration: SQL that runs on the one database it was written for, which the app's tests
on SQLite in memory never run. Rask moves data in C# — a [data step](data-writes.md#moving-data-in-c-with-bdata),
`b.Data(…)`, through the aggregates and their rules — and changes the schema with `MigrationBuilder`'s own operations,
which EF Core writes for every provider. Under `<RaskStrict>` it is an error.

```csharp
protected override void Up(MigrationBuilder b)
{
    b.CreateTable(/* …what `rask db add TankPistols` wrote… */);
    b.Sql("INSERT INTO TankPistols (TankId, PistolId) SELECT TankId, Id FROM Pistols");    // ℹ RASK213
    b.Data(async () =>                                                                     // ✓ in C#, every database
        await Tank.All.ForEach(async t => t.Draw(await Pistol.Where(p => p.TankId == t.Id).Select(p => p.Id))));
}
```

**A unique key that one database holds as a constraint and another as an index** — production made before a model
moved it, a fresh database since — is dropped by `b.DropUniqueKey("VirtualTank_name_tankId_key", "VirtualTank")`: the
constraint or the index of that name, whichever the table holds, and nothing when it holds neither, on every provider.

**Migrations written before the rule.** An app that already has migrations with SQL names its newest one ONCE, in the
project that holds them, at the time it turns the rule on:

```xml
<PropertyGroup>
  <RaskLegacyMigrationsThrough>20261201093000_Initial</RaskLegacyMigrationsThrough>
</PropertyGroup>
```

That migration and every older one are history, and keep their SQL — they already ran on production, and editing a
migration that ran changes nothing there. Every migration added after it is reported. Migrations are compared by the
timestamp their id starts with (the `[Migration("…")]` EF Core wrote), so the full id and the bare timestamp
(`20261201093000`) mean the same; a migration without the attribute is compared by its class name, which sorts after
every timestamp, so it is reported. Unset, every migration is reported — a new app has none to exempt. The value is set
once and never moved: moving it forward would exempt the migrations the rule is there to refuse.

**Not reported:** `Sql` in a helper outside a `Migration` type; `Sql` outside a migration is [RASK209](#rask209). A
suggestion by default; an error under `<RaskStrict>`. No quick-fix: a data step is written against today's model.

## RASK214

**A rule is given to a write the aggregate does not have, so nothing asks it** · Error

`[Authorize]` on a method of an aggregate is asked by the write of that name: a step's entry, a factory's, `Create` (its
generated entry — `X.Create(…)` — or `[Authorize]` on `Creating()`; an insert the app's own code
makes, `Save()` of one it built or `X.Create(x)`, asks the aggregate's own rule instead), `Update`
(`X.Update(id, version, …)` and `X.Update(id, x => …)`, or on `Updating()`) or `Delete` (an aggregate with the `Delete` opener — `X.Delete(id, version)`, `X.Delete(id)`, `x.Delete()` then `Save()` — on `Deleting()`). On
anything else the rule is asked by nothing, and the write it was meant to close stays open to everyone — so the build
stops:

```csharp
[Authorize(Roles = Roles.Admin)]                        // ✓ every write of it
public sealed class Supplier : Aggregate<SupplierId>
{
    [Authorize(Roles = Roles.Admin)]                    // ⛔ RASK214 — a question gets no entry
    public bool IsActive() => …;

    [Authorize(Roles = Roles.Owner)]                    // ⛔ RASK214 — no Delete opener
    private void Deleting() { }
}
```

**Fix:** put `[Authorize]` on the write that is meant — a step, a factory, `Creating()`, `Updating()` or `Deleting()` —
or on the aggregate for every write ([who may write](domain.md#who-may-write-it)); for `Delete`, open it with
`public new void Delete() => base.Delete();`.

## RASK215

**A call to an `[Uninterruptible]` method is not waited for at shutdown** · Warning

A stopping host waits for every call to a method marked
[`[Uninterruptible]`](jobs.md#uninterruptible-work-in-a-call-uninterruptible): the build writes an interceptor around
each call where it is written — the one inside `.OnClick(() => pumps.Reset(id))` too — that counts the call as running
until it has returned. A way in that no interceptor sees runs the method unheld, and a shutdown then cuts it in the
middle:

```csharp
public interface IPumps { Task Reset(string id); }

public sealed class PumpWork : IPumps
{
    [Uninterruptible]
    public Task Reset(string id) => …;   // ⚠ RASK215 — a call through 'IPumps.Reset', which it implements, is not held

    [Uninterruptible]
    public void Send<T>(T rows) { … }
}

Ui.Button.OnClick(pumps.Reset)           // ⚠ RASK215 — it is taken as a delegate, which no interceptor reaches
pumps.Send(rows);                        // ⚠ RASK215 — no interceptor can be written for this call because it is generic
```

The calls no interceptor can be written for: a generic method or a method of a generic type, a call through `base`, a
method that returns by reference, a method of a struct, an extension method called as one, a method whose signature
names a private type, a call inside an expression tree, a method that takes a `ref`/`out`/`in` parameter beside its
task, and one that hands back an awaitable other than `Task` or `ValueTask` (an `IAsyncEnumerable`, a custom
awaitable), whose end the shutdown cannot see. A component method that also carries `[Authorize]` is intercepted by
its check already, and a call takes one interceptor: mark a method it calls instead. A call through reflection is not
seen at all, and not reported.

**Fix:** call the method inside a lambda (`.OnClick(() => pumps.Reset(id))`); mark the interface member or the base
method too; make the method non-generic, or return a `Task`. Long work is better as a job enqueued
[`.Uninterruptible()`](jobs.md#work-a-deploy-must-not-cut-uninterruptible).

## RASK227

**An operation's `manyAggregates` argument is given in place** · Error

`b.Operation(…, roles: …)` once took the roles of a write as its second argument; who may write an aggregate is ASP.NET's
own `[Authorize]` now ([who may write](domain.md#who-may-write-it)), and that argument is `manyAggregates`, the reason an
operation writes more than one aggregate. A roles list left in place would bind to it and leave the write open, so the
reason is always named:

```csharp
b.Operation(p => p.Mark, Roles.Admin);                           // ⛔ RASK227
b.Operation(p => p.Mark, manyAggregates: "A mark files a claim"); // ✓ named
```

**Fix:** name it — `manyAggregates: "…"` — and say who may run the write with `[Authorize]`.

## RASK228

**An aggregate's `[Authorize]` names a policy nothing registers** · Error

Rask registers every `AuthorizationHandler<TRequirement>` and `AuthorizationHandler<TRequirement, TResource>` of the app,
and a policy named after its requirement — so `[Authorize(Policy = nameof(OwnsShelf))]` on an aggregate is met by its
handler, the aggregate the resource. A policy named otherwise must be added by hand (`AddPolicy("…", …)`); one neither
way refuses every write it guards, for everyone, so the build stops.

```csharp
public sealed record OwnsShelf : IAuthorizationRequirement;
public sealed class OwnsShelfHandler : AuthorizationHandler<OwnsShelf, Shelf> { … }

[Authorize(Policy = nameof(OwnsShelf))]   // ✓ registered by Rask
[Authorize(Policy = "Curators")]          // ⛔ RASK228 — unless AddPolicy("Curators", …) is in the app
public sealed class Shelf : Aggregate<ShelfId> { … }
```

**Fix:** declare the requirement (with a parameterless constructor) and its handler, or add the policy by hand. A policy
an `IAuthorizationPolicyProvider` of the app's own makes is not seen here: say `#pragma warning disable RASK228` with the
reason at the attribute.

## RASK229

**An authorization check names no write of the aggregate** · Error

`Authorize(product, nameof(Product.Mark))[…]`, `Authorize<Supplier>(nameof(Supplier.Create))[…]`,
`Current.IsAuthorized(…)` and `principal.IsAuthorized(…)` ask the rule of one write of the aggregate by its name: a step,
a factory, `Create`, `Update`, `Save`, or `Delete` for one that can be deleted. Any other name has no rule, and asking it
throws.

```csharp
await Current.IsAuthorized(product, nameof(Product.Mark));     // ✓
await Current.IsAuthorized(product, nameof(Product.IsMarked)); // ⛔ RASK229 — a question is no write
```

**Fix:** name the write. An opener is named by its name: `Authorize<Supplier>("Register")`.

## RASK230

**`IsNew` and `IsChanged(…)` are retired: the hooks say which save it is** · Error

An entity's rules no longer ask what the save writes. `Creating()` is asked only when the save inserts the row and
`Updating(Changes changed)` only when it changes a stored one, told what changes; a rule about one path goes in that
path's hook ([what every save asks](domain.md#what-every-save-asks)). Reported where `IsNew` or `IsChanged` binds to
nothing — an entity's own member of that name is left alone. [RASK203](#rask203)'s quick-fix moves what is mechanical;
this is what it left.

```csharp
protected override async IAsyncEnumerable<Problem> Saving()
{
    var fresh = IsNew;                                      // ⛔ RASK230
    if (fresh && HeldBy is not null) yield return Problem.Whole("A new fill is held by nothing.");
}

protected override async IAsyncEnumerable<Problem> Creating()               // ✓ only a new one
{
    if (HeldBy is not null) yield return Problem.Whole("A new fill is held by nothing.");
}

protected override async IAsyncEnumerable<Problem> Updating(Changes changed) // ✓ only a stored one
{
    if (HeldBy is not null && changed.AnyExcept(() => HeldBy)) yield return Problem.Whole("Held: it cannot change.");
}
```

**Fix:** move the rule into `Creating()` or `Updating(Changes changed)`, asking `changed.Has(() => X)`,
`changed.AnyExcept(() => X)` or `changed.Was(() => X)` for what `IsChanged(…)` asked. Inside `Deleting()` neither has a
use: nothing of a row that goes changes.

## RASK238

**An aggregate names a tenant's aggregate but belongs to no tenant** · Error

Tenant ownership is `IBelongsTo<Tenant>` on the aggregate, and only there: its children belong to the same tenant at
any depth, and an aggregate that says nothing is shared by every tenant
([multi-tenancy.md](multi-tenancy.md#an-aggregate-that-names-a-tenants-row-belongs-to-the-tenant)). An aggregate that
names a tenant-owned aggregate — its typed id, a `BelongsTo<T>` of it, or a key named `{T}Id` of its key type, on the
aggregate itself or on one of its children — would be shared by every tenant while pointing at one tenant's row. A
`HasMany` of another aggregate's rows is not a reference: those rows name this one.

```csharp
public sealed class Supply : Aggregate<SupplyId>, IBelongsTo<Tenant> { … }

public sealed class Distribution : Aggregate<DistributionId>          // ⛔ RASK238
{
    public BelongsTo<Supply> Supply { get; private set; }
}
```

> 'Distribution' names 'Supply' (Supply), which belongs to a tenant, but 'Distribution' says no IBelongsTo<Tenant>:
> unmarked, it is shared by every tenant. Say IBelongsTo<Tenant> on 'Distribution'.

**Fix:** say the tenant on the aggregate (**quick-fix available**, Fix all included) — it gets its own `TenantId`,
stamped, filtered and checked against the reference at the save like any tenant's row:

```csharp
public sealed class Distribution : Aggregate<DistributionId>, IBelongsTo<Tenant>   // ✓
{
    public BelongsTo<Supply> Supply { get; private set; }
}
```

## RASK239

**An entity's key is written by hand** · Error

Rask gives a `Guid` key, and a typed id over one, where the entity is constructed: a version-7 `Guid` from
`Uuid.Create()`, time-ordered and strictly increasing, so `new Order { Reference = r }` already holds its `Id` — an
event raised in the factory, a child pointing at its parent and a redirect all name the row that will be written — and
EF Core sets the stored key over it when it loads a row. An `Id = …` in an object initializer, a constructor or a factory
is a second maker, or an outside value made into the row's identity.

```csharp
public static Order Place(string reference) =>
    new() { Id = OrderId.Create(), Reference = reference };   // ⛔ RASK239

public static Supply Imported(Guid theirs) => new() { Id = theirs };   // ⛔ RASK239 — another system's id as ours
```

> 'Order' sets its own key 'Id = OrderId.Create()', which Rask gives every new 'Order' where it is constructed — delete the assignment; an outside system's id goes into a column of its own (ExternalId)

**Fix:** delete the assignment (**quick-fix available**, Fix all included). An outside system's id goes into a column
of its own — `Source` + `ExternalId`, unique together ([an outside system's id](domain.md#choosing-the-key-a-typed-id-over-a-guid)):

```csharp
public static Order Place(string reference) => new() { Reference = reference };                              // ✓
public static Supply Imported(SupplySource source, string theirs) => new() { Source = source, ExternalId = theirs };   // ✓
```

An integer key (the store's identity, or one `Configure` marks `ValueGeneratedNever()`) and a text key are the
caller's, and are not reported.

## RASK240

**The user is not `partial`** · Error · quick-fix

In an app that signs people in with Rask.Auth, the aggregate that says `IUser` is the account, and the build generates
what signing in needs into it: `Email`, `Password` (its `PasswordHash`, which app code can neither make nor read),
`EmailConfirmedAt`, `PasswordChangedAt`, `Roles`, `IsInRole` / `GrantRole` / `RevokeRole`, and its timestamps, version
and delete. They go into a `partial` declaration of the user's own, so the user has to be declared `partial`.

```csharp
public sealed class User : Aggregate<UserId>, IUser { }          // ⛔ RASK240
public sealed partial class User : Aggregate<UserId>, IUser { }  // ✓
```

The columns are those the former `Authenticatable` base class had — `PasswordHash` included — so a users table made
under it needs no migration. A user keyed by an `int` or a `long` (or a typed id over one) is an account too, and is
numbered by the store.

**Fix:** add `partial`. The quick-fix does.

## RASK241

**Route segment carries a constraint** · Error · quick-fix

A segment's type is its property's. `{Id}` over a `DriverId Id` takes a driver id and nothing else; an address whose
segment is not one (`/drivers/abc`) is not the page's — it falls to the next route or to the not-found page. A
`:guid` or `:int` beside the segment says the same thing a second time, and could only disagree.

```csharp
[Route("/drivers/{id:guid}")]   // ⛔ RASK241
[Route("/drivers/{Id}")]        // ✓ public required DriverId Id { get; init; }
```

**Fix:** drop the constraint. The quick-fix does, for every segment of the template.

## RASK242

**Route or query name repeats the property's** · Error · quick-fix

A segment fills the property of its own name, and a `[QueryParam]` is read under its property's name in camelCase
(`Dir` → `?dir=`, `DriverChip` → `?driverChip=`), whatever the case of either. A name is written only where it differs,
so the one that is written says something.

```csharp
[RouteParam("id")] public DriverId Id { get; init; }   // ⛔ RASK242 — the segment {id} fills Id anyway
[QueryParam("dir")] public SortDirection Dir { get; set; }   // ⛔ RASK242
[QueryParam] public SortDirection Dir { get; set; }          // ✓ ?dir=descending
[QueryParam("by")] public bool ByVehicle { get; set; }       // ✓ the key differs
```

A bare `[RouteParam]` no longer compiles (CS7036: it takes the segment's name); the same quick-fix removes it.

**Fix:** drop the name — and a `[RouteParam]` altogether. The quick-fix does.

## RASK243

**A route is gone to by its own `Go()`** · Error · quick-fix

A page of the app is gone to by its route, and only so: `Routes.DriversPage().Go()`. `Go.To` takes a raw path — one
that is no page of the app — and a `RouteUrl` handed to it still compiles, through its implicit conversion to text,
going there as a raw path.

```csharp
Go.To(Routes.DriversPage(Tab: DriverTab.Inactive)).Replacing();   // ⛔ RASK243
Routes.DriversPage(Tab: DriverTab.Inactive).Go().Replacing();     // ✓
```

**Fix:** call `.Go()` on the route. The quick-fix does.

## RASK244

**Two properties are the ends of one range** · Info

An aggregate or entity holds `XFrom` and `XTo` (or `From` and `To`) of `DateOnly`, or of one `Day` type: two properties
for what is one value — the first and the last day of a range — kept in order by hand, and asked "is this day in it?" by
hand at each query.

```csharp
public DateOnly? ValidFrom { get; private set; }   // ℹ RASK244
public DateOnly? ValidTo { get; private set; }
```

**Fix:** hold them as one [`DateRange`](domain.md#ranges-of-days-daterange). It is stored in the same two columns,
`ValidFrom` and `ValidTo`, so no data moves:

```csharp
public DateRange? Valid { get; private set; }

Fueling.Where(f => f.Vehicle.Valid!.Contains(f.At))   // ValidFrom <= day AND day <= ValidTo
```

A pair that is not one range — when a row was made and when it was revoked — can be left alone. A pair of moments is
not asked about.

## RASK245

**A sortable column is given nothing to order by** · Error

A list's order is the page's own: `[QueryParam] public DriverSort Sort { get; set; } = DriverSort.Name;` beside
`[QueryParam] public SortDirection Dir { get; set; }` (no initializer: an absent `?dir=` is `Ascending`, its type's
default — a query parameter is never a required chain step, [RASK095](#rask095)). The table's sortable headings name its members
(`Ui.TableColumn.Sortable(DriverSort.City)`), and `SortBy` says what each orders by. A member it leaves out is a column
the address may name and the list cannot sort by.

```csharp
Driver.SortBy(Sort, Dir, (DriverSort.Name, d => d.Name), (DriverSort.City, d => d.City));   // ⛔ RASK245 — DriverSort.Since
Driver.SortBy(Sort, Dir, (DriverSort.Name, d => d.Name), (DriverSort.City, d => d.City), (DriverSort.Since, d => d.Since));   // ✓
```

Columns handed over as an array are checked as the list is read instead: an `ArgumentException` names the member.

**Fix:** give the member its column, or take it out of the enum.
## RASK260

**Data is read in `Render`** · Error · quick-fix

`Render`, a member of the component `Render` calls, or a lambda it runs in place (`pistols.Select(p => …)`, any LINQ
operator) reads data: a read face (`Driver.Where(…).Page(…)`, `Count()`, `First()`), an aggregate's `Find`, or a call
on a service the component was constructed with — awaited (`store.PageAsync(…)`) or not (`board.StatusOf(id)`).
`Render` runs on every change and must not wait on the database. A `Query` reads once, keeps the rows, reads again when
an aggregate it reads is saved or a value it reads changes, and `Render` shows the rows it has. A service's own state is
saved nowhere, so its query names the event the service publishes when it changes — the message says
`Query(() => …).On<E>()` for one:

```csharp
Ui.TableCell[PumpBoard.Text(board.StatusOf(pistol.Id))]                              // ⛔ RASK260, inside a Select too

private Query<Dictionary<PistolId, PumpBoard.Status>> Statuses =>
    Query(() => board.Statuses()).On<PumpBoardChanged>();                          // ✓
Ui.TableCell[PumpBoard.Text(Statuses.Data?.GetValueOrDefault(pistol.Id) ?? default)]
```

```csharp
protected override Component Render() =>
    Ui.Text($"{Driver.Where(d => d.Active).Count().Result} active");   // ⛔ RASK260

private Query<int> DriverCount => Query(() => Driver.Where(d => d.Active).Count());
protected override Component Render() => Ui.Text($"{DriverCount.Data} active");   // ✓
```

Handlers, `Command(…)` lambdas and lifecycle hooks may read: only what `Render` runs as it renders is asked about.

**Fix:** declare the read as a query and show its `Data` (**quick-fix available** when the read takes no local or
parameter along — the query is declared before the member, named after what it reads).

## RASK261

**A component runs an aggregate's method** · Error · quick-fix

A component calls a method of an aggregate it holds — `driver.Rename(name)`. That changes an object in memory and saves
nothing. Every public method of an aggregate has a generated entry that loads it, asks the roles its `Configure` names,
runs the method and saves, in one transaction.

```csharp
driver.Rename(name);                                       // ⛔ RASK261
await Driver.Rename(driver.Id, driver.Version, name);      // ✓
```

**Fix:** call the entry (**quick-fix available** for a statement of its own in an async method or lambda — the id, the
version when the entry takes one, then the arguments).

An aggregate handed to a lambda to set up before the code that handed it saves it is not one the component holds:
`auth.Register(email, password, (User user) => user.Rename(name))` sets the new user's columns in the same insert, and
is not RASK261.

## RASK262

**A query writes** · Error

A `Query(…)` lambda calls an entry, a generated write (`Create`, `Update`, `Delete`, `Save`) or an aggregate's method. A
query runs when it is first shown and again whenever what it reads changes, so the write would run an unknown number of
times.

```csharp
Query<int> Seen => Query(() => Visit.Create(new VisitInput(Id)));   // ⛔ RASK262
Command Seen => Command(() => Visit.Create(new VisitInput(Id)));    // ✓
```

**Fix:** write in a `Command(…)` or a handler.

## RASK263

**An `On` only reloads a query** · Error · quick-fix

A component's `On(E e)` whose whole body is `X.Reload()` (awaited, returned or not) is the query `X` naming the event it
reads again on. Say it where the query is declared:

```csharp
Query<List<PumpStatus>> Statuses => Query(() => board.Statuses());
void On(PumpBoardChanged e) => Statuses.Reload();                                    // ⛔ RASK263

Query<List<PumpStatus>> Statuses => Query(() => board.Statuses()).On<PumpBoardChanged>();   // ✓
```

`.On<E>(e => …)` takes a filter when only some of the events concern the query.

**Fix:** delete the `On` and append `.On<E>()` to the query (**quick-fix available** when the query is an
expression-bodied property of the same declaration).

## RASK264

**A query or command reads a local** · Error

A `Query(…)` or `Command(…)` lambda reads a local or a parameter of the member it is written in. A query or command is
made once per call site for the component's life, so what it captured keeps the value of the first call. The lambda's
own parameters (`ct`, `id`), what it declares itself, and primary-constructor parameters (`store`, `route`) are fine.

```csharp
Element Row(int id) => Ui.Button("Ship", Command(() => store.Ship(id)));   // ⛔ RASK264: 'id' is Row's parameter

Command<int> Ship => Command((int id) => store.Ship(id));                    // ✓ the id is the command's argument
```

**Fix:** declare it as a property over component state (a field, a `[QueryParam]`), or hand it to the command as its
argument.

## RASK265

**A query listens for what is not an event** · Error

`.On<E>()` on a query names a type that is not an `IEvent`. A query reads again when an event it names is published, and
only `IEvent`s are published — this one would never fire.

```csharp
Query<List<PumpStatus>> Statuses => Query(() => board.Statuses()).On<PumpStatus>();   // ⛔ RASK265
```

**Fix:** name the event that says the data changed — `PumpBoardChanged : IEvent`.

## RASK267

**A row whose `TenantId` is required is written inside `Tenant.None()`** · Error

Inside `Tenant.None()` a new row of a tenant's table keeps a `NULL` `TenantId`: it belongs to no tenant, as an
administrator does ([multi-tenancy.md](multi-tenancy.md#a-row-of-no-tenant-tenantnone)). An aggregate whose `TenantId`
is required — `IsRequired()` in its `Configure`, `[Required]` on the property, or a `TenantId` declared not nullable —
cannot hold that row, so its write is reported where it is made: the factory's entry (`Driver.Create(…)`),
`Driver.Create(driver)` and `driver.Save()`, inside a `using (Tenant.None())` block or after `using var _ =
Tenant.None();`, with no nearer `Tenant.Use(id)` or `Tenant.Across()` between them.

```csharp
public static void Configure(EntityTypeBuilder<Driver> b) => b.Property(d => d.TenantId).IsRequired();

using (Tenant.None())
{
    await Driver.Create("Kovács");   // ⛔ RASK267
}
```

```text
'Driver' is written inside Tenant.None(), which gives a new row no tenant, and its TenantId is required (IsRequired() in its Configure) — open Tenant.Use(id) around the write, or leave TenantId optional when a row of no tenant is one it holds
```

What the build cannot see — a write in a method the block calls, a `Configure` in a class of its own — is refused at
run time with an `InvalidOperationException` saying the same.

**Fix:** open the tenant the row belongs to (`Tenant.Use(id)`), or — when a row of no tenant is one the table holds —
leave `TenantId` optional.

## RASK268

**A page over a list has an address outside the list's** · Error

A page that opens over a list — `[Over<CompaniesPage>]`, an entry's form in a [flyout](forms.md#an-entrys-form-in-a-flyout)
— is drawn with the list under it, and closing it goes back to the list's address. So its address is the list's with
the entry's part after it.

```csharp
[Route("/companies")] public sealed partial class CompaniesPage : Component { … }

[Route("/create"), Over<CompaniesPage>]   // ⛔ RASK268
public sealed partial class CompanyCreate : Component { … }
```

```text
'CompanyCreate' opens over CompaniesPage, but its address '/create' does not start with the list's '/companies' — write it under the list's: '/companies/…'
```

**Fix:** write it under the list's, named after the entry: `[Route("/companies/create"), Over<CompaniesPage>]`.

## RASK269

**Another aggregate's or its child's typed id stored by hand** · Error

Every reference an aggregate or one of its children stores to another aggregate — or to a child of another aggregate
([a child of another aggregate](domain.md#a-child-of-another-aggregate)) — is a `BelongsTo<X>`
([domain.md](domain.md#another-aggregate-belongsto)), never `X`'s typed id. Reported for a stored property of an entity —
public to read, with a setter or `{ get; }`'s own field, not computed, not `[NotMapped]` — whose type is the typed id of
an aggregate or of a child (or its nullable form), whatever the property is called. The entity is the one keyed by that
type: a typed id that keys two entities names none.

```csharp
public sealed class Fueling : Aggregate<FuelingId>
{
    public VehicleId? VehicleId { get; private set; }             // ⛔ RASK269
    public DriverId FilledBy { get; private set; }                // ⛔ RASK269
    public PistolId PistolId { get; private set; }                // ⛔ RASK269: Pistol, a child of Pump
}

public sealed class Fueling : Aggregate<FuelingId>
{
    public BelongsTo<Vehicle>? Vehicle { get; private set; }      // ✓ the column VehicleId, as before
    public BelongsTo<Driver> FilledBy { get; private set; }       // ✓ the column FilledById…
    public BelongsTo<Pistol> Pistol { get; private set; }         // ✓ the column PistolId, to the pump's pistol

    public static void Configure(EntityTypeBuilder<Fueling> b) =>
        b.Property(f => f.FilledBy).HasColumnName("FilledBy");   // …or the column it had
}
```

```text
'Fueling.VehicleId' stores the id of the aggregate 'Vehicle' — store a reference to another aggregate, or to a child of one, as BelongsTo<Vehicle>: declare 'public BelongsTo<Vehicle>? Vehicle { get; private set; }'
'Fueling.PistolId' stores the id of the child entity 'Pistol' — store a reference to another aggregate, or to a child of one, as BelongsTo<Pistol>: declare 'public BelongsTo<Pistol> Pistol { get; private set; }'
```

Not reported for the row's own `Id`, a part of a key of several columns, the tenant's (`IBelongsTo<Tenant>` keeps it), a
child's id of the root that holds it, an aggregate's id of a child it holds itself (each reaches the other already —
[RASK194](#rask194) refuses a `BelongsTo` there), an id inside a value object, a computed, `[NotMapped]`, static or
non-public property, a request, a row or a read face (none is an entity), a parameter or a local.

**Fix:** declare the reference (**quick-fix available**, **Fix all converts a whole app in one pass**) — the
[RASK196](#rask196) quick-fix: the id becomes `public BelongsTo<X>? X { get; private set; }`, `XId = id` becomes `X = id`,
a read `x.X?.Id`, a comparison, an index, a column name and the `HasOne…HasForeignKey` line follow. It is offered for an id
named `{X}Id`, whose reference `X` keeps the very column, its index and its foreign key, so the move is no migration
(`BelongsToMappingDiffTests` compares the two models on SQLite, SQL Server and PostgreSQL). An id of another name (`FilledBy`)
is moved by hand: the reference keeps its column with `b.Property(x => x.FilledBy).HasColumnName("FilledBy")`. An id that
had no relationship configured gains its foreign key and index — a migration that fails on a row naming a missing
aggregate, so look for those first. `LockedBy(n => n.Period, …)` takes the reference as it took the id.

---

## RASK295

**A computed reference cannot be computed by the database** · Error

An expression-bodied getter of type `BelongsTo<T>` or `BelongsTo<T>?` is a reference the database computes: one stored
computed column, `{Name}Id`, written from the getter's body
([a reference the database computes](data.md#a-reference-the-database-computes-an-expression-bodied-belongsto-getter)).
The body is read at compile time, and reported — naming the part — when it holds what no database computes: a method
call, another entity or a navigation, a pattern (`is null`), `?.`, `.Value` off a nullable, a static property, a member
C# computes with no column behind it, a private member, or another computed reference.

```csharp
public BelongsTo<Pistol> Pistol => ModifiedPistol ?? OriginalPistol;                    // ✓ column PistolId
public BelongsTo<Pistol> Pistol => ModifiedPistol is null ? OriginalPistol : ModifiedPistol.Value; // ✗ a pattern, .Value
public BelongsTo<Pistol> Pistol => Pick(ModifiedPistol, OriginalPistol);               // ✗ a method call
```

**Fix:** say it with `??`, `?:` and `== null`, over the row's own mapped members.

## RASK296

**A computed reference declared with `Computed(…)`** · Info · quick-fix

`b.Computed(f => f.CountedAt, f => f.ModifiedPistol ?? f.Pistol)` over a `{ get; private set; }` reference computes it
from the row's other references — which the getter says by itself, in the class, and with the same stored computed
column under the same name, so moving costs no migration.

```csharp
public BelongsTo<Pistol> CountedAt { get; private set; }
b.Computed(f => f.CountedAt, f => f.ModifiedPistol ?? f.Pistol);   // ℹ RASK296

public BelongsTo<Pistol> CountedAt => ModifiedPistol ?? Pistol;     // ✓
```

**Fix:** declare the getter (**quick-fix available**: it rewrites the property and deletes the `Computed(…)` line).

## RASK297

**A query reads a getter whose body no query can hold** · Error

A query reads an expression-bodied getter of an entity as its body ([data.md](data.md#a-getter-in-a-query-is-its-body)):
`Where(f => f.Counts)` is the comparisons `Counts` is written as, on the entity and on its read face. A body that calls
a method of the app, reads a field, tests a pattern, reads through `?.`, formats text or is a block is one no database
runs — the query would fail when it runs, and the read face carries no such getter. Reported where the query reads the
getter (a query of LINQ, EF Core or Rask.Data, a filtered index's `Where` too, and any read of the read face), naming the
getter and the part of its body:

```csharp
public string Display => Format(Plate);                  // an app method
public bool Counts => MergedParentId == null && State == FuelingState.Normal;

Fueling.Where(f => f.Display == "ABC-123");              // ⛔ RASK297: 'Format(Plate)' calls Fueling.Format(), …
Fueling.Where(f => f.Counts);                            // ✓ the two comparisons, in SQL
```

**Fix:** write the body from the row's columns, its children and LINQ over them (`Parts.Sum(p => p.Litres.Value)`,
`Filings.Any(f => f.UnfiledAt == null)`), or read the getter in C# once the rows are loaded. A getter marked
`[NotMapped]` is kept to C# on purpose and is reported too when a query reads it. EF Core's model builder is no query:
`b.Ignore(p => p.FirstDay)`, `b.Property(…)`, `b.HasIndex(…)` name a getter and never run it, and are not reported.

## RASK298

**A catch Rask's reads and writes never reach** · Warning (Error under `<RaskStrict>`) · quick-fix

Rask's `NotFound` derives from `Exception`, not from `KeyNotFoundException`, and Rask's `First()` and `Find(id)` throw it
rather than `InvalidOperationException`. So a `catch (KeyNotFoundException)` around an awaited Rask read or write, or a
`catch (InvalidOperationException)` around an awaited Rask `First` or `Find`, compiles and catches nothing: the missing
row goes on to where Rask answers it by itself ([not there](lifecycle.md#not-there-notfound)) — a page's not-found
page and 404, an endpoint's 404 problem, nothing for a handler, since the row is gone and the page stays.

A Rask read or write is a static member of an aggregate or an entity (the generated `Find`, `Delete`, `Where`, an
operation's entry), a member of an extension block over one, or a member of `Rask.Data` (`First()` on a query,
`Save()`). Only a call the try awaits counts; a lambda or a local function in the try is not looked into. A
`KeyNotFoundException` catch is left alone when the try also reads an indexer (a dictionary's throws it) or calls
`Rask.Auth`; an `InvalidOperationException` catch when the try also calls a Rask `Single`/`SingleOrDefault` (two rows
still throw it) or anything of `System.Linq` or EF Core.

```csharp
try { await Company.Delete(id); Toast.Success("Deleted."); }
catch (KeyNotFoundException) { }                                  // ⚠ RASK298 — never reached

await Company.Delete(id);                                         // ✓ a missing row is answered by Rask
Toast.Success("Deleted.");

try { var order = await Order.Find(id); … }
catch (InvalidOperationException) { Toast.Error("Gone."); }       // ⚠ RASK298

try { var order = await Order.Find(id); … }
catch (NotFound) { Toast.Error("Gone."); }                        // ✓ where the catch's body is the answer

var order = await Order.FindOrDefault(id);                        // ✓ or ask for null, where none is expected
```

**Fix:** delete the catch, or catch `NotFound` (**quick-fix available**: an empty catch is deleted — and the try with
it when nothing else is left of it, its statements kept in place — and a catch with a body catches `NotFound`; Fix all
supported). An exception your own code in the same try throws as `KeyNotFoundException` is the one case it cannot see:
move that call out of the try.

## RASK299

**A row read by its id through a filter** · Info · quick-fix

`Driver.Where(d => d.Id == id).First()`, `(await Driver.Where(d => d.Id == id)).SingleOrDefault()` and
`Driver.FirstOrDefault(d => d.Id == id)` read one row by its id, which the read face says in one call. `Single(id)`
throws `NotFound` naming the id, as `Find(id)` does; `SingleOrDefault(id)` answers null. Reported only where the id is
of the face's own id type (a `DriverId?` is left alone) and the filter is the id alone.

```csharp
var driver = await Driver.Where(d => d.Id == id).First();                    // ℹ RASK299
if ((await Driver.Where(d => d.Id == id)).SingleOrDefault() is not { } row)  // ℹ RASK299

var driver = await Driver.Single(id);                                        // ✓
if (await Driver.SingleOrDefault(id) is not { } row)                         // ✓
```

**Fix:** call `X.Single(id)` / `X.SingleOrDefault(id)` (**quick-fix available**, Fix all supported).

## RASK300

**A read face's id column compared where its navigation says the same** · Info · quick-fix

In a query, a read face's navigation compares with an id as its reference's column — the same word the aggregate's
`BelongsTo` is compared by — so `t.ProviderId == id` reads the same column under a second name. Nothing changes in
SQL; `t.ProviderId == id` keeps working.

```csharp
await Transaction.Where(t => t.ProviderId == id);   // ℹ RASK300
await Transaction.Where(t => t.Provider == id);     // ✓ the same SQL, no join
```

**Fix:** compare the navigation (**quick-fix available**, Fix all supported).

## RASK301

**A query reads `.Value` where the value object says it** · Info · quick-fix

A `Text` searches as itself — `Contains`, `StartsWith`, `EndsWith`, in a query its column's `LIKE` — and a value object
of one value orders as itself. Reported inside a query lambda only, where both forms are the same SQL.

```csharp
await Driver.Where(d => d.Name.Value.Contains(typed)).OrderBy(d => d.Name.Value);   // ℹ RASK301 twice
await Driver.Where(d => d.Name.Contains(typed)).OrderBy(d => d.Name);               // ✓
```

**Fix:** drop the `.Value` (**quick-fix available**, Fix all supported).

## RASK302

**A `HasOne` or `BelongsToThrough` cannot be read** · Error

A [`HasOne<X>`](data.md#the-one-row-that-belongs-here-hasone-and-belongstothrough) reads the one row of `X` whose
reference to the entity a unique index covers alone — `HasIndex(c => c.File).IsUnique()`,
`[Index(nameof(FileId), IsUnique = true)]` or the dependent end of a one-to-one. A `BelongsToThrough<X, Via>` reads `X`
through `Via`, which holds a reference to the entity and one to `X` (or is a child of `X`). The build refuses one it
cannot read:

- a `HasOne` whose target holds no such uniquely indexed reference, or two;
- a `BelongsToThrough` whose link holds no reference to the entity and to the target, or two pairs;
- either declared with a setter — nothing writes it — or named like a member the read face already has;
- a path whose rows the entity's read face has no collection of ([RASK108](#rask108)).

```csharp
public sealed class TransactionFile : Aggregate<TransactionFileId> { public HasOne<TransactionFileContent> Content { get; } }
// ❌ RASK302 while TransactionFileContent's reference to the file is not unique:
b.HasIndex(c => c.File);
// ✓
b.HasIndex(c => c.File).IsUnique();
```

**Fix:** index the reference unique (one row at most may name the entity), read it through a link with
`BelongsToThrough<X, Via>`, keep one reference where there are two, or declare it `{ get; }`.

## RASK303

**A `Configure` line something else says** · Warning · quick-fix

A column's default is the property's own C# initializer, and Rask's built-in sentences are the only wording of a refused
delete or a missing reference ([data.md](data.md#defaults-in-the-initializer-sentences-from-the-names)). So a
`Configure` line that sets a default (`b.Default(…)`) or words a sentence (`b.WhenReferenced("…")`,
`b.WhenMissing("…")`) says nothing the model needs: those methods are gone from the public API, and the line is
reported from syntax, since it no longer binds (the app sees CS1061 until the fix runs).

```csharp
b.Default(x => x.Limit, 10000);                                  // ⚠ RASK303
b.Default(x => x.At, () => Clock.Now);                           // ⚠ RASK303
b.WhenReferenced("The tank is still in use.");                   // ⚠ RASK303
b.Reference(x => x.Station).WhenMissing("No such station.");     // ⚠ RASK303

public Limit Limit { get; private set; } = 10000;                // ✓ the fix writes this
public DateTime At { get; private set; } = Clock.Now.UtcDateTime;
```

**Fix:** (**quick-fix available**) `b.Default(x => x.Limit, 10000);` becomes `= 10000;` on the property and the line
goes (a `() => Clock.Now` lambda on a `DateTime` becomes `= Clock.Now.UtcDateTime`). The fix writes only an initializer
that compiles under the analyzers: C#'s own default (`false`, `0`, `null`, `default`) is just deleted (an initializer
would be CA1805), a value-object property gets none (it would be [RASK150](#rask150)'s placeholder — its factory sets
it), and a value of a type the property cannot hold is deleted too, for you to set in the factory; the warning's
message says which. `b.WhenReferenced("…");`, `b.WhenMissing("…");` and a
`….WhenMissing("…")` in a chain are deleted — the whole line when nothing is left, else just the call. **Fix all** does a
whole document, project or solution. A refused delete then says the two types' names, a missing reference
"No such tank.".

## RASK304

**An initializer the database cannot default to** · Info

The model generator turns a property's initializer into the column's default when the database can say it: a constant,
a value object's `Create(constants)` / `new VO(constants)`, an implicit conversion from a constant count, `Clock.Now`.
C#'s own nothing (`0`, `false`, `""`, `null`, the enum value `0`) gives no default and needs none. Any other initializer
— a method call, another member, a `new` list — is C#-only: the entity starts with it, the column has none. This info says
so, so a default somebody expected in the database is not assumed.

```csharp
public TankCapacity Size { get; private set; } = TankCapacity.Create(10000);   // column DEFAULT 10000
public string Code { get; private set; } = Guid.NewGuid().ToString("N");        // ℹ RASK304: C#-only
```

**Fix:** nothing to fix when C# alone should start the row that way. To give the column a default as well, use one the
database can say, or `b.StoredDefault(x => x.M, stored)` for a value the value object refuses. No quick-fix.

## RASK308

**A read face's navigation compared with the default id** · Error · quick-fix

A read face's navigation compares with an id as the row that id names (`t.Provider == id`), so `t.Provider == default`
asks for the row whose id is the default — never for "no provider". No row is `null`.

```csharp
await Transaction.Where(t => t.Provider == default);   // ⛔ RASK308
await Transaction.Where(t => t.Provider == null);      // ✓ no provider
```

**Fix:** compare with `null` (**quick-fix available**).

## RASK309

**A child list is written by hand** · Error

Only `base.Update(draft)` — the body of `public void Update(UpdateRequest r) => base.Update(r);` — writes a whole list of
children. It takes them as rows of a `{Child}Row`: a row whose `Id` is a child's writes that child, a row with none adds
one, a child no row names goes — the same in every app. A copy of it written by hand is a second rule that drifts, so
this is refused: a member that holds children (`HasMany<X>`, a `List<X>` of child entities) assigned in a method, and
the mapping's own list write (`GeneratedModelWrites.Children`, `Links`) called from hand-written code. Starting
the children — a property's initializer, a constructor, an object initializer of a new aggregate — writes no list over,
and the aggregate's own verbs `Add` and `Remove` change one child at a time and stay — for a member held as an array,
the list it held with one child added or let go (`Spares = [.. Spares, part]`, `Spares = [.. Spares.Where(p => p != part)]`).

```csharp
public sealed partial class Supply : Aggregate<SupplyId>
{
    public void Update(UpdateRequest r) => base.Update(r);   // ✓ the one write of a whole child list

    public HasMany<SupplyPart> Parts { get; } = [];
    public List<SupplyPart> Spares { get; private set; } = [];

    public void Change(List<SupplyPartRow> rows) =>
        Spares = rows.Select(SupplyPart.For).ToList();       // ✗ RASK309
    public void Spare(SupplyPart part) => Parts.Add(part);   // ✓ one child, the aggregate's own verb
}

await Supply.Update(id, version, new() { …, Parts = [new() { …, Id = kept }, new() { … }] });   // ✓
```

**Fix:** open `Update` with `public void Update(UpdateRequest r) => base.Update(r);` and leave the list to Rask — its
rows name each child by `Id` — or change the children one at a time with the aggregate's `Add` and `Remove`.

## RASK316

**A query reads a member of a code** · Error

A code — a record deriving from `Rask.Values.Code` or `Code<TValue>` ([a fixed set in code](domain.md#a-fixed-set-in-code-code))
— is stored as its value alone. Its `Name`, its `Code`, whether it is retired and any data the record carries live in
the code, so no database compares, orders or selects by them. Reported for a member of a code read inside a lambda
that becomes an expression tree: a LINQ query, Rask's or EF Core's. A lambda over rows already read is a delegate and is
left alone, and so is one handed to a method of the `Rask` namespace (the kit's columns and bound controls), which names a member rather than querying it.

```csharp
Invoice.Where(i => i.Open).OrderBy(i => i.FuelType.Name);            // ⛔ RASK316 — names live in code
Invoice.Where(i => i.FuelType == FuelType.Diesel);                   // ✓ the code itself is its column
Invoice.Where(i => kinds.Contains(i.Kind)).OrderBy(i => i.FuelType); // ✓

var rows = await Invoice.Where(i => i.Open).ToListAsync();
rows.OrderBy(i => i.FuelType.Name);                                  // ✓ in memory
```

**Fix:** compare or order by the code itself, or read the rows and use the member in memory.

## RASK317

**A code is not declared as Rask writes one** · Error

A record deriving from `Rask.Values.Code` or `Code<TValue>` gets `All`, `Every`, `Create`, `Name` and its equality
generated into it, so it must be `sealed partial` (and so must every type it is nested in); it is the set of values
itself, so it derives from `Code` or `Code<TValue>` directly and is not generic; and its values are stored as a
`string`, an `int`, a `long`, a `short` or a `byte`.

```csharp
public partial record Kind : Code<string> { … }                   // ⛔ RASK317 — not sealed
public sealed partial record Rate : Code<decimal> { … }           // ⛔ RASK317 — no decimal column of codes
public sealed partial record Kind : Code<string> { … }            // ✓
```

**Fix:** declare it `sealed partial`, directly from `Code` or `Code<TValue>` of one of those types.

## RASK318

**Two values of a code are stored as the same value** · Error

A column holds a code's stored value and a read finds the value by it, so two statics stored as the same value would
read back as one of them. Reported where the second static's initializer names the same literal as an earlier one.

```csharp
public static readonly Fuel Diesel = new(1, "D");
public static readonly Fuel Petrol = new(1, "P");                 // ⛔ RASK318 — both stored as 1
```

**Fix:** give each value a stored value of its own. A value no longer used is kept and marked `[Retired]`, never
reused: rows stored with it still read as it.

## RASK319

**A `HasMany` of another aggregate** · Error

`HasMany<X>` lists the aggregate's own parts: loaded, saved and deleted with it. An `X` that is an
`Aggregate<TId>` has its own version, its own rules and its own writes, so it is never a part of another
([Aggregate boundaries](domain.md#aggregate-boundaries)).

```csharp
public sealed class TransactionFile : Aggregate<TransactionFileId>
{
    public HasMany<Transaction> Transactions { get; } = [];   // ✗ RASK319: Transaction is its own aggregate
}

public sealed class Transaction : Aggregate<TransactionId>
{
    public BelongsTo<TransactionFile>? File { get; private set; }   // ✓ the side that belongs holds the key
}

await Transaction.Where(t => t.File == fileId).Count();   // ✓ the file's transactions, read as a query
```

**Fix:** reference it with `BelongsTo<X>` on the side that belongs, and read the other way as a query. Where `X` really
is a part, derive it from `Entity<TId>`. For many of another aggregate, keep a link row as a part that holds its key.

## RASK323

**A unique value's or exclusive range's type arguments do not say its key** · Error

A value object saying `Unique<…>` of itself is unique within what its type arguments name (none: every tenant): the tenant (`Tenant`, the type the aggregate's `IBelongsTo<Tenant>` names, or any `ITenant`),
and an aggregate the row belongs to or refers to — its one `BelongsTo<X>`, its parent, or its `XId`. Reported when:

- the value is not one column — a value object of several values, a `Moment`, an entity;
- a type argument is neither the tenant nor an aggregate the row names;
- the row names the aggregate twice (`BelongsTo<Provider> Seller` and `BelongsTo<Provider> Buyer`), so the key is
  ambiguous — or not at all.

```csharp
public sealed class Invoice : Aggregate<InvoiceId>, IBelongsTo<Tenant>
{
    public BelongsTo<Provider> Seller { get; private set; }
    public BelongsTo<Provider> Buyer { get; private set; }
    public InvoiceNumber Number { get; private set; }   // ❌ RASK323: InvoiceNumber says Unique<Provider, Tenant>, the row names two Providers
}

public sealed partial record InvoiceNumber(string Value) : Text(Value), Unique<Provider, Tenant>;
```

**Fix:** name what the row holds once, or declare the index in `Configure` when the key is not one the type can say.

The same holds for a range saying `Exclusive<…>` (up to four arguments): the tenant, an aggregate the row references or a
child's parent, or a value type the row holds in exactly one property. Reported when the type is not a range (a record
deriving from `Range`, or a `DateRange`), an argument is a type the row neither belongs to, references nor holds once, or
the row holds it twice:

```csharp
public sealed partial record ChipPeriod(DateTime From, DateTime? To) : Range(From, To), Exclusive<ChipCode, Tenant>;

public sealed class Chip : Aggregate<ChipId>, IBelongsTo<Tenant>
{
    public ChipCode Code { get; private set; }
    public ChipCode Replaces { get; private set; }     // ❌ RASK323: ChipCode is held twice
    public ChipPeriod Period { get; private set; }
}
```

**Fix:** hold the value once, or name an aggregate the row references instead.

## RASK324

**A unique value's or exclusive range's condition is no index filter** · Error

A value object's `UniqueWhen<TEntity>.When` becomes the unique index's filter, which every database holds only as the
row's own columns compared with constants, joined by `&&`. A method call, a `||`, or a value read from outside the row —
a static property such as `DateTime.UtcNow` among them — is none:

```csharp
public sealed partial record LiveCompany(int Value) : Integer(Value), Unique<Tenant>, UniqueWhen<QueuedFile>
{
    public static Expression<Func<QueuedFile, bool>> When =>
        p => p.Api == QueuedFile.Distribution && p.State == QueuedFileState.Waiting;          // ✓
}

public static Expression<Func<QueuedFile, bool>> When => p => p.Created > DateTime.UtcNow;   // ❌ RASK324
public static Expression<Func<QueuedFile, bool>> When => p => p.State == Waiting || p.State == Running;   // ❌ RASK324
```

**Fix:** say the condition as columns and constants: a stored flag the row keeps, an enum compared with `==` / `!=`.

An exclusive range's `ExclusiveWhen<TEntity>.When` is read the same way — the row's columns against constants, joined by `&&`:

```csharp
public sealed partial record ChipPeriod(DateTime From, DateTime? To) : Range(From, To),
    Exclusive<ChipCode, Tenant>, ExclusiveWhen<Chip>
{
    public static Expression<Func<Chip, bool>> When => c => c.DriverId != null;                 // ✓
    // public static Expression<Func<Chip, bool>> When => c => c.Since > DateTime.UtcNow;       // ❌ RASK324
}
```

## RASK325

**A unique index is declared through the builder** · Warning · quick-fix

A unique index on an aggregate or one of its children declared with EF Core's `HasIndex(…).IsUnique()`. The value object
of the property it is over says it, `Unique<…>`: Rask then makes the index over the tenant, the parent and the references its type arguments
name, and a save that breaks it is refused under the field, in the reader's language, with a sentence made of the
`[Display]` names ("Ilyen néven már létezik tartály.") — where the builder's index says the provider's error.

```csharp
public DriverName Name { get; private set; }
b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();   // ⚠ RASK325
```

**Fix:** say `Unique<…>` on the value object (**quick-fix available** for an index over one property, and the tenant,
holding the app's own one-value value object: it adds `Unique<Tenant>`, or `Unique` for an index without the tenant,
and deletes the line):

```csharp
public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 60), Unique<Tenant>;   // ✓ the line is gone
```

A property of a plain type (`string`, `int`) cannot be unique: hold it in a value object that says `Unique`. The
message says so, and no fix is offered.

Rask's own plumbing tables (a queue, a session) are filled by no reader: their builder indexes are not flagged. An app's
table cannot say it is plumbing ([RASK365](#rask365)).

It fires only where a `Unique<…>` form says the same index: one value of the row, and beside it at most the tenant and
one key to each other aggregate (`b.HasIndex(x => new { x.Provider, x.Number })` → `Unique<Provider>` on `Number`'s
value object, said with no fix). An index no one property says stays EF's own and is not flagged
([domain.md](domain.md)): two or more values of the row (a record kept once over twelve columns, two values of one value
object), two keys to the same aggregate, or a reference alone (a one-to-one `HasIndex(t => t.Vehicle).IsUnique()`).

It does not fire where `Unique<…>` on the type would say more than the index: when another property holds the same value
object or typed id — another entity's (a VIN the tachograph rows hold too, a period id many rows hold) or a second one of
the same entity — since the type's `Unique<…>` would index every property that holds it; and on a filtered index
(`HasFilter(…)` or `.Where(…)`, before `IsUnique()` or after it), which is unique among some rows only. Both stay EF Core's
own, refused in the app's words with `.Refused(…)`.

The column, its type and its converter stay as they were; only the index's name and its filter (a null never clashes)
may change in the next migration. An index over several properties of the row is written as the property holding the
key's last part: `Unique<Provider, Country, Tenant>` on `Number`.

## RASK327

**A unique value's or exclusive range's condition or refusal reads another entity** · Error

A value object saying `UniqueWhen<TEntity>` is unique among the rows its `When` keeps, which are `TEntity`'s. Held by
any other entity (its `When` reads another entity than the one holding it), its index would have no filter to read:

```csharp
public sealed partial record LiveCompany(int Value) : Integer(Value), Unique<Tenant>, UniqueWhen<QueuedFile> { … }

public sealed class Upload : Aggregate<UploadId>, IBelongsTo<Tenant>
{
    public LiveCompany Company { get; private set; }   // ❌ RASK327: LiveCompany's When reads QueuedFile
}
```

**Fix:** hold it on `TEntity` only, or give the other entity a value object of its own.

An `ExclusiveWhen<TEntity>` range held by another entity is the same error:

```csharp
public sealed partial record ChipPeriod(DateTime From, DateTime? To) : Range(From, To), Exclusive<ChipCode>, ExclusiveWhen<Chip> { … }

public sealed class Badge : Aggregate<BadgeId>
{
    public ChipPeriod Period { get; private set; }   // ❌ RASK327: ChipPeriod's When reads Chip
}
```

A `UniqueRefused<THolder>` value is refused with a sentence of the row that holds it, handed as `THolder` — the read face
of the entity holding the value. Held by any other entity, the row it clashes with is another type:

```csharp
public sealed partial record TaxpayerVatNumber(string Value) : Text(Value), Unique<Tenant>, UniqueRefused<CompanyRead> { … }

public sealed class Partner : Aggregate<PartnerId>, IBelongsTo<Tenant>
{
    public TaxpayerVatNumber VatNumber { get; private set; }   // ❌ RASK327: Refused takes CompanyRead, the row is a PartnerRead
}
```

## RASK320

**An entity is the part of more than one parent** · Error

An entity has no identity outside its aggregate: its one parent loads, saves and deletes it. Two parents listing the same
entity type make one row the part of two aggregates, each saving it on its own version. Reported at each parent, as the
build ends (the editor's live analysis may not show it).

```csharp
public sealed class Driver : Aggregate<DriverId>  { public HasMany<Chip> Chips { get; } = []; }   // ✗ RASK320
public sealed class Vehicle : Aggregate<VehicleId> { public HasMany<Chip> Chips { get; } = []; }   // ✗ RASK320
```

**Fix: split the type — one child type per parent.** Rows that each have one parent are two kinds of row that happen to
look alike: give each parent its own child type.

```csharp
public sealed class Driver : Aggregate<DriverId>   { public HasMany<DriverChip> Chips { get; } = []; }    // ✓ one parent
public sealed class Vehicle : Aggregate<VehicleId> { public HasMany<VehicleChip> Chips { get; } = []; }   // ✓ one parent
```

A rule that spans the parents (a chip is held by one holder at a time) is not a reason to share the type: give each
child the range saying `Exclusive<ChipCode, Tenant>` ([Non-overlapping ranges](data.md#non-overlapping-ranges)).

**Or build the aggregate around the invariant** — for a row that is genuinely shared. What the two parents shared is a
thing of its own — the chip, its code unique in the tenant — so it becomes the aggregate, and who holds it becomes its
part, naming the others by key:

```csharp
public sealed class Chip : Aggregate<ChipId, Tenant>
{
    public HasMany<ChipHolding> Holdings { get; } = [];   // ✓ one parent: the chip
}

public sealed class ChipHolding : Entity<ChipHoldingId>
{
    public BelongsTo<Driver>? Driver { get; private set; }     // ✓ across the border: the key only
    public BelongsTo<Vehicle>? Vehicle { get; private set; }
}
```

## RASK321

**A delete cascades across aggregates** · Error

`OnDelete(DeleteBehavior.Cascade)` or `OnDelete(DeleteBehavior.ClientCascade)` on a relationship whose two ends belong to
two aggregates — `b.Reference(x => x.Y)`, `b.HasOne<Y>().WithMany()`, `b.HasMany(…).WithOne()` — deletes another
aggregate's rows behind its back: none of its rules are asked, none of its events raised, its version not checked. Inside
one aggregate the cascade stays: it is how the parts go with their root. An entity's aggregate is the one whose
`HasMany`/`HasOne` holds it; one no part holds is left alone. Reported as the build ends.

```csharp
public sealed class GasRefundClaim : Entity<GasRefundClaimId>   // a part of GasRefund
{
    public BelongsTo<Transaction> Transaction { get; private set; }

    public static void Configure(EntityTypeBuilder<GasRefundClaim> b) =>
        b.Reference(c => c.Transaction).OnDelete(DeleteBehavior.Cascade);   // ✗ RASK321: GasRefund → Transaction
}
```

**Fix:** drop the `OnDelete(…)`. Across aggregates every reference refuses the delete while it names the row — a
**non-null** one and a **nullable** one alike (`NoAction`, Rask's default for every reference that is no part) — and the
refusal is an `InUse` in Rask's own sentence naming who uses it: *The transaction cannot be deleted: a gas refund refers
to it. Delete or change that gas refund first.* A nullable reference may say instead that it lets go:
`b.Reference(c => c.Transaction).ClearsOnDelete()` — the delete then sets it to null on every row that names it, in the
same save, and each aggregate it changed raises its `XUpdated` as an update of its own would. On a non-null reference
that is [RASK363](#rask363).

## RASK322

**A static method of one aggregate writes another** · Error

Bulk work lives as a static method of the aggregate it changes — `Fueling.RematchFor(code, from) => Where(…).ForEach(f =>
f.Rematch())` — so a static method declared on an aggregate writes only that type
([aggregate boundaries](domain.md#aggregate-boundaries)). Reported inside such a method: a call of another aggregate's
factory or entry (`Chip.Create(…)`, `Chip.Update(…)`, `Chip.Delete(id)`, `Chip.Rematch(id)`, `Chip.Import(…)`), of an
operation on one it holds (`chip.Rematch()`, `chip.Save()`, `chip.Delete()`), and a `ForEach` over another aggregate's
rows. Reading it (`Where`, `Find`, `Count`, a property) and raising or publishing an event are not writes.

```csharp
public sealed class Fueling : Aggregate<FuelingId>
{
    public static Task RematchFor(ChipCode code, Day from) =>
        Where(f => f.Chip == code && f.Day >= from).ForEach(f => f.Rematch());   // ✓ Fuelings only

    public static async Task HandOver(ChipId chip, DriverId driver)
    {
        var found = await Chip.Find(chip);
        found.HandTo(driver);                                                      // ✗ RASK322
        await found.Save();                                                        // ✗ RASK322
    }
}
```

The message: *A Fueling static method writes only Fuelings; change a Chip through its own method or an event.*

**Fix:** move the write to a static method of `Chip` (`Chip.HandOver(chip, driver)`), and let the fuelings follow from
the event it raises — a handler on `Fueling` that calls `Fueling.RematchFor(…)`.

## RASK331

**A component is handed a `DbContext`** · Error, on every host

A component's constructor takes a `DbContext` or an `IDbContextFactory<T>`. A component runs where its page runs, and a
page that moves to the browser ([render modes](render-modes.md#render-modes)) cannot take a database connection along.
A read goes in a `Query` over the read face, a write through an entry or a service's method — both run on the server in
every mode. Unlike the other readiness rules this one is an Error whatever `<RaskRender>` says.

```csharp
public sealed partial class PumpsPage(IDbContextFactory<TaDomain> contexts) : Component   // ⛔ RASK331
{
    private Query<Shown> Listed => Query(async () => await PumpStore.History(contexts, …));
}

public sealed partial class PumpsPage(PumpStore store) : Component                         // ✓ the service opens the context
{
    private Query<Shown> Listed => Query(() => store.History(…));
}
```

**Fix:** read through the read face in a `Query`, or move the work into a service the component is handed (its methods
run on the server) or an entry.

## RASK332

**A component resolves a server-only service** · Info under `server` · Error under `wasm`, `auto` · quick-fix

`Current.Service<T>()` in a component's code resolves a [server-only](render-modes.md#server-only-code) service — one
that holds a `DbContext`, a socket, … — where the component runs. A service the component is handed in its constructor
is a stub in the browser, and every call on it runs on the server; `Current.Service<T>()` has nothing to give there.

```csharp
public Task Ping(PumpId id) => Current.Service<PumpTalk>().AtPump(id);   // ⛔ RASK332

public sealed partial class Pumps(PumpTalk talk) : Component            // ✓
{
    public Task Ping(PumpId id) => talk.AtPump(id);
}
```

**Fix:** take the service as a constructor parameter (**quick-fix available** — the primary constructor gains it, or
the one already there of that type is used; withheld for a `DbContext`, which is RASK331, where a constructor is
written out, and off the render path: only a call in `Render`, or in a member of the component `Render` calls
synchronously, is moved. A handler (sync or async), a hook, a lambda, a local function or an initializer may resolve on
purpose each time it runs, and moving it would change its scope silently; the diagnostic stays there).

## RASK333

**A component holds the service container** · Info under `server` · Error under `wasm`, `auto`

An `IServiceProvider` (or `IServiceScopeFactory`, `IServiceScope`, `IKeyedServiceProvider`) is a component's constructor
parameter, field, property or local, or is passed to a call in a component. The browser has its own container, which
holds none of the server's services, so code that resolves from a container it was handed cannot move there.

```csharp
public sealed partial class LoaderPage(IServiceProvider services) : Component    // ⛔ RASK333
{
    private Task Load(Stream file) => Loader.Run(services, file);                 // ⛔ RASK333
}

public sealed partial class LoaderPage(LoaderService loader) : Component        // ✓
{
    private Task Load(Stream file) => loader.Run(file);
}
```

**Fix:** take the services it resolves as constructor parameters.

## RASK334

**A frozen call takes a value that cannot travel** · Info under `server` · Error under `wasm`, `auto`

A lambda in a component that reaches the server — a read, an entry, a call on a service the component was handed, a
server-only type — is **frozen**: in the browser it is sent to the server and run there, with the values it takes from
where it is written. One of those values has no wire shape: a server-only type, an interface, a stream, a task, a
dictionary keyed by anything but a string. The message names it.

```csharp
Ui.Button("Refund").OnClick(async () => await refunds.Run(rows))   // ⛔ RASK334: 'rows' (IRefundRows)
Ui.Button("Refund").OnClick(async () => await refunds.Run(ids))    // ✓ List<RefundId>
```

A lambda that reaches nothing on the server, one that runs in place (`pumps.Select(p => …)`), and a `Query`/`Command`
lambda (RASK264's) are not frozen calls.

**Fix:** pass what the server needs — an id, a value, a record of values.

## RASK335

**A frozen call takes a delegate** · Info under `server` · Error under `wasm`, `auto`

A frozen lambda (see RASK334) takes a delegate along — a `Func`, an `Action`, any delegate. A delegate is code the
browser holds, and the server cannot run it. A local the lambda **changes** is fine: it is copied back after the call.

```csharp
Task Ask(PumpId pump, Func<string, bool> answered) =>
    Ui.Button("Ask").OnClick(async () => await talk.Ask(pump, answered));          // ⛔ RASK335: 'answered'

Task Ask(PumpId pump, PumpQuestion question) =>
    Ui.Button("Ask").OnClick(async () => await talk.Ask(pump, question));          // ✓ the choice as a value
```

**Fix:** hand the server the value the delegate would decide on — a record, an enum.

## RASK336

**A component field cannot move with the page** · Error under `auto` · not reported otherwise · quick-fix

Under `<RaskRender>auto</RaskRender>` a live page moves into the browser once it is idle, and its fields go with it. A
field written in the component has no [wire shape](render-modes.md#server-only-code) — a service, a task, a delegate, a
`CancellationTokenSource`, an interface — or belongs to the page it was made on: an `EditContext`, an `ElementRef`. What
travels is what the wire shapes say travels, and nothing else. Carried their own way and not asked about: a query or
command field, a field holding a service the component was handed in its constructor, and a read-only field built only
from the constructor's parameters (in its initializer or in the constructor) — the switch hands those again, and the
constructor builds the field again.

```csharp
private IRefundRows? _rows;                                  // ⛔ RASK336
private List<RefundRow> _rows = [];                          // ✓
private readonly InvoiceAttachment _attachment = new(uploads);   // ✓ uploads is a constructor parameter
```

**Fix:** hold a value with a wire shape, or read what it holds in a `Query`. A field built only from constructor
parameters that is not `readonly` gets a **quick-fix** making it `readonly`, offered when nothing but its initializer and
the constructors assign it (not in a lambda there either), and not for a `volatile` or `required` field or a declaration
of several fields.

## RASK337

**A form is over its entry's request** · Error · quick-fix

`Form.For(Driver.Create)` and `Form.For(Driver.Update, id)` hid the request they saved, and `Driver.Editor(…)` hid the two
pages it opened. They are gone, and this says what is written in their place beside the compiler's own error, which only says
that `For` or `Editor` does not exist.

```csharp
Form.For(Driver.Create)[f => [Ui.Field.Bind(() => f.Name)]]                    // ⛔ RASK337

private readonly Driver.CreateRequest Model = new();                           // ✓
Ui.Form.Model(Model).OnSubmit(r => Driver.Create(r))[f => [Ui.Field.Bind(() => f.Name)]]

private Query<Driver.UpdateRequest> Model => Query(() => Driver.UpdateRequest.Of(Id));   // ✓ an update, or a step
Ui.Form.Model(Model).OnSubmit(r => Driver.Update(Id, r))[f => [Ui.Field.Bind(() => f.Name)]]
```

**Fix:** the quick-fix writes the request the form is over and the submit that hands it to the entry, where the page can
hold it: a `Form.For` in a component's own member, over an id that is a member too. Where it cannot — an id handed to a
method, a `.Starting(…)` — the message shows what to write. An editor's two forms are pages over the list, which are yours to
name:

```csharp
[Route("/drivers/create"), Over<DriversPage>]        // was /drivers/new
[Route("/drivers/{Id}/update"), Over<DriversPage>]   // was /drivers/{id}/edit
```

An aggregate that is not `partial` has no request: make it `partial`. See
[an entry's form in a flyout](forms.md#an-entrys-form-in-a-flyout) and
[what each part became](upgrading.md#data).

## RASK350

**An `[OffThread]` method is taken as a delegate** · Warning

An [`[OffThread]`](cqrs.md#off-the-pages-thread--offthread) method leaves the page's thread through an interceptor
the build writes around each **call**. A method group is not a call: the delegate is invoked later, where no
interceptor reaches, so the method runs on whatever thread invokes it — in a browser the page's own, which it then
holds.

```csharp
Func<Task<string>> read = Workbooks.Ping;            // ✗ RASK350 — runs on the page's thread when invoked
Ui.Button.OnClick(Workbooks.Refresh)["Refresh"];     // ✗ RASK350

Func<Task<string>> read = () => Workbooks.Ping();    // ✓ the call inside the lambda is intercepted
```

**Fix:** call the method inside a lambda. `nameof(Workbooks.Ping)` is no delegate and says nothing.

## RASK365

**A retired storage marker: the property is the declaration** · Error · quick-fix (Info for a stamp's setter)

No marker interface says what a table stores any more:

- **`IVersioned`** — every aggregate has a `Version` concurrency token. A migration adds it to a table that had none, its
  rows starting at 1, as a new row does. An entry comes checked — `X.Rename(id, version, …)`, what a form calls — and
  unchecked — `X.Rename(id, …)`, for a job or a handler, which saves the aggregate as it now stands.
- **`IHasTimestamps`, `IHasCreatedAt`, `IHasUpdatedAt`** — a declared `public Moment CreatedAt { get; }` /
  `public Moment UpdatedAt { get; }` is the column, and Rask stamps it on save: `CreatedAt` when the row is added,
  `UpdatedAt` whenever a save changes it. Nothing is inherited from `Entity<TId>` any more. Any accessibility works; a
  private or protected stamp is stamped all the same, and is on no read face.
- **`IInfrastructure`** — Rask knows its own plumbing tables (outbox, jobs, mail, sessions, passkeys, stored files,
  cache, push subscribers). A table of the app's that is truly plumbing is not an aggregate, so it needs no marker.

The interfaces are gone from Rask.Data (`IInfrastructure` is internal to it), so the name binds to nothing — CS0246
(CS0122) beside this — and is matched as written; an app's own interface of the same name is left alone.

```csharp
public sealed class Product : Aggregate<ProductId>, IHasTimestamps, IVersioned            // ⛔ RASK365 (twice)

public sealed class Product : Aggregate<ProductId>                                         // ✓
{
    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }
}
```

A stamp declared with a setter is a suggestion (Info): Rask alone writes a stamp, through its backing field, so nothing
else should be able to.

```csharp
public Moment CreatedAt { get; private set; }   // ℹ RASK365
public Moment CreatedAt { get; }                // ✓
```

**Fix:** **quick-fix available** — takes the marker off, declares the stamps a timestamp marker asked for where the
class has none (named `Moment`, or `Rask.Values.Moment` in a file with no `using Rask.Values;`), and takes a
stamp's setter off; **Fix all** does a document, a project or the solution.

## RASK363

**`ClearsOnDelete()` on a reference that cannot be empty** · Error

`b.Reference(x => x.Y).ClearsOnDelete()` sets the reference to null when the row it names is deleted, so it is only for
a reference that may be empty, `BelongsTo<Y>?`. On a required `BelongsTo<Y>` there is nothing to clear it to. The model
refuses the line as it is built too, with the same words.

```csharp
public sealed class Fueling : Aggregate<FuelingId>
{
    public BelongsTo<Vehicle> Vehicle { get; private set; }
    public BelongsTo<Pump>? Pump { get; private set; }

    public static void Configure(EntityTypeBuilder<Fueling> b)
    {
        b.Reference(f => f.Vehicle).ClearsOnDelete();   // ✗ RASK363
        b.Reference(f => f.Pump).ClearsOnDelete();      // ✓ a pump's delete clears it, each fueling raises FuelingUpdated
    }
}
```

The message: *'f.Vehicle' cannot be empty, so a delete has nothing to clear it to — declare it BelongsTo<Vehicle>?,
or drop ClearsOnDelete() and let the delete be refused while it is named.*

**Fix:** declare the reference nullable when a fueling may outlive its vehicle, or drop `ClearsOnDelete()`: the vehicle's
delete is then refused while a fueling names it, in Rask's sentence naming who uses it.

## RASK368

**`Timestamp` is `Moment` now** · Error · quick-fix

Rask held its own times — `CreatedAt`, `UpdatedAt`, `DeletedAt`, a job's `RunAt`, a session's `ExpiresAt` — as a
`Timestamp`, a `Moment` of its own. There is one instant type now: [`Moment`](domain.md#moment-and-day), held as it is and still
derived from with rules of an app's own. It has the same members (`Now`, `At`, `Create`, `Parse`, `FromLocal`, `Utc`, …),
its column is the same UTC instant on every database and its wire the same ISO 8601 text, so a model that held a
`Timestamp` migrates to nothing. The name is not "Timestamp" because SQL Server's `timestamp` is a row version and
Postgres's `timestamp` is a wall-clock time without a zone.

```csharp
public Timestamp CreatedAt { get; }          // ✗ RASK368
var due = Timestamp.Now;                     // ✗ RASK368

public Moment CreatedAt { get; }             // ✓
var due = Moment.Now;                        // ✓
```

**Fix:** the quick-fix writes `Moment` in place of `Timestamp`; Fix all does a whole document, project or solution.
An app's own type named `Timestamp`, and a member named so (`entry.Timestamp`), are left alone.

## RASK362

**`Ui.AppFrame` is retired** · Error

`Ui.AppFrame` drew an app's frame in one line — the menu, breadcrumbs written from it, a sign-out that asked first. It was
the kit's own, not one of Flux UI's components, and is gone: an app lays its frame out of Flux's parts, as Flux's sidebar
layout does. The name binds to nothing (CS0117); RASK362 stands beside it and says what to write instead.

```text
Ui.AppFrame.Brand("PPTA").User(name).SignOut("/kilepes")[nav, Outlet]          // ✗ RASK362 — the kit no longer has it
```

```csharp
Div.Class("min-h-screen bg-white dark:bg-zinc-800")[                            // ✓ the recipe
    Ui.Sidebar.Sticky(true).Collapsible(Ui.SidebarCollapsible.Mobile)[
        Ui.SidebarHeader[Ui.SidebarBrand.Name("PPTA").Href(Routes.HomePage()), Ui.SidebarCollapse.Class("lg:hidden")],
        nav,
        Ui.SidebarSpacer,
        Ui.Dropdown.Position(Ui.DropdownPosition.Top).Align(Ui.DropdownAlign.Start)[
            Ui.SidebarProfile.Name(Current.Principal?.Identity?.Name),
            Ui.Menu[Ui.MenuItem.Icon(Ui.IconName.ArrowRightStartOnRectangle).OnClick(() => User.SignOut())["Kijelentkezés"]]
        ]
    ],
    Ui.Header.Class("lg:hidden")[Ui.SidebarToggle.Inset(Ui.Position.Left)],
    Ui.Main[Outlet],
    Ui.Toast, Ui.ConfirmLeave, Ui.Confirm
]
```

**Fix:** write the layout out as [An app's layout](ui-kit.md#an-apps-layout) shows. Breadcrumbs are each page's own
(`Ui.Breadcrumbs`, a list's step `Routes.DriversPage().AsLeft()`), and signing out is an ordinary menu item running
`User.SignOut()` — one press, the session ends at once and the reader lands on the sign-in page. An app with its own
sign-in runs its own sign-out there instead of linking to a page that asks.

## RASK364

**A menu item's `.SignOut()` is retired** · Error · quick-fix

`Ui.MenuItem….SignOut()` named the row "Sign out" with the arrow icon and asked "Are you sure you want to sign out?"
before a link to a sign-out page or endpoint was followed — two steps, and a GET that signs out, which any other site can
make the browser follow. Signing out is one press now, with no question and no page: the item runs `User.SignOut()`,
which ends the session on the server at once and lands on the sign-in page.

```text
Ui.MenuItem.Href(SignOut.Path).SignOut()                                                        // ✗ RASK364 — the step is gone
```

```csharp
Ui.MenuItem.Icon(Ui.IconName.ArrowRightStartOnRectangle).OnClick(() => User.SignOut())["Kijelentkezés"]   // ✓
```

**Fix:** write the item as above (**quick-fix available**: it rewrites the whole item, keeping words it already had in
`[…]`), and delete the app's own sign-out page or GET endpoint. An app with its own sign-in runs its own sign-out in the
handler. The catalog keys the step read, `SignOut` and `SignOutQuestion`, are retired with it.

## RASK367

**A constructor asks for an interface nothing registers** · Warning

Rask registers the app's own concrete classes a page or a component asks for in its constructor, and what those ask for
in turn ([app services](getting-started.md#app-services)), so `Program.cs` names none of them. An interface or an
abstract class has no one class to register: a page asking for one gets nothing, and fails when it is built. Reported
for the app's own interfaces and abstract classes only, and only when no `Add…`/`TryAdd…` call in the compilation names
it — the framework's and packages' interfaces are registered by their owners.

```csharp
public interface IOpsSource { Task<OpsCounts> Read(CancellationToken ct); }

public sealed partial class OpsPage(IOpsSource source) : Component   // ✗ RASK367
```

The message: *'Shop.Features.Ops.OpsPage' asks for 'Shop.Features.Ops.IOpsSource', an interface of the app that nothing
registers, so Rask cannot build it — add app.Services.AddScoped<Shop.Features.Ops.IOpsSource, YourImplementation>() to
Program.cs.*

**Fix:** register the implementation in `Program.cs` — `app.Services.AddScoped<IOpsSource, SqlOpsSource>();` — or ask
for the concrete class itself, which Rask registers for you.

## RASK371

**The app's own classes ask for each other** · Error

The classes Rask registers for a page or a component ([app services](getting-started.md#app-services)) ask for each
other in their constructors, so none of them can be built. The container would only say so when the page is first
opened; the build sees every constructor and names every class in the cycle, in the order they ask.

```csharp
public sealed class Hen(Egg egg) { }    // ✗ RASK371
public sealed class Egg(Hen hen) { }

public sealed partial class FarmPage(Hen hen) : Component { … }
```

The message: *'Shop.Egg' cannot be built: its constructor's classes ask for each other (Shop.Egg -> Shop.Hen -> Shop.Egg) —
take one of them as a method argument instead, or ask for an interface registered in Program.cs.*

Not reported when something breaks the cycle: a class the app registers itself (its registration builds it as it likes),
an interface in between, an optional parameter, or a class with more than one public constructor (the container picks
the one it can build).

**Fix:** pass one of them to the method that needs it (`hen.Lay(egg)`) rather than to the constructor, or have one ask
for an interface that `Program.cs` registers.

## RASK372

**`AddRask` on the host builder's `Services`** · Warning · quick-fix

A host wired by hand calls `AddRask` on its builder: `builder.AddRask(…)` registers the app's own classes its pages ask
for ([app services](getting-started.md#app-services)) when the host is built, after everything `Program.cs` registered,
so a class the app registers itself — before the call or after it — is registered once. `builder.Services.AddRask(…)`
registers them at the call, so one registered after it sits beside a second registration. Reported only where the
receiver is a host builder's `Services`; a bare service collection (a test's) keeps its `services.AddRask()`.

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRask(culture: Culture.Hu);   // ✗ RASK372
builder.AddRask(culture: Culture.Hu);            // ✓
```

**Fix:** call it on the builder (**quick-fix available**, Fix All included — every argument is kept; offered where the
call is a statement of its own, since the two return different things).

## RASK375

**An aggregate keeps a tenant key but belongs to no tenant** · Error · quick-fix

Tenant ownership is `IBelongsTo<Tenant>` on the aggregate, and nothing else: a member's name never turns the tenant
filter on. An aggregate root that keeps a tenant key without saying so is a table every tenant reads and writes whole,
while its rows say they are one tenant's. The app's user is the sharpest case: an account that declares `Guid? TenantId`
but no `IBelongsTo<Tenant>` signs its users in to their tenant while nothing keeps the accounts apart, so a partner's
page reads every other partner's users ([multi-tenancy.md](multi-tenancy.md#a-tenant-key-is-said-with-ibelongsto)).

Reported on an aggregate root (not a child, not one of Rask's own `IInfrastructure` tables, not the tenant aggregate
itself) that says no `IBelongsTo<…>` and has:

- a property named `TenantId`, of any type; or
- a reference to the tenant aggregate (the one that says `ITenant`): `BelongsTo<Tenant>`, the tenant's typed id, or a
  `{Tenant}Id` of its key type.

```csharp
public sealed partial class User : Aggregate<string>, IUser
{
    public Guid? TenantId { get; private set; }                    // ✗ RASK375
}

public sealed class Subscription : Aggregate<Guid>
{
    public BelongsTo<Tenant> Tenant { get; private set; }          // ✗ RASK375
}
```

```text
'User' keeps a tenant in 'TenantId' but says no IBelongsTo<…>: nothing keeps its rows apart, so every tenant reads and writes every other tenant's. Say IBelongsTo<Tenant> on 'User'.
```

Rask.Auth refuses the account shape at run time too: an account type that declares `TenantId` without
`IBelongsTo<Tenant>` stops the model from being built, and an account type of no tenant never carries a tenant claim
nor joins the tenant an administrator acts in, whatever its column holds.

**Fix:** say `IBelongsTo<Tenant>` on the aggregate — the quick-fix adds it when the project has one tenant aggregate —
and keep the `TenantId` it declares (in the tenant's key type) or drop it for the shadow column. An account of an app
whose users belong to no tenant drops the property. A tenant that has no row of its own is still an aggregate to name:
`public sealed class Partner : Aggregate<Guid>;`.

## RASK374

**A tenant scope can outlive the work it was opened for** · Error

`Tenant.Use(id)`, `tenant.Use()`, `Tenant.Across()` and `Tenant.None()` set the tenant for everything that runs in the
flow until they are disposed, including work started inside them. A scope that is stored, returned or passed on
ends wherever its holder disposes it, or never. Work started inside one and not awaited keeps it after the block ends.
Either way a job's `Tenant.Across()` can reach a user's page and show another customer's rows
([multi-tenancy.md](multi-tenancy.md#fails-closed)).

So the scope is the resource of a `using` block or a `using` declaration (through a `?:` or a `??` when it is
conditional), and nothing inside it is started and dropped: `_ = Send();`, an un-awaited `Task`, a `Task.Run` left
running, `ThreadPool.QueueUserWorkItem`.

```csharp
using (Tenant.Across()) { await Report.Build(); }        // ✓
using var scope = partner is { } p ? Tenant.Use(p) : null; // ✓
var scope = Tenant.Across();                             // ✗ RASK374: stored in a variable
public IDisposable In(Guid id) => Tenant.Use(id);        // ✗ RASK374: returned
using (Tenant.Across()) { _ = Mail.SendAll(); }          // ✗ RASK374: started and not awaited
```

```text
'Tenant.Across()' is stored in a variable — a tenant scope rides the flow, so it is opened in a using block or a using declaration and ends with the work it scopes
```

What the build cannot see (a method the block calls that fires and forgets) is reset at run time: every live
session's render, event and query fetch runs as the session.

**Fix:** open the scope in a `using` where the work is, and await the work inside it. A test helper that handed a
scope out is inlined at its call sites as `using var _ = Tenant.Use(id);`.

## RASK369

**A validation attribute Rask no longer asks** · Error · quick-fix

A DataAnnotations validation attribute — `[Required]`, `[StringLength]`, `[MaxLength]`, `[MinLength]`, `[Length]`,
`[Range]`, `[RegularExpression]`, `[EmailAddress]`, `[Phone]`, `[Url]`, `[Compare]`, `[CreditCard]`, `[AllowedValues]`,
a custom `ValidationAttribute` — or a `[DataType]`, on a property, a field, a parameter or a type. Rask asks none of
them any more: not a form, an entry, a save, a job's payload or an endpoint, so one left in place says a rule nothing
keeps. Only `System.ComponentModel.DataAnnotations` attributes are reported; MSBuild's `[Required]` and the display
attributes (`[Display]`, `[DisplayFormat]`, `[Editable]`, `[UIHint]`, `[ScaffoldColumn]`) are not validation.

```csharp
public sealed class Supplier : Aggregate<SupplierId>
{
    [Required, StringLength(200)] public string? Name { get; private set; }   // ✗ RASK369 (twice)
    [DataType(DataType.MultilineText)] public string Note { get; private set; } = "";   // ✗ RASK369
}

public sealed class Supplier : Aggregate<SupplierId>
{
    public SupplierName Name { get; private set; } = null!;                   // ✓ required by its type
    public SupplierNote Note { get; private set; } = null!;
}
public sealed partial record SupplierName(string Value) : Text(Value, MaxLength: 200);
public sealed partial record SupplierNote(string Value) : Multiline(Value, Required: false);
```

**Fix:** a single value's rule belongs to its value object — `Text(Value, MaxLength: …, MinLength: …, Pattern: …)`,
`Number(Value, Min: …, Max: …)`, `Integer`, `Day`, `Email`, `Phone`, `Url`, `Multiline`, `Password` — which refuses
a bad value as it is made, wherever it is made, and tells a bound control its `maxlength`, `pattern` and input type. A
value object, a typed id or a value type held without `?` is required by its type, so `[Required]` becomes the missing
`?`. A rule over several members is the type's `Rules()` (`IRules`, [RASK370](#rask370)) or an aggregate's
`Saving()`. **Quick-fixes:** on a property whose length, range and `[Required]` a base record says, *Declare a value
object from its rules* writes the record and retypes the property (the same fix as [RASK130](#rask130)); a `[Required]`
or a `[DataType]` is taken off — a `[Required] CompanyId? Company` becomes `CompanyId Company`. Fix all supported.

## RASK370

**IValidatableObject, which Rask no longer asks** · Error · quick-fix

A type that implements `IValidatableObject` or `IAsyncValidatableObject`. Rask asks neither any more: not a form, an
entry, a save, a job's payload or an endpoint.

```csharp
public sealed class Shipment : IValidatableObject                         // ✗ RASK370
{
    public DateOnly Pickup { get; set; }
    public DateOnly Delivery { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Delivery <= Pickup) yield return new ValidationResult("Delivery is after pickup.", [nameof(Delivery)]);
    }
}

public sealed class Shipment : IRules                                     // ✓
{
    public DateOnly Pickup { get; set; }
    public DateOnly Delivery { get; set; }

    public async IAsyncEnumerable<Problem> Rules()
    {
        if (Delivery <= Pickup) yield return Problem.At(Delivery, "Delivery is after pickup.");
    }
}
```

**Fix:** write the rules in `Rules()` of `IRules` (`Rask.Values`) — asked by a form over the model, an entry, a job's
payload and an endpoint, each problem under the member it names — or, on an aggregate or an entity, in an override of
`Saving()`, asked by every save. The **quick-fix** does it for an iterator `Validate` that does not read its
`ValidationContext`: the interface becomes `IRules` (on an aggregate or entity it goes and the method becomes
`protected override async IAsyncEnumerable<Problem> Saving()`), and each `yield return new ValidationResult("…",
[nameof(X)])` becomes `Problem.At(X, "…")`, one naming no member `Problem.Whole("…")`; a result naming several members
is left as written. `using Rask.Values;` is added where it is missing. Fix all supported.

## RASK373

**A refusal class that says nothing but its sentence** · Info (Warning under `<RaskStrict>`) · quick-fix

`if (cond) throw new X();` where `X` is a refusal of the app's own that carries nothing but its sentence. One line says the
same, with no class to name: `Conflict.When(cond, sentence)` refuses the request as a whole (`409`, a toast, the form's
own message), `UnprocessableContent.When(cond, () => field, sentence)` refuses it under one field (`422`, the message
under that input) — [refusing in one line](domain.md#refusing-in-one-line-conflictwhen-and-unprocessablecontentwhen).

```csharp
public sealed class PeriodClosed : Conflict
{
    public override string Sentence => Texts.Closed;
}

public sealed class EndsBeforeStart() : UnprocessableContent([new FieldFailure(Texts.EndsBeforeStart, [nameof(LastDay)])])
{
    public override string Sentence => Texts.EndsBeforeStart;
}

if (Closed) throw new PeriodClosed();                                                  // ℹ RASK373
Conflict.When(Closed, Texts.Closed);                                                   // ✓

if (lastDay < firstDay) throw new EndsBeforeStart();                                   // ℹ RASK373
UnprocessableContent.When(lastDay < firstDay, () => lastDay, Texts.EndsBeforeStart);   // ✓ under LastDay
```

Reported for exactly those two shapes of `X` — sealed, no member but `public override string Sentence => S;`, `S` a
string literal or a static member the throw site may read; the field one with no parameter and one `FieldFailure` saying
the same `S` under one field — and only where the field has a name at the throw site that the form names it by (a
parameter or local `lastDay`, or a member `LastDay`, is the field `LastDay`). Not reported: an `if` with an `else`; a
condition that declares a variable (`x is Foo f`, `out var n`), which only the `throw` leaves assigned after the `if`; a
class the compilation uses as a type — a `catch (X)`, a `typeof(X)`, an `is X`, a test's `Assert.Throws<X>` — which the
call would no longer throw. A `null` check still narrows after the call: both are `[DoesNotReturnIf(true)]`.

**Fix:** call it (**quick-fix available**, Fix all over a document, a project or the solution). The class is deleted once
nothing uses it — its file too when nothing else is left in it, and a `using` of a namespace it leaves empty — and kept
while another use still creates it (`x ?? throw new X()`). No fix is offered for a class another project of the solution
asks by its type: assert the sentence there (`Assert.Equal(Texts.Closed, refusal.Sentence)`), then fix.

## RASK377

**A culture written as its tag where Rask takes a `Culture`** · Error · quick-fix

`AddRask`'s `culture`, a `RaskApp`'s `c.Cultures` and the culture options (`SupportedCultures`, `SupportedUICultures`,
`DefaultCulture`) take a `Rask.Values.Culture`, generated from Unicode CLDR — there is no string overload. A tag written
as a string there does not compile (CS1503, CS0029); this names the member to write instead, which also carries the
language's CLDR data into the app ([localization.md](localization.md#a-culture-is-a-culture)). Reported where every
overload the compiler weighed takes a `Culture` at that argument, or the property assigned is one, and only for a tag
`Culture` has a member of; any other tag is left to the compiler's error.

```csharp
builder.AddRask(culture: "hu");                        // ✗ RASK377: write Culture.Hu
builder.AddRask(culture: Culture.Hu);                  // ✓
c.SupportedCultures.Add("en-gb");                      // ✗ RASK377: write Culture.EnGB
```

**Fix:** write the member (**quick-fix available**, Fix all over a document, a project or the solution; it adds
`using Rask.Values;` where the file cannot name `Culture` yet).

## RASK378

**A page's write keyed by a projected row is not checked against what the page showed** · Warning · quick-fix

An entry a page's event calls with no version — `Driver.Retire(row.Id)`, `Driver.Delete(row.Id)` — is checked against
the version the page showed ([data.md](data.md#the-page-checks-what-it-showed)). A row a query projects to a type of your
own (`.Select(d => new DriverRow(d.Id, d.Name))`) shows no version, so the write is not checked at all: a reader saving
over a change they never saw is not refused. Reported at the key, for every write of the component keyed by `x.Id` of a
row one of its queries projects (`new Row(…)` or `new Row { … }` in a `Select` inside `Query(…)`), when the call gives no
version itself — and at the `row.Id` handed to a method of the same component that keys such a write by it
(`Remove(row.Id)`, with `Task Remove(int id) => Driver.Delete(id)`).

A projection whose query reads **more than one aggregate** is reported even with a `Version`: which aggregate's version
it holds cannot be told, so the page checks nothing. Give the version in the call there.

```csharp
public sealed record DriverRow(int Id, string Name);

private Query<List<DriverRow>> Rows => Query(() => Driver.Where(d => d.Active).Select(d => new DriverRow(d.Id, d.Name)));

Ui.Button.OnClick(() => Driver.Retire(row.Id))["Retire"]   // ✗ RASK378: DriverRow carries no Version

public sealed record DriverRow(int Id, RowVersion Version, string Name);
….Select(d => new DriverRow(d.Id, d.Version, d.Name))      // ✓ checked against the version the row was read at
Driver.Retire(row.Id, row.Version)                          // ✓ the call gives it: checked against that one
```

**Fix:** carry the aggregate's `Version` in the projection (**quick-fix available** for a positional record built
positionally, when its query reads that one aggregate and every `new DriverRow(…)` in the solution is one of the
projections: it adds `RowVersion Version` after the record's `Id`, `d.Version` to each projection, and `using
Rask.Values;` where the file cannot name `RowVersion` yet), or give the version in the call.

## RASK379

**`X.New(…)` is gone: `X.Create(…)` makes one, `X.Create(rows)` many** · Error · quick-fix

`X.New(…)` mapped a draft onto a new aggregate and saved nothing — without running the opener, so what its `before:` sets
was left out, and one built with it could differ from one made with `X.Create(…)`. Every aggregate is made by its opener
now; a list of rows is made and saved in one save ([many at once](domain.md#many-at-once-createrows)). Reported beside the
compiler's CS0117 wherever `New` is asked of an aggregate that declares none itself.

```csharp
var supply = Supply.New(row);                              // ✗ RASK379
await supply.Save();
var supply = await Supply.Create(row);                     // ✓ quick-fix

db.AddRange(rows.Select(r => Supply.New(r)));              // ✗ RASK379
await db.SaveChangesAsync();
await Supply.Create(rows);                                 // ✓ quick-fix, for a context made for this alone

var supply = Supply.New(row);                              // ✗ RASK379
supply.Mark(file);
await supply.Save();
public static Task<Supply> Create(SupplyRow r) => Create<Supply>(r, before: s => s.Mark(r.File));   // ✓ the step, in the opener

await Obu.FindOrCreate(number, create: () => Obu.New(number, vehicle));      // ✗ RASK379
await Obu.FindOrCreate(number, create: () => Obu.Create(number, vehicle));   // ✓
```

**Fix:** `X.Create(…)` (**quick-fix available** where the save follows at once and the entry takes the same arguments; Fix
all supported). A step between the two belongs in the opener's `before:`, which only you can write. `X.Create(…)` asks the
opener's `[Authorize]`, which `New` then `Save()` did not: work with nobody signed in creates through an opener of its own.

## RASK380

**A box is drawn unticked where the aggregate may start it ticked** · Warning

The generated `CreateRequest` starts each member where the aggregate does, when generated code can say the initializer
again: a constant, a `static readonly` value ([the mapping rules](domain.md#create-and-update-from-a-draft)). Any other —
a computed static, a call — leaves the request's member empty, and a member nothing set keeps the aggregate's own value. A
text or a day drawn empty says that nothing was given; a `bool` drawn unticked says *no*. The reader who leaves the box
alone may then store *yes*.

```csharp
public sealed partial class Boat : Aggregate<Guid>
{
    public bool Insured { get; private set; } = Defaults.Insured();         // ⚠ RASK380: drawn unticked, stored as Insured() says
    public bool Racing { get; private set; } = true;                        // ✓ drawn ticked
    public bool Covered { get; private set; } = Defaults.Covered;           // ✓ `static readonly bool Covered = true;`

    public static Task<Boat> Create(CreateRequest r) => Create<Boat>(r);
}
```

Reported for a `bool` of an aggregate whose opener takes the generated `CreateRequest`, and of a child whose rows that
request holds. Not for a `bool?`, which has a state of its own for "not said", nor where only a draft of your own creates it.

**Fix:** start it at `true`, `false` or a `static readonly` value. Where the value has to be worked out each time, drop the
initializer and set it on the request the form is given — `new Boat.CreateRequest { Insured = Defaults.Insured() }` — so
the reader sees what is stored. There is no quick-fix: which of the two is meant is yours to say. Where no form
is drawn over the request, silence it at the line (`#pragma warning disable RASK380`).

## RASK381

**An entry takes its request, not the request's members as parameters** · Error · quick-fix

The overloads that listed a generated `CreateRequest`'s or `UpdateRequest`'s members as parameters are gone: an optional
parameter left out was `null`, and wrote `null` over what the member starts at, or over what is stored. On the request a
member nothing set is known to be unset ([Create and Update from a draft](domain.md#create-and-update-from-a-draft)). Reported beside the
compiler's own error (CS1501, CS1503, CS1739, …), which does not say what to write instead.
A value object left as a raw member's value, `Name = name`, is the compiler's own CS0029: the lightbulb **Take the value it holds**
reads it (`name.Value`, `name?.Value`, `paidAt.Utc.UtcDateTime`; Fix all supported), there and wherever else a value is taken.

```csharp
await Product.Create(ProductName.Create("Tea"), price);                       // ✗ RASK381
await Product.Create(new() { Name = "Tea", Price = price.Value });            // ✓ quick-fix

await Supply.Create("S-1", parts: [new SupplyPartRow("Bolt", 3)]);            // ✗ RASK381
await Supply.Create(new() { Number = "S-1", Parts = [new() { Name = "Bolt", Quantity = 3 }] });   // ✓ quick-fix

await Product.Update(id, version, name, price, note: null);                   // ✗ RASK381
await Product.Update(id, version, new() { Name = name.Value, Price = price.Value, Note = null });   // ✓ quick-fix
```

An opener or a step you wrote with parameters of its own — `Create(ProductName name) => Create<Product>(() => …)`,
`Rename(ProductName name)` — keeps them: only the overloads Rask listed are gone.

**Fix:** hand it the request (**quick-fix available**, Fix all supported). `new()` names it, except beside a second create of
one parameter, where the quick-fix writes `new Product.CreateRequest { … }`. It is not offered where an argument does not
say what the request is to be told — rows held in a variable: write those as the request's own
(`Supply.CreateRequest.PartsRow`).

The app's user is asked the same: `User.Create(name, password, fullName)` → `User.Create(new() { Name = name, Password = password,
FullName = fullName })`, and `User.Update(id, version, name, null)` → `User.Update(id, version, new() { Name = name, Password = null })`.

The generated row a draft of your own takes, `StampRow`, lost its parameters for the same reason and is reported under the
same id: `new StampRow("paid")` → `new StampRow { Text = "paid" }`.

## RASK382

**A request leaves out a member its entry may not be called without** · Error

A request written in the call itself must set every member the entry cannot do without. Left out, a number or a value object
would be refused as required when the call runs, and a text, a `bool` or a null taken as one nobody said.

- **A create of the generated `CreateRequest`**: every member that may not be null and that the aggregate starts at no value
  of its own. What counts as a value is what [RASK354](#rask354) asks of a draft: an initializer does; `null!`, `default` and an
  empty text do not.
- **A step or an opener written with parameters of its own**: every member whose parameter has no default, a nullable one
  included — exactly what the call with parameters asks for.

```csharp
await Truck.Create(new() { Plate = "ABC-123" });                       // ✗ RASK382: leaves out 'Axles'
await Truck.Create(new() { Plate = "ABC-123", Axles = 3 });            // ✓

// public void Board(int riders, string? driver, string? route = null)
await Truck.Board(id, new Truck.BoardRequest { Riders = 2 });                  // ✗ RASK382: leaves out 'Driver'
await Truck.Board(id, new Truck.BoardRequest { Riders = 2, Driver = null });   // ✓ 'Route' has a default

Truck.CreateRequest Model = new();                                     // ✓ held: a form fills it in
await Truck.Update(id, new() { Note = "washed" });                     // ✓ an update keeps what it does not say
```

A row written in the call is asked too (`Wheels = [new() { Brand = "Bar" }]` leaves out `Pressure`).

**A request held in a variable, a page's member or one read off JSON is not asked**: nothing in the code says what it will
hold by the time the entry runs. What it lacks then is refused as required under its name; a text, a `bool` or a nullable
nothing set is taken as empty, `false` or null.

**Fix:** set the member, start the property at a value or make the stored one optional — or give the step's parameter a default.

## RASK383

**The request of an entry is not generated, as the entry takes a value no request holds** · Error

Every entry of a `partial` aggregate gets a request, a member per parameter: a value (text, number, day, `bool`, enum, id, a
`Country`, a `Currency`, a `Culture`, a code), a value object, a list of rows. An entry that takes anything else — a `Stream`, a
class — gets none. Where that request is written, the compiler says only that a type or an argument is missing; this names
the parameter.

```csharp
public static Task<Shop> Create(string name, Stream logo) => …;

await Shop.Create(new() { Name = "Tea" });         // ✗ RASK383: 'Shop.CreateRequest' is not generated, as its parameter 'logo' (System.IO.Stream) is no value a request holds
new Shop.CreateRequest { Name = "Tea" };           // ✗ RASK383
await Shop.Create("Tea", logo);                    // ✓ the entry itself is generated either way
```

No request made of the stored members stands in for it: no entry would take that one. `b.Operation<Shop.CreateRequest>(…)` is
told the same by [RASK172](#rask172).

**Fix:** call the entry with its parameters, or take a value object of what the parameter means.

## RASK384

**A component's state is changed after `ConfigureAwait(false)`** · Warning

Between two awaits a handler or a lifecycle hook has the page to itself, so the members it writes there are one change to the
reader ([what a repaint sees of a handler at work](lifecycle.md#what-a-repaint-sees-of-a-handler-at-work)). An
`await x.ConfigureAwait(false)` gives that up for the rest of the method: what follows runs beside the page's repaints, and
one of them can draw the first of two members and not the second.

```csharp
private async Task Save()
{
    var saved = await Orders.Save(_order).ConfigureAwait(false);   // ⚠ RASK384
    _order = saved;
    _saving = false;                                               // the page can be drawn between the two
}
```

```text
'_order' is written after ConfigureAwait(false), so beside this component's repaints: the page can be drawn halfway through the change; await without it
```

It is told at every `ConfigureAwait(false)` after which the component's own field or property is written, or its own
`StateHasChanged()` called, and for `ConfigureAwaitOptions` without `ContinueOnCapturedContext`.

**Not reported:** a method that changes nothing of the component after it; a class that is no component; a lambda handed to
`Task.Run`, which is off the page on purpose; an `await using`, whose await comes as its scope ends; and what a method called
after the await writes, or the content of an object a field holds (`_rows.Add(…)`, `_form.Name = …`), which the page can be
drawn halfway through all the same.

**Fix:** await without it — a component has no use for `ConfigureAwait(false)` (**quick-fix available**: removes the call).
For work that is meant to run beside the page, write a local there and the component's members after a plain `await` of it.

## RASK385

**A form is given children it does not draw** · Error

`Ui.Form.Model(…)`, over a request or over a query, and Core's `Form.Model(query)` draw what their content function returns,
handed the object they edit. Children written straight into the brackets went to the indexer every component has, and the
form was drawn empty, saying nothing.

```csharp
Ui.Form.Model(Model).OnSubmit(r => Company.Create(r))[          // ⛔ RASK385: an empty <form>
    Ui.Field.Bind(() => Model.Name),
    Ui.Button.Submit["Save"]
]

Ui.Form.Model(Model).OnSubmit(r => Company.Create(r))[r => [    // ✓
    Ui.Field.Bind(() => r.Name),
    Ui.Button.Submit["Save"]
]]
```

```text
This form draws only what its content function returns: write [r => [ … ]] and bind the fields to r
```

Over a query there is nothing else to bind to: the form edits a working copy, and `r` is the only name it has.

**Not reported:** Core's `Form.Model(m)[a, b]` over a model the page holds, which draws its children
([forms](forms.md#2-formmodel-and-the-editcontext)).

**Fix:** return them from the function (**quick-fix available**: writes it, a sequence among the children spread with `..`).
The quick-fix writes `r.Name` for `Model.Name` where the form is over that very field, auto-property, parameter or local, it is
never assigned again, and the content uses it for its members alone. Anywhere else the names stay: over a query, bind the
fields to `r` yourself.
