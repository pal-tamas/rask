# Rask diagnostics (RASK001–RASK150, RASK165–RASK167, RASK171–RASK215, RASK222–RASK223, RASK227–RASK229, RASK238–RASK245, RASK260–RASK273, RASKVAL001–RASKVAL002)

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
| **RASK043** | adds `using static <Root>.Markup;` below the file's `namespace` line |
| **RASK071** | swaps ASP.NET's `[Route]` for Rask's own |
| **RASK084** | makes the accessor `private set` / `private init`, or the field `private` |
| **RASK085** | moves the collection into a `private readonly` field and exposes `IReadOnlyCollection<T>` (an aggregate's own children are RASK193's, whose fix declares a `HasMany<X>`) |
| **RASK092** | rewrites the unit to the form its count reads with (`2.Hour` → `2.Hours`) |
| **RASK093** | awaits the call (making the method `async`), or assigns it to a discard `_ =` |
| **RASK095** | adds the missing required steps right after the chain so far (or moves one taken too late) |
| **RASK096** | declares the event as a non-nullable `Callback` and fires it with `.Invoke(…)` |
| **RASK104** | turns the static field or get-only auto-property into an expression-bodied property (`static Component Empty => Div;`) |
| **RASK118** | adds `using static <Root>.Markup;` below the file's `namespace` line, or starts the chain from `Markup.X` where no import reaches the name |
| **RASK119** | deletes the redundant `StateHasChanged()` statement |
| **RASK121** | makes the `[JSInvokable]` method `public` |
| **RASK127** | rewrites `new KmRange(a, b)` into `KmRange.Create(a, b)`, and `km with { End = 5 }` into `KmRange.Create(km.Start, 5)` |
| **RASK129** | adds the missing `sealed` / `partial` to the value object's declaration |
| **RASK130** | declares a value object from the property's rules (`[StringLength(200)]` or `RuleFor(s => s.Name).MaximumLength(200)` → `public sealed partial record SupplierName(string Value) : Text(Value, MaxLength: 200);`), types the property as it, and takes off the rules its base arguments now say |
| **RASK131** | rewrites `[DisplayName("X")]` as `[Display(Name = "X")]`, adding `using System.ComponentModel.DataAnnotations;` where it is missing |
| **RASK133** | calls the factory's generated entry: `await using var db = …; db.Add(Product.Place(n)); await db.SaveChangesAsync(t);` → `await Product.Place(n, cancellationToken: t);` |
| **RASK137** | adds `IUpdatable` to the aggregate, so its `Update(…)` gets `X.Update(id, version, …)` |
| **RASK138** | renames a form's write to its CRUD name — a factory to `Create`, a `Change` to `Update` (adding `IUpdatable`) — with its generated entries, `DryRun…`, `May…`, the form's input and every call, `Form.For(X.Register)` → `Form.For(X.Create)` included (Fix all supported) |
| **RASK173** | makes the factory `private` |
| **RASK134** | drops the `: RaskMarkup` base or the `[RaskMarkup]` attribute and adds `using static <Root>.Markup;` below the `namespace` line |
| **RASK140** | reads Rask's `Clock` instead of the machine's: `DateTime.Now` and `DateTime.UtcNow` → `Clock.Now.UtcDateTime` (time is always UTC), `DateTime.Today` → `Clock.Today.ToDateTime(TimeOnly.MinValue)`, `x.ToLocalTime()` → `TimeZoneInfo.ConvertTimeFromUtc(x, Clock.Zone)` |
| **RASK147** | holds the member as a value object of Rask's — *Hold it as a Moment (an instant, always UTC: read .Utc, show with Format.Moment)* (`public DateTime FueledAt` → `public DeliveryFueledAt FueledAt`, with `public sealed partial record DeliveryFueledAt(DateTime Value) : Moment(Value);` written after the type) or *Hold it as a Day* (over a `DateOnly`), the `Day` offered first where the name says a day (`DueDate`, `PayDay`, `DeliveredOn`) |
| **RASK149** | deletes the aggregate's or the entity's empty `private X() { }`, with a comment on its line (Fix all supported) |
| **RASK150** | takes the made-up value off the required value object: no initializer on a private or init setter (RASKSUP004 answers CS8618), `= null!` on a public one |
| **RASK184** | none: name the refusal — a sealed class deriving `Conflict` with the sentence, thrown in place of the `InvalidOperationException`/`ArgumentException` |
| **RASK185** | moves the aggregate's load into the `Db.Transaction` block, as its first statement |
| **RASK186** | calls the operation's generated entry: `Supply.Update(id, s => s.Change(d), version: v)` → `Supply.Change(id, v, d)` |
| **RASK187** | calls the aggregate's own set write: `db.Pairings.Where(p => …).ExecuteDeleteAsync()` → `Pairing.DeleteWhere(p => …)`, `ExecuteUpdateAsync(s => …)` → `Pairing.UpdateWhere(p => …, s => …)` |
| **RASK192** | deletes the line that says what Rask does anyway — `.ToTable("fuelings")`, `.HasColumnName("pistol_id")`, `.HasDatabaseName("ix_fuelings_created_at")`, `[Table("fuelings")]`, an `OnDelete`/`HasMaxLength`/`HasPrecision`/`IsRequired()`/`HasKey(x => x.Id)`/`ValueGeneratedNever()`/`IsConcurrencyToken()`/`HasConversion` equal to the default — and a statement left saying nothing with it; Fix all does a whole document, project or solution |
| **RASK193** | declares the children as one `HasMany<X>`: `private readonly List<Pistol> _pistols = []; public IReadOnlyList<Pistol> Pistols => _pistols;` → `public HasMany<Pistol> Pistols { get; } = [];`, and `_pistols.Add(p)` / `_pistols.AddRange(ps)` in the aggregate → `Pistols.Add(p)` / `Pistols.Add(ps)` |
| **RASK194** | declares a `partial` or setter-less `BelongsTo` as `public BelongsTo<X>? X { get; private set; }` (Fix all supported) |
| **RASK196** | declares the reference as one `BelongsTo<X>`: `public VehicleId? VehicleId { get; private set; }` (and a hand-written `Vehicle` navigation beside it) → `public BelongsTo<Vehicle>? Vehicle { get; private set; }`, and every use follows — `Vehicle = id`, `x.Vehicle?.Id`, `Where(x => x.Vehicle == id)`, the index and column name the reference's, the `HasOne…HasForeignKey` line gone or `Reference(x => x.Vehicle).OnDelete(…)` (Fix all converts a whole app) |
| **RASK199** | replaces a `= null!` (or `= default!`) by what is true: deleted on a Rask domain member (`public ChipValidity Valid { get; private set; }`); elsewhere *Make it 'required'* (`public required string Plate { get; init; }`), *Make it nullable* (`string?`), *Make it a positional record* (`public sealed record ExportRow(string Plate, string Company);`, every `new ExportRow { … }` rewritten), or on an options class *Start it as ""* / *Start it as []* (Fix all for each but the record) |
| **RASK197** | puts the tenant column first in the index: `HasIndex(x => x.Name)` → `HasIndex(x => new { x.TenantId, x.Name })`, an anonymous type gets `TenantId` prepended, a list of names gets `"TenantId"` before them (Fix all supported) |
| **RASK200** | takes `InTextOrder()` out: `OrderBy(d => d.Name.InTextOrder())` → `OrderBy(d => d.Name)`, `TextOrderExtensions.InTextOrder(d.Name)` → `d.Name` (Fix all supported) |
| **RASK201** | declares the children the one way: `public HasMany<Chip> Chips { get; } = new();` (or `= new HasMany<Chip>()`, or `public partial HasMany<Chip> Chips { get; }`) → `public HasMany<Chip> Chips { get; } = [];` (Fix all supported) |
| **RASK207** | takes a retired form trait off: `IHasForm` / `IHasUpdateForm` → `IUpdatable` (unless it says it already), `IHasCreateForm` removed (Fix all supported) |
| **RASK203** | makes a retired rule method the override Rask asks: `private IEnumerable<Problem> Validate()` (or `async IAsyncEnumerable<Problem>`) → `protected override async IAsyncEnumerable<Problem> Rules()`, `ValidateDelete()` → `DeletionRules()`, the body kept (Fix all supported) |
| **RASK227** | moves roles given in place to `[Authorize]` on the method; the same fix answers what the retired spellings meet now — `roles:` (CS1739), `b.Writes` (CS1061), `[WrittenBy]` (CS0246) — a step's or factory's roles onto the method, `"Delete"`'s onto `Deleting()`, `b.Writes`'s onto the aggregate (Fix all supported) |
| **RASK238** | adds `IBelongsTo<Tenant>` after the last base type, naming the referenced aggregate's tenant: `Distribution : Aggregate<DistributionId>` → `Distribution : Aggregate<DistributionId>, IBelongsTo<Tenant>` (Fix all supported) |
| **RASK239** | deletes a key written by hand: `new() { Id = OrderId.Create(), Reference = r }` → `new() { Reference = r }`, `new Line { Id = Uuid.Create() }` → `new Line()`, a statement `Id = …;` removed (Fix all supported) |
| **RASK241** | drops the segment's constraint: `[Route("/drivers/{id:guid}")]` → `[Route("/drivers/{id}")]` (Fix all supported) |
| **RASK242** | drops the name a segment or a query key is read under anyway: `[RouteParam("Id")]` (and a bare `[RouteParam]`, CS7036) goes, `[QueryParam("dir")]` → `[QueryParam]` (Fix all supported) |
| **RASK243** | goes to the route by its own `Go()`: `Go.To(Routes.DriversPage(…))` → `Routes.DriversPage(…).Go()` (Fix all supported) |
| **RASK260** | extracts the read into a query: `await Driver.Where(d => d.Active).Count()` in `Render` → `DriverCount.Data`, and `private Query<int> DriverCount => Query(() => Driver.Where(d => d.Active).Count());` before the member |
| **RASK261** | writes through the entry: `driver.Rename(name);` → `await Driver.Rename(driver.Id, driver.Version, name);` (the version only when the entry takes one; in an async method or lambda) |
| **RASK263** | deletes the `On(E)` and says it on the query: `Statuses => Query(() => board.Statuses())` → `Statuses => Query(() => board.Statuses()).On<PumpBoardChanged>()` |
| **CS0117** on `X.MayY` | the generated `MayY` is gone: writes `await Current.IsAuthorized<X>(nameof(X.Y))` where an `await` can be written (Fix all supported) |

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
| [RASK028](#rask028) | Error | Ambiguous request handler (more than one handler for a query/command) |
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
| [RASK043](#rask043) | Warning | A component name is used in a type that has no chain entries |
| [RASK044](#rask044) | Warning | Chain sets the same property twice |
| [RASK045](#rask045) | Warning | Component built by a chain is assigned to afterwards |
| [RASK051](#rask051) | Error | Translation catalog is malformed |
| [RASK052](#rask052) | Warning | Translation catalog disagrees with the neutral catalog |
| [RASK053](#rask053) | Error | Remote message has no wire encoding |
| [RASK055](#rask055) | Error | Scoped JavaScript is no longer supported |
| [RASK060](#rask060) | Warning | `AddRask` is called twice on the same service collection |
| [RASK067](#rask067) | Error | Endpoint shape has no wire encoding |
| [RASK068](#rask068) | Warning | Endpoint has no generated client method |
| [RASK069](#rask069) | Error | Two endpoints claim one client method |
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
| [RASK101](#rask101) | Error | An authorization attribute on a handler or event is not one Rask reads |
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
| [RASK123](#rask123) | Error | An `[OffThread]` message cannot run in a Web Worker |
| [RASK124](#rask124) | Warning | An event's handlers disagree on who may publish it remotely |
| [RASK125](#rask125) | Warning | An action with several `[Route]`s gets a client method for the first |
| [RASK126](#rask126) | Warning | Lazy-loading proxies on a context that does not allow lazy loading |
| [RASK127](#rask127) | Error | A value object declared from a base record is made past its rules |
| [RASK128](#rask128) | Warning | A column is configured differently from its value object |
| [RASK129](#rask129) | Error | A value object declared from a base record is not `sealed partial` |
| [RASK130](#rask130) | Info | An aggregate stores a bare value where a value object would hold its rules |
| [RASK131](#rask131) | Warning | A property is named by `[DisplayName]`, which Rask never reads |
| [RASK132](#rask132) | Warning | A value object's `Validate` is never asked: declare it from a base record |
| [RASK133](#rask133) | Info | An aggregate is written on a DbContext around its own operations |
| [RASK134](#rask134) | Error | Markup outside a component comes from the project's `Markup` class |
| [RASK135](#rask135) | Warning | A query compares a `BelongsTo` with another reference |
| [RASK136](#rask136) | Error | An aggregate says `IUpdatable` but has no `Update` |
| [RASK137](#rask137) | Warning | An aggregate's `Update` has no entry, as it does not say `IUpdatable` |
| [RASK138](#rask138) | Info (Error under `<RaskStrict>`) | A form's write is not named `Create` or `Update` |
| [RASK139](#rask139) | Warning | A `Rules` method is not the in-type FluentValidation convention |
| [RASK140](#rask140) | Info | Domain code reads the machine's clock |
| [RASK141](#rask141) | Info | Domain code looks up a service |
| [RASK142](#rask142) | Info | Database work run side by side inside a transaction |
| [RASK143](#rask143) | Info | `[Key]` on an aggregate or an entity |
| [RASK144](#rask144) | Info | `[Compare]` names a property the model does not have |
| [RASK145](#rask145) | Warning (Error under `<RaskStrict>`) | An event reads a key the database has not produced yet |
| [RASK146](#rask146) | Error | A trait the class cannot carry |
| [RASK147](#rask147) | Warning (Error under `<RaskStrict>`) | The domain holds a bare `DateTime` |
| [RASK149](#rask149) | Info | A constructor Rask does not need |
| [RASK150](#rask150) | Warning | A required value object starts from a placeholder |
| [RASK165](#rask165) | Warning | A configuration call the generators read is written where they cannot see it |
| [RASK166](#rask166) | Info | A property only its constructors set can be `{ get; }` |
| [RASK167](#rask167) | Warning (Error under `<RaskStrict>`) | A moment of the app's own clock is written into a column kept as UTC |
| [RASK171](#rask171) | Warning | An operation's parameter takes a name its generated entry needs |
| [RASK172](#rask172) | Error | How an operation runs is written where its generated entry cannot read it |
| [RASK173](#rask173) | Error | A factory is not private, so its generated entry cannot be called |
| [RASK181](#rask181) | Warning | A FluentValidation rule rules a value object |
| [RASK182](#rask182) | Warning | A FluentValidation rule disagrees with its column |
| [RASK183](#rask183) | Error | A value object declares its rules twice |
| [RASK175](#rask175) | Error | An aggregate stores a password |
| [RASK176](#rask176) | Error | A password is sent back |
| [RASK177](#rask177) | Info | Code written for one database |
| [RASK178](#rask178) | Info | A transaction writes two aggregates without saying why |
| [RASK179](#rask179) | Error | An `On` is not an event handler |
| [RASK180](#rask180) | Error | Children are changed outside their aggregate |
| [RASK184](#rask184) | Info | An aggregate refuses with an exception no form can show |
| [RASK185](#rask185) | Info | An aggregate is loaded outside the transaction that changes it |
| [RASK186](#rask186) | Info | An update runs an operation that has a generated entry |
| [RASK187](#rask187) | Info | A raw ExecuteUpdate or ExecuteDelete writes an aggregate's rows |
| [RASK188](#rask188) | Info | An operation gets no Form.For, as one of its parameters is no field a form holds |
| [RASK191](#rask191) | Error | An event handler cannot be registered |
| [RASK192](#rask192) | Info | The configuration says what Rask's conventions already say |
| [RASK193](#rask193) | Info (Error under `<RaskStrict>`) | A child list exposed by hand |
| [RASK194](#rask194) | Error | A `BelongsTo` cannot be mapped |
| [RASK195](#rask195) | Error | A `BelongsTo` is loaded with the aggregate that holds it |
| [RASK196](#rask196) | Info | Another aggregate's id held by hand |
| [RASK197](#rask197) | Warning (Error under `<RaskStrict>`) | A unique index on a tenant's aggregate leaves the tenant out |
| [RASK198](#rask198) | Warning (Error under `<RaskStrict>`) | A factory leaves a member unset |
| [RASK199](#rask199) | Warning (Error under `<RaskStrict>`) | A member starts as `null!` |
| [RASK200](#rask200) | Warning | `InTextOrder()` is obsolete: a bare `OrderBy` is in the app's language |
| [RASK201](#rask201) | Info (Error under `<RaskStrict>`) | A `HasMany` not declared with `= []` |
| [RASK202](#rask202) | Info | A type takes the name of an aggregate's lifecycle event |
| [RASK203](#rask203) | Error | A `Validate()` or `ValidateDelete()` no save asks any more |
| [RASK204](#rask204) | Error | `IEventHandler` and `IDurableHandler` are retired |
| [RASK205](#rask205) | Error | An event handler changes another aggregate itself |
| [RASK206](#rask206) | Error | `OnDelete()` is retired |
| [RASK207](#rask207) | Error | A form trait that makes nothing any more |
| [RASK208](#rask208) | Warning | `IBroadcasts` is retired |
| [RASK209](#rask209) | Info (Error under `<RaskStrict>`) | Raw SQL in app code |
| [RASK210](#rask210) | Warning | An event in `events.manifest` is gone, and its rows may still wait |
| [RASK211](#rask211) | Info | An event is not in `events.manifest` |
| [RASK212](#rask212) | Warning (Error under `<RaskStrict>`) | An event carries an aggregate or an entity |
| [RASK213](#rask213) | Info (Error under `<RaskStrict>`) | A migration sends hand-written SQL |
| [RASK214](#rask214) | Error | A rule is given to a write the aggregate does not have, so nothing asks it |
| [RASK215](#rask215) | Warning | A call to an `[Uninterruptible]` method is not waited for at shutdown |
| [RASK222](#rask222) | Error | A `HasMany` of another aggregate cannot hold its dependents |
| [RASK223](#rask223) | Info | A dependent's delete rule the parent's delete asks row by row |
| [RASK227](#rask227) | Error · quick-fix | An operation's second argument is given in place, where the roles once were |
| [RASK228](#rask228) | Error | An aggregate's `[Authorize]` names a policy nothing registers |
| [RASK229](#rask229) | Error | An authorization check names no write of the aggregate |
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
| [RASK266](#rask266) | Error | An aggregate's editor drawn outside its list page's own code |
| [RASK267](#rask267) | Error | A row whose `TenantId` is required is written inside `Tenant.None()` |
| [RASK268](#rask268) | Error | An Api class has no single operation |
| [RASK269](#rask269) | Error | An Api class's route is not an API address |
| [RASK270](#rask270) | Warning | An external Api class does not say who may call it |
| [RASK271](#rask271) | Error | Two Api classes answer one address and method |
| [RASK272](#rask272) | Error | An Api class's property is no input |
| [RASK273](#rask273) | Warning | A raw minimal API |
| [RASKVAL001](#raskval001) | Error | Two validators for the same model |
| [RASKVAL002](#raskval002) | Warning | Validator cannot be constructed automatically |

**Retired, never recycled:** RASK005, RASK025, RASK027, RASK030, RASK032, RASK034, RASK042, RASK046, RASK047, RASK048,
RASK049, RASK050, RASK054, RASK056, RASK057, RASK058, RASK059, RASK061, RASK062, RASK063, RASK064, RASK065, RASK066, RASK070,
RASK075, RASK076, RASK077, RASK078, RASK079, RASK080, RASK081, RASK082, RASK083, RASK086, RASK088, RASK091, RASK100, RASK102, RASK148, RASK170, RASK174, RASK189,
RASK190 and RASK224, the islands build's
RASKISLAND001–019, and the npm front-end build's RASKSPA001–005 and RASKSPA007. Each guarded a mistake that can no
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
**Ambiguous request handler** · Error

A query (`IQuery<T>`) or command (`ICommand` / `ICommand<T>`) must have **exactly one** handler — the
[`Rask.Cqrs`](cqrs.md) dispatcher maps each request type to a single handler, so two handlers for the
same request would make dispatch non-deterministic. The generator reports this on each competing
handler.

```csharp
public sealed record GetValue : IQuery<int>;
public sealed class HandlerOne : IQueryHandler<GetValue, int> { /* ... */ } // ✗ RASK028
public sealed class HandlerTwo : IQueryHandler<GetValue, int> { /* ... */ } // ✗ RASK028
```

**Fix:** keep a single handler for the request type (merge the logic, or split into two distinct
request types). Events are exempt — an `IEvent` may have any number of
`IEventHandler`s.

## RASK029
**Handler cannot be registered** · Warning

A discovered handler can't be registered in DI, so it is skipped and dispatching its request would throw
at runtime. The causes are an **open generic** handler (its type parameters can't be closed at
registration time), a handler with **no public constructor** (the container can't build it), and a handler
the generated registry can't **name** — one declared `file`-local, or `private`/`protected` at any level of
its containing chain. That last group used to emit code that didn't compile (CS0234 / CS0122) instead of
being skipped.

```csharp
public sealed record GetValue : IQuery<int>;
public sealed class PrivateHandler : IQueryHandler<GetValue, int>
{
    private PrivateHandler() { }                                          // ✗ RASK029: no public ctor
    public Task<int> Handle(GetValue query) => Task.FromResult(1);
}
```

**Fix:** give the handler a public constructor, make it a closed (non-generic) type, or raise its
accessibility to at least `internal` and move it out of a `file`-local declaration. A request with
*no* handler at all is not flagged (the handler may live in another assembly) — it throws a clear
`InvalidOperationException` when dispatched.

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

Code that is not a component needs no `partial` at all: it imports the entries from the project's
generated `Markup` class ([RASK043](#rask043)).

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
**A component name is used in a type that has no chain entries** · Warning

Inside a component the chain's entries are *inherited members*. Everywhere else — a test, a fixture, a
mail or job handler, a static helper — they come from the project's own **`Markup`** class, which Rask
generates into the root namespace (as it generates `Routes`): the framework's tags, the project's own
components and every referenced component library's.

Without it the simple name binds to the component **type** (CS0119) — or, for an element, whose type is
named after its DOM interface (`HTMLDivElement`), to nothing at all (CS0103). Neither compiler error says
why; RASK043 does:

```csharp
namespace Shop.Parts;

internal static class Parts
{
    public static Component Loading() => Div.Class("spinner")["…"];   // ✗ RASK043 — CS0103
}
```

```csharp
namespace Shop.Parts;

using static Shop.Markup;   // ✓ below the namespace line

internal static class Parts
{
    public static Component Loading() => Div.Class("spinner")["…"];
}
```

**The import goes below the `namespace` line.** C# looks a simple name up namespace by namespace, outward,
and reads each namespace's own types *before* the usings written inside it — the usings at the top of the
file come last of all. Up there, a component type in an enclosing namespace (`Shop.OrderReceipt` from
`Shop.Tests`) would win the name and the chain would be CS0119 again; below the `namespace` line the import
wins. For the same reason a component declared in the file's **own** namespace — or nested in a type —
keeps its bare name for the type: reach its entry as **`Markup.X`**, which needs no `using` anywhere under
the root namespace.

A component of yours named after a tag keeps the name in `Markup` too (`Markup.Footer` is your `Footer`);
`Rask.Markup.Footer` is the `<footer>` tag itself.

The compiler's own report is **CS0119** ("'Div' is a type, which is not valid in the given context"),
often with a **CS0021** on the `[…]` that would have carried the children, or a **CS0120** in a static
context — none of which mentions Rask or the one line that fixes it.

**Fix:** add `using static <Root>.Markup;` below the `namespace` line — or, if it was really a component all
along, make it one (**quick-fix available** — the IDE lightbulb adds the import). A component's own chain
written there — `OrderReceipt.OrderId(…)` — is [RASK118](#rask118). Suppress with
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

**Remote message has no wire encoding** · Error

A message reaches a handler in another process by being *encoded*, and Rask generates that encoder at
compile time rather than discovering it by reflection — which is what lets a remote dispatch publish
clean under the WASM/AOT trimmer. The cost of that choice is that the set of shapes a message may take
is fixed, and a shape outside it has to be reported now rather than failing on the wire.

```csharp
// ✗ RASK053 — an interface names no single concrete type, so the receiver cannot know what to build
public sealed record Search(IFilter Filter) : IQuery<Hit[]>;

// ✓ a concrete type has one shape, so both sides agree on it
public sealed record Search(TextFilter Filter) : IQuery<Hit[]>;
```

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
// ✗ builder.Services.AddRask();
//   builder.Services.AddRask(configureCulture: c => c.SupportedCultures.Add("hu"));   // silently dropped

// ✓ builder.Services.AddRask(configureCulture: c =>
//   {
//       c.SupportedCultures.Add("en");   // the first entry is the default
//       c.SupportedCultures.Add("hu");
//   });
```

**Fix:** pass every option to a single `AddRask` call. The warning fires only for two calls **in the
same method body on the same receiver as written**, so a test file that builds one `ServiceCollection`
per case — or a method configuring two collections side by side — is left alone. See
[configuration](configuration.md) and [localization](localization.md).

## RASK067

**Endpoint shape has no wire encoding** · Error

A parameter or response type of an API endpoint cannot be encoded on the wire, so no typed client
method can call it. The message names the shape and says what is wrong with it — the same walk, and
the same vocabulary, as [RASK053](#rask053) for a CQRS message.

```csharp
[HttpPost("")]
public ActionResult<Post> Create([FromBody] Stream body) => ...;   // ✗ RASK067
```

**Fix:** take a record, a class or a collection of them. A type Rask can encode is one whose public
properties are themselves encodable — the shapes a JSON body can carry. If the parameter is really a
service rather than something the caller sends, mark it `[FromServices]`, and it leaves the client's
signature instead of being reported.

---

## RASK068

**Endpoint has no generated client method** · Warning

The endpoint works over plain HTTP; it just gets no typed caller, because something about it cannot be
expressed as a method signature. The message says which:

- its route has a **catch-all** segment (`{*rest}`), which no single parameter can fill;
- its route names a token **no parameter supplies**, so the client would build a URL with a hole in it;
- it would take a **second request body**, and a request has one;
- its response type is **not statically known** (`IActionResult`, `ActionResult`, `IResult`) and no
  `[ProducesResponseType(typeof(T), 200)]` says what the success case sends.

```csharp
[HttpGet("files/{*path}")]                    // ⚠ RASK068 — catch-all
public ActionResult<string> Read(string path) => ...;

[HttpGet("{id:int}")]                         // ⚠ RASK068 — nothing supplies {id}
public ActionResult<Post> Get() => ...;
```

A warning rather than an error, because one unusual endpoint should not break a build. It is reported
rather than skipped in silence for the opposite reason: a method simply missing from the client reads
as a broken generator, and the author has no way to find out why.

**Fix:** give the route a normal parameter segment, add the parameter it names, return the type
(`ActionResult<Post>` still lets you `return NotFound()`) or declare it with `[ProducesResponseType]` — or accept that
this endpoint is called by hand.

---

## RASK069

**Two endpoints claim one client method** · Error

Two actions on the same controller generate the same client method name — an overload the generator
cannot distinguish, and a CS0111 inside generated code if it were emitted.

```csharp
[HttpGet("{id:int}")] public ActionResult<Post> Get(int id) => ...;
[HttpGet("by-slug/{slug}")] public ActionResult<Post> Get(string slug) => ...;   // ✗ RASK069
```

**Fix:** rename one of the actions. The client method takes the action's own name, so naming them for
what they do — `Get` and `GetBySlug` — fixes the client and reads better on the server too.

---

## RASK070

**Retired.** It said a minimal API's response type was not statically known. Raw minimal APIs are no longer read for a
client (an API is an [Api class](api-endpoints.md#an-api-class)); a controller action of that shape is
[RASK068](#rask068).

---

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

---

## RASK268

**An Api class has no single operation** · Error

An [Api class](api-endpoints.md#an-api-class) is one address and one operation: exactly one public `Query()`,
`Create()`, `Update()` or `Delete()`, taking nothing (a `CancellationToken` at most). None, two, or one taking
parameters is reported, because the method is the HTTP method and the inputs are properties.

```csharp
[Route("/external/api/orders")]
public sealed class Orders : Api
{
    public Task<IReadOnlyList<Order>> Query() => ...;
    public Task<Order> Create() => ...;               // ⛔ RASK268
}
```

**Fix:** one class per operation — `Orders` (`Query`) and `PlaceOrder` (`Create`); an input is a property.

---

## RASK269

**An Api class's route is not an API address** · Error

An Api class needs a `[Route]` whose path has an `api` segment — `/external/api/…` for anyone, `/api/…` (or any other
path with an `api` segment) for the app's own page. Without one the class would be a page address, answered for
anyone and guarded by nothing.

```csharp
[Route("/orders")]                                  // ⛔ RASK269
public sealed class Orders : Api { public string Query() => ""; }
```

**Fix:** `[Route("/external/api/orders")]` for a program outside, `[Route("/api/orders")]` for the app's own page.

---

## RASK270

**An external Api class does not say who may call it** · Warning

Under `/external/`, or with `[External]` on it, anyone reaches the class, so whether anyone is answered is the class's own `[Authorize]`. A class
with neither `[Authorize]` nor `[AllowAnonymous]` is open by omission.

```csharp
[Route("/external/api/fates")]
public sealed class Fates : Api { public string Query() => ""; }   // ⚠ RASK270
```

**Fix:** `[Authorize]` (with a policy or roles where it needs one), or `[AllowAnonymous]` when open is the point.

---

## RASK271

**Two Api classes answer one address and method** · Error

Two classes on the same route (route tokens compared by position, not name) with the same operation would be an
ambiguous match at run time.

**Fix:** give one of them its own address, or make one of them the other's operation.

---

## RASK272

**An Api class's property is no input** · Error

A public settable property of an Api class is an input, and it has to come from somewhere: a `{token}` of the same
name in the route, `[QueryParam]`, or — for `Create` and `Update` only — the JSON body. A `Query` or `Delete` has no
body, so a plain property there is read from nowhere.

```csharp
[Route("/external/api/fates")]
[Authorize]
public sealed class Fates : Api
{
    public int[] Ids { get; set; } = [];             // ⛔ RASK272
    public string Query() => "";
}
```

**Fix:** `[QueryParam]` on it, a `{Ids}` token in the route, or make it non-public if it is not an input.

---

## RASK273

**A raw minimal API** · Warning

`MapGet`, `MapPost`, `MapPut`, `MapPatch`, `MapDelete` or `MapMethods` in an app that has Rask's Api classes. Rask
cannot see that endpoint: it gets no typed client, no OpenAPI entry and none of the compile-time checks above.

**Fix:** write it as an [Api class](api-endpoints.md#an-api-class). Where a raw endpoint is the point (a webhook that
reads the raw body, a health probe), opt the project in with `<RaskMinimalApis>true</RaskMinimalApis>`.

