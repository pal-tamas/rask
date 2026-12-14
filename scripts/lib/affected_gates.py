#!/usr/bin/env python3
"""Decide which CI gates a set of changed files can reach.

Reads changed repo-relative paths on stdin (one per line) and writes one line to stdout: either

    FULL<TAB><reason>

or the gate keys the change reaches, space-separated. .github/workflows/gates.yml tags each gate
with the key that selects it (`"when"`), so the list of gates stays there and only the reasoning
lives here.

This asks scripts/lib/affected_projects.py which PROJECTS the change reaches and holds no graph of
its own; every FULL that script answers is FULL here. What it adds is the step from projects to
gates, for the gates whose subject is not a test project's references:

    code       anything at all reached           -> the analyzer build, the unit tests, the formatter
    site       the published site is reached     -> the browser journeys over it
    server     the Rask.Server journeys' project
    devtools   the devtools journeys or their fixtures
    sqlite     the browser SQLite journeys or their fixture
    datademo   the data demo app or its journeys
    wasm       the browser host's own journeys or their fixture
    scripts    a file only the CI itself runs (CI_ONLY_FILES, below) -> the gate script tests, nothing built
    bench      what the byte and allocation budgets measure
    packaging  the CLI, the templates, the tutorial or a package's public surface (by FILE, see below)
                                                 -> the CLI build and the templates
    providers  the data stack the provider suites hold to real servers (by FILE, see below)
                                                 -> SQL Server and PostgreSQL on Testcontainers

The contract is the same lopsided one: a gate too many costs minutes on a runner, a gate too few
lets a break through until the next full run. The changed files are a run's OWN change
(scripts/lib/green_base.sh): on main, since the newest earlier run that started its gates, green or red;
on a ci/** branch, since its merge-base with main. A push to main is scoped, and publishing follows that
scoped run; the full set runs once a day (.github/workflows/full.yml). Until 2026-11-03 it ran behind
every push and publishing followed it — restore at 1.0 (docs/development-workflow.md, "Loosened until 1.0").

THE FAST LANE (`--lane fast`, owner 2026-12-10): a car branch — a ci/** branch that is neither a train
(ci/train-*) nor a release (ci/release/**) — proves the area it touched, fast, and the train proves every
gate before main. Its answer keeps the light gates of the answer above ("code": the analyzer and unit
shards, which build, test and format what the change reaches; "scripts") and adds a heavy gate (the browser
suites, benchmarks, CLI and templates, providers, coverage) only when the change touches that gate's OWN
inputs (FAST_OWN_INPUTS, below), so a car can prove its own provider tests before it boards. A FULL that
comes from something the light gates can still scope by themselves (a package pin, a shared file: the unit
and analyzer shards fall back to everything) becomes "code" plus those own inputs; a change to the CI
definition stays FULL, the whole set, as does an empty change.
"""

from __future__ import annotations

import re
import subprocess
import sys
from pathlib import Path

# gate key -> the projects (directory prefixes) whose being reached selects it.
PROJECT_GATES = {
    "site": ("src/Rask.Site/", "tests/Rask.Site.E2E.Tests/"),
    "server": ("tests/Rask.Server.E2E.Tests/",),
    "devtools": ("tests/Rask.DevTools.E2E.Tests/", "tests/Rask.DevTools.Fixture.Wasm/", "tests/Rask.DevTools.Fixture.Server/"),
    "sqlite": ("tests/Rask.SQLite.Browser.E2E.Tests/", "tests/Rask.SQLite.Browser.Fixture.Wasm/"),
    "datademo": ("src/Rask.Site.DataDemo/", "tests/Rask.Site.DataDemo.E2E.Tests/"),
    "wasm": ("tests/Rask.Wasm.E2E.Tests/", "tests/Rask.Wasm.Fixture.Wasm/"),
    # src/Rask.Wasm: ClientBundleSizeReport measures src/Rask.Wasm/Browser/rask.wasm.js, and neither
    # benchmark project references Rask.Wasm — the gate script builds it itself.
    "bench": ("tests/Rask.Benchmarks/", "tests/Rask.Benchmarks.VsBlazor/", "src/Rask.Wasm/"),
}

# The CLI build and template gates are selected by the FILES that changed, not by the projects reached,
# and that is a deliberate narrowing — the only one here that is narrower than the graph. Their test
# projects reference Rask.Server and Rask.Core, so the graph says every source change reaches them, and
# they are the longest gates there are (8-12 and 7-11 minutes): honoured, a scoped run would be no shorter
# than a whole one for any framework change. What they prove is that a scaffold and the tutorial's
# chapters, typed in as written, build and pass against this commit's packages — and what they compile
# against is the CLI and its templates, the tutorial itself, and the PUBLIC SURFACE of the packages
# (src/*/PublicAPI/, which every public addition, removal or rename moves: RS0016/RS0017 make it). The
# owner's rule (2026-12-01): no round of them a change cannot reach, so only those paths select them.
# Everything else that can break a scaffold — a kit class Tailwind keeps (#1214), a project file, an
# internal behaviour a chapter's test reads — is found by the daily whole run (full.yml) and before every
# release (release.yml), both of which run them unscoped; TemplatesCompileTests, in the unit gate,
# compiles the templates against the assemblies on every push. A packaged MSBuild import or a package pin
# is no narrowing at all: affected_projects.py answers FULL for it, and FULL runs these too.
PACKAGING_FILES = re.compile(
    r"^(src/Rask\.Cli/|src/Rask\.Templates/|tests/Rask\.Cli\.E2E\.Tests/|tests/Rask\.Templates\.E2E\.Tests/"
    r"|docs/tutorial/|src/[^/]+/PublicAPI/"
    r"|tests/Rask\.Cli\.Tests/(CliBuildE2E|RepoPins|DeployE2E|DeployHostFixture|TestDoubles)\.cs$"
    r"|scripts/run-(cli-build|template)-e2e\.sh$)"
)

# The provider gate is narrowed by FILE for the same reason: its suite references Rask.Server and Rask.Core, so the
# graph says every change reaches it. What it proves is the SQL Rask writes and the errors it translates per provider,
# and that lives in the data stack below; a break from anywhere else is found by the daily whole run.
PROVIDER_FILES = re.compile(
    r"^(src/Rask\.(Data|Postgres|SqlServer|SQLite|SQLite\.EntityFrameworkCore|Jobs|Cache|Logging|Storage|Auth)/|src/Rask\.Server/Backups/"
    r"|tests/Rask\.Providers\.E2E\.Tests/|tests/Rask\.Auth\.(IntKey|LongKey)\.E2E\.Tests/|tests/Shared\.AuthProviders/"
    r"|tests/Rask\.Auth\.(IntKey|LongKey)\.Tests/Model\.cs$|tests/Rask\.Data\.Tests/(ValueObjectMappingShapes|ValueCollectionNullabilityShapes)\.cs$"
    r"|tests/Rask\.Jobs\.Tests/FakeTimeProvider\.cs$|scripts/run-providers-local\.sh$)"
)

# The files only the CI itself runs: workflows other than the two that define the gates, and the scripts they
# call to decide, publish, cancel and prune. None of them builds, tests or packs anything a gate checks, and each
# is covered by its gate script test (scripts/tests/), which the "scripts" job runs without building the solution.
# Until 2026-12-01 every one of them, as every file under .github/ and scripts/, ran the whole set: twenty jobs of
# the account's twenty runners for a change to nightly.yml. ci.yml, gates.yml and the setup action stay FULL —
# they decide what every gate runs — and so does every other script (scripts/lib's build helpers, scripts/run-*).
CI_ONLY_FILES = re.compile(
    r"^(\.github/(?!workflows/(ci|gates)\.yml$|actions/)"
    r"|scripts/tests/[^/]+\.test\.sh$|scripts/upstream/|scripts/unlist-[^/]+\.sh$"
    r"|scripts/lib/(affected_gates\.py|attribution\.sh|cancel_[a-z_]+\.sh|ci_runs\.sh|green_base\.sh"
    r"|analyzer_report\.py|listed_versions\.py|nightly_[a-z_]+\.(sh|py)|no_node\.py|proven_by\.sh|prune_ci_branches\.sh"
    r"|publish_packages\.py|push_verdict\.sh|unlist_select\.py)$)"
)

# The browser shards' deal: which classes a site shard runs, nothing else.
SITE_FILES = re.compile(r"^scripts/lib/e2e-shards\.txt$")

# The fast lane's light gates: every car runs those of them its change reaches.
FAST_LIGHT = ("code", "scripts")

# The fast lane's heavy gates, each with its OWN inputs: the suite itself, the app or fixture it drives, the
# script that runs it. A car that touches one runs that gate; anything else that reaches it (the core, a
# shared project) waits for the train, which runs the whole push answer. "coverage" is the coverage job
# (and the shards' measuring for it), not a gate in gates.yml's list: the plan reads it apart.
FAST_OWN_INPUTS = {
    "site": re.compile(r"^(src/Rask\.Site/|tests/Rask\.Site\.E2E\.Tests/|scripts/lib/e2e-shards\.txt$|scripts/run-e2e-local\.sh$)"),
    "server": re.compile(r"^tests/Rask\.Server\.E2E\.Tests/"),
    "devtools": re.compile(r"^(tests/Rask\.DevTools\.(E2E\.Tests|Fixture\.Wasm|Fixture\.Server)/|scripts/run-devtools-e2e-local\.sh$)"),
    "sqlite": re.compile(r"^(tests/Rask\.SQLite\.Browser\.(E2E\.Tests|Fixture\.Wasm)/|scripts/run-browser-sqlite-e2e-local\.sh$)"),
    "datademo": re.compile(r"^(src/Rask\.Site\.DataDemo/|tests/Rask\.Site\.DataDemo\.E2E\.Tests/|scripts/run-data-demo-e2e-local\.sh$)"),
    "wasm": re.compile(r"^(tests/Rask\.Wasm\.(E2E\.Tests|Fixture\.Wasm)/|scripts/run-wasm-e2e-local\.sh$)"),
    "bench": re.compile(r"^(tests/Rask\.Benchmarks(\.VsBlazor)?/|scripts/run-benchmarks-local\.sh$)"),
    "packaging": re.compile(
        r"^(src/Rask\.Cli/|src/Rask\.Templates/|tests/Rask\.Cli\.E2E\.Tests/|tests/Rask\.Templates\.E2E\.Tests/|docs/tutorial/"
        r"|tests/Rask\.Cli\.Tests/(CliBuildE2E|RepoPins|DeployE2E|DeployHostFixture|TestDoubles)\.cs$"
        r"|scripts/run-(cli-build|template)-e2e\.sh$)"),
    "providers": re.compile(
        r"^(tests/Rask\.Providers\.E2E\.Tests/|src/Rask\.(Postgres|SqlServer)/|src/Rask\.Data/Providers/"
        r"|scripts/run-providers-local\.sh$)"),
    "coverage": re.compile(r"^(scripts/coverage-baseline\.json|scripts/lib/coverage\.py|tests/coverage\.runsettings)$"),
}


def reached_projects(root: Path, changed: list[str]) -> tuple[str | None, list[str]]:
    """(reason, []) when the scoper answers FULL, otherwise (None, projects)."""
    out = subprocess.run(
        [sys.executable, str(root / "scripts/lib/affected_projects.py"), str(root)],
        input="\n".join(changed) + "\n", capture_output=True, text=True, check=True,
    ).stdout
    lines = [line for line in out.splitlines() if line.strip()]
    if not lines:
        return "the graph named no projects", []
    if lines[0].startswith("FULL"):
        return lines[0].partition("\t")[2] or "the scoper refused to narrow", []
    return None, lines


def gates_for(changed: list[str], projects: list[str]) -> list[str]:
    keys = ["code"]
    for key, prefixes in PROJECT_GATES.items():
        if any(project.startswith(prefixes) for project in projects):
            keys.append(key)
    if any(PACKAGING_FILES.match(path) for path in changed):
        keys.append("packaging")
    if any(PROVIDER_FILES.match(path) for path in changed):
        keys.append("providers")
    return keys


def answer(root: Path, changed: list[str]) -> tuple[str | None, bool, list[str]]:
    """(reason, ci_definition, []) for a whole run, otherwise (None, False, the gate keys)."""
    if not changed:
        return "no changed files were supplied", True, []

    # The CI definition decides what every gate runs. A test may declare a workflow as something it
    # reads, which would scope a change to it down to that one test project — the one change that must
    # never be judged by a narrowed run of itself.
    for path in changed:
        if path.startswith(".github/") and not CI_ONLY_FILES.match(path):
            return f"{path} is part of the CI definition", True, []

    keys: list[str] = []
    if any(CI_ONLY_FILES.match(path) for path in changed):
        keys.append("scripts")
    if any(SITE_FILES.match(path) for path in changed):
        keys.append("site")
    rest = [path for path in changed if not CI_ONLY_FILES.match(path) and not SITE_FILES.match(path)]
    if rest:
        reason, projects = reached_projects(root, rest)
        if reason is not None:
            return reason, False, keys
        reached = gates_for(rest, projects)
        keys = reached + [key for key in keys if key not in reached]
    return None, False, keys


def fast_lane(changed: list[str], reason: str | None, keys: list[str]) -> list[str]:
    """A car's answer: the light gates the push answer reaches, and the heavy gates whose own inputs it touched."""
    light = ["code", *[key for key in keys if key == "scripts"]] if reason is not None else [k for k in keys if k in FAST_LIGHT]
    own = [key for key, inputs in FAST_OWN_INPUTS.items() if any(inputs.match(path) for path in changed)]
    return light + [key for key in own if key not in light]


def main() -> None:
    args = sys.argv[1:]
    fast = False
    if "--lane" in args:
        at = args.index("--lane")
        fast = args[at + 1] == "fast"
        del args[at:at + 2]
    root = Path(args[0] if args else ".").resolve()
    changed = [line.strip().replace("\\", "/") for line in sys.stdin if line.strip()]

    reason, ci_definition, keys = answer(root, changed)
    if fast and not ci_definition:
        sys.stdout.write(" ".join(fast_lane(changed, reason, keys)) + "\n")
    elif reason is not None:
        sys.stdout.write(f"FULL\t{reason}\n")
    else:
        sys.stdout.write(" ".join(keys) + "\n")


if __name__ == "__main__":
    main()
