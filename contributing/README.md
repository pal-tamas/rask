# Working on Rask

For whoever changes Rask itself. An app built on Rask needs [the documentation](https://rask.sh/docs/) instead. The rules are in
[`AGENTS.md`](../AGENTS.md), the playbooks in [`.agents/skills/`](../.agents/skills/README.md).

| Page | Answers |
|---|---|
| [Framework map](framework-map.md) | which project does what, the invariants the tests hold, diagnostic ids |
| [CI](ci.md) | which gate runs when, how a red run is read, cars and trains, the caches |
| [Gate scripts](gates.md) | what each gate proves, how it is run and narrowed, coverage, journeys |
| [Releases and dependencies](releases.md) | versions, nightlies, nuget.org, what follows upstream |
| [Documentation](documentation.md) | how a type's comment becomes a guide, what a page says |
| [Public API style](api-style.md) | how a public name is chosen, and the gate that records it |
| [Code analysis](code-analysis.md) | the analyzers, when a finding may be silenced, the design standard |
| [Testing gaps](testing-gaps.md) | where Rask's own tests are thin |
| [Repository settings](repository.md) | GitHub settings, secrets |
| [Live rendering](live-rendering.md) · [codec](live-rendering-codec.md) · [runtime](live-rendering-runtime.md) | how a page stays live |

## Done means

A change lands when its `ci/<topic>` run is green (`rask-ship`, then `land-on-main`). Nothing is built, tested or
formatted on the owner's machine: the commands below are what CI runs.

1. **Format and analyzers**: `dotnet format src/Rask.X/Rask.X.csproj --include <files>`, never `--no-restore` (without a
   restore the generated symbols are missing and it rewrites files it was only asked to check).
2. **Build, warnings as errors**: `dotnet build src/Rask.X -c Release -warnaserror`. A public member added, renamed or
   removed fails until `src/<Project>/PublicAPI/<tfm>/PublicAPI.Unshipped.txt` says so ([API style](api-style.md)).
3. **Tests**: a unit test for every feature and fix; E2E only for what a unit test cannot reach; an E2E journey for every
   `src/Rask.Site` change.
   - VSTest runs the suites: filter with `--filter FullyQualifiedName~ATests`. xUnit's own `-- --filter-class` is read as
     a RunSettings argument and runs everything.
   - Read the exit code, not the summary: a test that kills its host prints `[FATAL ERROR]` and then `Passed!` for the
     tests before it.
4. **Benchmarks** for a render or live-runtime hot path (`run-benchmarks`): move a budget on purpose, in the same commit,
   and quote the delta in its message.
5. **Docs and site**: the comment of the type ([documentation](documentation.md)), `src/Rask.Site`, `docs/`, `README.md`, `NUGET.md`, `llms.txt`, `https://rask.sh/docs/guides/ai-agents/`; one or two lines
   in `CHANGELOG.md` `[Unreleased]`: what changed, what to write instead.
6. **Review**: security, performance, memory (`rask-review`).
7. **Land**: a Conventional Commit, `origin/main` merged in, pushed to `ci/<topic>`, green.

## Build facts

- MSBuild node reuse is off for every build from the root (`Directory.Build.rsp`): the scoped-asset bake is not safe across
  reused workers. Working on `Rask.Wasm.Tasks`, run `dotnet build-server shutdown` before you judge a change: a reused node
  keeps the previous task assembly. Do not add `-m:1`.
- The inner loop is `rask dev` ([what hot-reloads](https://rask.sh/docs/guides/rask-dev/#what-an-edit-does)). Its gate is
  `scripts/run-watch-e2e.sh`: run it when you touch the hot-reload coordinator, the scoped-asset registry, the generated
  registries or `rask dev`. Hot reload of a WASM runtime is covered by no test.
- `CHANGELOG.md` and `client-bundle-size.csv` merge by themselves when two branches only add
  (`.gitattributes`, `.githooks/merge-append`, configured by the first build). Open each bundle-size block's comment with
  its date: the newest is read. `llms.txt` is written from the pages: `RASK_UPDATE_GOLDEN=1 dotnet test tests/Rask.Site.Tests`.
- The hooks are `core.hooksPath .githooks`, set by the first build. A relative path: a branch without `.githooks/` runs none
  and says nothing.
- No `Co-authored-by`, `Claude-Session` or "Generated with" line in a commit: `commit-msg` and `pre-push` refuse it
  (`scripts/lib/attribution.sh`). A human `Signed-off-by` passes.
