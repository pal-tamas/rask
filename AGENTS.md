# AGENTS.md — working on the Rask framework

The one instruction file for every AI assistant in this repository (there is no `CLAUDE.md`). It covers
work **on Rask itself**: the full-stack .NET web framework — UI, data, auth, background work, realtime and
deploy, all in C#. An assistant writing an app ON Rask reads
`https://rask.sh/docs/ai-agents/` and `llms.txt`; `rask new` scaffolds no `AGENTS.md`, deliberately (`ProjectGeneratorTests`).

The files decide: this file, `contributing/` and the code. Keep this file short — rules and pointers; the detail
lives in `contributing/` (for whoever changes Rask) and the `///` comments (for whoever uses it: today's Rask, in the present tense,
no history, no other framework, no app by name). A new coding rule goes into the repo, not into an assistant's memory.

## Skills (`.agents/skills/`)
Each skill is a folder with a `SKILL.md` (`.claude/skills` is a symlink to the same folder). Read the
matching one and follow it without being asked; the index is `.agents/skills/README.md`.
- **rask-ship** — definition of done before any commit. **land-on-main** — `ci/<topic>` run, then `main`.
- **rask-review** — security / performance / memory / DDD review of a diff.
- **add-html-tag** · **add-diagnostic** · **add-codefix** · **rename-public-member** — the scaffolding playbooks.
- **run-benchmarks** · **run-rask** · **run-rask-cli** — measure, launch and drive the real thing.
- **rask-seo** — on every site / docs / package-metadata change. **upstream-follower** — anything
  generated from or pinned to an upstream release. **check-dependency-updates** · **cut-release**.

## Rules
- **DX first.** Plain call sites; the framework does the work. A call site that needs ceremony is a framework gap.
- **Rask is the common denominator.** A gap an app hits is fixed in Rask, never worked around with a
  pragma or a local helper in the app. A DX question goes to the owner.
- **Ui wraps Core; behaviour lives in Core.** A `Ui.*` component adds only Flux's look: one element stays
  a `UiElement`, several parts make a `Component` that composes Core elements. Binding, validation, refusals, a form's working copy, routing,
  pending state live in `Rask.Core` behind a contract (`IFormControl<T>`, `EditContext`, `Form.Model`, …),
  so a markup-only app gets the same; behaviour Core lacks goes into Core first (the kit's own page, <https://rask.sh/docs/components/>).
- **Transparent WASM.** No hand-written CQRS for an app to keep a page working in the browser. WebAssembly is
  a render mode (`<RaskRender>server|wasm|auto</RaskRender>`, `https://rask.sh/docs/render-modes/`): under `auto` a live
  page switches in place to WASM once it is idle, carrying its state; every call site that reaches the server is
  frozen and runs there; there are no server-only pages. What cannot move is a RASK diagnostic (RASK331–RASK336).
- **CI builds, tests and formats — never this machine.** No `dotnet build`, `dotnet test`,
  `dotnet format` or gate script locally. Push to `ci/<topic>`; land on `main` when that run is green
  (`land-on-main`). Car runs prove the touched area fast (the fast lane); the train (`ci/train-*`) runs
  every gate before `main`. A red `main` is fixed forward, first. Details: `contributing/ci.md`.
- **Ask when unclear.** A design point, a name or a default you are not sure of is a question to the
  owner, never a silent guess. A rename is always the owner's decision.
- **Proposals show code.** Every proposed change quotes the current code (`file:line`) and its replacement.
- **Web-standard names.** Where a web standard names the thing (HTML/MDN, HTTP RFC 9110, Fetch, URL, DOM,
  Temporal), Rask uses that name.
- **The compiler catches what it can.** A new design moves a bug class to build time — types for units and
  currency, exhaustive switches, RASK errors — rather than a runtime check or a doc line.
- **Expected failures are types** (unions), not exceptions; an exception is for a bug or the impossible.
- **App tests go through the public path** — entries, read faces, pages/HTTP, the public API, the CLI through
  its real command line; a state the public path cannot produce is not tested. That rule is for apps (and
  `https://rask.sh/docs/testing/`): Rask's own tests may use `InternalsVisibleTo` and reflection.
- **No audit trail.** Only the `rask audit` rule checks.
- **`Program.cs` holds no configuration** — settings live in `appsettings.json` under `Rask`
  (`https://rask.sh/docs/configuration/`).
- **Files go to `Rask.Storage`**; the database provider is the default store (`https://rask.sh/docs/file-storage/`).
- **No `Co-Authored-By`, no `Generated with` / AI-attribution footer** — `.githooks/commit-msg` rejects them.
- **Conventional Commits** (`type(scope): subject`, `.githooks/commit-msg`). A `!` header needs a footer line `BREAKING CHANGE: what to write instead`: the changelog prints it. `CHANGELOG.md` is not edited by hand: `scripts/changelog.cs` writes it from the commits at a release, and the site shows what is unreleased. Own work lands through a pull
  request from its `ci/<topic>` branch; the coordinator fast-forwards `main` to the green, accepted sha (no
  merge button, no second CI run). Fork PRs are reviewed and merged as before.
- **Before a big push, `dotnet run scripts/all-tests.cs`**: every test project of the commit, from a clean clone, without
  stopping at the first red, with a table at the end. For a change that moves or deletes files, or touches the build. CI
  tells one red a push; the script's head says what it leaves to CI.
- **Deploy hosts:** `docker image prune` never with `-a` (it deletes the rollback images);
  `docker builder prune` needs `-a` (`https://rask.sh/docs/deployment/`).
- **Hold UX, security and performance together.** Prefer the BCL to a hand-rolled helper; SOLID + Clean
  Code — one responsibility per type and file, small well-named methods, no copied helper
  (`contributing/code-analysis.md#design`).
- **Warnings are errors** (CA, Meziantou, Roslynator, Sonar, `BannedSymbols.txt`). Fix a finding; silence
  one only when it cannot be fixed, at that site, with a `#pragma` reason (`contributing/code-analysis.md`).
- **A query is written in LINQ's and EF Core's own words and shapes.** An overload of Rask's only where the standard one cannot say it (a name from
  the address, a filter without a value), a word of its own only where neither has one (`contributing/api-style.md`, rule 15).
- **Every public name obeys `contributing/api-style.md`.** A public member you add, rename or remove is recorded
  in `src/<Project>/PublicAPI/<tfm>/PublicAPI.Unshipped.txt` (RS0016/RS0017) — that diff is the API review.
- **Before 1.0 nothing old is kept:** an old name, address or package is deleted, not left beside the new one, and the `CHANGELOG.md` says what
  to write instead; stored data still migrates safely. From 1.0 on the public API and the addresses are kept.
- **A new feature is tested in process by default** — a unit test, or a Ui/server test through
  `Rask.Testing` (render, click, submit, the host in memory). **Playwright E2E only for what needs a real
  browser:** the JS runtime (`rask.js`, `rask.wasm.js`), focus and keyboard, WASM boot and the server↔WASM
  switch, socket reconnect, layout and visual parity, file upload — plus ONE critical journey per feature
  area. **Anything that touches SQL keeps its provider tests** (SQLite, SQL Server, PostgreSQL;
  `run-providers-local.sh`). Owner, 2026-12-10; `https://rask.sh/docs/testing/`. Every `src/Rask.Site` change still
  updates its area's journey. A framework / render-hot-path change carries benchmark evidence.
- **User-facing change → update** the type's `///` comment, `src/Rask.Site`, `README.md`, `NUGET.md` and
  `llms.txt` (written by its test), plus one or two lines in `CHANGELOG.md` `[Unreleased]`: what changed, what to write instead.
- **The code is the documentation.** A public type's `///` comment is its guide and its IDE help: an example that compiles, the
  rule, the common mistake, as it is today (`contributing/documentation.md`).
- **A new RASK diagnostic id:** grep `src/` for it before you claim it and again before you land — several
  assemblies allocate in that space (`add-diagnostic`).
- **Zero Node/npm** for users, maintainers and CI: native binaries the build fetches and verifies;
  browser automation is Microsoft.Playwright (.NET).
- **Work in parallel where it is safe:** independent reads and searches together, one worktree per
  parallel task (two builds in one tree fight over `obj/`).

## Repository map
`src/` ships, `tests/` verifies — no third root (`scripts/lib/affected_projects.py`'s `PROJECT_ROOTS`).
Every package targets `net11.0` (+ `net11.0-browser`); `global.json` pins SDK 11.0.x. Nullable and implicit
usings on. Test names are sentences, each test three blank-line-separated blocks (setup · action · checks;
RASK116). A test reading a file outside its project declares it (`<RaskTestReads/>`).

The projects, the load-bearing invariants (attribute render order, the chain, names, `Callback<T>`,
routes, chain steps, `Key`) and the diagnostic-id ranges: `contributing/framework-map.md`.

## Where the detail lives
| Topic | Doc |
|---|---|
| Working on Rask, start here | `contributing/README.md` |
| CI, gate scripts, releases | `contributing/ci.md`, `contributing/gates.md`, `contributing/releases.md` |
| Projects, invariants, diagnostic ids | `contributing/framework-map.md` |
| Analyzers, design standard | `contributing/code-analysis.md` |
| Public names | `contributing/api-style.md` |
| Writing documentation | `contributing/documentation.md` |
| Diagnostics (descriptors are the source of truth) | `https://rask.sh/docs/diagnostics/` |
| DDD: aggregates, value objects, writes | `https://rask.sh/docs/domain/`, `https://rask.sh/docs/data-writes/` |
| Components, composition, forms | `https://rask.sh/docs/building-components/`, `https://rask.sh/docs/callbacks/`, `https://rask.sh/docs/forms/` |
| Routing, lifecycle, JS interop | `https://rask.sh/docs/routing/`, `https://rask.sh/docs/lifecycle/`, `https://rask.sh/docs/js-interop/`, `https://rask.sh/docs/browser-apis/` |
| Live rendering internals | `contributing/live-rendering.md` |
| Testing an app | `https://rask.sh/docs/testing/` |
| Deploy, configuration, storage | `https://rask.sh/docs/deployment/`, `https://rask.sh/docs/configuration/`, `https://rask.sh/docs/file-storage/` |
| Repository settings | `contributing/repository.md` |
