# Changelog

One or two lines a change: what changed, and what to write instead. The commit holds the reasons, the guide the use.
A change that breaks a call site starts with **BREAKING**. What came before is in git (`git log -- CHANGELOG.md`).

## [Unreleased]

### Security
- `Authorize(…)[…]` in a keyed row could show its content to someone it doesn't admit: a row that arrived after the first draw, made before a gate without a key, asked only for a signed-in user whatever role the page named, and a kept row went on asking the role it was first drawn with. The writes behind it were refused all the same, by the entry's own `[Authorize]`. It now asks what the page names at this draw; a gate told no rule shows nothing, and throws in development.
- `Authorize(document, "Delete")` and `IsAuthorized` refuse a type that told no rules, such as a base class: they took its writes for open to anyone.

### Added
- `Pressed.Never(typeof(App).Assembly)` in `Rask.Testing`: the handlers a page drew in some test and none pressed, by file and line, and the endpoints none asked for.
- `Ui.Toggle.Pressed(_bold).OnPressedChange(on => _bold = on)`: a toggle the page keeps, bound to nothing.
- `Ui.Field.Bind(() => r.Autos)` over a `[Flags]` enum draws a group of checkboxes, one for each named single bit, with the words and descriptions of their `[Display]`. A value named for no bit makes "none" an answer; without one, at least one is asked for. `FieldOption` has a `Description`.
- `Ui.FieldError.Bind(() => r.Pistols)`: what the form refuses a whole list for, under the list.
- `.Attributes(…)` on every part and control of `Rask.Ui`, and on what is typed into `Autocapitalize`, `Autocorrect`, `Spellcheck`, `InputMode`, `EnterKeyHint`, `MinLength`, `Debounce`, `Defer`, `Ref`, `OnKeyDown`, `OnFocus` and `OnBlur`; on an input `Min`, `Max`, `Step` and `List` too.
- `Company.IRequest`: what `Company.CreateRequest` and `Company.UpdateRequest` both have, so one method draws the fields of both windows: `Fields(Company.IRequest r) => [Ui.Field.Bind(() => r.ZipCode), …]`. Each form keeps its own request's rules, required marks and messages. A list of rows takes `r.Pistols.Add()`, which returns the new row, and `r.Pistols.Remove(row)`.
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
- `data-rask-copied="Copied"` on a `data-rask-copy` button: what it is called, and a screen reader is told, once it has copied.
- RASK390 (error): money or a range of days bound to one input. Write `[Ui.Calendar]` for the days, a control of your own for the money.
- `data-rask-disclosure` on a box and `data-rask-discloses` on its button: a part of the page shown and hidden with no round trip. `data-rask-focus` with no id, beside a field: a press there is a press in the field.
- An image that failed before the page was live runs its `OnError`.
- RASK389 (info): a page number handed to another class's method, where Rask cannot take it back to 1 by itself.
- A chain of a generic component of your own opens with any step: `EditorSheet.Heading("Change").Model(order)`. One that takes a service in its constructor has a chain too, and one no step of which names its type is opened by `Tally.Of<Order>()`.

### Changed
- A decimal in `Ui.Input` shows as many decimals as its value object's `Scale` once the reader has left it and as it is first drawn, 10 000,50; without a `Scale`, none that is a zero at its end.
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

### Fixed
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
