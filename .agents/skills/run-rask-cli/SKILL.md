---
name: run-rask-cli
description: Build and drive the `rask` CLI (src/Rask.Cli) — the framework's scaffolding front door (rask new / db / dev / deploy / info / doctor / completion). Use to run, build, smoke-test, or exercise the CLI, or to confirm a change to `rask new` actually scaffolds a real project on disk (not just that a unit test passes). Driven by a committed bash smoke script.
---

# Run / drive the `rask` CLI

`src/Rask.Cli` is the `rask` command-line tool: `rask new` scaffolds a project and
`rask info|db|dev|deploy|doctor` wrap the .NET SDK. Code *inside* a project is written by hand — the
CLI has no `generate` verb. It ships as a .NET tool (`ToolCommandName=rask`); from this repo you drive it
from source.

The command worth *driving* (vs. unit-testing) is `new`, the one that writes a project end to end. The
committed driver **`.agents/skills/run-rask-cli/smoke.sh`** builds the CLI, then checks: help and shell
completion, `new --dry-run`, a real `new` (files and the `global.json` pin), deploy scaffolding and its
`--dry-run` preview (no host, no Docker, no network), wrong command lines (exit 2 with a suggestion) and
the error paths (exit 1). It scaffolds into a `mktemp -d` dir and leaves nothing in the repo.

```bash
.agents/skills/run-rask-cli/smoke.sh                       # build the CLI, then run the smoke
RASK_CLI_NO_BUILD=1 .agents/skills/run-rask-cli/smoke.sh   # skip the build (already built)
```

It ends with `==> N passed, 0 failed.` and exits non-zero on any failure.

## Direct invocation
Everything after `--` is passed to `rask`:

```bash
dotnet run --project src/Rask.Cli -- info
dotnet run --project src/Rask.Cli -- new Shop --template server --output /tmp/Shop --dry-run
```

`--dry-run` prints what it would write and touches no network; a real `rask new` restores from nuget.org.

## In CI
The CLI's unit tests (`tests/Rask.Cli.Tests`) run in the `unit` gates; the `CLI build` gate
(`scripts/run-cli-build-e2e.sh`) packs this commit's packages, scaffolds every template and builds the
result warnings-as-errors. Run it alone on a branch:
`gh workflow run ci.yml --ref ci/<topic> -f only='CLI build'`.

## Gotchas
- **Mind the `--`.** Without it `dotnet` reads `new` and the flags as its own arguments
  (`Unrecognized command or argument 'new'`).
- **Project-bound commands walk UP for a single `.csproj`.** Run `db …` inside the project; from a dir
  with no project it exits 1 (`Couldn't find a .csproj`); a stray `.csproj` above you is picked up silently.
- **The version looks like `0.18.1-alpha.0.16`** — MinVer, from git height. `rask --version` and
  `rask info` report it.
