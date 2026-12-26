# Development workflow

How changes are made, verified, and shipped in this repo. GitHub is the single source of truth;
everything here is committed. AI assistants follow [`AGENTS.md`](../AGENTS.md), the one instruction
file, and the playbooks under `.agents/skills/` (`.claude/skills` is a symlink to them).

## The inner loop

Run the app you're changing with `rask dev`. It wraps `dotnet watch run`, so an edit to a component's
`Render()`, a scoped `.css`/`.ts`, a `[Route]` template or a CQRS handler is applied to the running
process and every open session repaints in place — a "Hot reload applied" pill confirms it. Edits the
runtime can't apply (adding a type, changing a signature) restart the app instead, and the page reloads
itself. [What hot-reloads](cli.md#what-hot-reloads) has the full list, including what doesn't. WASM is
covered — the host serves the client's build output for the session, since a published bundle is trimmed
and could never apply an update.

When something breaks, it says what broke. A save that doesn't compile shows the compiler errors in the
page — not "Reconnecting…" — and clears itself once the code builds; an exception from a handler or an
async lifecycle hook shows over the running app, which stays mounted with its state intact. See
[when the build fails](cli.md#when-the-build-fails).

The framework side of that loop has its own gate, `scripts/run-watch-e2e.sh` — it scaffolds an app, runs
it under a real `dotnet watch`, edits a file, and asserts the change reached the open live session
without it being torn down. Run it when you touch the hot-reload coordinator, the scoped-asset
registry, the generated registries, or `rask dev`. CI runs it before a release and on a
`ci/release/**` branch, not on every push (see [CI](#ci)).

There used to be a browser half, `scripts/run-wasm-watch-e2e.sh`, driving a WASM sample under
`dotnet watch`. It is gone with the app it edited, so **Mono applying a metadata delta to a live WASM
runtime is covered by nothing**.

## The definition-of-done gate

Every change passes this gate before it lands on `main` (the `rask-ship` skill). No hook enforces
it: CI runs the format check, the build, the tests and the browser journeys on the change's `ci/<topic>`
branch, and it lands only when that run is green ([Proving a change](#proving-a-change)). The commands
below are what those jobs run — none of them runs on the Mac.

1. **Format + analyzers** — `dotnet format src/Rask.X/Rask.X.csproj --include <the files you changed>`:
   the project you touched, never the solution. CI's
   `analyzers K/N` jobs run the `--verify-no-changes` after the push, each over the files the change touched in its own
   projects (every file of its projects when the change touched the rules).
2. **Clean build, warnings-as-errors** — of the project you touched, never the solution:
   `dotnet build src/Rask.X -c Release -warnaserror`.
   Enforced in `Directory.Build.props` (`TreatWarningsAsErrors`, `EnableNETAnalyzers`,
   `EnforceCodeStyleInBuild`), so a plain build enforces it too. See [code-analysis.md](code-analysis.md).
   The same build runs the **public-API gate**: anything public you added, renamed or removed fails
   until it is recorded in `src/<Project>/PublicAPI/<tfm>/PublicAPI.Unshipped.txt`. That diff is the
   API review — read it against [api-style.md](api-style.md) before you commit.
3. **Tests** — unit-test every feature/fix (`tests/Rask.*.Tests`); add E2E only when a unit test
   can't reach the path. **Every `src/Rask.Site` change gets an E2E** journey update
   (`tests/Rask.Site.E2E.Tests`). The tests run in CI on the `ci/<topic>` push — what a test job runs:
   ```bash
   dotnet build tests/Rask.Core.Tests -c Release
   dotnet test tests/Rask.Core.Tests -c Release --no-build
   ```
   One gate alone: `gh workflow run ci.yml --ref ci/<topic> -f only='<gate name>'`. The suites run
   through VSTest, so a filter is `--filter FullyQualifiedName~ATests`: xUnit's own `-- --filter-class ATests` is read as a RunSettings
   argument and silently runs everything. **Read the exit code, not the summary line**: a test that kills
   its host (stack overflow, `Environment.FailFast`, `Environment.Exit`) prints `[FATAL ERROR]` and then
   `Passed!` for the tests that reported before it died, with exit code 1 — which a `| tail` loses. The
   gates run tests through `scripts/lib/dotnet-test.sh`, which reads the TRX files back
   (`scripts/lib/test_verdict.py`) and fails a run whose host died, hung for 5 minutes, or reported fewer
   tests than xUnit discovered ([#1308](https://github.com/pal-tamas/rask/issues/1308);
   `scripts/tests/test-host-crash.test.sh` proves it). The build runs in parallel by default —
   don't add `-m:1` (the former WASM copy-race workaround is fixed at the source in
   `Rask.Spa.Hosting.targets`, which skips a referenced client's nested publish under `RaskWasm=false`).

   `Directory.Build.rsp` turns **MSBuild node reuse off** for every build started from the repository
   root. That is deliberate and load-bearing: the scoped-asset bake is not safe across reused workers
   ([#650](https://github.com/pal-tamas/rask/issues/650)), so with reuse on, publishing two different
   WASM apps in a row fails the second one. It costs about a fifth of a second per incremental
   build. If you are working on `Rask.Wasm.Tasks` itself, note that a reused node also pins the **task**
   assembly — run `dotnet build-server shutdown` before judging any change to it, or you are measuring
   the previous build's DLL.
4. **Benchmarks** — a render/live-runtime hot-path change is held by CI's `benchmarks` gate (wire bytes,
   bundle size, allocation budget); move a budget on purpose in the same commit and quote the delta
   from the job log in the commit body (the `run-benchmarks` skill).
5. **Docs & the site** — user-facing changes update `src/Rask.Site`, the relevant `docs/*.md`,
   `README.md`, `NUGET.md`, `llms.txt`, and `docs/ai-agents.md`. Add a `CHANGELOG.md`
   `[Unreleased]` entry (Keep a Changelog).
6. **Review** — security, performance, and memory held together with UX; prefer standard .NET
   APIs over hand-rolled code; refactor duplication you touch (the `rask-review` skill).
7. **Land on `main`** — Conventional Commit `type(scope): subject` (enforced by `.githooks/commit-msg`
   and, on a pull request, `commitlint.yml` — both `scripts/lib/conventional-commit.sh`), then
   merge `origin/main` in, push to `ci/<topic>`, and `git push origin HEAD:main` once that run is green
   ([Proving a change](#proving-a-change)). **Own work never goes through a pull
   request** — PRs are reserved for external contributions, which arrive from forks. `ci.yml` runs
   on the push; a red `main` is fixed forward. See the `land-on-main` skill.

**The shared files merge by themselves when two branches only add to them** (`.gitattributes`,
proved by `scripts/tests/merge-friendly-files.test.sh`). Two `CHANGELOG.md` bullets added under one
heading are both kept, whole (`.githooks/merge-append`, which the first `dotnet build` configures as it
does the hooks); two branches changing the same existing line still conflict. Two blocks appended to
`client-bundle-size.csv` are both kept, and the bundle gate reads the newest-dated one, so their order
does not matter — open each block's comment with its date, as every block does. `llms.txt` is written
one sentence per line (a list item continues on lines indented two spaces), so edits to different
sentences of a guide merge; keep new text that way.

## Versioning & releases

- **Versions come from git tags via MinVer** (`vX.Y.Z`); assemblies carry `AssemblyVersion`,
  `FileVersion`, and `InformationalVersion` automatically.
- **Stable release:** promote `CHANGELOG.md` `[Unreleased]` to a dated section, tag `vX.Y.Z`,
  push — `release.yml` runs every gate, the release-only ones included, and only then packs the
  NuGets and publishes to nuget.org + a GitHub release (the `cut-release` skill). Try those gates
  ahead of the tag on a `ci/release/**` branch.
- **Nightly:** `nightly.yml` starts when a push run of `ci` on `main` starts, packs that commit as
  `X.Y.(Z+1)-alpha.0.N` while the run builds it, and pushes it the moment the run's `analyzers K/N` shards (the
  build) and its `unit K/N` shards (the unit tests) are green — to GitHub Packages first, restorable within seconds
  ([Nightly builds](installation.md#nightly-builds-from-github-packages)), then to nuget.org (prerelease),
  which validates for another five to twenty-five minutes. A commit whose build did not pass publishes
  nothing, and neither does a run dispatched by hand on any branch but `main`; the completed run and an
  hourly schedule are the backstop (`scripts/lib/nightly_pick.sh`).
  `N` is [`scripts/lib/nightly_version.py`](../scripts/lib/nightly_version.py)'s, handed to the pack as
  `MinVerVersionOverride` — see [One version, one commit](#one-version-one-commit).
- **Both publish through one script, dependencies first** —
  [`scripts/lib/publish_packages.py`](../scripts/lib/publish_packages.py); see
  [How a version reaches nuget.org](#how-a-version-reaches-nugetorg).
- **The released version is the only one left listed.** After publishing, `release.yml` runs
  [`scripts/unlist-old-versions.sh`](../scripts/unlist-old-versions.sh), which unlists every older
  version of each package it just pushed — previous stables and the nightly prereleases alike. A
  nightly cadence puts hundreds of `-alpha` versions on the gallery between releases (`Rask.Server`
  reached 478 versions, only 23 of them stable), and a version list nobody would install is noise on
  every package page.

  **Unlisting is not deletion.** nuget.org gives an owner no way to delete a published version, by
  design, so an unlisted version still restores by exact reference and a pinned `PackageReference`
  keeps building — it is removed from search and the gallery, not from the feed.

  Two deliberate limits. The step is `continue-on-error` and every path in the script exits 0: the
  packages are already pushed by the time it runs, and a tidy-up must never red a released tag. And it
  spends a budget of ~240 calls then stops, because nuget.org rate-limits unlisting to roughly 250
  before a 403 whose retry-after runs to tens of minutes — the remainder is picked up by the next
  release, which supersedes it anyway. The key in `NUGET_API_KEY` needs the **Unlist** scope; a
  push-only key makes the step a no-op with a warning.

  Which versions are superseded is decided by
  [`scripts/lib/unlist_select.py`](../scripts/lib/unlist_select.py) under real semver ordering, table-
  tested in `scripts/tests/unlist-old-versions.test.sh`. Two rules there are load-bearing: nothing
  **newer** than the released version is ever touched, and a **prerelease never retires a stable**
  (by semver `0.21.0` is older than `0.21.1-alpha.0.1`, so without that rule a prerelease tag would
  unlist the current release).

  Candidates come from [`scripts/lib/listed_versions.py`](../scripts/lib/listed_versions.py), which reads
  the **registration** index, not the obvious `v3-flatcontainer/<id>/index.json`. Flat-container reports
  every version ever pushed, unlisted ones included — `rask.native` has all 209 of its versions unlisted
  and flat-container still returns all 209 — so selecting from it would spend the entire quota budget
  re-unlisting finished work and never reach the rest of the backlog. Only the registration index carries
  `listed` per version, and a missing `listed` field means listed.

- **A retired package is unlisted whole, by hand.** A package Rask stops shipping (`Rask.External`,
  `Rask.Blazor` and their tasks packages, `Rask.Spa.Tasks`) has no newer version for a release to keep, so
  no release ever tidies it. Run the **unlist-retired** workflow with the ids
  (`gh workflow run unlist-retired.yml -f packages="Rask.Blazor Rask.External"`): it runs
  [`scripts/unlist-retired-packages.sh`](../scripts/unlist-retired-packages.sh), which unlists every listed
  version and, unlike the release step, waits nuget.org's quota out instead of stopping, so one run finishes
  — tested in `scripts/tests/unlist-retired.test.sh`.

## CI

**Nothing blocks a commit or a push.** The git hooks take seconds and build nothing; the gates run in
GitHub Actions *after* the push, each as its own job. Own work still lands on `main` directly, and
`ci.yml` says afterwards whether it should have. A red `main` is fixed forward.

They used to run in the hooks, under a one-minute budget that only held on an idle machine: with
several worktrees gating at once each run shrank to two cores and took ten minutes and more. CI is
free for a public repository and nobody waits on it.

### What runs where

| When | What |
|---|---|
| `commit-msg` hook | Conventional Commits (`scripts/lib/conventional-commit.sh`) and the attribution guard. |
| `pre-commit` hook | `scripts/tests/front-doors.test.sh`, only when `README.md` or `NUGET.md` is staged; `scripts/tests/prose-comments.test.sh` over the staged `src/*.cs` files. |
| `pre-push` hook | The attribution guard again, over the commits being pushed. |
| **CI, every push to `main` or a `ci/**` branch and every pull request** — `ci.yml`, SCOPED | The gates of the **push** set the change can reach: `unit 1/5` … `unit 5/5` (the unit tests, cut by test project in `scripts/lib/unit-shards.txt`, each shard building only its own test projects and what they reference (a project dealt to shard 0 is tested by the analyzer shard that builds it), and not started when the change reaches none of them — the plan job asks each) and `analyzers 1/6` … `analyzers 6/6` (THE build, warnings as errors, with the analyzers on — there is no separate `build` job since 2026-12-01 — cut by project in `scripts/lib/analyzer-shards.txt`, each shard not started when the change reaches none of its projects; each shard also runs the formatter over the `.cs` files the change touched in its projects' directories — every file there when it touched the rules — and shard 1 the gate script tests and the files in no project's directory), the browser journeys when what they draw is reached, the benchmark budgets when what they measure is reached, the CLI build and templates when the CLI, a template, the tutorial (`docs/tutorial/`) or a package's public surface (`src/*/PublicAPI/`) changed (anything else that can break a scaffold is found by `full.yml` daily and before every release), the `providers` gate (SQL Server and PostgreSQL on Testcontainers) when the data stack or its suite changed. `scripts/lib/affected_gates.py` decides, from the push's OWN change — on `main`, from the head of the newest earlier run that started its gates, green or red; on a `ci/**` branch, from its merge-base with `main`; a change to `ci.yml`, `gates.yml`, the setup action, a gate script or the package pins runs the whole set, while a file only the CI itself runs — another workflow, the scripts that decide, publish, cancel and prune (`CI_ONLY_FILES` in `affected_gates.py`), a gate script test — runs the `gate scripts` job alone, the gate script tests with nothing built. A push to `main` of the very commit a `ci/**` run already passed, over at least the same change, runs no gate again: that run is its verdict (`scripts/lib/proven_by.sh`; "verified by train run <id>"). On `main`, a train and a release, a suite whose exact inputs already passed is skipped ([The test-result cache](#the-test-result-cache)). |
| **CI, once a day against `main`, and by hand** — `full.yml` | The whole **push** set, unscoped: build, the unit tests in their shards, and the analyzer build (`run-unit-local.sh`; no formatter — no change to check, restore at 1.0), browser E2E in three shards over one `site publish` job and the Rask.Server journeys (`run-e2e-local.sh`), devtools E2E, WASM E2E (`run-wasm-e2e-local.sh`), CLI build (`run-cli-build-e2e.sh`), templates (`run-template-e2e.sh`), providers (`run-providers-local.sh`), the benchmark byte and allocation budgets (`run-benchmarks-local.sh`). |
| **CI, before a release** — `release.yml` on a `v*` tag, and `ci.yml` on a `ci/release/**` branch | The push set plus the **release** set, which needs containers or a real host: watch hot reload (`run-watch-e2e.sh`), deploy, storage providers, installer. A tag on a commit that already passed them runs only what it has not passed (`scripts/lib/verified_by.sh`). |
| **Only when you ask** | BenchmarkDotNet timings, the SQLite load gate (`run-sqlite-load-local.sh`), the Linux dev-host gate (`run-devhost-linux-local.sh`). No hook, no workflow. |

The list of gates lives once, in `.github/workflows/gates.yml`, which `ci.yml`, `full.yml`
and `release.yml` all call, so they cannot drift. Jobs do not fail fast: one red gate says nothing about the others, and
every one reports.

Every job that builds sets up through `.github/actions/setup`, which also restores the caches: NuGet, the
workloads, Playwright's browsers and the native tools the build fetches itself (`~/.rask/{tailwind,typescript,litestream}`
and Rask.Pdf's Chrome in `~/.cache/rask` — the caching [deployment.md](deployment.md#caching-the-builds-tools-in-ci)
tells apps to do). Each tool is its own cache, keyed on the files that pin its version and digests, so a follower's
bump is a new key and one fresh, SHA-256-checked fetch; a warm runner never asks a release host, so its outage
cannot red `main` (#1314). They are saved on `main` only; every other ref reads
`main`'s copy.

Enable the hooks with `git config core.hooksPath .githooks` (the first `dotnet build` does it for
you); bypass one with `--no-verify`.

### A red job

**Every job runs one script from `scripts/`, the same one you run by hand.** The job's last step
is that command; run it in a worktree at that commit:

```bash
scripts/run-unit-local.sh                    # the build and analyzers jobs (RASK_UNIT_PART=build | analyzers | analyzers-K runs one)
scripts/run-e2e-local.sh                     # the "browser E2E" jobs (RASK_E2E_SITE=publish is the "site publish" job; prebuilt drives what it published)
scripts/lib/reproducible_prerender.sh        # after that publish: the prerender pass again, in a new process; red on any differing file
scripts/run-all-gates.sh --only 'E2E|CLI'    # several, by label
scripts/run-all-gates.sh --list              # every gate, and what it needs
```

On `main` every push gets its own run, started at once, so "which push broke it" has an answer. Each run
checks its own push and only it: it is measured from the head of the newest earlier run that started its
gates, green or red (`scripts/lib/green_base.sh main`), so a red push is named once and fixed forward, not
run again under every push after it. A run that has not started a gate when a newer push's run starts is
cancelled by it (`scripts/lib/cancel_superseded.sh`): the newer run is measured from before it, so its scope
holds the older push's change.

### Fail fast

A red run has named its push the moment one test fails, so nothing waits for the rest of it (2026-11-25):

- **Tests.** Every gate's `dotnet test` runs under `scripts/lib/test_watch.py` (through
  `scripts/lib/dotnet-test.sh`). The first failing test or dead host stops the run a few seconds later,
  once its message and stack have printed; in a scoped run the first assembly that fails stops the others,
  and the tail of each stopped one's log is shown. `RASK_TEST_FAIL_FAST=0` runs everything, to see every
  failure at once.
- **Hangs.** `--blame-hang-timeout 5m` (mini dumps) fails a hung test by name; xUnit prints each test still
  running after a minute (`[Long Running Test]`), which names a hang no test is in flight for; and the whole
  `dotnet test` is ended at 22 minutes (`RASK_TEST_RUN_TIMEOUT`, in minutes). The gate's step itself stops at
  36 minutes, inside the job's 40: GitHub keeps no log for a job its own timeout cancelled, and a failed
  step keeps it.
- **Jobs.** `ci.yml` calls `gates.yml` with `fail_fast: true` (a push to `main` or a `ci/**` branch). Inside one
  matrix GitHub's own `strategy.fail-fast` cancels the red gate's siblings. Every gate step runs under
  `scripts/lib/fail_fast.sh run`; the red one uploads a `red-gate` artifact, and every gate still running in
  another job (the other matrix, `site publish`, `coverage`) sees it within ~15 seconds (one ETag-conditional
  REST call, which costs no rate limit while nothing changes) and stops; a job that only gets its runner after a gate
  went red ends at its first step (`fail_fast.sh check`). A stopped gate ends red too, but its
  annotation says `<gate> stopped (not red)` and names the gate that failed first. **Nothing cancels the run**:
  GitHub ends a run `cancelled` once anything asks to cancel it, whatever its jobs concluded — the red gate's job
  included, and a job that fails afterwards changes nothing (probe runs 47092781762, 47092781770) — so until
  2026-12-03 a red run read exactly like one cancelled from outside, and was rerun instead of fixed. Now the red
  gate's job and the run end `failure`. `full.yml`, `release.yml` and the followers leave fail fast off and report
  every red gate. A gate that passed before the stop keeps its `success`, which is all `nightly.yml` reads:
  `scripts/lib/nightly_wait.sh` publishes when every `gates / analyzers K/N` and `gates / unit K/N` passed,
  whatever the other gates did, and nothing when one of them failed or was cancelled. A red run is not `success`,
  so `pages` and nightly's completed-run backstop skip it, and `scripts/lib/green_base.sh` counts it as main's last
  (red) run (older runs that ended `cancelled` with a failed gate step still count: `gates_failed` in
  `scripts/lib/ci_runs.sh`).

### Reading a red run

**Never rerun a red run, and never read a red one as "cancelled from outside".** A gate that fails says so:

1. `gh run view <run id>` — the run's conclusion is `failure`, the red gate's job is marked `X`, and the
   annotations list `RED GATE: <gate>` with the first compiler errors or the first failed test and its message.
   Any `<gate> stopped (not red)` annotation is a gate fail fast stopped: ignore it, read the gate it names.
2. The run's summary page carries the same under `Red gate: <gate>`.
3. The whole log: the command the annotation ends with — `gh run view --job <job id> --log-failed`.
4. Reproduce it with the script the gate runs (`gates.yml`, `"run"`), fix it, push the fix. A rerun of the same
   commit only spends twenty runners to fail the same way.

A run that really was cancelled from outside — a newer push to the same `ci/**` branch, `cancel_superseded.sh`
on main, a deleted branch — ends `cancelled` with no `RED GATE` annotation and no failed step.

### Proving a change

**Nothing is built, tested or formatted on the Mac** (owner, 2026-12-01). Every change is pushed to a
`ci/<topic>` branch first and lands on `main` only once that `ci` run is green (the `land-on-main` skill);
`ci.yml` deletes the landed branch after the push to `main`, and `ci-sweep.yml` sweeps weekly what was
forgotten (`scripts/lib/prune_ci_branches.sh`: landed or 14-day-stale `ci/**` branches, and the Actions caches
of deleted branches). The steps of the definition-of-done gate below that name a local `dotnet` command
describe what the CI job runs. A `ci/**` run fails fast, as `main`'s does; only the newest push to a
car or a train branch is kept running. It is scoped by its OWN commits, measured from `git merge-base origin/main HEAD`
(`scripts/lib/green_base.sh branch`) — what `main` did since is `main`'s runs' business, so a CI file
changed on `main` does not send every branch to the whole set (60% of the runner minutes until
2026-11-03). A change of the branch's own that reaches the CI itself, a gate script or the package pins
still gets the whole set. For the whole set on any branch:
`gh workflow run ci.yml --ref <branch>`. A `ci/release/**` branch runs the whole set and the release set
too — the way to find out before tagging rather than from a failed release.

**Car runs prove the touched area fast; the train runs every gate before main** (owner, 2026-12-10). A CAR is
a `ci/**` branch that is neither a train (`ci/train-*`) nor a release (`ci/release/**`); its run is the FAST
LANE (`ci.yml` hands `lane: fast` to `gates.yml`, which asks `scripts/lib/affected_gates.py --lane fast`):
the `analyzers K/N` and `unit K/N` shards its change reaches — the build warnings as errors, the tests, the
formatter — and the gate script tests, about 3-11 jobs. The heavy gates — the browser journeys and the site
publish, the Rask.Server, devtools and WASM suites, the benchmark budgets, the CLI build
and templates, `providers`, and the coverage job (with the shards' measuring for it) — run on a car only
when it touched that gate's OWN inputs (`FAST_OWN_INPUTS`): the suite, the app or fixture it drives, the
script that runs it (`tests/Rask.Providers.E2E.Tests/**`, `src/Rask.Postgres/**`, `src/Rask.SqlServer/**`
and `scripts/run-providers-local.sh` start `providers`; `src/Rask.Site/**` the site's shards;
`scripts/coverage-baseline.json` coverage; and so on). A car that changes `ci.yml`, `gates.yml` or the setup
action still runs the whole set. **A car analyses only what it touched, and its shards build their own** (owner, 2026-12-10; Laravel
Pint's `--dirty`): no `analyzers K/N` shard runs on a car. Its `build + changed analyzers` job compiles the
projects the change TOUCHED (a file in the project's directory) — warnings as errors, the analyzers on
(`-p:RaskAnalyzeOnly`, `Directory.Build.targets`) — and runs the formatter over the `.cs` files it changed. The unit
shards start with the plan and each compiles its own test projects at once, beside the others: a car is for wall
time, and one runner compiling every test project for all of them took 6.6 of a whole-set car's 17.5 minutes (ci run
48540997924) where each shard compiles its own closure in 1.5 to 3. Unit shard 0's `Rask.Data.Tests` runs in unit 2, and — when the car reaches at most eight of their suites — the light shards 2-4 as
ONE job (`unit 2+3+4/4`, `RASK_UNIT_PART=unit-2+3+4`) beside unit 1; all 24 of them in one job took 13.7 minutes,
so a car that reaches most of the tree keeps them apart. The gate script tests the change reaches run in `gate scripts`. A car that moves the rules
(`.editorconfig`, `Directory.*.props/targets`, `global.json`) keeps the analyzer shards: every project's findings
can move then. The train, `main` and a release analyse every project in the shards, and test the `unit build`
job's one compile in four shards. A green fast lane is a car's readiness to board; the train's run (the full
lane: every gate its change reaches, as described above) is the full gate before `main`, and the only kind of
`ci/**` run `proven_by.sh` lets a push to `main` take for its verdict — a car landed alone gets `main`'s own
scoped run. A newer push to a car or a train cancels the run it supersedes (one concurrency group per
branch); a `ci/release/**` run is never cancelled by one. To see the lane a car would get, from any commit:
`gh workflow run ci.yml --ref <branch> -f base=<sha> -f lane=fast`.

```bash
git push origin HEAD:refs/heads/ci/my-change
gh run watch          # pick the run
git push origin --delete ci/my-change
```

### The test-result cache

**Nothing that already passed runs again** (owner, 2026-12-10): a train, `main` and a release skip a test suite whose
exact inputs already passed green in an earlier run, build the unit shards' test projects once, and publish without
testing a commit already verified. It is pure bash and python over GitHub's own Actions cache and REST API — no Node,
no service.

**How it decides.** Each unit test project has a KEY (`scripts/lib/test_cache.py keys`): a SHA-256 over

- every file that can reach the project, by content — the answer `scripts/lib/affected_projects.py` gives, asked
  the other way round: its own directory, the directories of every project it references transitively (the analyzers
  and source generators it loads are `ProjectReference`s too), every directory it links source from, every file it
  declares reading at runtime (`<RaskTestReads/>`), its test data and lock files, and every file the graph refuses to
  narrow — `Directory.Build.props/targets`, `Directory.Packages.props`, `global.json`, `NuGet.config`, `.editorconfig`,
  the solution, every gate script (the cache's own among them) and any file that belongs to no project. Untracked files
  count too. A test whose code names the repository root but declares nothing it reads is keyed on the whole tree;
- everything under `.github/` — the workflows and the setup action;
- the exact SDK (`dotnet --version`, which fixes the runtime it carries; the workloads and older runtimes the setup
  action adds are pinned in `.github/`, hashed above — the plan installs none of them, so reading them off the disk
  made the plan's keys and the gates' never agree, ci run 48531336703), the runner image (`ImageOS`, `ImageVersion` —
  not in a `build` key —, `RUNNER_OS`, `RUNNER_ARCH`), whether coverage is
  measured, and any environment value a caller names (`--env`, a provider's image tag).

An analyzer shard is one key over every project dealt to it, recorded only by a run that analysed all of them. Every
other gate — the browser shards, the Rask.Server, devtools and WASM suites, the benchmark budgets,
the CLI build and templates, `providers`, the release gates — and the coverage gate are keyed on the WHOLE tree: they
aggregate, or drive everything, so they are skipped only when the very same tree passed them, under the same SDK and
image.

A suite that PASSES leaves a MARKER: an Actions cache entry whose key is `rask-pass-v1-<kind>-<hash>-r<run>-<sha>`,
saved by the job after the suite passed (`.github/actions/mark-passed`, written by
`scripts/lib/mark_passed_action.py`) and never for a red or stopped one. Beside it, the suite's own coverage goes to
the run's `testcov-<part>` artifact (a week). The plan finds markers with one REST call per key
(`actions/caches?key=…`), which sees every branch's entries (`actions/cache/restore` sees only its own branch's and
`main`'s, and a train is a new branch every time); a marker written by a pull request's run — a fork can write any key —
is never read. Any error is a miss: the suite runs.

**Who skips.** `gates.yml`'s plan asks `test_cache.py policy`:

| Run | Skips a suite whose key passed | Records what it passes |
|---|---|---|
| a train (`ci/train-*`), `main`, a release rehearsal (`ci/release/**`), a `v*` tag | yes | yes |
| a car (any other `ci/**`) — it runs everything it is asked to | no | yes |
| the daily full run (`full.yml`, scheduled or by hand) — it catches a wrong key | no | yes |
| a pull request; `no_cache` on a dispatch; a commit whose message says `[no-cache]` | no | yes |

Where it skips, the plan (`scripts/lib/plan_cache.sh`) drops a unit shard whose every suite passed and hands the
others the suites they skip; each skip is a log line — `skipped: identical inputs passed in run <id> (<sha>)` — and a
row of the plan's summary. A skipped suite still counts for the coverage gate: the plan restores its coverage from the
run that passed it, and a suite whose coverage does not come back is run. A different tree on `main` therefore runs
exactly the suites its change reaches, and `main` receiving the very commit a train passed runs nothing at all:
its `base` job says "verified by train run <id>" (`scripts/lib/proven_by.sh`, as before).

**Every unit shard builds its own** (owner, 2026-12-10: "it must get faster still"): each compiles its test projects'
closure beside the others, which is never later than waiting for one runner to compile them all (train 20's unit 1
waited 3.5 minutes for what it built itself in 140 s). **Build once per run** stays behind `RASK_UNIT_BUILD_ONCE=1`
on the plan: the `unit
build` job compiles every test project the run's unit shards will test, with
exactly a unit shard's properties (`run-unit-local.sh`, `RASK_UNIT_PART=prebuild`), and packs what the build wrote
under `src/` and `tests/` with its key (`test_cache.py union`, kind `build`) and a SHA-256 manifest
(`scripts/lib/unit_build.py`). Each unit shard unpacks it into a staging directory and uses it only when the key is the
one its own checkout computes, the projects are the ones it tests and every file is its manifest's; then it restores
packages and tests `--no-build`. On any doubt it builds its own projects, as it did before. The build key leaves out
the runner image's dated version (`ImageVersion`), which a rollout splits within one run — the build is the SDK's —
and keeps its OS; a test's pass keeps the whole image. A run whose build inputs an
earlier run already built takes that run's pack (a `build` marker; the pack lives three days), verified the same way.

**A gate takes the build of an earlier run with the same compile inputs** (owner, 2026-12-18; `scripts/lib/build_cache.sh`):
every unit shard, the provider legs and the browser and server journey shards look up their build key before they
compile. A build key holds only what the COMPILE reads — sources, `Directory.*`, the package pins, the SDK, the
properties, the generators — and so leaves out `.github/`, `.githooks/` and `scripts/`, but for the scripts that build
and set the properties (`RASK_BUILD_WITH`); a graph that reaches `Rask.Site` also keys the guides' git log. On a hit
the gate downloads that run's `build-<hash>` artifact, verifies it file by file against its own checkout
(`unit_build.py restore`) and tests on it, compiling nothing (`RASK_PREBUILT=1`); on any doubt it builds. A gate that
built packs what its build wrote, before its tests write anything, and shares it once it passed (every unit shard its
own projects; one provider leg and one shard of each journey suite for the family). An analyzer shard's verdict and
the published site are keyed the same way (kinds `analyzers-K` and `site`), so a change to a workflow or a gate script
alone compiles and analyses nothing again; the gate script tests are the `gate scripts` job's (`RASK_NO_CHECKS=1` in
the analyzer shards), and unit shard 0's projects are unit shard 5's (`RASK_UNIT_ZERO_HOME=5`), so an analysis the
cache skips takes neither with it. A full run of a `ci/` branch (lane and scope `full`) skips what passed with
identical inputs, as a train does. The daily full run takes nothing: it builds, analyses and tests everything.
**The train's critical path** (owner, 2026-12-10; train 20, ci run 48544126038: 16.3 minutes). The plan asks every
gate's cache question at once (`plan_cache.sh`; 62 s one after another). The site's prerender
companion compiles on a runner of its own, the `prerender companion` job, while the `site` job publishes the browser
bundle without it (`RASK_PRERENDER_LATER=1`); the site job then renders the pages with it
(`scripts/lib/build_prerender_companion.sh`, `scripts/lib/prerender_prebuilt.sh`, `RaskPrerenderCompanionPrebuilt` in
`Rask.Wasm.Prerender.targets`), and the reproducible-publish step proves them the same bytes. Compiled beside the
publish on the same four cores it saved nothing (375 s against 364, ci run 48562579010). The site
publish starts with the plan rather than after it and waits for the plan's verdict on its own runner
(`scripts/lib/await_plan.sh`): asking in the same instant as the gates the plan fans out to, it was the job left
without a runner (four minutes, ci run 48763355794). A site
whose inputs an earlier run published — Rask.Site's files, the SDK, the
newest commit of `docs/` — is not published again: the browser shards drive that run's `site-wwwroot` (kept three
days). The browser shards are dealt by measured seconds (`scripts/lib/e2e-shards.txt`). Rask.Site's analysis, one
compile of 6.5 minutes with every analyzer on, is halved: `Rask.Site 6 SonarAnalyzer` in
`scripts/lib/analyzer-shards.txt` gives `analyzers 6/6` its SonarAnalyzer packages and its home shard 4 the rest
(`RaskAnalyzerHalf`, `Directory.Build.targets`; only analyzer-only packages are ever taken out, never a source
generator), the two compiling side by side.

The analyzer shards still compile what they analyse — that compile IS their gate — and the heavy gates build their
own flavours (WASM publishes, Debug for devtools).

**Releases and nightlies.** A `v*` tag asks `scripts/lib/verified_by.sh` first: a commit a train, `main`'s verdict,
the daily full run or a rehearsal passed runs only the gates it has not passed — the release-only ones after a train,
none after a `ci/release/**` rehearsal of that commit — and then compiles once, because MinVer writes the tag's
version into every assembly at build time; no test runs against that build, and the log says so. A nightly whose
commit nuget.org already serves, every package from that very commit, is not packed or pushed again
(`publish_packages.py fetch`); the set is downloaded for the rolling release.

**Forcing a full run.** Any of:

```bash
gh workflow run ci.yml --ref ci/train-42 -f no_cache=true   # this run skips nothing (it still records)
git commit --allow-empty -m "chore: rerun the train [no-cache]"   # the commit's runs skip nothing
gh workflow run full.yml                                     # the whole set, unscoped, no cache
```

A wrong key is the one way this can put a red test on `main` unseen; the daily full run, which never skips, is what
finds it. A suite that reads a file at runtime from outside its own project must declare it (`<RaskTestReads/>`), as
it must already for the scoped runs to reach it.

### What a red `main` stops

Publishing. `pages.yml` triggers when a PUSH run of `ci` completes on `main` and does nothing unless it
concluded `success`, then deploys the newest commit such a run passed. `nightly.yml` does not wait that
long: it starts with the run, packs while it builds, and publishes once the run's `analyzers K/N` (the build) and `unit K/N` shards are green
(`scripts/lib/nightly_wait.sh`) — a later red gate is fixed forward by the next push. A newer push's
nightly cancels an older one that has not started pushing. The completed run and an hourly schedule are
its backstop. A pull request or a manual
`ci` run narrowed by `only` (or to another set) says nothing about `main` and publishes nothing.

**A commit a workflow lands is owed a verdict run too** (#1341). GitHub starts no workflow for what a
workflow's own `GITHUB_TOKEN` does, save a dispatch, so a Dependabot merge (`dependabot-merge.yml`), a
follower's landing (`upstream-follow.yml`) or a Flux relock (`upstream.yml`) starts no push run of `ci`
— and before the fix `nightly`, `pages` and the next push's scope never saw that commit. Each of them
now ends with `gh workflow run ci.yml --ref main` (a follower adds `-f base=<the main it landed on>`, so
only its change is gated). A dispatch of the push set on `main`, `only` empty, is titled
`main verdict <sha>` (`ci.yml`'s `run-name`), and that title makes it main's verdict exactly as a push
run is: `nightly`, `pages`, `upstream`'s waiting followers and `scripts/lib/green_base.sh` publish from or
measure against either (`MAIN_VERDICT` in `scripts/lib/ci_runs.sh`). Running
`gh workflow run ci.yml --ref main` by hand gives one too. GitHub sends no `workflow_run` for a run the
workflow token dispatched, either, so such a run's `publish` job, once it passed, dispatches
`nightly.yml -f ci_run=<its id>` (picked as that run's `requested` would be) and `pages.yml -f verdict=true`
(the newest commit a verdict run passed). A person's dispatch has the `workflow_run`, and no `publish`.
No App token or PAT is needed. Main runs ONCE: until 2026-11-03 publishing
followed `full`, the whole set, which ran a second time behind every push — see
[Loosened until 1.0](#loosened-until-10).

The price of a scoped push is named here once: a break the scoped run could not see is published, and
found by the next whole run — `full`, once a day — with green pushes on top of it. `full` red and `ci`
green means exactly that. `release.yml`'s `publish` job needs its `gates` job (both sets). A manual
`workflow_dispatch` of `nightly` or `pages` publishes whatever `main` holds, verdict or not.

### Loosened until 1.0

Until 1.0, CI speed comes before caution (decided 2026-11-03: 15,473 runner-minutes in 48 hours). Every
loosening is marked `restore at 1.0` where it is made, and listed here so the 1.0 release puts each back:

| Loosened | Where | Restore at 1.0 |
|---|---|---|
| `main` runs once: `full.yml` no longer runs behind every push, only daily and by hand. | `full.yml` | the `push: branches: [main]` trigger (and its half of `scripts/lib/cancel_superseded.sh`) |
| Publishing follows `main`'s scoped `ci` run, not the whole set. | `nightly.yml`, `pages.yml`, `upstream.yml`, `scripts/upstream/main-already-red.sh` | `workflow_run` of `full`, and `pick` querying `full.yml`'s green runs |
| `main`'s run is measured from the newest earlier run that STARTED its gates, red or green — a red gate is not run again under the pushes after it. | `scripts/lib/green_base.sh main` | measure from the newest GREEN push run (`status=success`) |
| Flux UI is followed weekly, not daily: `flux` and `flux-parity` run Mondays (and by hand). | `upstream.yml` (the `'41 4 * * 1'` schedule) | both jobs on the daily schedule, with the followers |
| No soak: the release set no longer runs against `main` every three hours (`soak.yml` deleted), so an image or a download that disappears is found on a `ci/release/**` branch or at the release. | — | `soak.yml` (`schedule: '23 */3 * * *'`, `gates.yml` with `set: release`), from the history |
| A nightly is pushed in one wave: a package can be served ahead of a dependency while nuget.org validates. | `nightly.yml` (`--waves 1 --jobs 8`) | level by level: drop `--waves`/`--jobs`, as `release.yml` |
| The formatter checks only the `.cs` files a change touched (every file when it touches an `.editorconfig`, a `Directory.*.props`/`.targets` or `global.json`), inside the `analyzers K/N` jobs, each over its own projects' files; with no scope base — the daily whole run, a release — it checks nothing. | `scripts/run-unit-local.sh` (the `analyzers-K` parts), `scripts/lib/format-scope.sh` | the whole tree in the daily `full` run: a job there running `dotnet format Rask.slnx --verify-no-changes` |
| A nightly is pushed the moment `main`'s `ci` run has green `analyzers K/N` (the build) and `unit K/N` shards, not when the run has passed: browser E2E, templates and the CLI build may still be going, and a red one is fixed forward. It is packed while the run builds. | `nightly.yml` (`workflow_run` `requested`), `scripts/lib/nightly_pick.sh`, `scripts/lib/nightly_wait.sh` | `workflow_run` `completed` of `full`, and `pick` taking only a commit whose whole run passed |
| The `unit K/N` shards build with the analyzers off (`-p:RunAnalyzers=false`) and run the unit tests (`scripts/lib/unit-shards.txt`), each building only its own test projects; the build itself, the analyzers, the formatter and the gate script tests are the `analyzers K/N` jobs beside them, cut by project (`scripts/lib/analyzer-shards.txt`, `-p:RaskAnalyzerShard=K` in `Directory.Build.targets`). The nightly pack skips the analyzers too. | `gates.yml` (`analyzers K/N`, `unit K/N`), `scripts/run-unit-local.sh` (`RASK_UNIT_PART`), `Directory.Build.targets` (`RaskAnalyzerShard`), `scripts/lib/analyzer-shards.txt`, `scripts/lib/nightly_pack.sh` | one `build` job, analyzers on, ahead of the tests; the pack with the analyzers |

### How a version reaches nuget.org

`nightly.yml` and `release.yml` pack the solution and hand `./artifacts` to
[`scripts/lib/publish_packages.py`](../scripts/lib/publish_packages.py). Nothing else pushes a package.

```bash
python3 scripts/lib/publish_packages.py plan   ./artifacts --projects src   # level, id, version — pushes nothing
python3 scripts/lib/publish_packages.py push   ./artifacts --source … --trusted-publisher pal-tamas --gate-index nuget.org
python3 scripts/lib/publish_packages.py verify ./artifacts                  # waits until every package is served, from this commit
```

- **The set is checked first.** One version, one commit, every dependency of ours packed, and
  (`--projects src`) exactly the projects under `src/` that are not `<IsPackable>false</IsPackable>`. A
  set that fails is not pushed at all (exit 2).
- **Order.** Read from the packed nuspecs: a package with no dependency in the set is level 0, and
  every other one sits a level above the deepest thing it depends on. Today that is eight levels, from
  `Rask.Wire` to `Rask.Server`. There is no list to keep.
- **Gate.** A level is pushed only when nuget.org *serves* everything it depends on. Accepted is not
  served: validation takes four to eleven minutes and finishes in no particular order, so without the
  gate `Rask.Server` can be restorable before `Rask` is. This is what makes a publish take the better
  part of an hour; removing `--gate-index` from the workflow trades it back for that window.
- **Waves.** `--waves N` folds the levels into at most N pushes, and the gate waits only between them.
  `--waves 1` pushes the whole set at once (`--jobs` at a time) and waits for nothing until `verify` —
  the check before the first push and the verify still refuse a version from another commit. `nightly.yml`
  publishes that way until 1.0 ([Loosened until 1.0](#loosened-until-10)); `release.yml` goes level by level.
- **Retry.** One package per `dotnet nuget push`, `--timeout 900`, five attempts with a doubling wait.
  A timeout, a 5xx or anything unrecognised is tried again; a 429 waits what the feed asks, or a minute;
  a 400/401/403/413 fails at once; a duplicate is success. The key is struck out of everything printed.
- **Key.** `--trusted-publisher <nuget.org profile>` trades the job's GitHub OIDC token for nuget.org's
  temporary key (trusted publishing; no secret stored, nothing to renew). That key lives one hour and the
  gate makes a publish longer, so a new one is asked for before a level once the one in hand is older than
  `--key-life` (40 minutes). `--api-key-env NAME` still pushes with a fixed key — GitHub Packages does.
- **Verify.** The job is green only when the flat container — what restore reads to resolve a version
  and to download; search and registration lag it — lists every package at the new version. Otherwise
  it fails and names what is missing.
- **One commit.** Before the first push, every package nuget.org already serves at the version must
  have been packed from this commit — its nuspec's `<repository commit="…">` — and the gate and verify
  ask the same of every package they wait for. One from another commit stops the run at once (exit 3,
  **MIXED VERSION** on the run page, naming each package and its commit).
- **A failed publish is finished by running it again.** *Re-run failed jobs* packs the same commit, so
  it gets the same version, and `--skip-duplicate` passes over what is already there. Whatever
  stopped it, nothing above the failure was pushed, so the half that exists restores. A nightly that
  is left unfinished is not waited for: the rolling `nightly` release moves only after the verify
  step, so the next run publishes the newest green commit, whole.

**Which commit is version X?** A nightly's number counts the commits since the last tag, which no run
list shows — and a `nightly` run is listed under `main`'s head, not under the commit it packed. Three
places say it:

```bash
# the package itself: <repository commit="…"> in its nuspec
curl -s https://api.nuget.org/v3-flatcontainer/rask/0.23.1-alpha.0.271/rask.nuspec | grep -o 'commit="[^"]*"'
gh release view nightly --json name                     # the newest nightly: "Nightly <version> (<sha>)" (the tag may sit below <sha>: scripts/lib/nightly_anchor.sh)
gh run view <run-id>                                    # the run's summary: version, commit, and why it was picked
```

And the other way round — does a nightly hold commit X: take that version's commit from its nuspec and
ask git, `git merge-base --is-ancestor X <commit> && echo yes`. The number alone does not say which
commit, only which came later.

#### One version, one commit

`0.23.1-alpha.0.526` is on nuget.org from two commits: `Rask`, `Rask.Cqrs` and `Rask.Api` from
`1ecef2685`, the rest from `cc68a07dd`, the merge on top of it. Both nightlies were green.

| Cause | What prevents it now |
|---|---|
| MinVer's height is the depth at which its first-parent-first walk meets the tag. Landing on `main` ends in a merge whose FIRST parent is the worktree branch, so the walk goes down the branch — and `cc68a07dd` came out at `1ecef2685`'s height, 526. (Counting the first-parent chain ties too: 529 for both.) | The nightly's `N` is `git rev-list --count <tag>..<commit>`, every commit the tag does not reach. A commit counts all its ancestors, and `main`'s next head descends from the last, so `N` is distinct and only grows: 2236 and 2238 for those two. |
| The second run's pushes were "duplicates", and a duplicate is success; verify asked only that every id was listed. | The served nuspec's commit is compared with the set's, before the first push and at every wait; a stranger fails the run. |

#### 2026-10-12: a nightly that left `Rask.Server` ahead of `Rask`

`0.23.1-alpha.0.273` was on nuget.org for `Rask.Server`, `Rask.Dashboard`, `Rask.Postgres` and three
more while `Rask`, `Rask.Ui`, `Rask.Data` and the rest were still at `.271`. Every app floating
`0.*-*` failed restore with NU1102, a production deploy among them. Three things made it possible:

| Cause | What prevents it now |
|---|---|
| One `dotnet nuget push "./artifacts/*.nupkg"`: file-name order, so hosts went before what they depend on. Even a clean nightly served `Rask.Server` 37 seconds before `Rask` (`.271`). | Order from the nuspecs, and the gate: nothing is pushed until its dependencies are served. |
| No retry, and the CLI's 300-second default: one stalled request ended the publish where it stood. | A push per package, a longer timeout, bounded retries; a failure stops below everything that depends on it. |
| "Done" meant the push command exited. Nothing asked whether the version was whole, and no run said which version or commit it was. | The verify step, the summary on the run page, and a `nightly` release that moves only after both. |

The rule that a nightly comes only from a commit `full` passed (the rule until 2026-11-03) held throughout, on the schedule as on
the completed run: both ask the same question in the `pick` job. The scheduled run that looked like a
publish from a red commit had published nothing — the commit had passed `full` on a second, scheduled
try three days earlier, and its nightly already existed. `pick` now writes what it decided on the run page.

### The workflows

- `ci.yml` — the gates a change reaches, on every push to `main` or a `ci/**` branch and every pull
  request; the whole set and the release set on a `ci/release/**` branch. By hand: `gh workflow run ci.yml --ref <branch> -f only='CLI build'`
  (`only` is a pattern over job names).
- `full.yml` — the whole push set against `main`, once a day and by hand (fourteen jobs at once so a
  push's own run finds runners). It gates nothing, and does not fail fast: it reports every red gate.
- `gates.yml` — the reusable list of gate jobs the others call.
- `ci-sweep.yml` — weekly: deletes landed or 14-day-stale `ci/**` branches and the Actions caches of deleted branches, listing each in the run summary.
- `ci-cancel-deleted.yml` — on a deleted `ci/**` branch: cancels its ci run still queued or going (`scripts/lib/cancel_branch_runs.sh`; a name pushed again before the workflow started — the merge train reuses `ci/train` — is safe: when the branch exists again, only runs on other heads are cancelled, never the one on the current head; the branches the workflow token deletes, `prune_ci_branches.sh` cancels itself).
- `commitlint.yml` — Conventional Commits and the attribution guard on PRs: the commits and the PR
  title, which is the squash subject and passes through no local hook.
- `nightly.yml` — prerelease publish of a commit whose push run of `ci` on `main` has green `analyzers K/N` and `unit K/N` shards: GitHub Packages, then nuget.org. A newer nightly queues behind one that is packing; it never cancels it.
- `pages.yml` — rask.sh, from a commit a push run of `ci` passed on `main`.
- `release.yml` — tag-triggered: every gate, then the stable publish.
- `upstream.yml` — daily (Flux UI weekly, Mondays: `flux` and `flux-parity`); follows what Rask is generated from. `scripts/upstream/follow.sh` moves the
  MDN snapshot to the latest stable data, records the public surface that moved with it
  (`scripts/public-api/record.py`), and moves every pin
  Dependabot cannot read to its newest stable release (the followers listed under *What updates
  itself*). Each follower is a job of its own (`upstream-follow.yml`, `follow.sh <follower>`): its
  commit is gated by what it can reach and THEN landed on `main`, with nobody watching — so a release
  the gates refuse holds back that source only. A refusal for a gate `main` is already red on
  (`scripts/upstream/main-already-red.sh`: red in `main`'s last `ci` push run, or in its last `full` run
  and not passed by a `ci` run since — the scoped `ci` skips what a push cannot reach) is not upstream's: the commit waits on
  `upstream-waits/<follower>` and is followed again when `main`'s `ci` next passes on a push. Every
  source keeps ONE issue, opened only when it needs a person — the gates refused what it shipped, or
  Flux UI moved — and closed by its next green run. An upstream that did not answer (a 502, a timeout:
the follower exits 75) is not "nothing moved": it writes nothing, keeps the branch an earlier run left,
and leaves an open issue open with a note (`scripts/upstream/report.sh`); the next run tries again. The Flux lock
  (`tests/Rask.Ui.Tests/Flux/flux.lock.json`) is measured on its runner, so it is relocked there:
  `gh workflow run upstream.yml -f relock=true`. The `flux` job runs after `flux-parity`, and relocks by
  itself when every move it sees is a look (or the release) and `flux-parity` found Rask.Ui matching Flux's
  live pages: only the lock was stale, and no issue opens. A KitBundle engine (`tiptap`, `intl-tel-input`)
  lands a bundle that grows by at most its follower's `maxGrowthBytes` (`scripts/upstream/followers.json`,
  the owner's number) with a `CHANGELOG.md` bullet naming the growth; a bigger one opens its issue.
- `dependabot-merge.yml` — merges a Dependabot pull request once `ci` has passed it. What must not
  move on its own is in `.github/dependabot.yml`'s ignore lists.

### The gate scripts

True of the scripts wherever they run — a CI job or your terminal.

- **Format + unit tests: `scripts/run-unit-local.sh`.** It builds the solution once, then runs the
  full `dotnet format Rask.slnx --verify-no-changes` (whitespace + style + analyzers) **concurrently
  with** every test except the browser E2E, and reports both statuses: a run that is red for
  formatting still tells you whether your tests pass. The full pass earns its place — import ordering
  is enforced by `dotnet format` alone, not by the warnings-as-errors build (#584). Before formatting
  it builds `src/*.Generators` in **Debug**: `dotnet format` evaluates the solution in the default
  configuration and resolves the analyzer references to `bin/Debug/`, and without those DLLs no
  source generator runs and the routing tests fail to bind with CS1503. The gate's own bash tests
  (`scripts/tests/*.test.sh`) run first, and every run ends with one line per phase saying where the
  time went.
- **In CI each analyzer shard formats its own share.** `scripts/lib/format-scope.sh` deals a file to the
  shard of the project whose directory holds it — the projects that shard already builds and analyses,
  by the same `scripts/lib/analyzer-shards.txt` — and a file in no project's directory (the source-linked
  `src/*.Shared/` and `tests/Shared*/` files) to shard 1. A change that touches the rules
  (`.editorconfig`, `Directory.*.props`/`.targets`, `global.json`) has every shard check every file of
  its projects, so the tree is checked once, a part in each job: it was one 1140-second
  `dotnet format` over the whole solution in shard 1, after a whole-solution build (29 minutes). There a
  shard runs `dotnet format whitespace` over its share and `dotnet format style` (import ordering and the
  code-style fixers) over its projects' directories, side by side, and not the `analyzers` pass: that is
  the analyzer build the same job has just run over the same projects, warnings as errors, and it was
  most of the formatter's time (316 of 550 s on shard 2, 476 of 687 on shard 4, CI run 41785916921).
  The source-linked files in no project's directory get the whitespace pass only: `dotnet format`
  analyses every project that compiles a file it is given, and the style pass over them analysed about
  100 projects (206 s); their code-style rules are the build's, in every project that compiles them.
  Those runs print the formatter's workspace load and per-pass timings; `scripts/tests/format-scope.test.sh`
  holds that every shard has a share and that between them they hold every project in `Rask.slnx`.
- **`dotnet format` never gets `--no-restore`.** With it,
  `dotnet format Rask.slnx --verify-no-changes` **modified 57 files it was only asked to check**:
  without a restore the workspace cannot resolve the source generators, every generated symbol goes
  missing, the usings look dead, and it writes. Check `git status` after any format run.
- **A hand run can be scoped to what changed.** `RASK_TEST_SCOPE=affected scripts/run-unit-local.sh`
  builds and tests only the projects the staged files can reach (or a range's, with
  `RASK_SCOPE_RANGE=origin/main...HEAD`); `RASK_FORMAT_SCOPE=staged|range` narrows the formatter the
  same way. `scripts/lib/affected_projects.py` walks `ProjectReference`, the `..\…` items a project
  pulls in, and every test's `<RaskTestReads/>` declarations, and answers FULL for anything it cannot
  map precisely (a repo-root import, the solution, a gate script, a hook, `.editorconfig`, a file no
  project owns). The run prints which it chose and why. A project that passed is stamped with the
  tree it passed on (`scripts/lib/gate_stamps.py`), and the next scoped run skips it when nothing in
  reach changed; `RASK_GATE_REUSE=0` runs everything. Unscoped is the default, and it is what CI runs.
- **A test that reads a file from disk declares it.** A contract test on another project's `rask.ts`,
  a walk of `docs/**/*.md`: no reference carries that edge, so the test's csproj names it —
  ```xml
  <ItemGroup Condition="false">
    <RaskTestReads Include="..\..\src\Rask.Server\Resources\**" />
  </ItemGroup>
  ```
  The group is `Condition="false"` so MSBuild never expands the glob (the scoper reads it as text;
  `scripts/tests/affected-projects.test.sh` enforces this). Forget the declaration and a scoped run
  skips the test that pins the file. The gate's own tests declare theirs on a `# gate-inputs:` header
  line, an ERE over repo-relative paths; a change under `scripts/` or `.githooks/` runs all of them.
- **Every script opts out of .NET CLI telemetry.** `scripts/lib/dotnet-env.sh` exports `DOTNET_CLI_TELEMETRY_OPTOUT=1`: the CLI walks and locks its spool under
  `~/.dotnet/TelemetryStorageService` on every exit, and a gate's hundreds of `dotnet` processes
  queue on a large one with the cores idle.
- **The scaffold templates compile in the unit gate.** `src/Rask.Templates` is in no project the
  solution builds, so `tests/Rask.Generators.Tests/TemplatesCompileTests.cs` materialises each
  template the way `rask new` does and compiles the C# in memory with the real generators. Restore,
  the project file, the MSBuild targets and publish stay with `scripts/run-cli-build-e2e.sh`. A using
  that a package's `build/*.props` adds for an app is listed in that test by hand.
- **`run-all-gates.sh` is every gate in one local run.** `--only 'E2E|CLI'` narrows it to the gates
  whose label matches. `--parallel` runs two lanes: the CLI build, template and watch gates pack with
  MinVer on and everything else builds with `MinVerSkip`, so in one tree they recompile each other's
  `obj/Release`; it checks out a second worktree at HEAD for that group and refuses a dirty tree.
- **A red gate names the culprit it actually found.** The CLI build and browser gates build browser
  targets, so they can fail for a reason that has nothing to do with your branch — most often
  `NETSDK1147`, the `wasm-tools` workload resolving as missing. `scripts/lib/build-failure.sh`
  classifies the build log — `code` (`error CS`, your branch), `workload`, `sdk`, `unknown` — and the
  gate prints the matching explanation. `CS` wins when both appear.
- **Attribution trailers are rejected, at both boundaries.** Commit messages carry no
  `Co-authored-by:`, no `Claude-Session:` and no "Generated with …" footer: GitHub's contributor list
  credits co-authors, and taking two such accounts back off cost a rewrite of all 970 commits. The
  rule lives once, in `scripts/lib/attribution.sh`, consulted by `.githooks/commit-msg` and again by
  `.githooks/pre-push` over the commits being pushed — the first only runs once `core.hooksPath` is
  set, which a fresh clone has not done. It is the one check CI cannot take over for own work: by
  the time CI sees the commit it is on `main`. A human `Signed-off-by:` passes. `commitlint.yml`
  makes one allowance the hooks do not: on a pull request **Dependabot opened**, Dependabot's own
  sign-off is dropped before the check.
- **Hooks in a worktree run the worktree's own copy.** `core.hooksPath` is the relative path
  `.githooks`, resolved against the **pushing worktree's** top level. If a branch does not contain
  `.githooks/` at all, **no hook runs and nothing says so**.
- **A public rename is one command.** `scripts/tools/RaskRename` renames a symbol across `Rask.slnx`
  the way an IDE does, then rewrites `Type.Old` in the templates, docs and agent guides.
  `.agents/skills/rename-public-member` is the playbook.

### Browser journeys

Every browser E2E suite is written as a few **journeys**, not one test per check. A journey is one user flow
through an area — sign in, create, edit, save, move between the key pages, watch a live update — as one test
class with one `[Fact]`: its own host (an `IClassFixture`, so its own port and server state), its own browser
context (its own cookies, storage and IndexedDB database) and named steps that stop at the first one that fails
(`tests/Shared.Playwright/Journey.cs`). The classes are xUnit collections of their own, so the journeys run side by
side; only a journey that shares something process-wide (the devtools' probe) sits in a collection that runs alone.

A journey records a Playwright trace throughout and keeps it **only when a step fails**, with a screenshot, the
page's HTML and its console, under `TestResults/E2E/<suite>/<journey>/`; a red browser gate uploads that folder as
an `e2e-…` artifact of its run. Its failure names the step: `NotesJourneyTests failed at step 4, "a prefix of the last
word matches in the body"`.

What goes in a journey is what only a browser can prove: the wiring between halves, navigation, live updates,
real form round trips, layout and focus. What a unit or integration test already proves — a rendered attribute,
a validation message's wording, a codec's bytes — is not repeated in a journey. `ci.yml` stops the run at the
first red gate; `full.yml` runs every journey of every suite to the end.

### The gates, one by one

- **Browser E2E — `scripts/run-e2e-local.sh`** (push set). The Playwright journeys in
  `tests/Rask.Site.E2E.Tests` and `tests/Rask.Server.E2E.Tests`. It publishes `src/Rask.Site` and
  builds the leaf test projects — the graph the suite runs, not the solution; that the whole solution
  compiles is the unit gate's claim. It passes `MinVerSkip=true` like the unit gate, so the two do
  not recompile each other's `obj/`; that is safe only while no fixture launches a published host
  out of process. While iterating on one journey, narrow it:
  `RASK_E2E_FILTER='FullyQualifiedName~WasmExampleTests' scripts/run-e2e-local.sh` — it says loudly
  that the run was filtered, because a narrowed green is not the gate.
- **Devtools E2E — `scripts/run-devtools-e2e-local.sh`** (push set). Rask DevTools against real pages
  (`tests/Rask.DevTools.E2E.Tests`): the pill, the dock and every tab. A gate of its own because the
  devtools exist only in a **Debug** build. It sets `DOTNET_MODIFIABLE_ASSEMBLIES=debug`; a Release build, or a run without the variable,
  fails naming the script rather than passing on nothing.
- **WASM E2E — `scripts/run-wasm-e2e-local.sh`** (push set). The browser host's own journeys
  (`tests/Rask.Wasm.E2E.Tests`) over `tests/Rask.Wasm.Fixture.Wasm`, served from an ASP.NET host inside the
  test process that issues the sign-in cookie: a gate of its own because nothing else publishes the fixture.
- **CLI build — `scripts/run-cli-build-e2e.sh`** (push set). The only thing proving the code the CLI
  *writes* compiles: it packs this commit's packages to a local feed, scaffolds every `rask new` flag
  combination and the [tutorial](tutorial/00-overview.md) walk-through, and builds each with
  `-warnaserror`. The script exports `RASK_CLI_BUILD_E2E=1`; without it every case reports
  **SKIPPED** rather than passing silently, and the gate fails unless every class it opts into passed a test
  (`scripts/lib/opted_in_ran.sh`) — as do the template, watch, deploy and storage gates for their own variables.
- **Templates — `scripts/run-template-e2e.sh`** (push set). Scaffolds `server` and
  `wasm` through the dispatch `rask new` uses and builds what it wrote. Exports
  `RASK_TEMPLATE_E2E=1`, with the same SKIPPED rule.
- **A missing piece fails, it never skips.** A test that needs something of the machine fails without it, in CI
  always; outside CI only its named opt-out skips it: `RASK_NO_CHROMIUM=1` (Rask.Pdf's printing tests),
  `RASK_NO_MONOSPACE_FONT=1` (their web-font tests), `RASK_NO_WASM_PACK=1` (the WebAssembly SDK pack's tests),
  `RASK_NO_DOCKER_BUILDX=1` (the deploy gate's runner build cache), `RASK_NO_SUDO=1` (the provider gate's box scripts).
  `RASK_PROVIDERS_SERVERS` refuses a server it does not know.
- **Watch hot reload — `scripts/run-watch-e2e.sh`** (release set). See [the inner loop](#the-inner-loop).
- **Deploy — `scripts/run-deploy-e2e-local.sh`** (release set). Points the real `rask deploy` at a
  throwaway privileged container standing in for a bare VPS and asserts on the host: an image built
  over SSH, a container answering its health check, a blue-green swap, a Caddyfile a real Caddy
  accepted, a volume that outlived its container. Every other deploy test is mocked. **Not covered:**
  real DNS and Let's Encrypt — the gate uses a `.test` domain.
- **Installer — `scripts/run-install-e2e-local.sh`** (release set). Runs the working tree's `rask.sh`
  in containers that lack a .NET SDK and tools, then asserts a working `rask` and `dotnet-ef`, plus a
  scaffolded project that builds. Its cheap half, `scripts/tests/install-script.test.sh`,
  is one of the unit gate's own tests: the pure helpers, POSIX `sh`, truncation safety (by running
  prefixes of the file) and the install URL byte-identical everywhere it is written. **Not covered:**
  a real Windows host.
- **Storage providers — `scripts/run-storage-providers-local.sh`** (release set). Rask.Storage's S3 and
  Azure signing against MinIO and Azurite, in containers; a provider fact whose server is not reachable
  reports SKIPPED, never PASSED.
- **Providers — `scripts/run-providers-local.sh`** (push set, when the data stack or its suite changed;
  daily in `full.yml`). `tests/Rask.Providers.E2E.Tests` against a real SQL Server 2022, PostgreSQL 19 and
  PostgreSQL 18 (the floor `docs/data.md` supports, `RASK_PROVIDERS_POSTGRES=floor`), which the suite starts itself on
  Testcontainers — one container per server per run, on first use, stopped
  at the end; no service container or `docker run` in any workflow. **Local policy: no Docker by default.**
  Outside CI (`CI`/`GITHUB_ACTIONS` unset) the server facts report SKIPPED ("runs in CI on Testcontainers")
  and the SQLite legs run; `RASK_PROVIDERS_LOCAL=1` lets it start the containers on your machine (SQL Server
  only on amd64 — its image segfaults under emulation on Apple Silicon). There is no hand-started server to
  point a leg at, and no test anywhere needs local Docker. SQL Server runs in a process of its own
  (`RASK_PROVIDERS_SERVERS`): EF Core refuses a process its twenty-first internal service provider. Only
  what Rask writes or translates per provider is held to a server — collations, locks, sequences, the DDL
  the conventions write, decimals, constraint violations, the batteries' own SQL, migrations; everything
  provider-independent runs on SQLite alone ([the conformance suite](data.md#the-conformance-suite)).
  The numbered accounts have suites of their own, because an app declares one user type:
  `tests/Rask.Auth.IntKey.E2E.Tests` and `tests/Rask.Auth.LongKey.E2E.Tests` run the account flows of an `int` and of a
  `long` key (sign-in, sessions, the `auth_sessions`/`auth_passkeys` columns, the last number a key holds) on SQL Server
  and PostgreSQL in one process each.
- **Linux dev host — `scripts/run-devhost-linux-local.sh`** (on request, `RASK_DEVHOST_E2E=1`, in no
  CI job). Verifies the Linux half of [`https://<name>.test`](cli.md#httpsnametest) in a throwaway
  container where the CA anchors, NSS databases, `/etc/hosts` and the port sysctl are really
  modified, ending with a `curl` TLS handshake with no `--cacert`. **Not covered:** macOS and Windows.
- **Benchmarks — `scripts/run-benchmarks-local.sh`** (push set). Checks both wire-byte baselines —
  the standalone codec and the head-to-head against Blazor — byte-for-byte, holds a live update to its
  allocation budget (`Baselines/allocation-budget.csv`, exact; measured with
  `DOTNET_TieredCompilation=0 DOTNET_TieredPGO=0`, which the script sets on that one process, so the count
  is the same on every run), and smoke-runs the three
  live-session capacity reports; `session-churn --smoke` asserts that 100 create→dispose cycles leave
  nothing behind. Every check runs even when an earlier one fails. A regression means one of two
  opposite things: the render/diff path got heavier (fix the code, leave the baseline), or a
  scenario's own markup changed (refresh the baseline in the same commit and say why) — the vs-Blazor
  report tells them apart, because Blazor's numbers move by the same amount in the second case.
  Build before `--check`: the baseline is read from `bin/`.

### Coverage and its floor

The `unit K/N` jobs measure line and branch coverage of every shipped package on the test run they
make anyway — no test runs twice for it. `RASK_COVERAGE=1` (set by `gates.yml` for the unit parts)
turns on coverlet's collector (`tests/coverage.runsettings`: Rask's assemblies only, generated code
left out); each shard folds its Cobertura files with `scripts/lib/coverage.py shard`, and the
`coverage` job merges the shards into one figure per package — a table in the job summary and the
`coverage-merged` artifact, kept a week.

The floor is `scripts/coverage-baseline.json`, and it only goes up. The `coverage` job fails when a
package falls more than 0.3 points (or three of its lines or branches, when that is more) under it, checked for a package whose every contributing test
project ran (whatever changes a package reaches all of them, so a scoped run measures the packages it
can lower; the daily full run measures everything). The floor's list of them is as old as its last raise,
so a package is also checked only when every measuring test project that references it ran — a test
project that started covering it since is not missed. After a whole run, raise it:

```bash
gh run download <run id> -n coverage-merged -D /tmp/cov
python3 scripts/lib/coverage.py raise /tmp/cov/coverage-merged.json
```

A package whose code was deleted or moved is the one reason to lower its floor —
`--allow-drop <package>`, said in the commit. Where each package is thin, and which tests would
close it, is [testing-gaps.md](testing-gaps.md). A test earns its place by proving a behaviour once,
at the lowest layer that can — never to move a percentage.

### Sharing one machine

A CI runner has its machine to itself and skips all of this. By hand, several worktrees share one
box, so `scripts/lib/machine-lane.sh` gives it a budget of **10 slots** (the performance cores) that
the unit and browser gates claim against:

| gate | what it does | waits? |
|---|---|---|
| `run-unit-local.sh` | takes whatever is left, floor 2, and **shrinks into it**; prints the size it chose | never |
| a browser gate — build and publish | a partial claim; several worktrees may build at once | never |
| a browser gate — the suite | claims the whole budget; two browser suites never overlap | yes, oldest first |

A unit gate younger than a waiting browser suite is not waited for, so "exclusive" is not "an empty
machine". Contention produces boot timeouts and dead fixtures, never a false assertion pass: **a
green under contention is trustworthy; a red is not** — re-run it alone
(`ps -Ao pid,etime,command | grep -E '[r]un-(e2e|unit)-local'` shows what else is live). Every other
gate, and any plain `dotnet build`, is invisible to the budget; a red browser suite that finds a
heavy build still running names it ([#850](https://github.com/pal-tamas/rask/issues/850)).

| variable | effect |
|---|---|
| `RASK_LANE_SLOTS` | the budget (default `10`). |
| `RASK_LANE_DISABLE=1` | switch the mechanism off: every gate gets its maximum and nothing waits. |
| `RASK_E2E_QUEUE_TIMEOUT` | seconds to wait before giving up (default `5400`); the gate then exits 1 and names what holds the slots. |
| `RASK_E2E_QUEUE_POLL` | seconds between checks (default `20`). |
| `RASK_E2E_QUEUE=0` | do not wait; refuse immediately. |
| `RASK_E2E_ALLOW_CONCURRENT=1` | do not wait; run alongside. Treat a red from that run as suspect until re-run alone. |

## Dependencies

The standing rule is **the latest release** — .NET (11 today) and every tool a build fetches. Nothing in the repo,
the build or a scaffolded app needs Node or npm: TypeScript and esbuild arrive as native binaries, and
so does Tailwind. A scaffolder is a
recommendation every new project inherits, so a maintenance-only pin hands users a runtime that has
stopped getting security patches.

**What updates itself.** `.github/dependabot.yml` covers, weekly: NuGet (the repo's central versions
and `scripts/tools/RaskRename`'s and `scripts/tools/KitBundle`'s own), GitHub Actions (the workflows and the shared
`.github/actions/setup`) and the base images of every template
`Dockerfile` and `scripts/devhost` (.NET held to its 11.0 line). Everything Dependabot cannot read is
moved daily by a follower under `scripts/upstream/`, run by `follow.sh` in `upstream.yml`, each with a
self-test over saved upstream answers (`scripts/tests/upstream-*.test.sh`). The followers, their commands and
the files each writes are ONE list, `scripts/upstream/followers.json`; its `manual` part names what is still
generated by hand, and why. `scripts/tests/upstream-registry.test.sh` fails a change that adds a file whose header
names a generator under `scripts/{upstream,flux,mdn}` that is on neither list — a new generator gets a follower:

| Follower | Pins | Upstream |
| --- | --- | --- |
| `images.py` | `CurlImage`, the backup's `alpine`, the E2E's images, the suite's and the benchmark's `postgres:NN.N-alpine` — each to the newest tag of the same shape, the PostgreSQL floor within its major | Docker Hub |
| `litestream.py` | `RaskLitestreamVersion`, its seven SHA-256s (downloaded and checked against `checksums.txt`), the templates' `litestream/litestream` image | GitHub releases |
| `tools.py` | `RaskEsbuildVersion`, `RaskTsgoVersion` (TypeScript 7's native compiler), `RaskTailwindVersion`, with every digest in `TypeScriptToolPins.cs` / `TailwindPins.cs` recomputed from the download | the npm registry's tarball URLs, GitHub releases |
| `chrome.py` | `RaskPdfChromeVersion` and its per-platform SHA-256s (`Rask.Pdf.ChromePin.props`) — the newest Stable a week old | Chrome for Testing |
| `actions.py` | the action majors in the deploy workflow `rask deploy` scaffolds | GitHub releases |

Not followed, on purpose: Roslyn (held to the SDK's compiler).
The runner image (`runs-on: ubuntu-26.04`) is moved by hand: the workflow token may not push a change
to `.github/workflows`.

Families
that must move together are grouped (`microsoft-extensions`, `test-tooling`, `spectre-console`,
`sqlitepclraw`); the two `Microsoft.CodeAnalysis.CSharp*` packages are ignored on purpose, because
an analyzer referencing a newer Roslyn than the running `csc` is CS9057 and raises the compiler floor
for every downstream consumer.

**What does not.** The runner image, by hand (above); the holds named in `.github/dependabot.yml`'s
ignore lists; and anything new. A pin added outside both is a pin nobody moves, so give it a follower
(or a Dependabot entry) in the same change — the `check-dependency-updates` skill lists what exists.

**What keeps the copies honest.** A version stated twice is a version that can drift, so the pairs that
matter most are asserted by an offline unit test rather than by a comment:

| Test | Holds together |
| --- | --- |
| `PackagePinFamilyTests` | the Spectre and SQLitePCLRaw pairs, the one-version platform stack, and that every SQLite project can still reach the patched SQLitePCLRaw |
| `EfToolProbeTests` | the `dotnet-ef` floor the CLI checks for vs. the EF Core version in `Directory.Packages.props` |
| `ResolveTypeScriptToolTaskTests` | reads `RaskTsgoVersion`/`RaskEsbuildVersion` out of `Rask.Core.targets` instead of restating them |

They need no network and run in the ordinary unit gate — CI's `unit K/N` jobs, on every push and
every pull request — so the gate that runs for a version bump is the one that checks it was complete.

**Landing a Dependabot PR.** `ci.yml` runs the short `deps` set on the pull request (`build`, the `unit K/N` and `analyzers K/N` shards with the formatter, CLI build, templates — the browser suites run on `main` after the merge),
and `dependabot-merge.yml` squash-merges the pull request once that run has passed, then dispatches
`ci` on `main` — the push set's `main verdict` run, which nightly and Pages publish from (a merge made
with the workflow's token starts no push run; see *Publishing*). A red one waits for a
person: `main` has no required checks, so a red run does not disable the merge button — read the run first.
Then land it locally, not from the web UI — check the branch out and push it.

A green `commitlint` check on a Dependabot PR means its title and commits are Conventional and carry
no trailer *other than* Dependabot's own sign-off, which CI lets through on those PRs only. The hooks
do not: `pre-push` refuses the commit until that line is gone, so landing one starts with
`git commit --amend --reset-author` and deleting the `Signed-off-by:` line.

**Vulnerability scanning is manual.** `dotnet list Rask.slnx package --vulnerable --include-transitive`
is the only scan that runs anywhere; no workflow runs it.


## Framework map

The contributor's map of the framework: what each project is, the two roots, and the invariants the
tests hold. The rules for working in the repository are in the root `AGENTS.md`.

### Projects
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
  There is NO meta-package any more: `Rask` = shared core, `Rask.Server`/`Rask.Wasm` = host + batteries.
- `src/Rask.Spa.Hosting` — `AddRaskSpaHost()`/`MapRaskSpa()`: serves a Rask WASM app from its ASP.NET host (WASM is a SPA, never a render mode; `docs/spa.md`). `src/Rask.Wasm.Tasks` — `BakeScopedAssetsTask`.
- **ZERO Node/npm** for users, maintainers and CI: tsgo, esbuild and Tailwind are native binaries the build fetches and verifies; browser automation is Microsoft.Playwright (.NET).
- `src/Rask.Cli` — the `rask` CLI (owns all scaffolding via `rask new`).
- `src/Rask.Web` — every web API from MDN (generated at build from the Core snapshot by `src/Rask.Dom.Tasks`'s WebEmitter): globals in `Rask.Web`, MDN interfaces in `Rask.Web.Types`, each chain one `__raskWeb.run` round trip, kept objects as `IJSObjectReference` handles. Imported for every Server/WASM app by its own `build/Rask.Web.props` (buildTransitive): `global using Rask.Web;` + `global using Types = Rask.Web.Types;` — never the `Types` namespace itself (CS0104 with the globals); Rask's `EditContext`/`FormData`/`DataTransfer`/`EventTarget`/`Touch` keep the bare name by global alias there; a library on `Rask` alone gets none of it.
- `src/Rask.WebPush` — opt-in server-side Web Push sender (VAPID + RFC 8291; browsers subscribe via MDN's `PushManager`). Zero external deps.
- `src/Rask.Xlsx` — an Excel workbook from headings and rows (`Xlsx.Write(...)`, namespace `Rask.Xlsx`): zero deps, `net11.0` + `net11.0-browser`.
- `src/Rask.Pdf` — `await Pdf.From(route | component)` (namespace `Rask.Pdf`): the page rendered as a first GET for the CALLER, printed by a
  pinned Chrome for Testing shell over our own DevTools pipe (zero deps). The BUILD fetches the shell (`build/Rask.Pdf.targets`, SHA-256
  checked) and the template Dockerfiles copy it; never a download at run time. Reaches the server render through Core's internal
  `IPrintablePages` (Rask.Server implements it); a RaskApp finds it by name (`PdfLoader`). Pin moved by `scripts/upstream/chrome.py`.
- `src/Rask.Site` — the ONE app published to rask.sh: landing page at `/`, showcase + guides at `/docs`.
  Browser-WASM only; `samples/` is deleted. It is `IsPackable=false` + `RaskPublicApiTracked=false`:
  an APP under `src/` would otherwise be treated as a shippable library by both repo-wide gates.

### Layout — two roots, no others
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

### The load-bearing invariants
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
- **Names:** elements + markup primitives are BARE (inherited by components). Markup is written in a component, a test
  or a mail — `partial class X : ComponentTest` (Rask.Testing) and `partial class X : Mail` (Rask.Mail) get the same
  entries (the tags, the project's own components, referenced libraries'); any class whose base chain reaches
  `RaskMarkup` is a host and needs `partial` (RASK036). A static helper or job handler writes no markup (RASK043/RASK118);
  `: RaskMarkup` / `[RaskMarkup]` on other classes is retired, RASK134; `Markup.Footer` (the framework's `Rask.Markup`)
  when a member hides a tag; `<html>` is `Html`). Families are GROUPED, never bare — `Ui.Button`/`Ui.Tone`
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
  for nesting, `[NotFound]` for the catch-all. Generates `Routes.X(...)` (reachable from anywhere under the root
  namespace, no using), and `Routes.X(...).Go()` navigates. A `{Segment}` fills the property of its name, no attribute.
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

### Subsystems and diagnostics
Routing/lifecycle (`docs/routing.md`, `docs/lifecycle.md`), scoped CSS/TypeScript + typed browser APIs
(`docs/js-interop.md`, `docs/browser-apis.md` — the wrapper map), forms +
validation (`docs/forms.md`), auth (`docs/authentication.md`), context/callbacks (`docs/composition.md`),
diagnostics RASK001–133 + RASK140–150 + RASK165–166 + RASK184–188, RASK025/027/030/032/034/042/046–050/054/056–059/061–066/075–083/086/088/091/100/102 retired (`docs/diagnostics.md` — analyzer descriptors are the source of truth), getting
started / migration / testing / architecture (`docs/`). Trimming: `src/Rask.Site` must
`dotnet publish -c Release` with zero IL warnings — new reflection needs a DAM annotation or justified suppression.

- **HTML elements are GENERATED from MDN** (`src/Rask.Core/Dom/mdn.snapshot.json`, moved daily by the `mdn` follower in `upstream.yml`, never by the build): MDN type names
  (`HTMLAnchorElement`), entries named after tags (`A`), IDL attribute names (`ColSpan`). Missing/behaviour → `add-html-tag` skill.
- **New diagnostic** → `add-diagnostic` skill. Diagnostic IDs RASK001–133, RASK140–150, RASK165–167, RASK184–188 and RASK202–208 (the aggregate-write analyzers) are documented in `docs/diagnostics.md`
  (RASK025/027/030/032/034/042/046–050/054/056–059/061–070/075–083/086/088/091/100/102/125/136/137/280–286 are retired and never recycled, and so is RASK357, folded into RASK351; RASK351–356 and RASK361 are taken (the retired markers and the draft mapping, `Rask.Batteries.Generators`), RASK363 the nullable reference's delete, RASK365 the storage-marker retirement, RASK368 the one instant type, RASK366 is reserved for the near-miss stamp, archive and tenant names; the next free id is RASK367 (RASK189/190 are retired too; RASK349 is the Rask.Cqrs retirement, RASK350 the `[OffThread]` delegate); RASK140–149 is the domain analyzers' block, full since RASK149; RASK150–159 is the value-object/forms block, RASK152 its next; RASK165–169 is the value-object/data block, full since RASK168). **Grep `src/`
  for the id before you claim it, AND again before you merge** — THREE assemblies allocate in this space
  (`Rask.Generators`, `Rask.Batteries.Generators`, and `Rask.Generators.Shared`'s
  source-linked `RegistryGeneratorBase`) and
  RS1019 only checks one compilation, so this line goes stale silently. This has now bitten five times on one
  branch: #865 took RASK054, #871 took RASK055, and #864 took RASK056–059 out from under #880's own RASK056,
  caught only at merge; the API client generator then wrote RASK061–064 against a checkout whose base already
  had them. #984 then took RASK067–070 out from under #985's own RASK067, again caught
  only at merge. Treat a merge from main as invalidating every id you hold.
