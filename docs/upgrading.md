# Upgrading Rask

> **Moving an app's model onto aggregates instead?** That is [Upgrading to the domain way](upgrading-to-domain.md).

Rask is before 1.0, so a release can remove an API outright rather than keep a deprecated twin of it. This page
lists what a released version took away and what replaces it, so an app written against an older release — or an
answer written from one — finds its way to the current API. The guides describe only the current API; the
[CHANGELOG](../CHANGELOG.md) has the reasons and the full detail of every change.

The first section lists what `main` has removed since the last release (0.24.0) — what the next release takes away.
Everything after it was gone by **0.24.0**.

## On `main`, not yet released

Most of these are a compile error or a diagnostic whose IDE quick-fix rewrites the call site; the CHANGELOG's
*Unreleased* section has the detail.

| Removed | Use instead |
| --- | --- |
| `b.Operation(…, roles: …)`, `b.Writes(roles: …)`, `[WrittenBy]` | ASP.NET's `[Authorize(Roles = …)]` on the aggregate, a step, the factory or `DeletionRules()`. See [who may write it](domain.md#who-may-write-it). |
| The generated `X.MayY` | `await Current.IsAuthorized<X>(nameof(X.Y))`, or `Authorize<X>(nameof(X.Y))[…]` in markup. |
| `Authorize.Role("x")`, `Authorize.Roles("a", "b")`, a bare `Authorize[…]`, `.Authorizing(…)` | `Authorize("x")`, `Authorize("a,b")`, `Authorize()[…]`, `.Checking[…]`. See [declarative gating](authentication.md#declarative-gating). |
| `IHasForm`, `IHasCreateForm`, `IHasUpdateForm`, the generated `XModel`, `X.Model(id)`, `x.ToModel()` | `IUpdatable`, and `Form.For(X.Create)` / `Form.For(X.Update, id)` (RASK207). |
| `Validate()`, `ValidateDelete()` found by name | `protected override async IAsyncEnumerable<Problem> Rules()` / `DeletionRules()` (RASK203). |
| `await x.Delete()` deleting at once | `x.Delete(); await x.Save();` |
| `IEventHandler<T>`, `IDurableHandler<T>`, `OnDelete()` | `static Task On(E e, …)` on the aggregate or a static class (durable), `[Immediate]` for in memory, `static Task On(XDeleted e)` for a delete (RASK204, RASK206). |
| `IBroadcasts` | Nothing: a live query refreshes after a save that touches what it read (RASK208). |
| `Rask.Core.Forms.PickedFile` | `Rask.Values.Upload` (same members). |
| `RASK177` covering raw SQL under `<RaskStrict>` | `RASK209`; a project with migrations that call `Sql(…)` sets `<RaskLegacyMigrationsThrough>`. |

`events.Published<T>()` in a test is `events.Raised<T>()` now; the old name still compiles.

## The CLI

| Removed | Use instead |
| --- | --- |
| `rask new --auth` | Nothing: accounts are a battery like the rest, on by default. `rask new` refuses the flag by name; auth is always registered, and quiet in an app that declares no `User : Authenticatable`. |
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
| `IBroadcast` / `Topic<T>` | An event is the message: `IDispatcher.Publish(event)` runs its `On(E e)` handlers and hands it to every open subscription (`QueryClient.Subscribe<T>()`). See [Subscriptions](subscriptions.md). |
| `IOutboxEvent`, `RaskDataOptions.DispatchDomainEventsInProcess` | A `static Task On(E e)` handler gets its own outbox row in the same transaction; `[Immediate]` on it runs it in memory after the commit. See [the outbox](outbox.md). |

## Data

| Removed | Use instead |
| --- | --- |
| `ITimestamped`, `ISoftDeletable`, `IValueObject`, `[SkipModel]` | The traits a table carries are marker interfaces beside the aggregate's base (`IHasTimestamps`, `IVersioned`, `ISoftDeletes`, `IUpdatable`, …), read like a sentence. See [Domain modelling](domain.md). |

## The UI kit

Each `Ui.*` component below was rebuilt as Flux UI's own, and nothing beyond Flux's surface stayed.

| Component | Removed | Use instead |
| --- | --- | --- |
| Toast | the page-owned `Ui.Toast.Message(…).OnDismiss(…)`, `Ui.Toaster` | the frame's `Ui.Toast`, mounted once by `Ui.AppFrame` |
| Checkbox, radio, switch | `Tone`/`Size`, `Options(...)`, `Layout(Ui.ChoiceLayout.X)`, `CheckAll()` | option children; `Ui.CheckboxAll` inside `Ui.CheckboxGroup` |
| Slider | `Ui.Range` | `Ui.Slider.Bind(() => m.Amount).Min(0).Max(100).Step(10)` |
| OTP | `Joined`, `Tone`, `Size`, `Hint`, `Description`, `Badge`, `Invalid`, `AccessibleLabel`, required `Length` | `Ui.OtpGroup` for `Joined`, `DescriptionTrailing` for `Hint`; the bound member's message marks the cells |
| Input, textarea | `Ui.Search`, floating labels/`Floating`, `Hint`, `Tone`/`Error("…")`, `AccessibleLabel`, `ShowValidating`, `AutoSize`, `Ui.Resize`, the old `Size`/`Variant` | `Ui.Input.Icon(Ui.IconName.MagnifyingGlass)`, `Description`, `Invalid()` + `Ui.Error.Message("…")`, `Rows(UiTextareaRows.Auto)`, `Resize` |
| Select | `.Options(list)`, `Ui.MultiSelect`, `Native()`, `OptionTemplate`, `OptionGroup`, `OptionDisabled`, `Filter((v, text) => …)`/`OnSearch`/`Loading`, `EmptyText`/`LoadingText`, `SelectAll()`, `Chips(n)`, `Floating`, `Tone`, the old `Variant`/`Size`, `Hint`, `AccessibleLabel` | option children, `.Listbox`, the option's children/`Icon`/`Avatar`/`Description`, `Ui.SelectGroup`, `Ui.SelectOption.Disabled()`, `Filter(false)`, `Empty`, `Description`, `Label` |
| Calendar, date picker | the `Label`/`Month`/`OnMonth`/`FirstDay`/`Hint` steps, `Ui.DatePicker.Values` | the mode step that opens the control: `Ui.Calendar.Bind(() => m.Day)` and its range and multiple forms |
| File input | `Ui.FileInput` and its `Dropzone()` | `Ui.FileUpload` with `Ui.FileUploadDropzone`; a plain file field is `Ui.Input.Of<string>().Type(InputType.File).OnFiles(…)` |
| App frame | `Ui.Shell`, `Ui.TopBar`, `Ui.SidebarFooter`, the page-heading `Ui.Header.Title(...)` | `Ui.AppFrame` with `Ui.SidebarNav` |
| Separator | `Ui.Divider` | `Ui.Separator` |
| Fieldset, label | `Ui.Fieldset.Text`/`Help`, the old `Ui.Label.Text` | `Ui.Fieldset.Legend("…").Description("…")` |
| Accordion | `Ui.Collapse`, `Ui.AccordionSection`, `Ui.Marker` | `Ui.Accordion[Ui.AccordionItem.Heading("…")["…"]]` |
| Icon | the kit's names `Close`/`Search`/`Warning`/`Gear` | Heroicons' own names: `XMark`, `MagnifyingGlass`, `ExclamationTriangle`, and a cog is `Cog6Tooth` |
| Pagination | `Pages`/`Current` | `Ui.Table.Paginate(…)` |
| Timeline | `Ui.Timeline.Vertical` | nothing: vertical is the default |
| Swap | `Ui.Swap` | `Ui.Toggle.OnIcon(…).OffIcon(…)` |

The [UI kit guide](ui-kit.md) and each component's page on [rask.sh/ui](https://rask.sh/ui/) show the current API.
