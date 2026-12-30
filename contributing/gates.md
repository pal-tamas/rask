# Gate scripts

Every CI job runs one script from `scripts/`; the same command runs it by hand.

```bash
scripts/run-unit-local.sh                 # build, analyzers, format, unit tests (RASK_UNIT_PART=build | analyzers-K | … runs one part)
scripts/run-e2e-local.sh                  # browser E2E (RASK_E2E_SITE=publish | prebuilt splits it as CI does)
scripts/run-all-gates.sh --list           # every gate, and what it needs
scripts/run-all-gates.sh --only 'E2E|CLI' # several, by label
```

- `RASK_TEST_SCOPE=affected` builds and tests only what the staged files reach, `RASK_SCOPE_RANGE=origin/main...HEAD` what a
  range reaches; `RASK_FORMAT_SCOPE=staged|range` narrows the formatter. `RASK_GATE_REUSE=0` ignores earlier passes.
  `scripts/lib/affected_projects.py` answers FULL for whatever it cannot map.
- The unit gate builds `src/*.Generators` in **Debug** before it formats: `dotnet format` reads the default configuration,
  and without those DLLs no generator runs.
- In CI each analyzer shard formats its own projects' files (`scripts/lib/format-scope.sh`); files in no project's directory
  are shard 1's, and get the whitespace pass only.
- A red CLI, template or browser gate prints what kind of failure it was (`scripts/lib/build-failure.sh`): `code` is your
  branch, `workload` and `sdk` are the machine.
- `run-all-gates.sh --parallel` needs a clean tree: it checks out a second worktree at HEAD.
- `tests/Rask.Generators.Tests/TemplatesCompileTests.cs` compiles every template in memory. A `using` a package's
  `build/*.props` adds for an app is listed there by hand.
- `scripts/tools/RaskRename` renames a public symbol everywhere (`rename-public-member`).

## A test that reads a file declares it

No reference carries that edge, so its csproj names it. An undeclared read is skipped when that file changes.

```xml
<ItemGroup Condition="false">
  <RaskTestReads Include="..\..\src\Rask.Server\Resources\**" />
</ItemGroup>
```

A gate script test declares its own on a `# gate-inputs:` header line, an ERE over repo-relative paths.

## Browser journeys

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

## The gates, one by one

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
  combination and the [tutorial](https://rask.sh/docs/guides/00-overview/) walk-through, and builds each with
  `-warnaserror`. The script exports `RASK_CLI_BUILD_E2E=1`; without it every case reports
  **SKIPPED** rather than passing silently, and the gate fails unless every class it opts into passed a test
  (`scripts/lib/opted_in_ran.sh`) — as do the template, watch, deploy and storage gates for their own variables.
  Its shard 3 (`CLI image starts + dev host`) builds the scaffold's own Dockerfile and starts the image; in CI it runs on a whole run
  only (`full.yml`, a release), as a publish inside an image takes minutes.
- **Templates — `scripts/run-template-e2e.sh`** (push set). Scaffolds `server` and
  `wasm` through the dispatch `rask new` uses and builds what it wrote. Exports
  `RASK_TEMPLATE_E2E=1`, with the same SKIPPED rule.
- **A missing piece fails, it never skips.** A test that needs something of the machine fails without it, in CI
  always; outside CI only its named opt-out skips it: `RASK_NO_CHROMIUM=1` (Rask.Pdf's printing tests),
  `RASK_NO_MONOSPACE_FONT=1` (their web-font tests), `RASK_NO_WASM_PACK=1` (the WebAssembly SDK pack's tests),
  `RASK_NO_DOCKER_BUILDX=1` (the deploy gate's runner build cache), `RASK_NO_SUDO=1` (the provider gate's box scripts).
  `RASK_PROVIDERS_SERVERS` refuses a server it does not know.
- **Watch hot reload — `scripts/run-watch-e2e.sh`** (release set). An app under a real `dotnet watch`, edited, its live session kept.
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
  PostgreSQL 18 (the floor `https://rask.sh/docs/guides/data/` supports, `RASK_PROVIDERS_POSTGRES=floor`), which the suite starts itself on
  Testcontainers — one container per server per run, on first use, stopped
  at the end; no service container or `docker run` in any workflow. **Local policy: no Docker by default.**
  Outside CI (`CI`/`GITHUB_ACTIONS` unset) the server facts report SKIPPED ("runs in CI on Testcontainers")
  and the SQLite legs run; `RASK_PROVIDERS_LOCAL=1` lets it start the containers on your machine (SQL Server
  only on amd64 — its image segfaults under emulation on Apple Silicon). There is no hand-started server to
  point a leg at, and no test anywhere needs local Docker. SQL Server runs in a process of its own
  (`RASK_PROVIDERS_SERVERS`): EF Core refuses a process its twenty-first internal service provider. Only
  what Rask writes or translates per provider is held to a server — collations, locks, sequences, the DDL
  the conventions write, decimals, constraint violations, the batteries' own SQL, migrations; everything
  provider-independent runs on SQLite alone ([the conformance suite](https://rask.sh/docs/guides/tables/)).
  The numbered accounts have suites of their own, because an app declares one user type:
  `tests/Rask.Auth.IntKey.E2E.Tests` and `tests/Rask.Auth.LongKey.E2E.Tests` run the account flows of an `int` and of a
  `long` key (sign-in, sessions, the `auth_sessions`/`auth_passkeys` columns, the last number a key holds) on SQL Server
  and PostgreSQL in one process each.
- **Linux dev host — `scripts/run-devhost-linux-local.sh`** (push set, on a whole run only, behind `CLI image starts`).
  Verifies the Linux half of [`https://<name>.test`](https://rask.sh/docs/guides/rask-dev/#httpsshoptest) where the CA anchors,
  NSS databases, `/etc/hosts` and the port sysctl are really modified, ending with a `curl` TLS handshake with no `--cacert`;
  and runs the real `rask dev` on a scaffolded app, in a terminal on its `.test` name and without one on the address of
  `--urls`. By hand it runs in a throwaway container, the first half alone. **Not covered:** macOS and Windows.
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

## Coverage and its floor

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

## Sharing one machine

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
heavy build still running names it.

| variable | effect |
|---|---|
| `RASK_LANE_SLOTS` | the budget (default `10`). |
| `RASK_LANE_DISABLE=1` | switch the mechanism off: every gate gets its maximum and nothing waits. |
| `RASK_E2E_QUEUE_TIMEOUT` | seconds to wait before giving up (default `5400`); the gate then exits 1 and names what holds the slots. |
| `RASK_E2E_QUEUE_POLL` | seconds between checks (default `20`). |
| `RASK_E2E_QUEUE=0` | do not wait; refuse immediately. |
| `RASK_E2E_ALLOW_CONCURRENT=1` | do not wait; run alongside. Treat a red from that run as suspect until re-run alone. |
