#!/usr/bin/env bash
# gate-inputs: Directory\.Build\.targets$|scripts/lib/(analyzer|unit)-shards\.txt$|Rask\.slnx$|.*\.csproj$|\.github/workflows/
# Table test for scripts/lib/affected_gates.py — which CI gates a change reaches on a push to main —
# and for the plan step in gates.yml that turns that answer, or a pull request's diff, into jobs.
#
# Driven against THIS repository's real project graph, because the answer is a property of that graph:
# a table over a toy graph would keep passing after a reference that carries a gate is removed.
#
# What matters most is the direction of every error. A row that says "site" where none is needed costs
# minutes on a runner; a row that omits it lets a browser break through until the next full run. So
# the rows that assert a gate IS reached are the ones to keep when in doubt.
#
# Usage:  scripts/tests/affected-gates.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
failures=0
checked=0

gates() {
  printf '%s\n' "$@" | python3 "$root/scripts/lib/affected_gates.py" "$root"
}

# expect_has <name> <key> <changed file...>
expect_has() {
  name="$1"; key="$2"; shift 2
  checked=$((checked + 1))
  out="$(gates "$@")"
  case " $out " in
    *" $key "*|FULL*) printf '  ok   %-58s -> %s\n' "$name" "$out" ;;
    *) printf '  FAIL %-58s -> %s (expected %s)\n' "$name" "$out" "$key" >&2; failures=$((failures + 1)) ;;
  esac
}

# expect_lacks <name> <key> <changed file...>   — and it must NOT be a FULL run, or the row proves nothing
expect_lacks() {
  name="$1"; key="$2"; shift 2
  checked=$((checked + 1))
  out="$(gates "$@")"
  case " $out " in
    FULL*|*" $key "*) printf '  FAIL %-58s -> %s (expected no %s, and no FULL)\n' "$name" "$out" "$key" >&2; failures=$((failures + 1)) ;;
    *) printf '  ok   %-58s -> %s\n' "$name" "$out" ;;
  esac
}

# expect_full <name> <changed file...>
expect_full() {
  name="$1"; shift
  checked=$((checked + 1))
  out="$(gates "$@")"
  case "$out" in
    FULL*) printf '  ok   %-58s -> %s\n' "$name" "$(printf '%s' "$out" | tr '\t' ' ')" ;;
    *) printf '  FAIL %-58s -> %s (expected FULL)\n' "$name" "$out" >&2; failures=$((failures + 1)) ;;
  esac
}

echo "==> affected_gates.py"

# The core reaches everything that is drawn with it.
expect_has   "the core reaches the site's browser journeys"        site      src/Rask.Core/Component.cs
expect_has   "the core reaches the Rask.Server journeys"           server    src/Rask.Server/RaskServerOptions.cs
expect_has   "any change reaches the build and the unit tests"     code      src/Rask.Mail/Mail.cs

# A battery nobody draws with does not pay for a browser.
expect_lacks "a mail change does not publish the site"             site      src/Rask.Mail/MailProcessor.cs
expect_has   "a comment that is a page of the site publishes it"   site      src/Rask.Mail/Mail.cs
expect_lacks "a site page does not pack the CLI feed"              packaging src/Rask.Site/Program.cs

# The site, and only the site's own journeys.
expect_has   "a site page reaches the site journeys"               site      src/Rask.Site/Program.cs
expect_lacks "a site page does not reach the Rask.Server journeys" server    src/Rask.Site/Program.cs
expect_has   "a journey edit reaches its own suite"                site      tests/Rask.Site.E2E.Tests/WasmExampleTests.cs
expect_has   "a devtools fixture reaches the devtools journeys"    devtools  tests/Rask.DevTools.Fixture.Wasm/Program.cs
expect_has   "the browser host reaches its own journeys"           wasm      src/Rask.Wasm/WasmLiveSession.cs
expect_lacks "a server change does not reach them"                 wasm      src/Rask.Server/LiveSession.cs

# The byte and allocation budgets follow what they measure.
expect_has   "the core reaches the benchmark budgets"              bench     src/Rask.Core/Component.cs
expect_has   "the browser runtime's bundle is one of them"          bench     src/Rask.Wasm/Browser/rask.wasm.ts
expect_lacks "a site page does not reach them"                     bench     src/Rask.Site/Program.cs

# The CLI gates are selected by file, not by the graph (affected_gates.py says why): the graph would
# select them for every source change, and they are the longest gates there are.
expect_lacks "an ordinary core change does not pack the CLI feed"  packaging src/Rask.Core/Component.cs
expect_has   "the feed's own fixture reaches the CLI gates"        packaging tests/Rask.Cli.Tests/CliBuildE2E.cs
expect_has   "the CLI reaches the CLI gates"                       packaging src/Rask.Cli/Program.cs
expect_has   "a template reaches the CLI gates"                    packaging src/Rask.Templates/server/Program.cs
expect_has   "the tutorial reaches the CLI gates"                  packaging tests/Rask.Tutorial.Tests/03-orders-and-auth/Order.cs
expect_has   "a package's public surface reaches the CLI gates"    packaging src/Rask.Core/PublicAPI/net11.0/PublicAPI.Unshipped.txt
# Narrowed on 2026-12-01 (owner): what a scaffold or a chapter does NOT compile against runs them daily
# (full.yml) and before a release, not on every push.
expect_lacks "a shipped project file does not pack the CLI feed"   packaging src/Rask.Mail/Rask.Mail.csproj
expect_lacks "a kit component does not pack the CLI feed"          packaging src/Rask.Old/UiSelectSearch.cs
expect_lacks "the kit's Tailwind input does not pack the CLI feed" packaging src/Rask.Old/Styles/ui.css

expect_has   "the data layer reaches the provider servers"          providers src/Rask.Data/Db.cs
expect_has   "a provider package reaches them"                      providers src/Rask.Postgres/PostgresOptions.cs
expect_has   "the provider suite reaches itself"                    providers tests/Rask.Providers.E2E.Tests/ProviderLeg.cs
expect_has   "the accounts reach the provider servers"                providers src/Rask.Auth/AccountKey.cs
expect_has   "an auth key suite reaches itself"                     providers tests/Rask.Auth.IntKey.E2E.Tests/IntServer.cs
expect_lacks "an ordinary core change does not start them"          providers src/Rask.Core/Component.cs
expect_lacks "a site page does not start them"                      providers src/Rask.Site/Program.cs

# Whatever the project scoper refuses to narrow is not narrowed here either.
expect_full  "the gates' own workflow"                             .github/workflows/gates.yml
expect_full  "the workflow that calls them"                        .github/workflows/ci.yml
expect_full  "the setup every gate runs"                           .github/actions/setup/action.yml
expect_full  "a build helper the gates source"                     scripts/lib/machine-lane.sh
# A file only the CI itself runs gets the gate script tests and nothing built (affected_gates.py, CI_ONLY_FILES).
expect_only() {   # <name> <exact answer> <changed file...>
  name="$1"; want="$2"; shift 2
  checked=$((checked + 1))
  out="$(gates "$@")"
  if [ "$out" = "$want" ]; then printf '  ok   %-58s -> %s\n' "$name" "$out"
  else printf '  FAIL %-58s -> %s (expected %s)\n' "$name" "$out" "$want" >&2; failures=$((failures + 1)); fi
}
expect_only  "another workflow runs the gate script tests alone"   scripts   .github/workflows/nightly.yml
expect_only  "...and so does a script only the CI runs"            scripts   scripts/lib/nightly_pick.sh
expect_only  "...or a gate script test"                            scripts   scripts/tests/proven-by.test.sh
expect_only  "the browser deal reaches the site's shards alone"    site      scripts/lib/e2e-shards.txt
expect_has   "a CI-only file beside code adds the gate scripts"    scripts   scripts/lib/proven_by.sh src/Rask.Xlsx/CellText.cs
expect_has   "...and keeps the code's own gates"                   code      scripts/lib/proven_by.sh src/Rask.Xlsx/CellText.cs
expect_full  "a gate script"                                       scripts/run-unit-local.sh
expect_full  "the package pins"                                    Directory.Packages.props
expect_full  "nothing at all"                                      ""

# --- the fast lane: a car proves what it touched, the train runs every gate --------------------------
# A car (a ci/** branch other than ci/train-* and ci/release/**) asks with --lane fast: the light gates the
# answer above reaches ("code", "scripts"), and a heavy gate only when the change touched its own inputs.
echo "==> the fast lane"

# fast_only <name> <exact answer, or FULL> <changed file...>
fast_only() {
  name="$1"; want="$2"; shift 2
  checked=$((checked + 1))
  out="$(printf '%s\n' "$@" | python3 "$root/scripts/lib/affected_gates.py" "$root" --lane fast)"
  case "$want:$out" in
    FULL:FULL*) printf '  ok   %-58s -> %s\n' "$name" "$(printf '%s' "$out" | tr '\t' ' ')" ;;
    *) if [ "$out" = "$want" ]; then printf '  ok   %-58s -> %s\n' "$name" "$out"
       else printf '  FAIL %-58s -> %s (expected %s)\n' "$name" "$out" "$want" >&2; failures=$((failures + 1)); fi ;;
  esac
}

fast_only "a car's core change builds and tests, no browser"       code              src/Rask.Core/Component.cs
fast_only "...nor the benchmarks or the providers"                 code              src/Rask.Data/Db.cs
fast_only "a car's package bump builds and tests everything, alone" code             Directory.Packages.props
fast_only "a car's public surface waits for the train's CLI gates" code              src/Rask.Core/PublicAPI/net11.0/PublicAPI.Unshipped.txt
fast_only "a car touching the provider suite proves it"            "code providers"  tests/Rask.Providers.E2E.Tests/ProviderLeg.cs
fast_only "...or a provider package"                               "code providers"  src/Rask.Postgres/PostgresOptions.cs
fast_only "...or the script that runs them"                        "code providers"  scripts/run-providers-local.sh
fast_only "a car touching the site proves its journeys"            "code site"       src/Rask.Site/Program.cs
fast_only "a car touching the Rask.Server journeys runs them"      "code server"     tests/Rask.Server.E2E.Tests/RuntimeTests.cs
fast_only "a car touching the benchmarks runs their budgets"       "code bench"      tests/Rask.Benchmarks/AttrBagBenchmarks.cs
fast_only "a car touching the CLI runs the CLI gates"              "code packaging"  src/Rask.Cli/Program.cs
fast_only "a car touching the coverage floor runs coverage"        "code coverage"   scripts/coverage-baseline.json
fast_only "a car touching ci.yml runs the whole set"               FULL              .github/workflows/ci.yml
fast_only "...or gates.yml"                                        FULL              .github/workflows/gates.yml
fast_only "...or the setup action"                                 FULL              .github/actions/setup/action.yml
fast_only "a car touching another workflow runs the gate scripts"  scripts           .github/workflows/nightly.yml
fast_only "a car's empty change runs the whole set"                FULL              ""
expect_has   "the train (no lane) keeps the core's browser journeys" site            src/Rask.Core/Component.cs
expect_has   "...and its benchmarks"                               bench             src/Rask.Core/Component.cs
expect_full  "...and the whole set for a package bump"             Directory.Packages.props

# The plan's own lane decision (scripts/lib/find_base.sh, ci.yml's `base` job until 2026-12-19), run per branch: only a
# car takes the fast lane. A `gh` that answers nothing stands in for main's earlier runs.
lane_gh="$(mktemp -d)"
printf '#!/bin/sh\nexit 0\n' >"$lane_gh/gh" && chmod +x "$lane_gh/gh"
lane_of() {   # <event> <ref>  -> full | fast
  ( cd "$root" && PATH="$lane_gh:$PATH" EVENT="$1" REF="$2" ASKED_LANE="${3:-}" GITHUB_RUN_ID=1 GITHUB_REPOSITORY=o/r \
      GITHUB_OUTPUT=/dev/stdout scripts/lib/find_base.sh 2>/dev/null | sed -n 's/^lane=//p' )
}
lane_is() {   # <name> <want> <event> <ref> [<the lane a manual run asked for>]
  checked=$((checked + 1))
  got="$(lane_of "$3" "$4" "${5:-}")"
  if [ "$got" = "$2" ]; then printf '  ok   %-58s -> %s\n' "$1" "$got"
  else printf '  FAIL %-58s -> %s (expected %s)\n' "$1" "${got:-(none)}" "$2" >&2; failures=$((failures + 1)); fi
}
lane_is "a car branch takes the fast lane"                         fast push refs/heads/ci/wire-shapes
lane_is "...a nested car branch too"                               fast push refs/heads/ci/fix/one
lane_is "a train branch runs the full lane"                        full push refs/heads/ci/train-18
lane_is "a release rehearsal runs the full lane"                   full push refs/heads/ci/release/v1.2.0
lane_is "main runs the full lane"                                  full push refs/heads/main
lane_is "a manual run on a car runs the full lane"                 full workflow_dispatch refs/heads/ci/wire-shapes
lane_is "...unless it asks for the fast one"                       fast workflow_dispatch refs/heads/ci/wire-shapes fast
lane_is "a pull request runs the full lane"                        full pull_request refs/pull/12/merge


# --- the bargain a scoped push rests on -----------------------------------------------------------
# A push is scoped only because a whole run follows it and publishing waits for THAT run. Each half
# is one line in a workflow, and losing either turns "fast" into "unchecked" without anything failing.
echo "==> wiring"

# wired <name> <a workflow (*.yml), or a path from the root> <ERE>
wired() {
  checked=$((checked + 1))
  case "$2" in *.yml) wired_file="$root/.github/workflows/$2" ;; *) wired_file="$root/$2" ;; esac
  if grep -qE -- "$3" "$wired_file"; then
    printf '  ok   %s\n' "$1"
  else
    printf '  FAIL %s (no match for %s in %s)\n' "$1" "$3" "$2" >&2
    failures=$((failures + 1))
  fi
}

wired "the whole run is unscoped"                    full.yml    '^      scope: full$'
wired "the whole run is the push set"                full.yml    '^      set: push$'
wired "the whole run is on a schedule"               full.yml    '^    - cron: '
wired "the whole run leaves runners for a push"      full.yml    '^      parallel: [0-9]+$'
wired "nightly follows main's ci"                    nightly.yml '^    workflows: \[ci\]$'
wired "nightly starts when main's ci starts"         nightly.yml '^    types: \[requested, completed\]$'
wired "nightly asks nightly_pick.sh what to publish" nightly.yml 'run: scripts/lib/nightly_pick\.sh$'
wired "nightly pushes only after the build passed"   nightly.yml "if: needs\.prepare\.outputs\.go == 'true'"
wired "nightly waits on the analyzer shards by name"  scripts/lib/nightly_wait.sh 'startswith\("gates / analyzers "\)'
wired "the build reads the shards from the list"    Directory.Build.targets 'scripts/lib/analyzer-shards\.txt'
wired "...and refuses a shard the list does not name" Directory.Build.targets '<Error Text="RaskAnalyzerShard must be a shard'
wired "every shard formats, and a car's build job"   scripts/run-unit-local.sh 'if \[ "\$unit_part" = "analyzers" \] \|\| \[ -n "\$analyzer_shard" \] \|\| \[ "\$analyze_changed" = 1 \]; then'
wired "...its own share of a rule change"            scripts/run-unit-local.sh '^      rask_start_shard_format$'
wired "...dealt by the shared deal"                  scripts/run-unit-local.sh 'rask_format_share "\$format_deal" "\$analyzer_shard"'
wired "...whitespace over the whole share"           scripts/run-unit-local.sh 'dotnet format whitespace Rask\.slnx --verify-no-changes -v diag --include \$format_dirs \$format_files'
wired "...style over its projects' directories only" scripts/run-unit-local.sh 'dotnet format style Rask\.slnx --verify-no-changes -v diag --include \$format_dirs \\$'
wired "a shard skips a scope without its projects"   scripts/run-unit-local.sh 'nothing to analyse\."$'
wired "pages publishes what main's ci passed"        pages.yml   'workflows/ci\.yml/runs\?branch=main&status=success'
wired "...from a verdict run"                        pages.yml   'select\(\$MAIN_VERDICT\)\]\[0\]\.head_sha'
wired "pages follows main's ci"                      pages.yml   '^    workflows: \[ci\]$'
wired "pages follows a push run, not a manual one"   pages.yml   "github\.event\.workflow_run\.event == 'push'"
wired "...or a dispatched verdict on main"           pages.yml   "startsWith\(github\.event\.workflow_run\.display_title, 'main verdict '\)"
wired "ci titles a dispatch of the push set on main" ci.yml      "format\('main verdict \{0\}', github\.sha\)"
wired "...the title ci_runs.sh reads"                scripts/lib/ci_runs.sh 'startswith\("main verdict "\)'
wired "...and upstream.yml follows"                  upstream.yml "startsWith\(github\.event\.workflow_run\.display_title, 'main verdict '\)"
wired "a run the workflow token dispatched tells nightly itself" ci.yml '^          gh workflow run nightly\.yml --ref main -f ci_run="\$GITHUB_RUN_ID"$'
wired "...and pages"                                 ci.yml      '^          gh workflow run pages\.yml --ref main -f verdict=true$'
wired "...only for that run"                         ci.yml      "github\.triggering_actor == 'github-actions\[bot\]'"
wired "nightly hands pick the run ci named"          nightly.yml '^          ASKED_RUN: \$\{\{ inputs\.ci_run \}\}$'
wired "pages deploys the verdict when asked"         pages.yml   '\[ "\$VERDICT" = "true" \]'
wired "nightly hands pick the run's title"          nightly.yml '^          CI_TITLE: \$\{\{ github\.event\.workflow_run\.display_title \}\}$'
wired "a Dependabot merge asks ci for main's verdict" dependabot-merge.yml '^          gh workflow run ci\.yml --ref main$'
wired "a follower's landing asks ci for main's verdict" upstream-follow.yml '^          gh workflow run ci\.yml --ref main -f base="\$before"$'
wired "a Flux relock's landing asks ci for main's verdict" upstream.yml '^          gh workflow run ci\.yml --ref main -f base="\$before"$'
wired "ci.yml has the plan find its base"           ci.yml      '^      find: true'
wired "...the plan's scope, base and lane steer its pick" gates.yml '^          BASE: \$\{\{ inputs\.find && steps\.find\.outputs\.sha \|\| inputs\.base \}\}$'
wired "main is measured from its last started run"   scripts/lib/find_base.sh 'green_base\.sh" main "\$GITHUB_RUN_ID"'
wired "a ci/** branch is measured by its own commits" scripts/lib/find_base.sh 'green_base\.sh" branch\)'
wired "a ci/release/** branch is never scoped"       scripts/lib/find_base.sh '"\$\{REF:-\}" != refs/heads/ci/release/\*'
wired "the gates ask affected_gates.py"              gates.yml   'scripts/lib/affected_gates\.py'
wired "...in the lane ci.yml chose"                  gates.yml   'affected_gates\.py \. --lane "\$\{LANE:-full\}"'
wired "the plan picks in the lane find_base.sh chose" gates.yml  '^          LANE: \$\{\{ inputs\.find && steps\.find\.outputs\.lane \|\| inputs\.lane \}\}$'
wired "a fast-lane car's analyzer shards measure no coverage" gates.yml   "RASK_COVERAGE: .*needs\\.plan\\.outputs\\.coverage == 'true' && startsWith\\(matrix\\.gate\\.part \\|\\| '', 'analyzers-'\\)"
wired "...while every unit shard does, for the cache"  gates.yml   "RASK_COVERAGE: \\$\\{\\{ \\(startsWith\\(matrix\\.gate\\.part \\|\\| '', 'unit-'\\) \\|\\|"
wired "...and starts no coverage job"                gates.yml   "needs\\.plan\\.outputs\\.coverage == 'true' && \\(contains"
wired "...nor one where the gate scripts job merges"  gates.yml   "needs\\.plan\\.outputs\\.coverage_job != 'false'$"
wired "car pushes and gate-running pull requests run one at a time" ci.yml "'ci-one-at-a-time' \\}\\}$"
wired "...and a waiting run never cancels the running one" ci.yml "^  cancel-in-progress: false$"
wired "main never takes a car's fast run for proof"  scripts/lib/proven_by.sh '\.title == "lane"'
wired "a release runs every gate its commit has not passed" release.yml "^      set: \\$\\{\\{ needs\\.verified\\.outputs\\.push_run != '' && 'release' \\|\\| 'all' \\}\\}$"

checked=$((checked + 1))
if grep -qE '^      scope:' "$root/.github/workflows/release.yml"; then
  printf '  FAIL %s\n' "release.yml passes no scope (the default is the whole set)" >&2
  failures=$((failures + 1))
else
  printf '  ok   %s\n' "release.yml passes no scope (the default is the whole set)"
fi

# --- the plan ---------------------------------------------------------------------------------------
# gates.yml's own plan step, lifted out of the workflow and run as written over a throwaway repository
# with one template. It is what decides which gates a set selects — the deps set is the rule
# dependabot-merge.yml's merge rests on.
echo "==> the plan"

sandbox="$(mktemp -d)"
trap 'rm -rf "$sandbox"' EXIT
python3 - "$root/.github/workflows/gates.yml" "$sandbox" <<'PY'
import sys, textwrap

lines = open(sys.argv[1], encoding="utf-8").read().split("\n")
indent = lambda line: len(line) - len(line.lstrip())
gates = next(i for i, line in enumerate(lines) if line.strip() == "GATES: >-")
run = next(i for i, line in enumerate(lines) if i > gates and line.strip() == "run: |")
end = next(i for i, line in enumerate(lines) if i > run and line.strip() and indent(line) <= indent(lines[run]))
open(sys.argv[2] + "/gates.json", "w", encoding="utf-8").write(" ".join(line.strip() for line in lines[gates + 1:run]))
open(sys.argv[2] + "/plan.sh", "w", encoding="utf-8").write(textwrap.dedent("\n".join(lines[run + 1:end])) + "\n")
PY

repo="$sandbox/repo"
mkdir -p "$repo/src/Rask.Templates/server"
echo '//' > "$repo/src/Rask.Templates/server/Program.cs"
sandbox_git() {
  git -C "$repo" -c user.name=gate -c user.email=gate@example.invalid -c commit.gpgsign=false -c core.hooksPath=/dev/null "$@"
}
sandbox_git init -q
sandbox_git add -A && sandbox_git commit -qm "base"
echo '<Project/>' > "$repo/Directory.Packages.props"
sandbox_git add -A && sandbox_git commit -qm "a NuGet bump"
nuget_bump="$(sandbox_git rev-parse HEAD)"

# planned <set> <only> <pull request base> [<head>]  -> the gates as JSON
planned() {
  [ -z "${4:-}" ] || sandbox_git checkout -q "$4"
  ( cd "$repo" && SET="$1" ONLY="$2" SCOPE=full BASE="" PR_BASE="$3" GATES="$(cat "$sandbox/gates.json")" \
      GITHUB_OUTPUT="$sandbox/output" bash -eo pipefail "$sandbox/plan.sh" >/dev/null 2>&1 )
  sed -n "s/^${PLAN_OUTPUT:-gates}=//p" "$sandbox/output"
  : > "$sandbox/output"
}

# plans <name> <jq filter that must be true> <planned args...>
plans() {
  name="$1"; holds="$2"; shift 2
  checked=$((checked + 1))
  out="$(planned "$@")"
  if [ -n "$out" ] && [ "$(jq -r "$holds" <<<"$out")" = "true" ]; then
    printf '  ok   %s\n' "$name"
  else
    printf '  FAIL %s -> %s\n' "$name" "$(jq -c '[.[].name]' <<<"${out:-[]}")" >&2
    failures=$((failures + 1))
  fi
}

named='[.[].name]'
plans "the gate script tests are a job of their own, building nothing" 'any(.[]; .name == "gate scripts" and .part == "checks" and .when == "scripts")' push 'gate scripts' ""
plans "...started beside analyzer shard 1, which never runs them (RASK_NO_CHECKS)" 'any(.[]; .part == "checks") and any(.[]; .part == "analyzers-1")' push "" ""
plans "a whole run compiles everything in the analyzer shards: no job for the reached projects" 'all(.[]; (.part // "") != "reached")' push "" ""
wired "a car compiles what it reaches and nothing else of it builds" gates.yml '"name": "reached projects compile", "wasm": true, "run": "scripts/run-unit-local\.sh --lane-slots \$\(nproc\)", "part": "reached"'
wired "...only where no analyzer shard runs"          gates.yml '\[ "\$analyze" = changed \] \|\| gates='
plans "only= names one job"                                "$named == [\"templates\"]" push 'templates$' ""
plans "a NuGet bump takes the deps set"                    "($named | index(\"templates\") != null) and any(.[]; .part == \"analyzers-1\")" deps "" "$nuget_bump~1" "$nuget_bump"
plans "...and no release-only gate"                        "$named | index(\"deploy\") == null" deps "" "$nuget_bump~1" "$nuget_bump"

# The unit tests run in the unit shards scripts/lib/unit-shards.txt deals, one "unit K/N" job per shard
# number it uses, each building only its own test projects; the build job runs none.
unit_list="$root/scripts/lib/unit-shards.txt"
unit_n="$(awk '!/^#/ && NF >= 2 && $2 > n { n = $2 } END { print n + 0 }' "$unit_list")"
[ "$unit_n" -ge 1 ] || unit_n=1
unit_parts="$(seq 1 "$unit_n" | jq -R '"unit-" + .' | jq -sc 'sort')"
unit_names="$(seq 1 "$unit_n" | jq -R --arg n "$unit_n" '"unit " + . + "/" + $n' | jq -sc 'sort')"
plans "no build job (the analyzer shards are the build), and the tests in no job of the old shape" 'all(.[]; .name != "build" and (.part // "") != "build") and all(.[]; (.part // "") | startswith("tests") | not)' push "" ""
plans "one unit job per shard the list deals"              '[.[] | select((.part // "") | startswith("unit-")) | .part] | sort == '"$unit_parts" push "" ""
plans "...each named for its shard"                         '[.[] | select((.part // "") | startswith("unit-")) | .name] | sort == '"$unit_names" push "" ""
plans "...in a Dependabot bump's set too"                   '[.[] | select((.part // "") | startswith("unit-")) | .part] | sort == '"$unit_parts" deps "" "$nuget_bump~1" "$nuget_bump"
plans "...each selected by any change"                      'all(.[] | select((.part // "") | startswith("unit-")); .when == "code")' push "" ""
checked=$((checked + 1))
unit_strays="$(awk '!/^#/ && NF >= 2 { print $1 }' "$unit_list" | while read -r unit_project; do
  grep -qE "Path=\"[^\"]*/$unit_project\.csproj\"" "$root/Rask.slnx" || echo "$unit_project"
done)"
if [ -z "$unit_strays" ]; then
  printf '  ok   %s\n' "every project unit-shards.txt deals is in Rask.slnx"
else
  printf '  FAIL %s -> %s\n' "every project unit-shards.txt deals is in Rask.slnx" "$(echo $unit_strays)" >&2
  failures=$((failures + 1))
fi
plans "...and so does the formatter"                       'all(.[]; ((.part // "") | startswith("format") | not) and (.name | startswith("format") | not))' push "" ""
# The analyzer build is cut by project into the shards scripts/lib/analyzer-shards.txt deals: shards
# 1..N, N the highest number it uses, and between them they cover every project — one "analyzers K/N"
# job per shard, no shard without a job (its projects would go unanalysed) and no job without a shard.
shard_list="$root/scripts/lib/analyzer-shards.txt"
shard_n="$(awk '!/^#/ && NF >= 2 && $2 > n { n = $2 } END { print n + 0 }' "$shard_list")"
[ "$shard_n" -ge 1 ] || shard_n=1
shard_parts="$(seq 1 "$shard_n" | jq -R '"analyzers-" + .' | jq -sc 'sort')"
shard_names="$(seq 1 "$shard_n" | jq -R --arg n "$shard_n" '"analyzers " + . + "/" + $n' | jq -sc 'sort')"
plans "the analyzer shards run beside the unit shards, not ahead of them" 'any(.[]; .name == "analyzers 1/'"$shard_n"'" and .part == "analyzers-1") and any(.[]; .part == "unit-1")' push "" ""
plans "...in a Dependabot bump's set too, every shard"     '[.[] | select((.part // "") | startswith("analyzers")) | .part] | sort == '"$shard_parts" deps "" "$nuget_bump~1" "$nuget_bump"
plans "a Dependabot bump formats what it changed, in the shards" '([.[] | select((.part // "") | startswith("analyzers-")) | .part] | sort == '"$shard_parts"') and all(.[]; .name | startswith("format") | not)' deps "" "$nuget_bump~1" "$nuget_bump"
plans "one analyzer job per shard the list deals"          '[.[] | select((.part // "") | startswith("analyzers")) | .part] | sort == '"$shard_parts" push "" ""
plans "...each named for its shard"                         '[.[] | select((.part // "") | startswith("analyzers")) | .name] | sort == '"$shard_names" push "" ""
plans "...each running the unit script"                     'all(.[] | select((.part // "") | startswith("analyzers")); .run == "scripts/run-unit-local.sh --lane-slots $(nproc)")' push "" ""
# Selected by any change, as the build is: a shard skips a scope that misses its projects by itself, and
# a narrower key would miss a change that reaches one of them and not the key's own projects.
plans "...each selected by any change"                      'all(.[] | select((.part // "") | startswith("analyzers")); .when == "code")' push "" ""
# A name the list deals that is no project of the solution is a typo: that project sits in shard 1.
checked=$((checked + 1))
shard_strays="$(awk '!/^#/ && NF >= 2 { print $1 }' "$shard_list" | while read -r shard_project; do
  grep -qE "Path=\"[^\"]*/$shard_project\.csproj\"" "$root/Rask.slnx" || echo "$shard_project"
done)"
if [ -z "$shard_strays" ]; then
  printf '  ok   %s\n' "every project analyzer-shards.txt deals is in Rask.slnx"
else
  printf '  FAIL %s -> %s\n' "every project analyzer-shards.txt deals is in Rask.slnx" "$(echo $shard_strays)" >&2
  failures=$((failures + 1))
fi

# The range the formatter checks: a pull request run with no scope base still has one, its own diff.
checked=$((checked + 1))
pr_range="$(PLAN_OUTPUT=range planned deps "" "$(sandbox_git rev-parse "$nuget_bump~1")" "$nuget_bump")"
if [ "$pr_range" = "$(sandbox_git rev-parse "$nuget_bump~1")..$nuget_bump" ]; then
  printf '  ok   %s\n' "an unscoped pull request hands the formatter its own diff"
else
  printf '  FAIL %s -> %s\n' "an unscoped pull request hands the formatter its own diff" "${pr_range:-(none)}" >&2
  failures=$((failures + 1))
fi

# The site is published once, by a job only the gates that drive it wait for: those are planned apart.
plans "no gate that waits for nothing drives the site"     'all(.[]; (.site // false) | not) and any(.[]; .part == "analyzers-1")' push "" ""
plans "the small browser suites share one job with the benchmarks and CLI build 1/2, one build family over the four (2026-12-19)" \
  '[.[] | select(.name == "devtools E2E + WASM E2E + benchmarks + CLI build 1/2" and .when == "devtools wasm bench packaging" and .build == "bench+cli+devtools+wasm-e2e" and .pack == true and .browser == true and .feed == true)] | length == 1' push "" ""
PLAN_OUTPUT=site_gates plans "the browser shards drive the published site" \
  'length > 0 and all(.[]; .site == true and .suite == "site" and (.name | startswith("browser E2E")))' push "" ""

# The browser shards are dealt by class in scripts/lib/e2e-shards.txt, and the plan writes their filters. A
# shard below the last with no class would run with an empty filter — every journey, a whole suite again —
# and a class the list names that the suite does not have would sit in no shard's filter while the last
# shard's negation still excludes nothing: both are typos to catch here. The clipboard classes share no shard.
e2e_list="$root/scripts/lib/e2e-shards.txt"
e2e_gates="$(grep -cE '"name": "browser E2E [0-9]+/[0-9]+",.*"shard": [0-9]+' "$root/.github/workflows/gates.yml")"
checked=$((checked + 1))
e2e_problems="$(awk -v n="$e2e_gates" '!/^#/ && NF >= 2 { if ($2 > n || $2 < 1) print "shard " $2 " of " $1 " has no job"; seen[$2] = 1 }
  END { for (k = 1; k < n; k++) if (!seen[k]) print "shard " k " is dealt no class" }' "$e2e_list")
$(awk '!/^#/ && NF >= 2 { print $1 }' "$e2e_list" | while read -r e2e_class; do
  git -C "$root" grep -qw --untracked -e "class $e2e_class" -- tests/Rask.Site.E2E.Tests || echo "$e2e_class is no class of the site suite"
done)
$(awk '!/^#/ && ($1 == "WasmExampleTests" || $1 == "UiKitFormControlsTests" || $1 == "UiKitColorPickerTests") { print $2 }' "$e2e_list" \
  | sort | uniq -d | sed 's/^/two clipboard classes in shard /')"
if [ -z "$(printf '%s' "$e2e_problems" | tr -d '[:space:]')" ]; then
  printf '  ok   %s\n' "every browser shard is dealt a class that exists, and the clipboard classes apart"
else
  printf '  FAIL %s -> %s\n' "every browser shard is dealt a class that exists, and the clipboard classes apart" "$(echo $e2e_problems)" >&2
  failures=$((failures + 1))
fi
mkdir -p "$repo/scripts/lib" && cp "$e2e_list" "$repo/scripts/lib/e2e-shards.txt"
PLAN_OUTPUT=site_gates plans "the plan writes each browser shard's filter from the deal" \
  'length > 1 and (.[:-1] | all(.[]; .filter | test("^FullyQualifiedName~\\."))) and (.[-1].filter | test("^FullyQualifiedName!~\\."))' push "" ""

echo
if [ "$failures" -gt 0 ]; then
  echo "affected-gates: $failures of $checked checks FAILED." >&2
  exit 1
fi
echo "affected-gates: $checked checks passed."
