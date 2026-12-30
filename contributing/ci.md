# CI

No hook builds anything; the gates run in GitHub Actions after the push, each a job of its own. A red `main` is fixed
forward, first.

## What runs where

| When | What |
|---|---|
| `commit-msg` hook | Conventional Commits (`scripts/lib/conventional-commit.sh`), the attribution guard |
| `pre-commit` hook | `front-doors.test.sh` when `README.md` or `NUGET.md` is staged; `prose-comments.test.sh` over staged `src/*.cs` |
| `pre-push` hook | the attribution guard over the commits pushed |
| `ci.yml`: a push to `main` or `ci/**`, a pull request | the **push** set, only the gates the change can reach (`scripts/lib/affected_gates.py`), fail fast |
| `full.yml`: daily on `main`, and by hand | the whole push set, no fail fast, no cache, no formatter |
| `release.yml` on a `v*` tag, `ci.yml` on `ci/release/**` | the push set plus the **release** set: watch hot reload, deploy, storage providers, installer |
| only when you ask | BenchmarkDotNet timings, `run-sqlite-load-local.sh`, `run-devhost-linux-local.sh` |

The gates are listed once, in `.github/workflows/gates.yml`, which the three workflows call. In the push set: `unit K/N`
(by test project, `scripts/lib/unit-shards.txt`), `analyzers K/N` (the build, warnings as errors, and the formatter;
`scripts/lib/analyzer-shards.txt`), browser, server, devtools and WASM E2E, CLI build, templates, `providers`, the
benchmark budgets, `coverage`, `gate scripts`. One gate alone: `gh workflow run ci.yml --ref <branch> -f only='<name>'`
(a pattern over job names).

The other workflows:

- `nightly.yml`, `pages.yml`: publishing ([below](#what-a-red-main-stops)).
- `upstream.yml`, `upstream-follow.yml`, `dependabot-merge.yml`: what follows upstream ([releases](releases.md#dependencies)).
- `commitlint.yml`: the commits and the title of a pull request, the squash subject no local hook sees.
- `ci-sweep.yml`: weekly, deletes landed or 14-day-old `ci/**` branches and the caches of deleted branches.
- `ci-cancel-deleted.yml`: cancels the run of a deleted `ci/**` branch.

## Proving a change

Push to `ci/<topic>`; land when that run is green. One Rask run goes at a time and one waits: a newer push replaces the
waiting one, whoever's it is. Look at the queue first (`gh run list -R pal-tamas/rask -L 5`).

```bash
git push origin HEAD:refs/heads/ci/my-change
gh run watch --interval 120
```

- **A car** is a `ci/**` branch that is neither `ci/train-*` nor `ci/release/**`. Its run is the fast lane: the build and
  analyzers over the projects it touched, the unit shards it reaches, the gate script tests, and `reached projects compile`:
  the fixtures, E2E suites and benchmarks it reaches, compiled and not run. A heavy gate runs only when
  the car touched that gate's own inputs (`FAST_OWN_INPUTS` in `affected_gates.py`), so a green push run may have left the
  browser suites, the byte budgets or coverage out.
- A car that changes `ci.yml`, `gates.yml` or the setup action runs the whole set; one that changes the rules
  (`.editorconfig`, `Directory.*.props/targets`, `global.json`) runs every analyzer shard.
- The scope is the branch's own commits, from `git merge-base origin/main HEAD` (`scripts/lib/green_base.sh branch`).
- **Before landing, every gate**: `gh workflow run full.yml -R pal-tamas/rask --ref ci/<topic>`, green on the exact sha,
  attempt 1. It too has one waiting place, which a new dispatch takes.
- `ci/release/**` runs the release set as well: the way to find out before tagging.
- To see the lane a car would get: `gh workflow run ci.yml --ref <branch> -f base=<sha> -f lane=fast`.

## Reading a red run

**Never rerun a red run.** The same commit fails the same way.

1. `gh run view <id>`: the red gate's job is marked `X`, and an annotation says `RED GATE: <gate>` with the first compiler
   errors or the first failed test. `<gate> stopped (not red)` is a gate fail fast stopped: read the one it names.
2. The whole log: the command the annotation ends with, `gh run view --job <job id> --log-failed`.
3. Reproduce it with the script the gate runs ([gates](gates.md)), fix it, push the fix.

A run cancelled from outside (a newer push, a deleted branch) ends `cancelled`, with no `RED GATE` and no failed step.

Fail fast, in detail: the first failing test or dead host stops its gate (`scripts/lib/test_watch.py`;
`RASK_TEST_FAIL_FAST=0` runs everything); a red gate uploads a `red-gate` artifact and the others stop within 15 seconds
(`scripts/lib/fail_fast.sh`). A hung test is ended by name after 5 minutes, a `dotnet test` after 22
(`RASK_TEST_RUN_TIMEOUT`), a gate's step after 36. `dotnet-test.sh` reads the TRX files back (`test_verdict.py`) and fails
a run whose host died, hung, or reported fewer tests than were discovered.

On `main` each run checks its own push: it is measured from the newest earlier run that started its gates
(`green_base.sh main`), and a run that has started none is cancelled by a newer push (`cancel_superseded.sh`).

## The test-result cache

What already passed with the same inputs is not run again. A suite's key (`scripts/lib/test_cache.py`) is a SHA-256 over
every file that can reach it, `.github/`, the SDK, the runner image, whether coverage is measured, and what the caller
names with `--env`. An analyzer shard has one key over its projects; every other gate is keyed on the whole tree. A pass
leaves a marker, `rask-pass-v1-<kind>-<hash>-r<run>-<sha>`; any error is a miss.

| Run | Skips what passed | Records |
|---|---|---|
| a train, `main`, `ci/release/**`, a tag, `full` of a `ci/**` branch | yes | yes |
| a car | no | yes |
| the daily `full` | no | yes |
| a pull request, `-f no_cache=true`, `[no-cache]` in the commit message | no | yes |

- `main` receiving the commit a train passed runs nothing (`scripts/lib/proven_by.sh`); a car landed alone gets `main`'s own run.
- **A build is reused the same way** (`scripts/lib/build_cache.sh`): a unit, provider or journey shard takes the pack of an
  earlier run with the same compile inputs, checked file by file, and builds on any doubt. The published site too.
- The caches of tools (NuGet, workloads, Playwright, `~/.rask`, Chrome) are saved on `main` only and keyed by the files
  that pin them (`.github/actions/setup`).
- **A wrong key is the one way this puts a red test on `main` unseen**; the daily `full` finds it. A suite that reads a file
  outside its project declares it ([gates](gates.md#a-test-that-reads-a-file-declares-it)).

Unit shard 0's projects run in shard 5 (`RASK_UNIT_ZERO_HOME`) or, on a car, beside unit 2. `Rask.Site`'s analysis is
halved between two analyzer shards (`RaskAnalyzerHalf`). The site publish starts with the plan and waits for its verdict
(`await_plan.sh`); its prerender companion compiles on a runner of its own and `reproducible_prerender.sh` proves the bytes.

## What a red `main` stops

Publishing. `pages.yml` deploys the newest commit whose push run of `ci` on `main` ended `success`. `nightly.yml` packs while
the run builds and publishes once its `analyzers K/N` and `unit K/N` shards are green (`scripts/lib/nightly_wait.sh`).

A commit a workflow lands with its own token starts no push run, so that workflow ends with
`gh workflow run ci.yml --ref main`: a run titled `main verdict <sha>`, which counts as main's verdict everywhere
(`MAIN_VERDICT` in `scripts/lib/ci_runs.sh`) and whose `publish` job dispatches nightly and pages. By hand it works too.

A scoped push can publish a break its run could not see: `full` red with `ci` green means exactly that.

## Loosened until 1.0

Until 1.0, CI speed comes before caution. Each loosening is marked `restore at 1.0` where it is made, and listed here:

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

