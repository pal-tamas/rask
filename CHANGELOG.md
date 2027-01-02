# Changelog

One or two lines a change: what changed, and what to write instead. The commit holds the reasons, the guide the use.
A change that breaks a call site starts with **BREAKING**. What came before is in git (`git log -- CHANGELOG.md`).

## [Unreleased]

<!-- changelog.cs: generated from c7fbcfcac -->

The lines below are written by hand, for the commits up to the one named above. From it on, `scripts/changelog.cs` writes them from the commits, at a release and for the site's changelog page.

### Security
- The page that answers a form sent too early links to itself, whatever path was asked for: `//elsewhere.example` led to that host.
- A form with a handler, pressed before the page's runtime was there, was sent by the browser as a GET, with everything typed, a password too, in the address. It is a POST now, is kept on the page, and is sent once when the runtime is there, unless the words around it have changed by then: in a list without keys it may stand for another row. With no script at all, the server answers that nothing was changed. A form that says `.Attributes(("method", "get"))`, and one with no handler, stay as they are.
- `Authorize(…)[…]` in a keyed row could show its content to someone it doesn't admit: a row that arrived after the first draw, made before a gate without a key, asked only for a signed-in user whatever role the page named, and a kept row went on asking the role it was first drawn with. The writes behind it were refused all the same, by the entry's own `[Authorize]`. It now asks what the page names at this draw; a gate told no rule shows nothing, and throws in development.
- `Authorize(document, "Delete")` and `IsAuthorized` refuse a type that told no rules, such as a base class: they took its writes for open to anyone.

### Removed
- **BREAKING** `Rask.Server` and `Rask.Wasm` bring no components of their own any more: an app that draws names `Rask.Ui` (every new app does). `Rask.Old`'s look of the 404, the 403, a refused form and the toasts is gone from the host, and with it `/css/rask-ui.css` (an app still on `Rask.Old` with no Tailwind sheet sets `<RaskUiWriteStylesheet>true</RaskUiWriteStylesheet>` and puts `UiStylesheet.Href()` in a `<link>` of its own); each is drawn plainly, in the app's own text.
- **BREAKING** `c.Toasts.At(…).For(…)`, `Rask:Toasts` and, on a WASM host, `c.Ui.Off()`. Where toasts stand is said by the toaster: `Ui.Toaster.Position(Ui.ToasterPosition.TopCenter).Timeout(8.Seconds)` once in the layout.

### Added
- `Ui.Select.Items(Invoice.Select(i => i.Country).Distinct().Choices())`: a select takes a source of rows, as `Ui.Combobox` does, and names the chosen one when no row holds it any more.
- `Job.Where(…).ExecuteUpdate(…)`: the rows of Rask's own models (jobs, mails, stored files, sessions) changed in one statement, as RASK187 tells.
- `Ui.Button.Submit` of `Rask.Ui` shows shadcn's spinner while its form saves.
- An app that imports `Rask.Ui` has the dialogs of `.Confirm("…")`, `Confirm.Ask("…")` and an unsaved form without placing them, in the reader's language. One it draws itself is still the one that asks.
- `Invoice.Select(i => i.Country).Distinct().Choices()`: the values the rows hold as a picker's choices, by name in the reader's language. One the picker holds is named even when no row has it any more.
- RASK395 (warning): `Order.AsQueryable().Include(o => o.Lines)` loads no line, and EF Core says nothing. It names `Include`, `ThenInclude`, `AsSplitQuery`, `IgnoreQueryFilters`, `TagWith` and their like after `AsQueryable()`. Write `Order.Include(o => o.Lines).AsQueryable()`.
- `Invoice.Select(Row).OrderBy(Sort, Dir).ThenBy(i => i.Number).Paginate(Page, 15)`: a projected list ordered by the member of its row the address names, `?sort=number`. No name, or one the row doesn't show, leaves the query's own order. Before a `Select` it doesn't compile, because the address could order by a column the page never shows.
- `.Where(Name, (d, name) => d.Name.Value.Contains(name))`: a filter the reader may leave out, on every query. Null, a blank text or an empty list is every row. RASK394 (error) names a value that can never be missing: write a plain `Where`.
- `Where`, `OrderBy`, `ThenBy` and `Distinct` after a `Select`: `await Invoice.Select(i => i.Currency).Distinct()`. Null is one of the values, as in LINQ.
- Countries and currencies come in the order of their names in the reader's language: `OrderBy(i => i.Country)`. `i.Country.DisplayName()` works in a query too.
- `.Choices(i => i.Id, i => Named(i), search: (i, words) => i.Number.Value.Contains(words))`: a picker whose words the app makes.
- `OrderBy(Sort, Dir)` and `Paginate(Page, 15)` on a list in memory, `Paginate` on any `IQueryable`, and `page.Select(row => …)`, which keeps the total and the place.
- `Ui.Field.Bind(() => r.Company).Required(r.Express)`: a field marked as one to be filled only when the page says so, for whatever control stands in it.
- `Ui.Toaster.Position(Ui.ToasterPosition.TopCenter)`: where the toasts stand, with sonner's six places.
- `Pressed.Never(typeof(App).Assembly, with: "Shop.Tests")` in `Rask.Testing`: the handlers no test pressed, by file and line, and the endpoints none asked for. It counts what this project's browser journeys pressed, and what the test project named `with` did.
- `Ui.Toggle.Pressed(_bold).OnPressedChange(on => _bold = on)`: a toggle the page keeps, bound to nothing.
- `Ui.Field.Bind(() => r.Autos)` over a `[Flags]` enum draws a group of checkboxes, one for each named single bit, with the words and descriptions of their `[Display]`. A value named for no bit makes "none" an answer; without one, at least one is asked for. `FieldOption` has a `Description`.
- `Ui.FieldError.Bind(() => r.Lines)`: what the form refuses a whole list for, under the list.
- `.Attributes(…)` on every part and control of `Rask.Ui`, and on what is typed into `Autocapitalize`, `Autocorrect`, `Spellcheck`, `InputMode`, `EnterKeyHint`, `MinLength`, `Debounce`, `Defer`, `Ref`, `OnKeyDown`, `OnFocus` and `OnBlur`; on an input `Min`, `Max`, `Step` and `List` too.
- `Company.IRequest`: what `Company.CreateRequest` and `Company.UpdateRequest` both have, so one method draws the fields of both windows: `Fields(Company.IRequest r) => [Ui.Field.Bind(() => r.ZipCode), …]`. Each form keeps its own request's rules, required marks and messages. A list of rows takes `r.Lines.Add()`, which returns the new row, and `r.Lines.Remove(row)`.
- `AuthError.PasskeyAlreadyAdded`: `User.AddPasskey(…)` on a device that has one says "This device already has a passkey.". `IWebAuthn.Create` throws `CredentialAlreadyRegisteredException` for it.
- `await Confirm.Ask("…")` and `await Confirm.Require("…")`, with `.Heading(…)`, `.No(…)`, `.Yes(…)` and `.Primary()`: a question from code, asked in the app's own dialog, whatever kit draws it.
- `Ui.Sheet`, `Ui.Dialog` and `Ui.Drawer` of `Rask.Ui` on a page over its list (`[Over<…>]`) close back to the list by themselves, its filters and its page kept.
- Files in `Rask.Ui`: `Ui.Field.Bind(() => r.Scan)` over an `Upload`, and `Ui.Input.OnFiles(…)` with `.Accept(…)` and `.Multiple()`.
- The package `Rask.Ui`: shadcn/ui's components as typed C#, in its nova and vega looks. `dotnet add package Rask.Ui`, and `@import "./vendor/rask-ui/nova.css";` in `Styles/app.css`.
- A control of your own stands in a field as it is: `Ui.Field.Bind(() => r.Price)[MoneyField]`. RASK391 (error) names one that holds another type, RASK392 (error) one that has neither a `Bind` nor a `Value`. Its other steps may come first: `MoneyField.Class("w-40").Bind(…)`.
- `Fragment.Key(t.Id)[Dt[…], Dd[…]]`: several children under one key, with no element around them.
- `public BelongsToMany<Lamp> Lamps { get; } = [];`: references to many rows of another aggregate, or of its parts, in a table with no class. An entry takes them as a list of ids, both ends read as rows, and an id that names nothing or another tenant's row is refused under the list. `BelongsToOneOrMany<Lamp>` and `HasOneOrMany<OrderLine>` hold one at least.
- `b.Reference(m => m.Lamps)` says what Rask cannot know of that table: `.ToTable(…)` and `.KeepsRowId()` for one you have, with no migration, `.Unique()` for one owner a row, `.ClearsOnDelete()`, `.OnDelete("…")`. `HasOne<Mast> Mast { get; }` on a lamp then reads its one mast.
- RASK386 (info): a class that only links two entities. Write `BelongsToMany<Lamp>`; the quick-fix does it and keeps the table.
- `X.Delete(ids)`, `X.Archive(ids)` and `X.Restore(ids)`: many in one transaction, every one or none, each refused row named.
- `await Parcel.MoveTo(ids, shelf)`: every step takes the ids of many, in one transaction, every one or none, each refused row named. Write it instead of a loop in `Db.Transaction(…, manyAggregates: "…")`.
- RASK385 (error): `Ui.Form.Model(m)[a, b]` draws nothing. Write `[r => [a, b]]`; the quick-fix does it.
- RASK384 (warning): a component's state set after `ConfigureAwait(false)`. Await without it; the quick-fix does it.
- `Ui.Form` and `Form.Model(query)` take `.Class("…")` and every other step of a plain form.
- `await Ui.Confirm.Require("…")`: Yes goes on, any other answer ends the handler and a form stays open as typed. Write it instead of `if (!await Ui.Confirm.Ask("…")) return;`.
- The Dockerfile `rask new` writes compiles the app ahead of time, so a deployed app starts sooner; the image takes longer to build. In an app you have, add `-p:PublishReadyToRun=true --use-current-runtime --self-contained false` to its `dotnet publish`.
- `data-rask-tooltip="id"` works on the trigger itself, with the bubble anywhere in the page, as well as around the two.
- A first step takes a component's `Data` and `Aria` as pairs: `Ui.Field.Data(("row", "7"))`.
- `FieldScope` and `IFormControl` are public: a control of your own stands in a field, and a field you draw knows its control, its message and its ids.
- `Context.Provide(new QueryFormLook { Loading = …, Failed = …, ChangedMeanwhile = … })[Router]`: how every form over a query waits, fails and tells of a change, said once.
- RASK387 (error): a form's content of one parameter reads `Submitting` or `Error` off its model. Write `[(r, submit) => [ … ]]`.
- RASK388 (error): an id bound with no rows to pick it from.
- `Toast.Show("…")`: a toast of no kind, with no icon.
- `await Toast.Promise(work, "Creating…", o => $"{o.Number} is created", "Not created")`: one toast that says work is going on and then how it ended. A refusal says its own sentence.
- `Toast.Info("…").Close()` takes a toast back.
- `Rask.Ui` has the parts of a chat: `Ui.Bubble`, `Ui.Message`, `Ui.Marker`, `Ui.Attachment`, `Ui.CodeBlock`, `Ui.Trace`, `Ui.MessageScroller` and `Ui.Questionnaire`.
- `Rask.Ui` has shadcn's chart: `Ui.ChartContainer`, `Ui.ChartTooltip`, `Ui.ChartLegend` and their contents. What is drawn in it is written with the parts of `Chart`, under recharts' names: `Chart.BarChart.Data(rows)[Chart.Bar.DataKey((Row r) => r.Desktop)]`.
- SVG attributes that are numbers take one: `Circle.Cx(5).Cy(2.5).StrokeWidth(1.5)`, with a decimal point in every language. Write it instead of `$"{x}"`; the text `.Cx("50%")` stays.
- `data-rask-copied="Copied"` on a `data-rask-copy` button: what it is called, and a screen reader is told, once it has copied.
- RASK390 (error): money or a range of days bound to one input. Write `[Ui.Calendar]` for the days, a control of your own for the money.
- `data-rask-disclosure` on a box and `data-rask-discloses` on its button: a part of the page shown and hidden with no round trip. `data-rask-focus` with no id, beside a field: a press there is a press in the field.
- An image that failed before the page was live runs its `OnError`.
- RASK389 (info): a page number handed to another class's method, where Rask cannot take it back to 1 by itself.
- A chain of a generic component of your own opens with any step: `EditorSheet.Heading("Change").Model(order)`. One that takes a service in its constructor has a chain too, and one no step of which names its type is opened by `Tally.Of<Order>()`.

### Changed
- A prerendered page is there to be read first: the .NET runtime is fetched once the page is painted and the browser idle, at low priority, or at once when the reader presses, types or tabs.
- A browser app downloads the JSON metadata of the web types it uses, not of every one there is: an app with one call through `Navigator` or `Window` downloads 21 KB (compressed) for it, where it was 885.
- A published browser app that calls no web API downloads 875 KB less (compressed).
- A published browser app with `UseRaskSqlite` or `UseRaskFullTextSearch` downloads 608 KB less (compressed): `SqliteDataReader.GetSchemaTable()` is left out where neither the app nor a library of its names it, or `DataTable`. The publish says so.
- A host wired by hand (`builder.AddRask()`, `app.MapRask<App>()`) writes the same document as `RaskApp`: charset and viewport, the script that starts a dark page dark, the app's stylesheet under its version, the built-in toasts, and the dialogs of `.Confirm("…")` and of an unsaved form. What the app's root writes itself stands in its place, once: its charset, its viewport, its `AppearanceScript`, its link to the same stylesheet, its toaster, its dialog.
- On a host wired by hand, in an app with no toaster of its own, a handler that fails leaves the page and says so in a toast with its reference, as on `RaskApp`. To have the page replaced, write `ErrorBoundary[Router]` in the root. A page that can't be drawn is replaced as ever.
- **BREAKING** An enum's member without `[Display]` is shown in words, `InProgress` as "In progress", in selects and radio groups too. Write a `[Display(Name = "…")]` for anything else.
- The choices made of a currency's rows carry its code as the second line, and typing the code finds it; a code's (`: Code`) are called by their names.
- **BREAKING** The devtools' panel is drawn with `Rask.Ui`, so an app that wants them references that package, as every new app does; without it they stay off and say so once at the start. The pill and its bar look the same in every app: they take over none of the page's colours.
- A page is in the reader's browser after about a second, whatever its queries still read: what isn't there shows as being read and follows by itself. It took up to five seconds. A search engine, a link's preview, a check of the site and a print still get the finished page, with its `404` or its redirect.
- A component test sees what a reader sees: what stands in a closed dialog, popover, `<details>` or tab, or under `hidden`, is found by nothing until what opens it is pressed, `await page.Click("Filters")`. The failure names the button. What is inert or waits behind an open window is seen and can't be pressed. `page.Html` and `page.Root` hold everything.
- An app builds faster: the analyzers RASK316 and RASK297 asked the compiler about every member an app reads, and were the costliest of all. The publish's prerender takes the project's `<RaskEntries>Used</RaskEntries>` too.
- **BREAKING** A form over a model with an `OnSubmit` asks before it is left unsaved, with nothing written for it. `.ConfirmLeave(false)` where nothing is lost, as in a sign-in form; `Form.Model(this)` and a form with no `OnSubmit` don't ask.
- A `Ui.Combobox` of `Rask.Ui` in a sheet, a dialog, a drawer or a popover behind a trigger reads its rows as that is first opened, not with the page. Write the fields as they are, not `_open ? fields : null`.
- A `Ui.Combobox` of `Rask.Ui` reads its rows again as it is next opened after a save of what they are read from.
- **BREAKING** `X.DeleteWhere(p)` and `X.UpdateWhere(p, set)` are EF Core's words on the query: `X.Where(p).ExecuteDelete()` and `X.Where(p).ExecuteUpdate(s => s.SetProperty(…))`, with the same stamps, refusals and pages told. The filter may read the rows another one points at. Every row is `X.All.ExecuteDelete()`, and a filter that may be left out, `Where(value, …)`, is refused. RASK187's quick-fix writes the new ones.
- A query result a tenant's pages share is read again by a page that opens a minute after it: what was written past Rask, by raw SQL or by the container before a deploy, is seen then.
- **BREAKING** `When`, `FilterIn`, `FilterBetween`, `SortBy`, `Distinct(key)`, `Query((rows, ct) => …)` and `Paginate(…, sum:)` of a query are gone, and RASK245 with them. Write `.Where(value, (row, value) => …)`, `.Where(ids, (row, ids) => ids.Contains(row.Id))`, `.Where(to, (row, to) => row.At.Day <= to)`, `.Select(Row).OrderBy(Sort, Dir)`, `.Select(key).Distinct()`, `.AsQueryable()` and `.Sum(…)`.
- `<RaskEntries>Used</RaskEntries>` in the project file: a component is given the chain entries its own code names, not every component's, so a large app's generated code, build and formatter take a fraction of the time and memory. Off by default (`All`), where nothing changes. A chain written by another generator needs the name in the component's own code too (RASK397); any other value is RASK396.
- Cancel, and the cross of a sheet or a dialog, ask before unsaved input is lost, as Escape does: every way out of a form with `ConfirmLeave` does. An untouched form and one just saved close at once.
- `await row.ChooseInMenu("edit")` in `Rask.Testing.Playwright` takes the place of `RowMenu.Choose(row, "edit")`.
- A page whose own code writes a `[QueryParam]` member hears `OnUpdated` once the address has followed it, as it does after a link.
- rask.sh: the home page is a whole todo app as its two files; follow what happens in it and the line that does it lights.
- A decimal in `Ui.Input` with a `Scale` of two shows both decimals once the reader has left it and as it is first drawn, 10 000,50. With more or without a `Scale`, none that is a zero at its end, whatever the column gives back.
- Every page downloads 9 KB less script (`rask.js` 115 KB, `rask.wasm.js` 100 KB): WebRTC comes with the first call to `IWebRtc`, and the developer's error panel only in development.
- The pages `rask new` writes: each empty field says what it wants, home greets who is signed in and leads to their devices and to signing out, and a device is "Chrome on macOS".
- Registering tells what is wrong with the address and the password before it asks for the first-run token.
- **BREAKING** `Get("tags")` on a form's `FormData` is the first of several values posted under one name, as in a browser, not the last. `GetAll("tags")` gives them all. Where a hidden `false` stands ahead of a checkbox of the same name, take the hidden field out: `ContainsKey` says whether the box is ticked.
- **BREAKING** A second `.Aria(…)`, `.Data(…)` or `.Attributes(…)` adds its names, where it used to drop the ones before it: `.Aria("label", "Bold").Aria("pressed", "true")` says both. The same name again takes the later value.
- `Routes.SuppliersPage().AsLeft()` is Core's, for an app with any kit or none: the same call, and every page a session shows is remembered.
- `Rask.Testing.Playwright` drives `Rask.Ui`: `Listbox.Choose` a `Ui.Select` and a `Ui.Combobox`, `RowMenu.Choose` a `Ui.DropdownMenu` by an item's key, `Controls.Answer` a `Ui.AlertDialog`, `page.FormErrors()` a `Ui.FieldError`.
- `rask new` draws its pages with shadcn/ui's components, `Rask.Ui`, in the nova look. An app you have stays as it is.
- A deleted row hands keyboard focus to the same control of the next row, else of the one before, else to the list, where it used to fall to the top of the page. Rows need a `Key`; nothing to write.
- **BREAKING** `OnFirstRender` and `OnRendered` do not run while a page is prerendered: nothing is painted and no browser is there. What the page's own HTML needs is loaded in `OnMount`, or with a `Query`.
- **BREAKING** A publish whose page can't be prerendered is red and names the page. It was published without it before, with a line in the log.
- **BREAKING** `Ui.AppearanceScript` is `AppearanceScript`: dark mode is Core's, on every page of a Rask host, with a kit or without. `Rask.appearance` and `Rask.dark` stay.
- **BREAKING** A text over its value object's length is no longer cut: a bound input or textarea has no `maxlength`, the whole text stays with the value object's message under it, and nothing is saved until it fits. Write `.MaxLength(100)` where the browser is to stop; a one-time code keeps it.
- **BREAKING** A `[QueryParam]` member is the address: `Page = 2` in a handler, or a control bound to it, moves it in place of the current history entry, and a list goes back to its first page when a filter it is read under changes. Write that instead of `Go.With("page", "2")` and `.Live().AfterBind(…)`; keep a value that is not for the address in a plain property.
- A day or a time in an address is written as ISO: `?day=2026-03-05`, was `03/05/2026`, which is still read.
- A picker over an id no row has says so: "No such depot."
- **BREAKING** A form's content is handed its model: `Form.Model(m)[r => [ … ]]`. The state of the submit is the second argument: `[(r, submit) => [ … ]]`, over a query too.
- A panel with `data-rask-place` that says `data-side` is told the side it took, and one that grows into view is placed by its own size.
- A page loads the browser script of a calendar, a list with a search, a chart, a colour picker and the like only where one is drawn: `rask-hooks.js` is 56 KB, was 143 KB.
- **BREAKING** The UI kit stands in `Rask.Old`, namespace and package, while its successor is built under the name `Rask.Ui`. Write one `global using Rask.Old;`, and `Rask.Old` for a `PackageReference` to `Rask.Ui`; your stylesheet, its `--color-accent` and the `RaskUi…` settings stay.
- **BREAKING** Only in Development does an app on SQLite make an `app.db` beside itself: in Production, Staging or any other environment one with no `Rask:ConnectionStrings:App` does not start. Set `Rask__ConnectionStrings__App=Data Source=/data/app.db`; `rask deploy` does. `rask new` writes no `App` line into `appsettings.json` any more.
- `TestDatabase.Start()` always has the fakes of the cache, jobs, mail, push and files, whatever the model maps. For the real one, register it: `services: s => s.AddRaskCache<RaskAppDbContext>()`.
- **BREAKING** `db.X`, and the list a referenced row's read gets, are named by the plural the table has: `db.People`, `db.Shelves`, not `db.Persons`, `db.Shelfs`. No table changes its name.
- **BREAKING** `Query.State` is `Pending | Loaded<T> | Failed` and `Command.State` is `Idle | Running | Done | Refused | Faulted`. Write `Rows.State is Pending` for `Rows.IsLoading`, `Run` for `Send`, `IsRunning(id)` for `IsPendingFor(id)`.
- A command runs once at a time for each argument, a form takes one as its submit (`.OnSubmit(Save)`), and `.OnSuccess(…)` says what follows it.
- **BREAKING** What `Jobs.Run(…)` hands back is a `RunningJob`, not a `Running`.
- **BREAKING** `RefusedRow<TRow>.Refusal` is an `IRefusal`: a `Conflict`, a `NotFound` or a `Forbidden` names its row in `RowsRefused<TRow>` too. Catch that around `X.Create(rows)`, and read `Refusal.Failures`.
- RASK038 and RASK039 are gone, with `[RaskRequiredProperties]`: a chain that leaves out a required property has not compiled for long.
- **BREAKING** What only served code written against an older Rask is gone: RASK134, 207, 208, 230, 303, 337, 349, 362, 364, 368, 379 and 381, the quick-fixes that moved old code, and `rask new`'s answers to retired flags. An old name is now the compiler's own error.
- **BREAKING** Nothing of an app derives from `RaskMarkup`: markup is written in a `Component`, a `ComponentTest` or a `Mail`.
- **BREAKING** A list of ids an entry takes is `List<TId>` on its request: `new() { Tags = [id] }`, not `[new() { Value = id.Value }]`.
- **BREAKING** `Form.For`, `X.Editor(…)` and `XInput` are gone: `Ui.Form.Model(Model).OnSubmit(r => X.Create(r))[r => …]`.
- **BREAKING** `X.Create` and `X.Update` take their request: `X.Create(new() { Name = "Tea" })`.
- **BREAKING** `User.Create` and `User.Update` take their request: `User.Update(id, new() { FullName = "…" })`.
- **BREAKING** An `UpdateRequest` keeps what it does not say. To clear a member, set it: `Note = null`.
- **BREAKING** A create written in the call says every member the aggregate may not be without (RASK382).
- **BREAKING** A `{Child}Row` has members, no parameters: `new StampRow { Text = "paid" }`.
- **BREAKING** `X.New(…)` is gone: `X.Create(rows)` makes and saves many in one call.
- A save made elsewhere draws an open page once, when the new rows are there, not once before them too. A page that shows `IsFetching` is still drawn as the read begins.
- The page of a record that is not there answers 404.
- **BREAKING** The `type` of a refused body is `https://rask.sh/docs/guides/validation/#a-rejected-request`: a client that compares it takes the new address. Messages and help links open rask.sh.
- Phone metadata follows libphonenumber v9.0.46: 4 bytes more (brotli), 35276 in all.

### Fixed
- An app that calls JavaScript with `[JSImport]` could not be prerendered: the build of its pages failed with CS0227.
<<<<<<< ours
||||||| base
- An app that calls JavaScript with `[JSImport]` could not be prerendered: the build of its pages failed with CS0227.
=======
- On a prerendered page, what a script of the page had written on an element before Rask's own scripts were there was taken away as the app took over: a menu opened at once closed again.
- An app that calls JavaScript with `[JSImport]` could not be prerendered: the build of its pages failed with CS0227.
>>>>>>> theirs
- A prerendered page that shows the app's version said `1.0.0` until the app took over. The pages are now built with the version of the app they belong to.
- A browser app wrote a language as English where the visitor's browser spoke another: an app in English and Hungarian, opened in an English browser, wrote `3/14/2026` for Hungarian. It now ships and loads the one file of culture data that holds all of its languages, by `Rask:Cultures`. Languages named in code only bring all the data (1.6 MB before compression); `<BlazorIcuDataFileName>icudt_no_CJK.dat</BlazorIcuDataFileName>` in the project names a smaller file.
- Offline on a prerendered site, an address opened for the first time draws itself, not the home page.
- A prerendered page that queries the app's own `Rask.Data` database is written with its rows: the publish found no database.
- A row added to a form and taken away again refused every save, with the message of the row that was gone, where a press draws only a part of the page: a form in a dialog, written over its model as `Form.Model(Model)[r => …]`. Its rules, its message and what could not be read in it go with it now. A row that is only hidden is asked as ever.
- A query that reads its own rows took the whole app down with a stack overflow. It is RASK398 (error) where the build sees it, and else an exception that names the query.
- `Company.Choices(c => c.Id.Value, c => c.Name)`: a picker by the plain value of a typed id failed as it was asked.
- An enum whose names come from a `ResourceType` is shown by them in a select.
- A box bound to a member that turns one of the address round, `bool Closed { get => !Open; set => Open = !value; }`, narrows the list as it is pressed. It waited for the next press.
- `Pressed.Never` knows a handler written in a generic helper, and one a helper is handed and calls in its own, `OnCheckedChange(on => set(on))`. It called them never drawn.
- `Pressed.Never(…, with: "Shop.Tests")` finds the record of a run that collected its coverage. It said there was none.
- An address no page answers is a 404 for every app: with a not-found page of its own it could say 200.
- `route.With(…)` in a list under an open page is the list's address, `/companies?page=2`, and no longer the open page's.
- `route.With("companies", null)`, `Go.With("companies", null)` and `Go.Without("companies")` take a list out as well, `companies[]=…`.
- What was typed into a form as it went, or its window closing, could reach the form that came in its place, on the next page or the next step of the same one. A field or window of another component is a new one in the browser too. Two fields one component swaps in one place still need a `Key`.
- A page that opens with a dialog of its own keeps it when a navigation leads there from a page that had one open. It closed, and took `?edit=new` off the address.
- A page over a list (`[Over<…>]`) keeps what was typed in it when the list behind it reads its rows again, by anybody's save. It was made anew, and its Save said it had saved while it stored what the database already had.
- A `Query` reads again as the state changes that a method of the component reads for it, also where that method is handed a count or a row of a read: `await PageIds(total)`.
- A `Query` that reads by state of a type of the component's own, `private sealed record Kind(…)`, or of one the build generates, reads again as that state changes. It went on showing the rows of the values before.
- A `Query` over the entities of an aggregate, `RefundLine.Where(…)` with the refund not named, reads again when anybody saves the aggregate. It kept showing the rows it first read.
- On a dark page the browser's own parts are dark too, a date field's icon among them: the theme switch sets `color-scheme`.
- A `Query` follows what a method handed on as an argument reads, `Query(() => Page(rows, WithLines))`: a save of it did not draw the page again.
- A sheet or a dialog of `Rask.Ui` opens on its first control, a form that arrives after it opened included. The box that scrolls in it took the focus, and its frame.
- A picker's rows of `Rask.Ui` show their `Detail` under the words: two products of one name look different.
- `Listbox.Choose` of `Rask.Testing.Playwright` picks in the field's own list while another one is still closing.
- A `[QueryParam]` member written by a component on the page, a table's pager or heading, draws the page again. A page with no link in it moved the address and stayed as it was.
- `12.5` typed or pasted into an amount is twelve and a half in Hungarian too: where a dot groups no thousands it is the decimal mark. It became 125.
- RASK015 no longer asks for a component beside a stylesheet that the app's own one imports, `@import "../Features/Print/print.css"`.
- A control of `Rask.Ui` written plainly in its field, `Ui.Field.Bind(…)[Ui.Input.Aria(…)]`, keeps its `Aria`, `Data` and `Attributes`; `Ui.Textarea.Autofocus()` takes the focus; a handler may be the first step of a chain, `Ui.Input.OnFiles(files => …)`, `Ui.Checkbox.OnCheckedChange(on => …)`.
- A computed property of an aggregate may read a constant of an enum: `public Autos Autos => All & ~AutoOff;` with `const Autos All = …`. Its read model didn't build.
- A delete or a step is told of a colleague's save since also where a page's query hands over a record around its list: the version shown was looked for only three members deep, and a list and a page of rows counted as one each. A page that reads such rows and shows no version of the one it writes says so in development, as a warning.
- What a component is told by a step written by hand, a method or an indexer that keeps it in a field, holds in a keyed row as a property does. A table made twice in one render was drawn empty, and a kept row's `Ui.Select.Items(…)`, `Ui.Combobox.Items(…)`, `Ui.Calendar.DayButton(…)` or `Cached` could show what the page had said before. RASK393 (warning) names a step whose field the component writes elsewhere too, or only adds to: that one can't go along.
- The reconnect overlay waits 700 ms before it shows, in production too: a deploy or a blip of the network that is over by then shows nothing.
- `rask new` of a nightly pins the packages published with it: it pinned the release before, and did not build.
- `rask new`'s "Your devices" lists no device that was signed out. In an app you have, add `&& s.ExpiresAt > now` to its `Session.Where(…)`.
- The built-in 404 and error pages are read on a dark page: they take the page's own colours.
- The button of a toast, `Toast.Error("…").Action("Save anyway", () => Saved++)`, shows what it changed on the page that said the toast.
- An app with no kit says the error page, the not-found page, a lost connection and a failed save in Hungarian too.
- `.Aria("describedby", null)` writes no attribute; it wrote an empty one.
- `Form.Model(this)`, a form over the page's own members, left a select beside it on the wrong option.
- A select, a command palette and a menu used by the keys took the row that opened or moved under a mouse at rest: a letter and Enter chose the wrong one. Only a mouse that moves lights a row.
- Two quick picks on a slow link: the answer to the first no longer writes its words over the second, and a list opened again starts on what was just picked.
- A trimmed browser app stores aggregates with typed ids and secrets: "Cannot create an instance of value converter type" was what each save and read said.
- `await page.WaitForRask()` waits for the submit of a form whose field the browser calls invalid too: a test could read the page before the save.
- `X.UpdateRequest.Of(id)` of an `Update` you write yourself, `Update(IReadOnlyList<LampId> lamps)`, opens with the ids of its `BelongsToMany` or `BelongsToOneOrMany`. The list was empty, so a save cleared it and a change made meanwhile went unnoticed. The ids in another order are the same list.
- **BREAKING** A step handed a list named as a member it cannot be read off has no request: RASK383 where one is written. Its form opened empty, and a save cleared the member. Call the step with its parameters, or name the list otherwise.
- The refusal of an id in a list of references is named by the `[DisplayName]` of the class it refers to ("No such lamp."), then by the list's `[Display]`, then by the type. A single reference is named by its `[Display]`, as before.
- `b.Reference(m => m.Lamps).OnDelete("…")` says the sentence alone: the key stays what the app's `DeleteBehavior(…)` says.
- RASK238 is said of a `BelongsToMany` too: an aggregate of no tenant that refers to a tenant's rows.
- A button pressed as its page is drawn anew is clicked: a page that arrives while the button is down waits for the click, a second at most, where it moved the button from under the pointer and the press was lost.
- The image `rask new` writes runs as it is: both databases are in `/data`, which the app may write to. In an app you have, copy the two `ENV Rask__ConnectionStrings__…` lines of a new Dockerfile.
- `Rask:Snapshots:DestinationDirectory`, when relative, lies beside the database file: a deployed app's snapshots are on its data volume, not in the container that a deploy replaces.
- The dashboard's Backup and Snapshots cards show a SQLite app Litestream's status and its snapshots, with nothing to register.
- A press on one of more than 4,096 handlers of one component reaches it after the page changed, as in a shorter list.
- RASK166 is said of a partial aggregate too: the request the generator nests in it no longer hides it.
- `.SortBy(…)` on an `IQueryable` orders rows of one value by their key, as a model query's does: no row is on two pages.
- A test on `TestDatabase` fails with what a listener threw after a `Db.Transaction`. It was only logged.
- A battery registered on `TestDatabase` (`services: s => s.AddRaskMail<RaskAppDbContext>()`) is the one the test gets, not the fake.
- `X.DryRunDelete(id)` refuses no delete whose references are cleared by it (`ClearsOnDelete()`).
- `rask dev --urls …` answers there, also in an app whose launch profile names another address.
- The console's cache keys and files keep one order over their pages when many share a moment.
- On SQL Server the reads warn of no decimal without a precision: where the entity is mapped it is still said.
- A saved form no longer asks before it is left when a list in it holds an accent, a quote, `&` or an emoji.
- A host stays in its own language when another starts in the same process, two test hosts say: its pages, handlers, endpoints and jobs. A page of an app that names no language in `Rask:Cultures` is written in English (en-US) whatever culture the app sets on the thread or the request.
- An open page could stay on old rows after a save made elsewhere, when another save came at the same moment or its read could not begin. It shows the newest now.
- A WebAssembly page on the HTTP fallback gets its answer when a call fails: some were left waiting.
- `Rask:Cache:DefaultLifetime` in `appsettings.json` is read.
- `Rask:Auth:LoginPath` is where an open page sends a reader to sign in as well, not only a first request; a WebAssembly app says it in `AddRaskAuthClient(o => o.LoginPath = "/signin")`. **BREAKING** `RouteAuthorizationGuard.ChallengePath` is gone.
- A bare `Ui.Error` and a `Ui.Label` in a `Ui.Field` belong to its `Ui.Pillbox`, as they do to a select.
- `User.DryRunDelete(id)` of an account deleted meanwhile says what every aggregate's does.
- `Form.Model(request)[a, b]` over an entry the reader may not run is drawn with its controls disabled, as `[r => [a, b]]` is.
- A dry run asks the entry's `[Authorize]` first: a form open while its reader's rights change no longer says a name is taken, and `DryRunX(…)` throws the entry's `Forbidden`.
- A read cancelled on SQL Server ends in an `OperationCanceledException`, as on every other database, and a request whose caller has gone logs no error.
- A page whose code is still being compiled on a freshly started host is not reported as holding its page.
- A dashboard panel is drawn when what it reads changed, not at every poll.
- A handler that throws `OperationCanceledException` is drawn and answered like any other, and leaves a form's `f.Error` empty.
- A save draws a page once, and never slows it. Saves faster than the page can be drawn are shown together every 250 ms and logged at Information.
- A number out of its value object's range is refused in the page's words, not the browser's.
- A form submits once at a time, however long the save takes.
- A page that loops is slowed from its first pause on, and the log names the component that asks.

[Unreleased]: https://github.com/pal-tamas/rask/commits/main
