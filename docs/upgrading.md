# Upgrading Rask

> **Moving an app's model onto aggregates instead?** That is [Upgrading to the domain way](upgrading-to-domain.md).

Rask is before 1.0, so a release can remove an API outright rather than keep a deprecated twin of it. This page
lists what a released version took away and what replaces it, so an app written against an older release — or an
answer written from one — finds its way to the current API. The guides describe only the current API; the
[CHANGELOG](../CHANGELOG.md) has the reasons and the full detail of every change.

Everything below was gone by **0.24.0**. A removal still on `main` and not yet in a release is noted in the guide it
belongs to and in the CHANGELOG's *Unreleased* section until the next release ships it.

## Validation (next release; on `main`)

DataAnnotations validation and FluentValidation are gone (CHANGELOG *Unreleased*). A leftover is a compile error with a
quick-fix, so the build lists every site; this table is what each one becomes.

| Removed | Use instead |
| --- | --- |
| `[Required]` on a hand-written model's member | Hold it without `?`: a value type, a typed id or a value object is required by its type (a typed id at its default is unset). RASK369's fix removes the attribute and the `?`. |
| `[StringLength]`, `[MaxLength]`, `[MinLength]`, `[Length]`, `[Range]`, `[RegularExpression]`, `[EmailAddress]`, `[Phone]`, `[Url]` | A value object: `public sealed partial record FullVin(string Value) : Text(Value, MinLength: 17, MaxLength: 17, Upper: true);` — or `Number`, `Integer`, `Day`, `Email`, `Phone`, `Url`. RASK369's fix drafts it from the attributes. |
| `[DataType(DataType.Date / MultilineText / Password)]` | A value object of that kind: `Day`, `Multiline`, `Password` (a `DateTime` that is a day becomes a `Day` record over `DateOnly`, with its column). RASK369. |
| `[Compare]`, `[CreditCard]`, `[AllowedValues]`, `[DeniedValues]`, a custom `ValidationAttribute` | The model's `Rules()` (`IRules`), or an aggregate's `Saving()`. RASK369. |
| `IValidatableObject` / `IAsyncValidatableObject` | `IRules`: `public async IAsyncEnumerable<Problem> Rules()` with `Problem.At(Member, "…")` / `Problem.Whole("…")`; on an aggregate, `Saving()`. RASK370's fix converts the simple yields. |
| `AbstractValidator<T>`, an in-type `static Rules`, the `Rask.Validation.FluentValidation` package | A value object per value, `Rules()` across members; drop the package reference. |
| `[SkipValidation]` | Nothing: the walk already skips unloaded navigations, the lazy loader and value objects. |
| `RaskValidation.RegisterRequiredFields` / `RegisterFieldRules` in an app's static constructor | A typed id or value object held without `?` on the model, and its rules in its type or `Rules()`. Still compiles, hidden: it is for generated code. |
| A thrown `System.ComponentModel.DataAnnotations.ValidationException` turned into field failures | Throw `UnprocessableContent` / `FieldsRefused`. |
| `AddValidation(o => o.LocalizerProvider = …)` resource keys (`RequiredAttribute_Error`, …) | Nothing to translate: the sentences are the value objects' and `Rules`' RaskString keys. |
| RaskString `ValidationLength`, `ValidationTooMany`, `ValidationTooFew`, `ValidationCount`, `ValidationBetween`, `ValidationUrl`, `ValidationCreditCard`, `ValidationMatch`, `ValidationNotAllowed`, `ValidationInvalid`, `ValidationAboveAndAtMost`, `ValidationAtLeastAndBelow`, `ValidationAboveAndBelow`, `ValidationAbove`, `ValidationBelow`, `ValidationExactLength`, `ValidationBase64` | Delete the catalog entry; nothing says them now. |

A save now checks a bare column too: a string past `HasMaxLength`, a decimal with more whole digits than
`HasPrecision(p, s)` leaves, and a null in a NOT NULL string column are refused under the field before anything is
written — where SQLite used to keep such a value.

### What TA and Eszaf change at the bump

Checked against their `main` on 2026-12-15:

- **TA** (`main` 0d14ec8f)
  - `Ta/Features/Supplies/SupplyForm.cs:21-22` — `[Required] public DateTime? Delivered { get; set; } = LocalTime.NowToTheMinute();`
    → `public DeliveryMoment Delivered { get; set; } = DeliveryMoment.Create(LocalTime.NowToTheMinute());`, and
    `SupplySave.cs:22` `DeliveryMoment.Create(form.Delivered!.Value, nameof(form.Delivered))` → `form.Delivered`.
  - `Ta/Features/Supplies/Supply.cs:64` and `:77` — `[DataType(DataType.Date)] InvoiceMoment? dateOfInvoice,
    [DataType(DataType.Date)] InvoiceMoment? dateOfPayment` → an `InvoiceDay(DateOnly Value) : Day(Value)` value object
    for both parameters and their properties (owner V8): a column change and a migration, after a prod pre-check that
    every stored invoice and payment moment is at midnight.
  - `[Display]` stays everywhere. Its bare columns (`HasMaxLength(1000)` ids and codes) are now also checked by the save,
    as SQL Server already did.
- **Eszaf** (`main` 359c0512)
  - `Eszaf/Features/Vehicles/VehicleDetails.cs:26-27` — `[StringLength(17, MinimumLength = 17, ErrorMessage = "Az
    alvázszám 17 karakter.")] public string? Vin` → `public sealed partial record FullVin(string Value) : Text(Value,
    MinLength: 17, MaxLength: 17, Upper: true, Message: "Az alvázszám 17 karakter.");` and `public FullVin? Vin`
    (the plan's conversion); `Vehicle.cs:150` `Vin.CreateOptional(details.Vin?.ToUpperInvariant(), nameof(Vin))` →
    `Vin.CreateOptional(details.Vin?.Value, nameof(Vin))`.
  - `Features/Loaders/LoaderPage.cs:20-21`, `Features/ManualTransactions/ManualTransactionInput.cs:17-26`,
    `Features/Supplies/SupplyDistribution.cs:19-20` — delete the static-constructor `RaskValidation.RegisterFieldRules` /
    `RegisterRequiredFields` calls and hold the members as typed ids without `?` (owner V7; they still compile, but are
    generated-code only).
  - `Features/Shared/Endpoints/Rules.cs` (`ApiRules`, a 400 with FluentValidation's English) and
    `Features/DeliveryNotes/Request.cs:13` (`Broken()`) → the request implements `IRules` and the endpoint answers the
    422 problem (owner V10; may ship without prior partner notice). `Eszaf.Tests/Features/Shared/MachineFormatsTests.cs:50`
    follows.
## Hosting (on `main`, next release)

| Changed | Use instead |
| --- | --- |
| `builder.Services.AddRask(…)` on a host wired by hand | `builder.AddRask(…)`, every argument the same. The old form still works and is warning [RASK372](diagnostics.md#rask372), whose quick-fix rewrites it. The builder's registers the app's own classes its pages ask for when the host is built, so a class `Program.cs` registers itself is registered once. |
| `app.Services.AddScoped<OpsStats>()` for a class a page or component asks for | Nothing: the build registers it ([app services](getting-started.md#app-services)). An explicit line still wins. |

Downstream hand-wired hosts switch with one line each at their next Rask bump: TA `Program.cs:48`, Eszaf `Program.cs:91`,
and Eszaf's `SignInNetworksTests.cs:80` and `HansaSignInTests.cs:75`.

## The CLI

| Removed | Use instead |
| --- | --- |
| `rask new --auth` | Nothing: accounts are a battery like the rest, on by default. `rask new` refuses the flag by name; auth is always registered, and quiet in an app that declares no `User : IUser`. |
| `--data`, `--jobs`, `--all-batteries` and the other positive battery flags | Every battery is included; drop one with `--no-<battery>`. The old flags fail with a message naming the replacement instead of being accepted and disregarded. |
| `OptInFlags` (#854) | Languages are configured in appsettings.json (`Rask:Cultures`, the first entry the default), never on the command line. |

## Rendering and navigation

| Removed | Use instead |
| --- | --- |
| `NavigationQuiescenceTimeout` | Nothing: a page reached in place is sent at once and what its `OnMount`/`OnUpdated` read follows in the next frame. An appsettings key of that name is ignored. |

## CQRS and events

| Removed | Use instead |
| --- | --- |
| `Notify` | Inject `IDispatcher` where one is to hand. |
| `IBroadcast` / `Topic<T>` | An event is the message: `IDispatcher.Publish(event)` runs its `IEventHandler`s and reads again every open query that hears it (`.On<T>()`). See [Queries and commands](query.md#a-query). |
| `IOutboxEvent`, `RaskDataOptions.DispatchDomainEventsInProcess` | `IEventHandler<T>` runs in memory after the commit; `IDurableHandler<T>` gets its own outbox row in the same transaction. See [the outbox](outbox.md). |
| `IQuery<T>` + `IQueryHandler<TQuery, T>`, `dispatcher.Query(…)` / `Dispatcher.Query(…)` | A read at the call site: `Query<Order?> Order => Query(() => Orders.Find(id));`, or the aggregate's read face. See [queries](query.md). |
| `ICommand` / `ICommand<T>` + `ICommandHandler<…>`, `dispatcher.Send(…)` / `Dispatcher.Send(…)` | The aggregate's entry: `await Supply.Add(form);` (on a page `Command(() => Supply.Add(form))`). An outside caller posts to a plain [minimal API](http-endpoints.md) that calls the entry. |
| `ICommandHandler<TJob>` over a job | `IJobHandler<TJob>` (RASK349's quick-fix writes it). See [jobs](jobs.md). |
| `IPipelineBehavior<,>`, `RequestHandler<T>`, `CqrsOptions.AddBehavior` / `AddOpenBehavior` | Nothing: there is no request pipeline. Delete them. |
| `ValidationBehavior`, `IRequestValidator<T>`, `IRemoteRequestValidator`, `CqrsOptions.ValidateRequests`, `Rask:Cqrs:ValidateRequests` | The rule on the value object, the aggregate's `Saving()` or a unique index — every save asks it. A job's payload is checked at `Jobs.Enqueue` by its own `IRules.Rules()`. See [validation](validation.md#a-writes-rules-are-the-domains). |
| `CqrsOptions.HandlerLifetime`, `Rask:Cqrs:HandlerLifetime` | Nothing: an event handler is transient. The key refuses to start the app — delete it. |
| `RequestValidationError` (public) | Internal; `UnprocessableContent.Failures` / `Errors` carry what was refused. |
| `Unit` | Nothing: a method that answers nothing returns `Task`. |
| `IPolicyEvaluator`, `IDispatchPrincipal` | Rask.Core's authorization: `user.IsAuthorized(…)`, `[Authorize]` on an entry. A job handler's `[Authorize]` still decides who sees its work on the bell. |
| `[RaskCqrsTransport]`, `IRemoteDispatch`, remote publish | A plain minimal API (`MapGet`/`MapPost`), called with an `HttpClient`. |
| `[LocalOnly]` | Nothing: nothing crosses a process, every event is local. RASK349's quick-fix deletes the attribute. |
| `Test.Refuses(() => Dispatcher.Send(new AddSupply(form)))` | `Test.Refuses(() => Supply.Add(form))` |
| The `Rask.Cqrs` package, `using Rask.Cqrs;` | Nothing: the events are in the `Rask` package, namespace `Rask`, which every app imports. Drop the `PackageReference`; the quick-fix on CS0234 deletes the `using`, and `Rask.Cqrs.IEvent` reads `Rask.IEvent`. |
| `Dispatcher.Publish(e)`, `Dispatcher.IsOn` | `Events.Publish(e)`, `Events.IsOn` — the same static class as `Events.Fake()`. Quick-fix on CS0103, Fix all included. |
| `IDispatcher` | `IEvents`. Quick-fix on CS0246. |
| `CqrsRegistry`, `CqrsOptions` | `EventRegistry`, `EventOptions`. Quick-fix on CS0103/CS0246. |
| `AddRaskCqrs(…)` | `AddRaskEvents(…)`, every argument the same. Quick-fix on CS1061. |
| `Rask:Cqrs` in appsettings | `Rask:Events` (`EventPublishStrategy`, `StopOnFirstEventException`). A key left under `Rask:Cqrs` refuses to start the app. |
| `Rask.Cqrs.DurableEvent` | `Rask.Outbox.DurableEvent`. Quick-fix on CS0234. |
| `host.Configure(c => c.Cqrs.Off())` (WebAssembly) | Nothing: events are always on. Delete the line. |
| `<RaskCqrsCodec>` | `<RaskOffThreadCodec>`. |
| `WorkReported.At` as a `DateTime` | A `Moment`: `e.At.Utc`, `Format.Moment(e.At)`. |

## Data

| Removed | Use instead |
| --- | --- |
| `ITimestamped`, `IVersioned`, `IValueObject`, `[SkipModel]` | The traits a table carries are marker interfaces beside the aggregate's base (`IBelongsTo<T>`, …); the operations are public one-liners the aggregate writes (`Create`, `Update`, `Delete`), read like a sentence. See [Domain modelling](domain.md). |
| `ISoftDeletes`, `ISoftDeletable` (and `DeletedAt`, `SoftDeleteInterceptor`, the query filter that hid deleted rows) | Every delete is a real delete: open it with `public new void Delete() => base.Delete();`. To keep the row, declare [`public Moment? ArchivedAt { get; }`](domain.md#archiving-archivedat) and open `Archive()` / `Restore()` — `X.Archive(id, version)` / `X.Restore(id, version)`, `x.ArchivedAt`, `X.Where(…).WithArchived()` for `IgnoreQueryFilters()`. Migrating: the next `rask db add` adds `ArchivedAt` and copies the `DeletedAt` stamps into it by itself (`deleted_at` into `archived_at`), so rows already stamped are archived after it — still hidden, read-only, kept — and the `DeletedAt` is dropped by the migration after; an aggregate that declares no `ArchivedAt` sees the column retired and then dropped, and its migration fails while rows it hid are left — delete them first with `X.DeleteWhere(…)`, or declare `ArchivedAt`. The column is dropped by the second migration after the change, not the first ([what leaves the model](data.md#what-leaves-the-model-kept-one-migration-dropped-by-the-next)). `Rask.Auth`'s `Session` and `Passkey` no longer soft-delete: ending a session sets `ExpiresAt` to now and the prune removes the row, and the upgrade's migrations delete the sessions that were signed out and the passkeys that were removed, so neither signs anyone in again. |
| A migration scaffolded by 0.24.1-alpha.0.3376–3404 that relaxes a column to `NULL` (`nullable: true`, then a `rask_retired_in_this_run` step) (unreleased) | The release before still reads that column as never null, and throws on the rows the new one adds while both run. Not deployed yet: remove it and scaffold again, or make it `nullable: false` with a `defaultValueSql:` the old release can read (`SYSUTCDATETIME()`, `now()`, `''`, `0`). Delete an `UpdateData` with `columns: new string[0]` from it too, and, to run it as a SQL Server script, every `CREATE TABLE #rask_retired_in_this_run` but the first. Deployed already: nothing to do once the old release is stopped. See [What leaves the model](data.md#what-leaves-the-model-kept-one-migration-dropped-by-the-next). |
| `IVersioned` | Nothing: every aggregate has a `Version`. Every entry comes in two overloads, `X.Op(id, version, …)` (refuses a stale save, what a form uses) and `X.Op(id, …)` (loads the aggregate as it now stands; a direct call without a version is unchecked). |
| `IHasTimestamps`, `IHasCreatedAt`, `IHasUpdatedAt` | Declare the stamps: `public Moment CreatedAt { get; }` and `public Moment UpdatedAt { get; }`, get-only. Rask stamps `CreatedAt` on add and `UpdatedAt` on every save that changes the row. Nothing is inherited from `Entity<TId>` any more: a class that declares no stamp has no stamp column. |
| `IInfrastructure` | Nothing: Rask knows its own plumbing tables, and an app table that is plumbing is not an aggregate. |
| `IBroadcasts` | Nothing: every committed save already outdates every open live query that reads it, across sessions ([RASK208](diagnostics.md#rask208)). |
| `IHasForm`, `IHasCreateForm`, `IHasUpdateForm` | the `Create` and `Update` openers, and a form over their requests ([RASK207](diagnostics.md#rask207)). |
| `Form.For(X.Create)`, `Form.For(X.Update, id)`, `Form.For(X.Step, id)`, `OperationForm<T>` | `Ui.Form.Model(Model).OnSubmit(r => X.Create(r))[r => …]` over `X.CreateRequest Model = new();`, and over `Query(() => X.UpdateRequest.Of(Id))` for an update or a step ([RASK337](diagnostics.md#rask337), quick-fix). `.OnSaved(…)` and `.Saved("…")` go into the submit, after the entry; `.Starting(…)` into the request or its query; `.Missing(…)` is the form's own sentence, and the page answers 404. The aggregate must be `partial`. |
| `X.Editor(…)`, `UiAggregateEditor`, `Routes.XsPage().New()` / `.Edit(id)`, `/xs/new`, `/xs/{id}/edit` | Two [pages over the list](forms.md#an-entrys-form-in-a-flyout): `[Route("/xs/create"), Over<XsPage>]` and `[Route("/xs/{Id}/update"), Over<XsPage>]`, linked with `Routes.XCreate()` and `Routes.XUpdate(id)`; the Delete is the row menu's `.Remove(…)` or a button of the page's own. |
| `XInput`, `XCreateInput`, `XUpdateInput`, `XStepInput`, `XInput.Of(id)` | The entry's request: `X.CreateRequest`, `X.UpdateRequest.Of(id)`, `X.StepRequest.Of(id)` — in `Test.FormShows` too. |
| `User.Create(name, password, …)`, `User.Update(id, [version,] name, password, …)` | `User.Create(new() { Name = …, Password = …, … })`, `User.Update(id, new() { … })` ([RASK381](diagnostics.md#rask381), quick-fix): what is not said stays, a blank password too. |
| `RaskString.EditorNew`, `EditorEdit`, `EditorDelete`, `EditorDeleteQuestion`, `EditorDeleteHeading`, `EditorSaved`, `EditorDeleted` | Nothing: the headings and the questions are the page's own. Take them out of an app's catalog. |
| `b.NoOverlap(key, x => x.Period, …)`, with `.WithinRootTenant()` or `.AcrossTenants("…")` (unreleased) | The range says it of itself: `record ChipPeriod(DateTime From, DateTime? To) : Range(From, To), Exclusive<ChipCode, Tenant>;` — the key's types as type arguments, the tenant (the row's own, or a child's root's) for `.WithinRootTenant()`, none for `.AcrossTenants`. The quick-fix on the compiler's CS1061 at the old call writes it and deletes the line (Fix all included). See [Non-overlapping ranges](data.md#non-overlapping-ranges). |
| `b.NoOverlap(…).Where(x => …)` (unreleased) | No quick-fix: the condition moves onto the range as `ExclusiveWhen<TEntity>` with `public static Expression<Func<TEntity, bool>> When => x => …;` beside the `Exclusive<…>`. |
| `b.NoOverlap(key, x => x.StartsAt, x => x.EndsAt, …)`, the two-ends overload (unreleased) | No quick-fix: hold the two columns as one range value object (`record Booked(DateTime From, DateTime? To) : Range(From, To), Exclusive<Room>`, mapped onto the old columns), then say `Exclusive<…>` on it. |
| A `NoOverlap` key the type cannot say — a `string`, an `int` foreign key (unreleased) | No quick-fix: wrap the key in a value object of its own (or hold the reference as `BelongsTo<X>`), then say it as a type argument. |
| Rows that already overlap when `Exclusive<…>` first reaches a table (unreleased) | Clean the overlaps first. On PostgreSQL the migration refuses: the exclusion constraint cannot be added over rows that break it, so it fails and leaves the table as it was. SQL Server and SQLite let existing rows stand and refuse only a new or moved overlap. |

The markers `IVersioned`, `IHasTimestamps`, `IHasCreatedAt`, `IHasUpdatedAt` and `IInfrastructure` are
[RASK365](diagnostics.md#rask365), an error; its quick-fix (Fix all) removes the marker and declares the stamps it
asked for. A stamp declared with a setter is an Info, and the quick-fix makes it `{ get; }`. Then run `rask db add`:
it produces one migration that adds `Version` (default 1) to each aggregate table that lacked it, so existing rows
start at 1 and new rows start at 1. A call that passed no version before (an aggregate that was not `IVersioned`) now
binds the unchecked overload and behaves as it did. A table seeded with `HasData` whose rows name no `Version` (an
anonymous seed) gets the database default `1` on that column, so its seed builds and its rows start at 1 too; no other
table's schema changes.

## Values

| Removed | Use instead |
| --- | --- |
| `Timestamp` (not yet in a release; on `main`) | `Moment`, held as it is: `public Moment CreatedAt { get; }`, `Moment.Now`, `Moment.At(instant)`, `Moment.Create(utc)` — the same members, the same UTC column (`timestamptz` on PostgreSQL, `datetime2` on SQL Server, the same text on SQLite) and the same wire, so the next migration is empty. [RASK368](diagnostics.md#rask368)'s quick-fix writes `Moment` in place of `Timestamp`, and Fix all does a whole solution. Not called a timestamp because SQL Server's `timestamp` is a row version and PostgreSQL's a wall-clock time without a zone. `Day` is held as it is the same way (`new Day(date)`). |

## The UI kit

Each `Ui.*` component below was rebuilt as Flux UI's own, and nothing beyond Flux's surface stayed.

| Component | Removed | Use instead |
| --- | --- | --- |
| Toast | the page-owned `Ui.Toast.Message(…).OnDismiss(…)`, `Ui.Toaster` | the layout's `Ui.Toast`, placed once beside its `Outlet` |
| Checkbox, radio, switch | `Tone`/`Size`, `Options(...)`, `Layout(Ui.ChoiceLayout.X)`, `CheckAll()` | option children; `Ui.CheckboxAll` inside `Ui.CheckboxGroup` |
| Slider | `Ui.Range` | `Ui.Slider.Bind(() => m.Amount).Min(0).Max(100).Step(10)` |
| OTP | `Joined`, `Tone`, `Size`, `Hint`, `Description`, `Badge`, `Invalid`, `AccessibleLabel`, required `Length` | `Ui.OtpGroup` for `Joined`, `DescriptionTrailing` for `Hint`; the bound member's message marks the cells |
| Input, textarea | `Ui.Search`, floating labels/`Floating`, `Hint`, `Tone`/`Error("…")`, `AccessibleLabel`, `ShowValidating`, `AutoSize`, `Ui.Resize`, the old `Size`/`Variant` | `Ui.Input.Icon(Ui.IconName.MagnifyingGlass)`, `Description`, `Invalid()` + `Ui.Error.Message("…")`, `Rows(UiTextareaRows.Auto)`, `Resize` |
| Select | `.Options(list)`, `Ui.MultiSelect`, `Native()`, `OptionTemplate`, `OptionGroup`, `OptionDisabled`, `Filter((v, text) => …)`/`OnSearch`/`Loading`, `EmptyText`/`LoadingText`, `SelectAll()`, `Chips(n)`, `Floating`, `Tone`, the old `Variant`/`Size`, `Hint`, `AccessibleLabel` | option children, `.Listbox`, the option's children/`Icon`/`Avatar`/`Description`, `Ui.SelectGroup`, `Ui.SelectOption.Disabled()`, `Filter(false)`, `Empty`, `Description`, `Label` |
| Calendar, date picker | the `Label`/`Month`/`OnMonth`/`FirstDay`/`Hint` steps, `Ui.DatePicker.Values` | the mode step that opens the control: `Ui.Calendar.Bind(() => m.Day)` and its range and multiple forms |
| File input | `Ui.FileInput` and its `Dropzone()` | `Ui.FileUpload` with `Ui.FileUploadDropzone`; a plain file field is `Ui.Input.Of<string>().Type(InputType.File).OnFiles(…)` |
| App frame | `Ui.Shell`, `Ui.TopBar`, `Ui.SidebarFooter`, the page-heading `Ui.Header.Title(...)`, `Ui.AppFrame` (RASK362) | Flux's sidebar layout written out ([an app's layout](ui-kit.md#an-apps-layout)): `Ui.Sidebar`, `Ui.Header`, `Ui.Main`, the page's own `Ui.Breadcrumbs`, a profile menu item running `User.SignOut()` |
| Separator | `Ui.Divider` | `Ui.Separator` |
| Fieldset, label | `Ui.Fieldset.Text`/`Help`, the old `Ui.Label.Text` | `Ui.Fieldset.Legend("…").Description("…")` |
| Accordion | `Ui.Collapse`, `Ui.AccordionSection`, `Ui.Marker` | `Ui.Accordion[Ui.AccordionItem.Heading("…")["…"]]` |
| Icon | the kit's names `Close`/`Search`/`Warning`/`Gear` | Heroicons' own names: `XMark`, `MagnifyingGlass`, `ExclamationTriangle`, and a cog is `Cog6Tooth` |
| Pagination | `Pages`/`Current` | `Ui.Table.Paginate(…)` |
| Timeline | `Ui.Timeline.Vertical` | nothing: vertical is the default |
| Swap | `Ui.Swap` | `Ui.Toggle.OnIcon(…).OffIcon(…)` |

The [UI kit guide](ui-kit.md) and each component's page on [rask.sh/ui](https://rask.sh/ui/) show the current API.
