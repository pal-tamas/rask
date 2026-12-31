# Framework map

What each project is, the two roots, and the invariants the tests hold.

## Projects
- `src/Rask.Core` — **the `Rask` package** (assembly stays `Rask.Core`): rendering, live context, routing, scoped
  CSS/TypeScript, lifecycle, AND the whole HTML/SVG element family (generated from MDN by `src/Rask.Dom.Tasks`, MDN-named types in `Rask.Core`);
  ships the analyzers and the build hooks (`build/Rask.props|targets`, twinned into `buildTransitive/`). Both hosts
  depend on it `PrivateAssets="none"`; a component library references it alone. The tags live HERE so their entries
  land on `RaskMarkup` and reach every component by INHERITANCE — a referenced library's must be injected per host (~8.7k members).
- `src/Rask.Generators` — the chain entries, ONE `Routes` class per project in its root namespace (`Routes.{Type}(...)`,
  nested by folder only on a type-name clash: `Routes.Admin.HomePage()`), per-page `Url()`/`Go()`, `[Route]` registration.
- `src/Rask.Server` — ASP.NET host + EVERY server battery + `RaskApp` (`App/`: `RaskApp.Create(args).Run<App>()`,
  `RaskBatteryWiring`, `RaskAppDbContext`). `AddRask()`/`MapRask<TApp>()` stay for a hand-wired host.
  `src/Rask.Wasm` — browser host; `Batteries/` wires the client halves (Cqrs, Query, Auth.Client, validation, Ui).
  No meta-package: `Rask` = shared core, `Rask.Server`/`Rask.Wasm` = host + batteries.
- `src/Rask.Spa.Hosting` — `AddRaskSpaHost()`/`MapRaskSpa()`: serves a Rask WASM app from its ASP.NET host (WASM is a SPA, never a render mode; `https://rask.sh/docs/guides/spa/`). `src/Rask.Wasm.Tasks` — `BakeScopedAssetsTask`.
- **ZERO Node/npm** for users, maintainers and CI: tsgo, esbuild and Tailwind are native binaries the build fetches and verifies; browser automation is Microsoft.Playwright (.NET).
- `src/Rask.Cli` — the `rask` CLI (owns all scaffolding via `rask new`).
- `src/Rask.Web` — every web API from MDN (generated at build from the Core snapshot by `src/Rask.Dom.Tasks`'s WebEmitter): globals in `Rask.Web`, MDN interfaces in `Rask.Web.Types`, each chain one `__raskWeb.run` round trip, kept objects as `IJSObjectReference` handles. Imported for every Server/WASM app by its own `build/Rask.Web.props` (buildTransitive): `global using Rask.Web;` + `global using Types = Rask.Web.Types;` — never the `Types` namespace itself (CS0104 with the globals); Rask's `EditContext`/`FormData`/`DataTransfer`/`EventTarget`/`Touch` keep the bare name by global alias there; a library on `Rask` alone gets none of it.
- `src/Rask.WebPush` — opt-in server-side Web Push sender (VAPID + RFC 8291; browsers subscribe via MDN's `PushManager`). Zero external deps.
- `src/Rask.Xlsx` — an Excel workbook from headings and rows (`Xlsx.Write(...)`, namespace `Rask.Xlsx`): zero deps, `net11.0` + `net11.0-browser`.
- `src/Rask.Pdf` — `await Pdf.From(route | component)` (namespace `Rask.Pdf`): the page rendered as a first GET for the CALLER, printed by a
  pinned Chrome for Testing shell over our own DevTools pipe (zero deps). The BUILD fetches the shell (`build/Rask.Pdf.targets`, SHA-256
  checked) and the template Dockerfiles copy it; never a download at run time. Reaches the server render through Core's internal
  `IPrintablePages` (Rask.Server implements it); a RaskApp finds it by name (`PdfLoader`). Pin moved by `scripts/upstream/chrome.py`.
- `src/Rask.Site` — the documentation of rask.sh: guides and demos at `/docs`, the kit at `/ui`. Its publish is the whole site: `Home.targets` joins the home page.
- `src/Rask.Site.Home` — the home page at `/`, a small app of its own with a database in the tab, so a reader of the docs downloads none.
- `src/Rask.Site.Frame` — what both have around their pages and in their heads: the bar, the foot, the 404, `PageMeta`.
  Browser-WASM only. It is `IsPackable=false` + `RaskPublicApiTracked=false`:
  an APP under `src/` would otherwise be treated as a shippable library by both repo-wide gates.

## Layout — two roots, no others
`src/` is what ships, `tests/` is what verifies or measures. Adding a third root means teaching
`scripts/lib/affected_projects.py`'s `PROJECT_ROOTS` about it, or a scoped run skips it.
- **Every test is named as a sentence and shaped in three blocks** (setup · action · checks, blank-line separated):
  `Remember_loads_once_then_serves_from_the_cache`. RASK116 (the analyzer a `<RaskStrict>` app's tests get) is an
  error in every `*.Tests` project (`Directory.Build.targets` + `.editorconfig`): a name that isn't one fails the build.
- **A test that reads a file from disk outside its project DECLARES it** (`<RaskTestReads/>` in a `Condition="false"`
  ItemGroup of its csproj) — the gates are scoped, and an undeclared read is skipped when that file changes.
- `tests/Rask.*.Tests` — unit/integration, mostly one per `src/` project. `tests/Rask.*.E2E.Tests` — the
  end-to-end suites. `tests/Rask.Benchmarks*` — BenchmarkDotNet; not test projects, so `dotnet test`
  skips them and the scoped runner filters them out by the `.Tests` suffix.

## The load-bearing invariants
- `Component` (base: `Render`, `Children`, `Key`, `TagName`, `WriteAttributes`) → `Element` (universal
  HTML attrs). `Text` encodes; `Raw` is verbatim. `Fragment`/`Doctype` special-cased in `HtmlSerializer`.
- **Attribute render order: id, class, style, title, the plain globals (lang, dir, hidden, inert,
  popover, contenteditable, spellcheck, translate), data-*, role, tabindex, aria-* (typed, then the Aria bag), `Attributes`
  (the verbatim escape hatch), then tag-specific — tests assert it; preserve it.**
- Markup is a CHAIN: `Div.Class("panel")[Span["hi"]]` — no `new`, no factory call. Children via the
  indexer (no `Children:` param; `..` spread breaks — pass enumerables). A component's REQUIRED props are
  chain steps taken first (any order); `Bind` vs `Value` are mutually exclusive openings — both live on
  the ENTRY, so taking one leaves the other unreachable; type arguments are inferred from the opening
  step, or stated with `.Of<T>()`, which hands back the state still owing any required steps. See `https://rask.sh/docs/guides/building-components/`.
- **Names:** elements + markup primitives are BARE (inherited by components). Markup is written in a component, a test
  or a mail — `partial class X : ComponentTest` (Rask.Testing) and `partial class X : Mail` (Rask.Mail) get the same
  entries (the tags, the project's own components, referenced libraries'); any class whose base chain reaches
  `RaskMarkup` is a host and needs `partial` (RASK036). A static helper or job handler writes no markup (RASK043/RASK118);
  nothing outside Rask derives from `RaskMarkup`; `Markup.Footer` (the framework's `Rask.Markup`)
  when a member hides a tag; `<html>` is `Html`). Families are GROUPED, never bare — `Ui.Button`/`Ui.Tone`
  (kit, namespace `Rask`), `Trigger.*`, `Validation.*` — via `[RaskChainGroup]`.
- **The chain's receiver IS the component** — one shape, and a step hands back exactly what it was called
  on. Every event prop is a `Callback<T>` — a non-invocable STRUCT, so
  `x.OnClick(fn)` finds no applicable member and falls through to the extension setter. A delegate-typed
  prop would be invocable, stop lookup dead and never reach it (CS1593), so keep events on `Callback<T>`.
  A shape-only indexer (a form's submit state, a grid's columns) is declared on the component itself.
  Page root renders into `<body>`; Rask adds the shell (`Head`/`HtmlLang`/`BodyClass`/`Shell`) + runtime `<script>` — RASK021.
- **A routable component carries `[Route("/x")]`** — repeat it for a page that answers several URLs (first
  declared is canonical, the rest are alternates the router matches but nothing generates); `[ParentRoute(typeof(Layout))]`
  for nesting, `[NotFound]` for the catch-all. Generates `Routes.X(...)` (reachable from anywhere under the root
  namespace, no using), and `Routes.X(...).Go()` navigates. A `{Segment}` fills the property of its name, no attribute.
- **Chain steps** (generated per public prop): nullable→optional; non-nullable no-initializer→**required**
  (RASK001); initializer/`[SkipFactory]`/`Children`→excluded. Inject framework services via the **ctor**, not
  settable non-nullable props (those become required steps; `required`+DI ctor→RASK002).
- **`Key`** — reconciliation identity, a chain step that can go ANYWHERE in the chain (generic components too); enables trusted structural diff; not a reactive prop.
- **One `Callback`/`Callback<T>` property per event**, declared NON-nullable and fired `await OnX.Invoke(v)`
  (unset = no-op, never a required step), taking either handler shape (sync or async) at the
  call site — a plain `Func<…>` still types a template or a selector. It is a STRUCT, which is what keeps
  the setter reachable now the component is the receiver (above). Auto-wrapped to re-render the owning parent.
  **Refs**: `ElementRef<HTMLDialogElement>` in a field carries MDN's members (`await _d.ShowModal()`, generated); untyped `ElementRef.New()` passes to `IJSRuntime`. **Context**: `Context.Provide<T>` /
  `Context.Get<T>`/`Required`/`Has`. Construct components via the **chain**, never `new` outside Core (RASK014).

## Behaviour in the browser

What an element asks of the runtime by an attribute (`data-rask-…`, a popover, a menu's role) is a **hook**. `rask-hooks.js`
holds the ones most pages need; one that a single component needs is a file of `src/Rask.Core/Resources/rask-hooks/`,
served as a script of its own and loaded where such an element is drawn: with the first response, a later render, a page
move, over the socket, the HTTP stream and in WebAssembly alike. To add one:

- the file, plus a line with its attributes in `rask-hook-table.ts` and in `HookBundleTag.cs`, in the order the scripts run,
  and its import in `rask-devtools-frame.ts`. No project file names it;
- it imports `rask-owned`, `rask-bound`, `rask-focus` or `rask-menu-keys` from above the folder (the page has one copy) and its
  own parts from `rask-hooks/lib/`, never another file of the folder: two scripts talk through the seam in `rask-owned.ts`;
- `rask-hooks.ts` gets nothing one component alone needs. The size gate holds it to its size, and each script to a ceiling.

`HookBundleContractTests` holds all of it but the last sentence.

## HTML elements

Generated from MDN (`src/Rask.Core/Dom/mdn.snapshot.json`, moved by the `mdn` follower, never by the build): MDN type names
(`HTMLAnchorElement`), entries named after tags (`A`), IDL attribute names (`ColSpan`). Something missing: `add-html-tag`.

`src/Rask.Site` must `dotnet publish -c Release` with zero IL warnings: new reflection needs a DAM annotation or a
justified suppression.

## Diagnostic ids

The descriptors are the source of truth; `https://rask.sh/docs/guides/diagnostics/` explains each id to its reader (`add-diagnostic`,
`add-codefix`). Four assemblies allocate ids (`Rask.Generators`, `Rask.Batteries.Generators`, the source-linked
`Rask.Generators.Shared`, the MSBuild targets), and RS1019 checks one compilation only. So **grep `src/` for the id before
you claim it, and again before you land**: a merge from `main` invalidates every id you hold. RASK366 is reserved.

**Retired, never recycled:** RASK005, RASK025, RASK027, RASK030, RASK032, RASK034, RASK042, RASK046, RASK047, RASK048,
RASK049, RASK050, RASK054, RASK056, RASK057, RASK058, RASK059, RASK061, RASK062, RASK063, RASK064, RASK065, RASK066, RASK067, RASK068, RASK069, RASK070,
RASK075, RASK076, RASK077, RASK078, RASK079, RASK080, RASK081, RASK082, RASK083, RASK086, RASK088, RASK091, RASK100, RASK102, RASK124, RASK125, RASK134, RASK136, RASK137, RASK139, RASK144, RASK148, RASK170, RASK174, RASK175, RASK181, RASK182, RASK183, RASK189,
RASK190, RASK197, RASK200, RASK204, RASK206, RASK207, RASK208, RASK222, RASK223, RASK224, RASK230, RASK280–RASK286, RASK303, RASK337, RASK349, RASK357, RASK362, RASK364, RASK368, RASK379, RASK381,
RASKISLAND001–019, RASKSPA001–005, RASKSPA007, RASKVAL001–002.
