# CLAUDE.md

Every package targets `net11.0` (plus `net11.0-browser` for WASM), from `RaskNetTargets` in
`Directory.Build.props`; **`global.json` pins the SDK to 11.0.x** (moved from .NET 10 on 2026-11-11).
Test projects build for `$(RaskTestTarget)`. Nullable + implicit usings on. **Rask** is a C#
component framework (Blazor-like): Roslyn chain generator, scoped CSS/TypeScript, routing, live diff
runtime over WS (Server) or JSImport/JSExport (WASM). This file is the **map** — read the code,
the `docs/`, and the tests for depth. Keep this file small; put how-to detail in `.claude/skills/`.

## Workflows → skills (use them automatically)
`.claude/skills/` holds the committed playbooks; apply the matching one without being asked.
- **flux-component** — a `Rask.Ui` component, EXACTLY as Flux UI draws and behaves it: measure fluxui.dev's live docs
  (`scripts/flux/`), write it from the measurements, prove it with `flux parity` (`dotnet run --project scripts/flux/Flux -- parity`). Never read `livewire/flux` (proprietary).
- **rask-ship** — definition of done before any commit: write the code + its tests → CHANGELOG → review →
  push to `ci/<topic>` → land on main when that run is green. The Mac only edits: no local build/test/format.
- **add-html-tag** · **add-diagnostic** · **add-codefix** — elements from MDN (refresh + hand partial) / RASK0xx+docs+test / IDE quick-fix+test.
- **run-benchmarks** — before/after `Allocated` delta for render-hotpath changes (required evidence).
- **rask-review** — security / performance / memory / .NET-C# review lens (wraps /code-review, /security-review).
- **rask-seo** — search + AI-assistant discoverability of rask.sh and the packages (page/guide copy, JSON-LD, sitemap, llms.txt); on EVERY site/docs/package-metadata change.
- **land-on-main** — Conventional-Commit, merge `origin/main`, push `HEAD:ci/<topic>`, wait for its green `ci` run, then `git push origin HEAD:main`. **Never open a PR** for own work.
- **cut-release** — CHANGELOG promote + `vX.Y.Z` tag. **check-dependency-updates** — NuGet + the pins outside CPM.
- **upstream-follower** — anything generated from or pinned to an upstream release is a follower in `scripts/upstream/followers.json`
  (daily → gated → auto-landed, one issue per source); never a hand-run script or a build side effect.

Standing rules: do your best every change, holding **UX + security + performance** together; prefer
standard .NET APIs (don't reinvent); refactor duplication you touch; **SOLID + Clean Code** (one
responsibility per type and file, small well-named methods, no copied helper — `docs/code-analysis.md#design`);
unit-test every feature (E2E
only when unreachable); **PARALLEL BY DEFAULT** — independent reads/searches/commands go out in ONE batch,
independent sub-tasks fan out to subagents (a worktree each: two builds in one tree fight over `obj/`), a long
build or gate runs in the background while the next step is prepared; a new script, gate or test runs
concurrently on all cores under ONE shared `-m` budget, and anything serial states its reason at the site
(a shared `obj/`, a port, a global sink); E2E for every `src/Rask.Site` change.
**NEVER BUILD OR TEST LOCALLY — push to `ci/<topic>`, land when green** (owner, 2026-12-01: the Mac only
edits; no `dotnet build/test/format`, no gate script). The hooks take seconds (commit-msg,
front doors, attribution). A push to `ci/<topic>` or `main` runs `ci.yml`, which FAILS FAST — the first red
job cancels the whole run (a cancelled run is not green); `full.yml` does not, it reports everything. `ci.yml`
runs the gates the change can REACH, each its own job (`scripts/lib/affected_gates.py` decides, and runs
everything for whatever it cannot narrow); `full.yml` runs the whole set — build, unit, format, every
browser E2E, CLI build, templates — once a day, and `nightly.yml`/`pages.yml`
publish only from main's VERDICT run of `ci` (a push, or a landing workflow's `main verdict` dispatch) — `pages` once it passed, `nightly` once its `analyzers K/N` (the build) and `unit K/N` shards are green (until 1.0); a push to `main` of a commit its `ci/**` run already passed runs no gate again (`scripts/lib/proven_by.sh`). A red `main`
(`gh run list --branch main --workflow ci`, and `--workflow full` for what a scoped run cannot see) is
fixed forward, first; a job is reproduced with the script
it names (in CI: `gh workflow run ci.yml --ref ci/<topic> -f only='<gate>'`). Finished work lands on `main` only after
its `ci/<topic>` run is green; `ci/release/**` adds the release-only gates (watch, deploy, storage providers, installer —
`release.yml` runs them all before it packs). SQL Server/PostgreSQL legs run in CI only, on Testcontainers (`providers` gate).
**The benchmark gates run in CI** — `scripts/run-benchmarks-local.sh` is the `benchmarks` job: wire bytes,
bundle size and the allocation budget, all exact counts; times are in no gate (a runner's clock proves nothing);
the public installer is `rask.sh`/`rask.ps1` at the ROOT (published to Pages by `pages.yml`, gated by
`scripts/tests/install-script.test.sh` + `scripts/run-install-e2e-local.sh`, `docs/installation.md`);
**user-facing change → update `src/Rask.Site` + docs/README/NUGET.md/llms.txt/docs/ai-agents.md**; keep
everything up to date; CHANGELOG `[Unreleased]` per notable change; Conventional Commits
(commitlint); no `Co-Authored-By`/`Generated-with`. Build is warnings-as-errors + analyzers
(`src/`: CA latest-recommended, Meziantou, Roslynator, Sonar, `BannedSymbols.txt`; see `docs/code-analysis.md`) —
**FIX a finding; silence one only if unfixable, at that site, with a `#pragma` reason**. **Every public name obeys
`docs/api-style.md`**; the build records the surface in `src/*/PublicAPI/<tfm>/`, so an unrecorded
public member is a build error (RS0016/RS0017). Releases: tag→`release.yml`; nightly
prerelease on `main`→`nightly.yml`. AI artifacts: `AGENTS.md`, `llms.txt`, `docs/ai-agents.md` (a scaffold has
no `AGENTS.md`; `ProjectGeneratorTests` keeps it that way). Full detail: `docs/development-workflow.md`. Ask only when truly blocked.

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
  `src/Rask.Wasm` — browser host; `Batteries/` wires the client halves (Cqrs, Query, Auth.Client, Cqrs.Client, validation, Ui).
  There is NO meta-package any more: `Rask` = shared core, `Rask.Server`/`Rask.Wasm` = host + batteries.
- `src/Rask.Spa.Hosting` — `AddRaskSpaHost()`/`MapRaskSpa()`: serves the `wasm-hosted` template's Rask WASM app from its ASP.NET host (WASM is a SPA, never a render mode; `docs/spa.md`). `src/Rask.Wasm.Tasks` — `BakeScopedAssetsTask`.
- **ZERO Node/npm** for users, maintainers and CI: tsgo, esbuild and Tailwind are native binaries the build fetches and verifies; browser automation is Microsoft.Playwright (.NET).
- `src/Rask.Validation.FluentValidation` — opt-in validator: no host references it; an app adds the package and it wires itself in through Core's internal `DiscoveredValidators` (DataAnnotations is in Core). `src/Rask.Cli` — the `rask` CLI (owns all scaffolding via `rask new`).
- `src/Rask.Web` — every web API from MDN (generated at build from the Core snapshot by `src/Rask.Dom.Tasks`'s WebEmitter): globals in `Rask.Web`, MDN interfaces in `Rask.Web.Types`, each chain one `__raskWeb.run` round trip, kept objects as `IJSObjectReference` handles. Imported for every Server/WASM app by its own `build/Rask.Web.props` (buildTransitive): `global using Rask.Web;` + `global using Types = Rask.Web.Types;` — never the `Types` namespace itself (CS0104 with the globals); Rask's `EditContext`/`FormData`/`DataTransfer`/`EventTarget`/`Touch` keep the bare name by global alias there; a library on `Rask` alone gets none of it.
- `src/Rask.WebPush` — opt-in server-side Web Push sender (VAPID + RFC 8291; browsers subscribe via MDN's `PushManager`). Zero external deps.
- `src/Rask.Xlsx` — an Excel workbook from headings and rows (`Xlsx.Write(...)`, namespace `Rask.Workbooks`): zero deps, `net11.0` + `net11.0-browser`.
- `src/Rask.Pdf` — `await Pdf.From(route | component)` (namespace `Rask.Printing`): the page rendered as a first GET for the CALLER, printed by a
  pinned Chrome for Testing shell over our own DevTools pipe (zero deps). The BUILD fetches the shell (`build/Rask.Pdf.targets`, SHA-256
  checked) and the template Dockerfiles copy it; never a download at run time. Reaches the server render through Core's internal
  `IPrintablePages` (Rask.Server implements it); a RaskApp finds it by name (`PdfLoader`). Pin moved by `scripts/upstream/chrome.py`.
- `src/Rask.Site` — the ONE app published to rask.sh: landing page at `/`, showcase + guides at `/docs`.
  Browser-WASM only; `samples/` is deleted. It is `IsPackable=false` + `RaskPublicApiTracked=false`:
  an APP under `src/` would otherwise be treated as a shippable library by both repo-wide gates.

## Layout — TWO roots, no others
`src/` is what ships, `tests/` is what verifies or measures. There is no `site/`, `samples/` or
`benchmarks/` any more. Adding a third root means teaching
`scripts/lib/affected_projects.py`'s `PROJECT_ROOTS` about it, or a scoped run skips it.
- **Every test is named as a sentence and shaped in three blocks** (setup · action · checks, blank-line separated):
  `Remember_loads_once_then_serves_from_the_cache`. RASK116 (the analyzer a `<RaskStrict>` app's tests get) is an
  error in every `*.Tests` project (`Directory.Build.targets` + `.editorconfig`): a name that isn't one fails the build.
- **A test that reads a file from disk outside its project DECLARES it** (`<RaskTestReads/>` in a `Condition="false"`
  ItemGroup of its csproj) — the gates are scoped, and an undeclared read is skipped when that file changes.
- `tests/Rask.*.Tests` — unit/integration, mostly one per `src/` project. `tests/Rask.*.E2E.Tests` — the
  end-to-end suites. `tests/Rask.Benchmarks*` — BenchmarkDotNet; not test projects, so `dotnet test`
  skips them and the scoped runner filters them out by the `.Tests` suffix.

## Commands (what CI runs — not on the Mac; the CI reproduction is `gh workflow run ci.yml --ref ci/<topic> -f only=…`)
```bash
dotnet build Rask.slnx
dotnet test Rask.slnx --filter "FullyQualifiedName!~Rask.Site.E2E"   # fast inner loop
dotnet test Rask.slnx --filter FullyQualifiedName~ATests                 # one class
dotnet run --project src/Rask.Site
```

## Primitives & rules (the load-bearing invariants)
- `Component` (base: `Render`, `Children`, `Key`, `TagName`, `WriteAttributes`) → `Element` (universal
  HTML attrs). `Text` encodes; `Raw` is verbatim. `Fragment`/`Doctype` special-cased in `HtmlSerializer`.
- **Attribute render order: id, class, style, title, the plain globals (lang, dir, hidden, inert,
  popover, contenteditable, spellcheck, translate), data-*, role, tabindex, aria-* (typed, then the Aria bag), `Attributes`
  (the verbatim escape hatch), then tag-specific — tests assert it; preserve it.**
- Markup is a CHAIN: `Div.Class("panel")[Span["hi"]]` — no `new`, no factory call. Children via the
  indexer (no `Children:` param; `..` spread breaks — pass enumerables). A component's REQUIRED props are
  chain steps taken first (any order); `Bind` vs `Value` are mutually exclusive openings — both live on
  the ENTRY, so taking one leaves the other unreachable; type arguments are inferred from the opening
  step, or stated with `.Of<T>()`, which hands back the state still owing any required steps. See `docs/building-components.md`.
- **Names:** elements + markup primitives are BARE (inherited by components; ELSEWHERE — tests, mail/job handlers,
  helpers — `using static <Root>.Markup;` BELOW the namespace line: the generated per-project class with the tags, the
  project's own components and referenced libraries'; `Markup.X` for a component of the file's own namespace; `: RaskMarkup`
  / `[RaskMarkup]` hosts are retired, RASK134; `Markup.Footer` when a member hides one; `<html>` is `Html`). Families are GROUPED, never bare — `Ui.Button`/`Ui.Tone`
  (kit, namespace `Rask`), `Trigger.*`, `Validation.*` — via `[RaskChainGroup]`.
- **The chain's receiver IS the component** — one shape, and a step hands back exactly what it was called
  on. `Build<T>`, the mode-carrying `Build<T, TMode>`, `FormBuild<T>` and `GridBuild<T, TKey>` are gone.
  What makes that safe is that every event prop is a `Callback<T>` — a non-invocable STRUCT, so
  `x.OnClick(fn)` finds no applicable member and falls through to the extension setter. A delegate-typed
  prop would be invocable, stop lookup dead and never reach it (CS1593), so keep events on `Callback<T>`.
  A shape-only indexer (a form's submit state, a grid's columns) is declared on the component itself.
  Page root renders into `<body>`; Rask adds the shell (`Head`/`HtmlLang`/`BodyClass`/`Shell`) + runtime `<script>` — RASK021.
- **A routable component carries `[Route("/x")]`** — repeat it for a page that answers several URLs (first
  declared is canonical, the rest are alternates the router matches but nothing generates); `[ParentRoute(typeof(Layout))]`
  for nesting, `[NotFound]` for the catch-all. Generates `X.Url(...)`/`X.Go(...)` (C# 14 static
  extensions, need the page's namespace imported). **Inside a markup host the bare `X` is the chain's
  chain ENTRY, not the type**, so qualify or use `Routes.X()` (reachable from anywhere under the root namespace, no using).
- **Chain steps** (generated per public prop): nullable→optional; non-nullable no-initializer→**required**
  (RASK001); initializer/`[SkipFactory]`/`Children`→excluded. Inject framework services via the **ctor**, not
  settable non-nullable props (those become required steps; `required`+DI ctor→RASK002).
- **`Key`** — reconciliation identity, a chain step that can go ANYWHERE in the chain (generic components too; #1118, RASK046 retired); enables trusted structural diff; not a reactive prop.
- **One `Callback`/`Callback<T>` property per event**, declared NON-nullable and fired `await OnX.Invoke(v)`
  (unset = no-op, never a required step), taking either handler shape (sync or async) at the
  call site — a plain `Func<…>` still types a template or a selector. It is a STRUCT, which is what keeps
  the setter reachable now the component is the receiver (above). Auto-wrapped to re-render the owning parent.
  **Refs**: `ElementRef<HTMLDialogElement>` in a field carries MDN's members (`await _d.ShowModal()`, generated); untyped `ElementRef.New()` passes to `IJSRuntime`. **Context**: `Context.Provide<T>` /
  `Context.Get<T>`/`Required`/`Has`. Construct components via the **chain**, never `new` outside Core (RASK014).

## Subsystems → read `docs/`
Routing/lifecycle (`docs/routing.md`, `docs/lifecycle.md`), scoped CSS/TypeScript + typed browser APIs
(`docs/js-interop.md`, `docs/browser-apis.md` — the wrapper map), forms +
validation (`docs/forms.md`), auth (`docs/authentication.md`), context/callbacks (`docs/composition.md`),
diagnostics RASK001–133 + RASK140–150 + RASK165–166 + RASK184–188, RASK025/027/030/032/034/042/046–050/054/056–059/061–070/075–083/086/088/091/100/102/125/208 retired (`docs/diagnostics.md` — analyzer descriptors are the source of truth), getting
started / migration / testing / architecture (`docs/`). Trimming: `src/Rask.Site` must
`dotnet publish -c Release` with zero IL warnings — new reflection needs a DAM annotation or justified suppression.

## Conventions
- **HTML elements are GENERATED from MDN** (`src/Rask.Core/Dom/mdn.snapshot.json`, moved daily by the `mdn` follower in `upstream.yml`, never by the build): MDN type names
  (`HTMLAnchorElement`), entries named after tags (`A`), IDL attribute names (`ColSpan`). Missing/behaviour → `add-html-tag` skill.
- **New diagnostic** → `add-diagnostic` skill. Diagnostic IDs RASK001–133, RASK140–150, RASK165–167, RASK184–188 and RASK202–208 (the aggregate-write analyzers) are documented in `docs/diagnostics.md`
  (RASK025/027/030/032/034/042/046–050/054/056–059/061–070/075–083/086/088/091/100/102/125/208 are retired and never recycled; the next free id is RASK214 (RASK189/190 are retired too); RASK140–149 is the domain analyzers' block, full since RASK149; RASK150–159 is the value-object/forms block, RASK151 its next; RASK165–169 is the value-object/data block, RASK168 its next). **Grep `src/`
  for the id before you claim it, AND again before you merge** — THREE assemblies allocate in this space
  (`Rask.Generators`, `Rask.Batteries.Generators`, and `Rask.Generators.Shared`'s
  source-linked `RegistryGeneratorBase`) and
  RS1019 only checks one compilation, so this line goes stale silently. This has now bitten five times on one
  branch: #865 took RASK054, #871 took RASK055, and #864 took RASK056–059 out from under #880's own RASK056,
  caught only at merge; the API client generator then wrote RASK061–064 against a checkout whose base already
  had them. #984 then took RASK067–070 out from under #985's own RASK067, again caught
  only at merge. Treat a merge from main as invalidating every id you hold.
