#!/usr/bin/env bash
# The format + unit/integration gate.
#
# CI runs this script as its build and format jobs (RASK_UNIT_PART) on every push (.github/workflows/gates.yml), and it
# runs the same way by hand. No git hook runs it. Steps: build once, run every test EXCEPT the browser E2E (that's its own
# gate — see run-e2e-local.sh), and, by hand, the formatting check. In CI that is a gate of its own: scripts/format.cs over
# every file, with no build.
#
# Usage:  scripts/run-unit-local.sh
# Skip:   RASK_SKIP_UNIT=1
set -euo pipefail

if [ "${RASK_SKIP_UNIT:-}" = "1" ]; then
  echo "run-unit-local: RASK_SKIP_UNIT=1 — skipping."
  exit 0
fi

root="$(git rev-parse --show-toplevel)"
# shellcheck source=lib/dotnet-env.sh
. "$root/scripts/lib/dotnet-env.sh"
cd "$root"

# Sourced at the TOP, not inside the failure branch below where the contention hint used to reach for
# it. A helper that only exists on one branch of an `if` is the shape run-e2e-local.sh argues against:
# it is loaded exactly when things are already going wrong, which is the worst moment to discover that
# the load itself is broken.
# shellcheck source=lib/machine-lane.sh
. "$root/scripts/lib/machine-lane.sh"

# How much of this machine may we take?
#
# This gate NEVER WAITS: a run that starts small costs less than one that queues behind every other
# worktree. So instead of queueing, it asks how much room is left and SHRINKS INTO IT. On an idle box
# that is the full eight slots; on a box with two other gates running it is two, and the run still
# starts immediately. (CI passes --lane-slots itself: nothing else is running on the runner.)
#
# The count goes into ARGV via a one-time re-exec rather than into the environment, because the whole
# point is that a gate in ANOTHER worktree can read it back out of `ps` and account for it. An
# environment variable is invisible there. The re-exec happens before any work, so nothing is
# repeated; the guard is the presence of the flag itself.
case "${1:-}" in
  --lane-slots)
    # ${2:?} rather than $2: with `set -u` a bare $2 aborts with "unbound variable" and no hint, and
    # this is the one flag the script now advertises in its own argv.
    lane_slots="${2:?run-unit-local: --lane-slots needs a number}"
    shift 2
    ;;
  *)
    # An ABSOLUTE path, not "$0". `cd "$root"` above has already moved us, so a relative $0 — which is
    # what `bash ../scripts/run-unit-local.sh` from a subdirectory gives — no longer resolves, and a
    # failed exec kills the shell outright rather than falling through. Verified: it dies with
    # "No such file or directory" and the gate never runs.
    #
    # The ceiling comes from rask_lane_unit_max, because that is the number every OTHER gate credits a
    # unit gate with before this re-exec lands. Hardcoding 8 here meant RASK_LANE_UNIT_MAX=4 would make
    # readers account for 4 while this took 8 — over-subscribing the box silently, which is the
    # direction the library says is unsafe.
    exec "$root/scripts/run-unit-local.sh" --lane-slots "$(rask_lane_fit 2 "$(rask_lane_unit_max)")" "$@"
    ;;
esac

echo "run-unit-local: taking $lane_slots of $(rask_lane_budget) slots on this machine."

# --- Where the time goes --------------------------------------------------------------------------
#
# Printed on EVERY exit, red ones included: a gate that cannot say which phase spent its time gets
# "optimised" by guesswork. rask_phase closes the phase that just ended; the
# scoped test projects run alongside other work, so they report their own seconds
# and are listed apart rather than added to a total they do not extend.
phase_table=""
phase_mark=$SECONDS
alongside_table=""
rask_phase() {
  phase_table="$phase_table$(printf '    %4ds  %s' "$((SECONDS - phase_mark))" "$1")
"
  phase_mark=$SECONDS
}
rask_alongside() {
  alongside_table="$alongside_table$(printf '    %4ds  %s' "$1" "$2")
"
}
rask_print_phases() {
  [ -n "$phase_table" ] || return 0
  echo "==> Where the time went (${SECONDS}s in all)"
  printf '%s' "$phase_table"
  if [ -n "$alongside_table" ]; then
    echo "    of which, running alongside each other (slowest first):"
    printf '%s' "$alongside_table" | sort -rn | head -12
  fi
}
trap rask_print_phases EXIT

# --- Scope: which projects can this change actually reach? --------------------------------------
#
# Opt-in: RASK_TEST_SCOPE=affected narrows a hand run to the projects the change can reach. Unset — the
# default, and what CI runs — it does the whole solution, which is what makes narrowing safe: nothing
# is published on the strength of a scoped run alone.
#
# scripts/lib/affected_projects.py owns the graph, follows both ProjectReference and the
# source-linked <Compile Include="..\..."/> edges this repo uses, and answers FULL for anything it
# cannot map precisely — a repo-root import, a gate script, a shared file that belongs to no project.
# The reason is always PRINTED: a gate that silently narrows itself is the failure mode this
# repository has paid for most often, so a scoped run says what it scoped to and a full run says why
# it could not.
#
# Two ways of asking "what changed":
#   * by default, the STAGED files.
#   * with RASK_SCOPE_RANGE set to a git range (origin/main...HEAD), everything that range changed, as
#     one unit. Scoping a branch to only its tip commit would be unsound: a file changed in an earlier
#     commit of the same range would go untested.
scope_projects=""
if [ "${RASK_TEST_SCOPE:-}" = "affected" ]; then
  if [ -n "${RASK_SCOPE_RANGE:-}" ]; then
    scope_changed="$(git diff --name-only --diff-filter=ACMR "$RASK_SCOPE_RANGE" | grep . || true)"
    scope_source="the push range $RASK_SCOPE_RANGE"
  else
    scope_changed="$(git diff --cached --name-only --diff-filter=ACMR -z | tr '\0' '\n' | grep . || true)"
    scope_source="the staged change"
  fi

  if [ -z "$scope_changed" ]; then
    echo "==> Scope: nothing changed in $scope_source — running the full solution."
  else
    scope_out="$(printf '%s\n' "$scope_changed" | python3 "$root/scripts/lib/affected_projects.py" "$root")"

    case "$scope_out" in
      FULL*)
        echo "==> Scope: FULL solution — $(printf '%s' "$scope_out" | head -1 | cut -f2-)"
        ;;
      "")
        echo "==> Scope: the graph named no projects — running the full solution."
        ;;
      *)
        scope_projects="$scope_out"
        echo "==> Scope: $(printf '%s\n' "$scope_projects" | grep -c .) project(s) reachable from the staged change:"
        printf '        %s\n' $scope_projects
        ;;
    esac
  fi
fi

# RASK_UNIT_PART cuts this gate into pieces CI runs on separate machines (.github/workflows/gates.yml);
# a hand run leaves it unset and gets everything.
#
#   build          the warnings-as-errors build with the analyzers OFF (-p:RunAnalyzers=false; the source
#                  generators still run), and nothing else. The nightly is pushed the moment it and every
#                  unit shard are green (scripts/lib/nightly_wait.sh), so it carries nothing else.
#   unit-K         shard K's test projects (scripts/lib/unit-shards.txt): it builds only those and what they
#                  reference, analyzers off, runs them, and ends at once on a scoped run that reaches none
#                  of them. Until 2026-11-25 `build` ran every test after the whole build, one runner for 44
#                  assemblies: 16 minutes, the run's critical path.
#   checks         the gate script tests and nothing else: no build (a change to the CI's own files).
#   reached        what a car's change reaches and no other job of it compiles (scripts/lib/reached_unbuilt.py):
#                  the browser fixtures, the E2E suites, the benchmarks. A car's unit shards compile the unit test
#                  projects, its build job the projects it touched; everywhere else the analyzer shards compile all.
#   analyzers      the gate script tests, the same build with the analyzers ON; no tests. CI runs it as the shards below.
#   analyzers-K    the analyzers of shard K's projects alone (scripts/lib/analyzer-shards.txt;
#                  -p:RaskAnalyzerShard=K, Directory.Build.targets): it builds only those projects, so
#                  their references compile with the analyzers off, and ends at once on a scoped run that
#                  reaches none of them. Shard 1 (every project the list does not name) also
#                  runs the gate script tests.
#                  Each shard prints its projects' analyzer seconds, which is what the list is dealt by.
#
# The shards split the analyzer build by project on 2026-11-03: one job with every analyzer on was the
# run's critical path (17 minutes of build against 6 with them off), and Rask.Site alone is about 45% of
# the analyzer time. Between them the shards analyse every project, and no rule is turned off.
#
# The tests had jobs of their own until 2026-11-03 (`tests`, `tests-1/2`, `tests-2/2`), and so did the
# formatter (`format`, `format-src`, `format-tests`), each rebuilding the solution the `build` job had
# just built: about 45% of a whole run's runner minutes went on building the same source again. Then, the
# same day, the analyzers went to a job of their own: they are most of a compile — SonarAnalyzer alone
# 585 of the 800 analyzer-seconds of a Rask.Site build — and the nightly waited for them. Restore at 1.0:
# one `build` job, analyzers on, ahead of the tests (contributing/ci.md, "Loosened until 1.0").
# With RASK_TEST_SCOPE=affected as well (a scoped CI run), the scope narrows what each part compiles.
unit_part="${RASK_UNIT_PART:-}"
shard_list="$root/scripts/lib/analyzer-shards.txt"
# The highest shard the list names: shards 1..N exist, one "analyzers K/N" job each in gates.yml.
shard_count="$(awk '!/^#/ && NF >= 2 && $2 > n { n = $2 } END { print n + 0 }' "$shard_list")"
[ "$shard_count" -ge 1 ] || shard_count=1
analyzer_shard=""
case "$unit_part" in
  analyzers-[1-9]|analyzers-[1-9][0-9]) analyzer_shard="${unit_part#analyzers-}" ;;
esac
# The unit-test shards, dealt by scripts/lib/unit-shards.txt as the analyzer shards are by theirs.
unit_list="$root/scripts/lib/unit-shards.txt"
unit_count="$(awk '!/^#/ && NF >= 2 && $2 > n { n = $2 } END { print n + 0 }' "$unit_list")"
[ "$unit_count" -ge 1 ] || unit_count=1
unit_shard=""
case "$unit_part" in
  unit-[1-9]|unit-[1-9][0-9]) unit_shard="${unit_part#unit-}" ;;
  # Several shards in one job, unit-2+3+4: a car's light shards, one runner for what is a minute of tests each.
  unit-[1-9]+*) unit_shard="${unit_part#unit-}"
    case "$unit_shard" in *[!0-9+]*|*++*|*+) unit_shard="" ;; esac ;;
esac
unit_shard_max=0
for n in ${unit_shard//+/ }; do [ "$n" -le "$unit_shard_max" ] || unit_shard_max="$n"; done
case "$unit_part" in
  ""|build|analyzers|checks|prebuild|reached) ;;
  *)
    if { [ -z "$analyzer_shard" ] || [ "$analyzer_shard" -gt "$shard_count" ]; } \
      && { [ -z "$unit_shard" ] || [ "$unit_shard_max" -gt "$unit_count" ]; }; then
      echo "run-unit-local: RASK_UNIT_PART must be build, prebuild, reached, analyzers, checks, analyzers-1..analyzers-$shard_count, unit-1..unit-$unit_count or several of those joined by + (unit-2+3+4), or unset — not '$unit_part'." >&2
      exit 1
    fi
    ;;
esac
# The parts that compile with the analyzers off: `build` and the unit shards.
analyzers_off=0
[ "$unit_part" != "build" ] && [ "$unit_part" != "prebuild" ] && [ "$unit_part" != "reached" ] && [ -z "$unit_shard" ] || analyzers_off=1
# Whether this part runs the gate script tests: a hand run, `analyzers` and shard 1 do; `build`, the unit
# shards and every other analyzer shard do not.
runs_checks=1
[ "$analyzers_off" = 0 ] || runs_checks=0
[ -z "$analyzer_shard" ] || [ "$analyzer_shard" = 1 ] || runs_checks=0
# The `gate scripts` job runs them (gates.yml): an analyzer shard whose analysis the result cache skips still has them run.
[ "${RASK_NO_CHECKS:-}" != "1" ] || runs_checks=0
# The analyzer parts run no tests; `build` runs no analyzers, gate script tests or tests; a unit
# shard runs its own test projects alone. An analyzer shard reports its analyzer seconds per project
# (-p:ReportAnalyzer, read back out of a binary log).
analyzer_flags=""
analyzer_binlog=""
[ "$analyzers_off" = 0 ] || analyzer_flags="-p:RunAnalyzers=false"
build_note=""
[ "$analyzers_off" = 0 ] || build_note="; analyzers off"
if [ -n "$analyzer_shard" ]; then
  analyzer_binlog="${TMPDIR:-/tmp}/rask-analyzers-$$.binlog"
  analyzer_flags="-p:RaskAnalyzerShard=$analyzer_shard -p:ReportAnalyzer=true -bl:$analyzer_binlog"
  build_note="; analyzers on for shard $analyzer_shard's projects only"
fi
# CHANGED-ONLY ANALYSIS (owner, 2026-12-10; Laravel Pint's --dirty): a car's one build job (RASK_UNIT_PART=prebuild
# with RASK_ANALYZE=changed) compiles every test project the car's unit shards test AND runs the analyzers on the
# projects the change touched — a file in a project's directory;
# every other project compiles with the analyzers off (warnings still errors). The train, main and a release keep
# the analyzer shards, every project analysed. Nothing else changes a project's analyzer findings but its own
# files, the rules (which never take this path: gates.yml keeps the shards then) and the analyzers themselves.
analyze_changed=0
analyze_list=""
if [ "$unit_part" = "prebuild" ] && [ "${RASK_ANALYZE:-}" = "changed" ]; then
  [ -n "${RASK_SCOPE_RANGE:-}" ] || { echo "run-unit-local: RASK_ANALYZE=changed needs RASK_SCOPE_RANGE (the change)." >&2; exit 1; }
  analyze_changed=1
  analyzers_off=0
  analyze_list="${TMPDIR:-/tmp}/rask-analyze-$$.txt"
  # shellcheck source=lib/format-scope.sh
  . "$root/scripts/lib/format-scope.sh"
  git diff --name-only --diff-filter=d "$RASK_SCOPE_RANGE" \
    | rask_format_owner <(rask_format_deal "$shard_list" "$root/Rask.slnx") | cut -f3 | grep . | LC_ALL=C sort -u >"$analyze_list" || true
  analyzer_binlog="${TMPDIR:-/tmp}/rask-analyzers-$$.binlog"
  # The project NAMES, one per line, for Directory.Build.targets (RaskAnalyzeOnly).
  analyze_names="${analyze_list%.txt}.names"
  sed 's#.*/##; s#\.csproj$##' "$analyze_list" >"$analyze_names"
  analyzer_flags="-p:RaskAnalyzeOnly=$analyze_names -p:ReportAnalyzer=true -bl:$analyzer_binlog"
  build_note="; analyzers on for the $(grep -c . "$analyze_list" || true) project(s) the change touched only"
  echo "==> Analyzers: the projects the change touched (the train analyses every project):"
  if [ -s "$analyze_list" ]; then sed 's/^/        /' "$analyze_list"; else echo "        none"; fi
fi

# A change that moves the rules themselves — scripts/lib/format-scope.sh says which do — moves every project's findings, so a
# scoped run analyses them all after all.
# shellcheck source=lib/format-scope.sh
. "$root/scripts/lib/format-scope.sh"
# Every solution project, its directory and its shard, for a shard's build.
format_deal="${TMPDIR:-/tmp}/rask-format-deal-$$.txt"
rask_format_deal "$shard_list" "$root/Rask.slnx" >"$format_deal"
rules_moved=""
if { [ "$unit_part" = "analyzers" ] || [ -n "$analyzer_shard" ] || [ "$analyze_changed" = 1 ]; } && [ "${RASK_FORMAT_SCOPE:-}" = "range" ] && [ -n "${RASK_SCOPE_RANGE:-}" ]; then
  # Every path, deletions too: a deleted .editorconfig changes the rules as much as an edited one.
  rules_moved="$(git diff --name-only "$RASK_SCOPE_RANGE" | rask_rules_moved)"
  if [ -n "$rules_moved" ] && [ -n "$scope_projects" ]; then
    echo "==> Scope: every project after all — $rules_moved changed, and with it the rules."
    scope_projects=""
  fi
fi

# A shard builds its own projects (the ones the scope reaches, on a scoped run) and nothing else: their
# references compile with the analyzers off, which they need anyway. A shard left with nothing to build has nothing to
# analyse.
shard_build=""
if [ -n "$analyzer_shard" ]; then
  # The solution's projects in this shard: listed with its number, or (shard 1) not listed at all.
  shard_build="$(rask_shard_projects "$format_deal" "$shard_list" "$analyzer_shard")"
  if [ -n "$scope_projects" ]; then
    # shellcheck disable=SC2086  # deliberate word split: the set is one project per word
    shard_build="$(printf '%s\n' "$shard_build" | grep -xF -f <(printf '%s\n' $scope_projects) || true)"
  fi
  if [ -z "$shard_build" ] && [ "$runs_checks" = 0 ]; then
    echo "==> Analyzers (shard $analyzer_shard of $shard_count): the change reaches none of its projects — nothing to analyse."
    rm -f "$format_deal"
    exit 0
  fi
  case "$shard_build" in
    "")  echo "==> Scope: analyzer shard $analyzer_shard of $shard_count — the change reaches none of its projects; nothing to build." ;;
    *)   echo "==> Scope: analyzer shard $analyzer_shard of $shard_count — $(printf '%s\n' "$shard_build" | grep -c .) project(s) built, its own analysed:"
         printf '        %s\n' "$shard_build" ;;
  esac
fi
rm -f "$format_deal"

# A test project dealt to unit shard 0 (scripts/lib/unit-shards.txt) is tested by the analyzer shard that builds
# it, from that build: a project that costs minutes to compile — Rask.Data.Tests took 9.5 with the analyzers off
# (ci run 46632121276) — was compiled twice, once by its analyzer shard and once more by its unit shard.
# Not when a unit shard is their home (RASK_UNIT_ZERO_HOME): an analysis the result cache skips leaves their tests
# to run, and that shard builds them (or takes their build, scripts/lib/build_cache.sh).
analyzer_tests=""
if [ -n "$analyzer_shard" ] && [ -n "$shard_build" ] && [ -z "${RASK_UNIT_ZERO_HOME:-}" ]; then
  # shellcheck disable=SC2086  # deliberate word split: the set is one project per word
  analyzer_tests="$(rask_format_deal "$unit_list" "$root/Rask.slnx" \
    | awk -F'\t' '$1 == 0 && $3 ~ /\.Tests\/[^\/]+\.csproj$/ && $3 !~ /\.E2E\.Tests\// { print $3 }' \
    | grep -xF -f <(printf '%s\n' $shard_build) || true)"
  [ -z "$analyzer_tests" ] || { echo "==> Tests run here, from this build (unit shard 0):"; printf '        %s\n' $analyzer_tests; }
fi

# A unit shard's test projects: listed with its number, or (shard 1) not listed at all; the end-to-end
# suites are no unit shard's. On a scoped run, only those the change reaches.
unit_tests=""
if [ -n "$unit_shard" ]; then
  # Where no analyzer shard runs (a car's changed-only analysis: gates.yml sets RASK_UNIT_ZERO_HOME=2), unit shard
  # 0's projects — tested by their analyzer shard otherwise — are tested by that unit shard, from the run's one build.
  # Only then: beside an analyzer shard that tests them, they would be compiled and run twice.
  zero_home="${RASK_UNIT_ZERO_HOME:-}"
  unit_tests="$(rask_format_deal "$unit_list" "$root/Rask.slnx" | awk -F'\t' -v shards="$unit_shard" -v zero="$zero_home" \
    'BEGIN { n = split(shards, s, "+"); for (i = 1; i <= n; i++) mine[s[i]] = 1 }
     (($1 in mine) || ($1 == 0 && (zero in mine))) && $3 ~ /\.Tests\/[^\/]+\.csproj$/ && $3 !~ /\.E2E\.Tests\// { print $3 }')"
  if [ -n "$scope_projects" ]; then
    # shellcheck disable=SC2086  # deliberate word split: the set is one project per word
    unit_tests="$(printf '%s\n' "$unit_tests" | grep -xF -f <(printf '%s\n' $scope_projects) || true)"
  fi
  # SUITES RUN IN TWO HALVES (scripts/lib/unit-splits.txt, unit_split.py): the shard the deal gives such a project runs
  # its first half (`<csproj>#1`), and the shard unit-splits.txt names its second (`<csproj>#2`) — where the change
  # reaches the project at all. From here to the test run a half is a run of its own (its result-cache key, its
  # coverage); the build is of the project, whichever half.
  unit_runs="$unit_tests"
  while IFS=$'\t' read -r split_name split_second; do
    [ -n "$split_name" ] || continue
    split_path="$(rask_format_deal "$unit_list" "$root/Rask.slnx" | awk -F'\t' -v n="$split_name" \
      '{ p = $3; sub(/.*\//, "", p) } p == n ".csproj" { print $3 }')"
    [ -n "$split_path" ] || { echo "run-unit-local: unit-splits.txt names $split_name, which Rask.slnx does not hold" >&2; exit 1; }
    # Both halves on this job (unit-2+5, or unit shard 0 at home on the second half's shard): one run of the whole.
    if [[ "+$unit_shard+" == *"+$split_second+"* ]] && ! printf '%s\n' $unit_runs | grep -qxF "$split_path" \
      && { [ -z "$scope_projects" ] || printf '%s\n' $scope_projects | grep -qxF "$split_path"; }; then
      unit_runs="$(printf '%s\n' $unit_runs "$split_path#2")"
    elif [[ "+$unit_shard+" != *"+$split_second+"* ]]; then
      unit_runs="$(printf '%s\n' $unit_runs | sed "s|^$split_path\$|$split_path#1|")"
    fi
  done < <(python3 "$root/scripts/lib/unit_split.py" halves)
  unit_runs="$(printf '%s\n' $unit_runs | grep . || true)"
  unit_tests="$(printf '%s\n' $unit_runs | sed 's/#.*//' | awk '!seen[$0]++')"
  if [ -z "$unit_tests" ]; then
    echo "==> Unit tests (shard $unit_shard of $unit_count): the change reaches none of its test projects — nothing to run."
    exit 0
  fi
  echo "==> Scope: unit shard $unit_shard of $unit_count — $(printf '%s\n' "$unit_tests" | grep -c .) test project(s), built with what they reference:"
  printf '        %s\n' "$unit_runs"
fi

# What the change reaches and neither a unit shard nor the build job of a car compiles.
if [ "$unit_part" = "reached" ]; then
  [ -n "${RASK_SCOPE_RANGE:-}" ] || { echo "run-unit-local: RASK_UNIT_PART=reached needs RASK_SCOPE_RANGE (the change)." >&2; exit 1; }
  reached_all="$(rask_format_deal "$unit_list" "$root/Rask.slnx" | cut -f3)"
  # shellcheck disable=SC2086  # deliberate word split: the set is one project per word
  [ -z "$scope_projects" ] || reached_all="$(printf '%s\n' "$reached_all" | grep -xF -f <(printf '%s\n' $scope_projects) || true)"
  reached_built="$(printf '%s\n' "$reached_all" | grep -E '\.Tests/[^/]+\.csproj$' | grep -vE '\.E2E\.Tests/' || true)
$(git diff --name-only --diff-filter=d "$RASK_SCOPE_RANGE" \
    | rask_format_owner <(rask_format_deal "$shard_list" "$root/Rask.slnx") | cut -f3)"
  # shellcheck disable=SC2086  # deliberate word split: one argument per project
  scope_projects="$(printf '%s\n' "$reached_all" | python3 "$root/scripts/lib/reached_unbuilt.py" "$root" $reached_built)"
  if [ -z "$scope_projects" ]; then
    echo "==> Reached projects: the unit shards and the build job compile every one — nothing to build."
    exit 0
  fi
  echo "==> Scope: $(printf '%s\n' "$scope_projects" | grep -c .) reached project(s) no other job of this run compiles:"
  printf '        %s\n' $scope_projects
fi

# THE TEST-RESULT CACHE (scripts/lib/test-cache.sh; contributing/ci.md, "The test-result cache"). A test
# project whose every input — its files and its references', the SDK, the runner image, the CI's own files —
# already passed in an earlier run is not built or run again where the policy lets a run skip (main, a train, a
# release); everywhere else its key is only remembered, for the marker its pass leaves. Off on a hand run.
# shellcheck source=lib/test-cache.sh
. "$root/scripts/lib/test-cache.sh"
if [ -n "$unit_shard" ] && rask_cache_on; then
  echo "==> Test-result cache: $RASK_CACHE"
  unit_runs="$(rask_cache_filter test "$unit_runs")"
  unit_tests="$(printf '%s\n' $unit_runs | sed 's/#.*//' | awk '!seen[$0]++')"
  if [ -z "$unit_tests" ]; then
    echo "==> Unit tests (shard $unit_shard of $unit_count): every test project's inputs already passed — nothing to run."
    exit 0
  fi
fi
# An analyzer shard is one key over every project dealt to it, the scope aside: its pass is a pass of all of them,
# recorded only by a run that analysed all of them. The suites it tests (unit shard 0) are skipped on their own keys.
shard_key=""
if [ -n "$analyzer_shard" ] && rask_cache_on; then
  shard_key="$(rask_cache_key "analyzers-$analyzer_shard" \
    "$(rask_shard_projects <(rask_format_deal "$shard_list" "$root/Rask.slnx") "$shard_list" "$analyzer_shard")")"
  [ -z "$analyzer_tests" ] || analyzer_tests="$(rask_cache_filter test "$analyzer_tests")"
  shard_hit="$(rask_cache_hit "$shard_key")"
  if [ -n "$shard_hit" ] && [ -z "$analyzer_tests" ]; then
    echo "==> Analyzers (shard $analyzer_shard of $shard_count) skipped: identical inputs passed in run $(cut -f1 <<<"$shard_hit") ($(cut -f2 <<<"$shard_hit"))"
    exit 0
  fi
fi

rask_phase "scope"

# RASK_UNIT_PLAN=1: decide the scope and stop, before anything needs the SDK. gates.yml's plan job asks each
# unit and analyzer shard this on a scoped run and drops the shards that answer with one of the "nothing to
# run/analyse" exits above, which would otherwise each hold a runner for a checkout and an SDK setup to say so.
if [ "${RASK_UNIT_PLAN:-}" = "1" ]; then
  echo "plan: this part has work"
  # The unit shards' test projects, for the run's one build of them (gates.yml, `build`).
  [ -z "$unit_shard" ] || printf 'plan: test %s\n' $unit_tests
  exit 0
fi

# Cheap and first: the gates' own shared logic. rask_build_failure_kind decides whether a red gate tells
# you your branch is broken or your machine is busy, and it is plain bash, so nothing else would catch a
# regression in it.
#
# Run CONCURRENTLY, with ONE exception below. They are independent bash scripts that stub `ps`/`pgrep`
# rather than touching the machine, and the slowest (machine-lane, 54 cases) sets the floor for all of
# them either way. `wait -n` is deliberately not used: it needs bash 4.3+, and macOS still ships bash
# 3.2 as /bin/bash, so this collects statuses by pid instead.
gate_tests_failed=0

# Which of them this change can reach. Each test is about the script it sits beside, so scripts/ and
# .githooks/ run all of them; a test whose subject lives elsewhere names it on a `# gate-inputs:` line
# (an ERE over repo-relative paths) -- the public-API prober's is src/Rask.Cache and the MSBuild
# imports. An unscoped or FULL run executes every one. This was the costliest step a narrow commit
# paid for: ~45 s, nearly all of it the prober's four builds, on changes that could not affect it.
#
# None in the `build` part or analyzer shards 2..N: shard 1 runs them, off the nightly's way.
rask_gate_test_applies() {
  [ "$runs_checks" = 1 ] || return 1
  [ -z "$scope_projects" ] && return 0
  inputs="$(sed -n 's/^# gate-inputs: //p' "$1" | head -1)"
  printf '%s\n' "$scope_changed" | grep -E "^(scripts/|\.githooks/)${inputs:+|$inputs}" >/dev/null
}

# The exception, and the reason the blanket "no shared state" this comment used to claim is not true:
# public-api-gate proves the analyzer by writing src/Rask.Cache/__PublicApiGateProbe.cs into the REAL
# worktree and briefly moving that project's PublicAPI baselines aside (it restores both on exit, so
# nothing is left behind). attribution-guard ends by asserting the working tree is exactly where it
# was. Run concurrently, the guard sees the prober's mutations and fails with "a git env var leaked
# into the temp repo" — naming a cause that is not the one, on a run where nothing is wrong.
#
# It is the GUARD that runs alone rather than the prober: the guard is pure bash and costs about a
# second, while the prober is four builds of Rask.Cache and is precisely what the concurrency is for.
serial_test="scripts/tests/attribution-guard.test.sh"
if [ -e "$serial_test" ] && rask_gate_test_applies "$serial_test"; then
  echo "==> Gate script test (alone: it asserts the working tree is untouched)"
  serial_log="${TMPDIR:-/tmp}/rask-gate-test-$$-attribution-guard.log"
  if bash "$serial_test" >"$serial_log" 2>&1; then
    cat "$serial_log"
  else
    cat "$serial_log" >&2
    echo "run-unit-local: gate script test FAILED: $serial_test" >&2
    gate_tests_failed=1
  fi
fi

if [ "$runs_checks" = 0 ]; then
  echo "==> Gate script tests: not in the $unit_part part — analyzer shard 1 runs them."
else
  echo "==> Gate script tests (concurrent)"
fi
gate_test_pids=""
gate_test_names=""
for t in scripts/tests/*.test.sh; do
  [ -e "$t" ] || continue
  if [ "$t" = "$serial_test" ]; then continue; fi   # already run, alone, above
  if ! rask_gate_test_applies "$t"; then
    [ "$runs_checks" = 0 ] || echo "    skipped $t -- nothing it covers changed"
    continue
  fi
  bash "$t" >"${TMPDIR:-/tmp}/rask-gate-test-$$-$(basename "$t" .test.sh).log" 2>&1 &
  gate_test_pids="$gate_test_pids $!"
  gate_test_names="$gate_test_names $t"
done

# shellcheck disable=SC2086  # deliberate word split: the names line up with the pids collected above
set -- $gate_test_names
for pid in $gate_test_pids; do
  gate_test_name="$1"; shift
  gate_test_log="${TMPDIR:-/tmp}/rask-gate-test-$$-$(basename "$gate_test_name" .test.sh).log"
  # Output is printed either way. A gate test that passes silently is one nobody notices has stopped
  # asserting anything, which is the failure this repository keeps paying for.
  if wait "$pid"; then
    cat "$gate_test_log"
  else
    cat "$gate_test_log" >&2
    echo "run-unit-local: gate script test FAILED: $gate_test_name" >&2
    gate_tests_failed=1
  fi
  rm -f "$gate_test_log"
done
rask_phase "gate script tests"
[ "$gate_tests_failed" -eq 0 ] || exit 1

# `checks`: the gate script tests alone — the job a change to the CI's own scripts and workflows gets, and
# nothing else (scripts/lib/affected_gates.py, "scripts"): it builds nothing.
if [ "$unit_part" = "checks" ]; then
  echo "==> Gate script tests passed (RASK_UNIT_PART=checks: nothing is built)."
  exit 0
fi

# A coverage run (RASK_COVERAGE=1: the unit shards in CI) compiles the real source paths into the PDBs rather than
# CI's deterministic /_/ root, so coverlet finds the files it maps lines to (tests/Directory.Build.props already
# keeps them for the test projects; this is the src/ half). Nothing else reads the paths of a unit build.
coverage_flags=""
[ "${RASK_COVERAGE:-}" != "1" ] || coverage_flags="-p:DeterministicSourcePaths=false"

# A shard builds the set it chose above.
skip_build=0
if [ -n "$analyzer_shard" ]; then
  case "$shard_build" in
    "") skip_build=1 ;;
    *) scope_projects="$shard_build" ;;
  esac
fi
[ -z "$unit_shard" ] || scope_projects="$unit_tests"
# BUILD ONCE PER RUN: gates.yml's `build` job runs this part over every test project the run's unit shards test
# (RASK_PREBUILD_PROJECTS), with exactly a unit shard's properties, and hands the outputs to each of them.
if [ "$unit_part" = "prebuild" ]; then
  scope_projects="$(printf '%s\n' ${RASK_PREBUILD_PROJECTS:-} | grep . || true)"
  if [ "$analyze_changed" = 1 ] && [ -n "$rules_moved" ]; then
    echo "run-unit-local: RASK_ANALYZE=changed, but $rules_moved changed, and with it the rules: every project needs its analyzers. gates.yml keeps the analyzer shards for such a change." >&2
    exit 1
  fi
  if [ "$analyze_changed" = 1 ]; then
    # The test projects, and the projects it analyses.
    scope_projects="$(printf '%s\n' "$scope_projects" "$(cat "$analyze_list")" | grep . | LC_ALL=C sort -u || true)"
    if [ -z "$scope_projects" ]; then
      echo "==> Nothing to build: the change touched no project and reaches no test."
    fi
  fi
  [ -n "$scope_projects" ] || [ "$analyze_changed" = 1 ] || { echo "run-unit-local: RASK_UNIT_PART=prebuild needs RASK_PREBUILD_PROJECTS." >&2; exit 1; }
  [ -n "$scope_projects" ] || skip_build=1
fi
# A unit shard whose every test project the `build` job compiled (scripts/lib/unit_build.py restore verified the
# outputs against this checkout's own key, file by file) compiles nothing: a restore, then the tests, --no-build.
# Anything missing, and it builds them itself as it always did.
if [ -n "$unit_shard" ] && [ "${RASK_PREBUILT:-}" = "1" ]; then
  prebuilt_ok=1
  for tp in $unit_tests; do
    stem="$(basename "$tp" .csproj)"
    if ! grep -qxF "$tp" <<<"$(printf '%s\n' ${RASK_PREBUILT_PROJECTS:-})" \
      || ! compgen -G "$root/$(dirname "$tp")/bin/Release/*/$stem.dll" >/dev/null; then
      echo "==> Prebuilt outputs: $tp is not among them — building this shard's projects here."
      prebuilt_ok=0
      break
    fi
  done
  [ "$prebuilt_ok" = 0 ] || skip_build=2
fi

if [ "$skip_build" = 1 ]; then
  echo "==> Build: none — this shard has no project the change reaches."
elif [ "$skip_build" = 2 ] && printf '%s\n' "$unit_tests" | python3 "$root/scripts/lib/unit_build.py" assets "$root" -; then
  # The pack holds each test project's obj/ as the build's restore wrote it, and the NuGet cache every package it names:
  # a restore here would change nothing, and evaluating the projects for it was 5-11 s of every unit shard (2026-12-20).
  echo "==> Build: none — the run's build job compiled these (verified), and their restore is the pack's (every package in place)."
elif [ "$skip_build" = 2 ]; then
  echo "==> Build: none — the run's build job compiled these (verified); restoring their packages only."
  prebuilt_proj="${TMPDIR:-/tmp}/rask-prebuilt-$$.proj"
  {
    echo '<Project DefaultTargets="Restore">'
    echo '  <ItemGroup>'
    printf '%s\n' $unit_tests | while read -r p; do
      [ -n "$p" ] && echo "    <ScopedProject Include=\"$root/$p\" />"
    done
    echo '  </ItemGroup>'
    echo '  <Target Name="Restore">'
    echo '    <MSBuild Projects="@(ScopedProject)" Targets="Restore" Properties="MSBuildRestoreSessionId=$([System.Guid]::NewGuid())" />'
    echo '  </Target>'
    echo '</Project>'
  } >"$prebuilt_proj"
  # shellcheck disable=SC2086  # deliberate word split: the same properties as the build, so the assets match
  dotnet msbuild "$prebuilt_proj" -t:Restore -m:"$lane_slots" -p:Configuration=Release \
    -p:RaskWasm=false -p:WasmBuildNative=false -p:MinVerSkip=true -p:RaskSpaBuild=false $analyzer_flags $coverage_flags
  rm -f "$prebuilt_proj"
elif [ -n "$scope_projects" ]; then
  # ONE MSBuild invocation over the affected set, not a loop of `dotnet build` per project. The set
  # has edges inside it, and two concurrent builds of a project that both depend on a third race on
  # that third one's obj/ and bin/. The traversal file lives in TMPDIR precisely so it does NOT pick
  # up the repo's Directory.Build.props — each csproj still imports its own chain from its own
  # location, which is the only chain that should apply to it.
  scope_proj="${TMPDIR:-/tmp}/rask-affected-$$.proj"
  # Tests read build products of projects they do not reference: Rask.Core.Tests reads the WASM
  # runtime bundle, src/Rask.Wasm/Browser/rask.wasm.js, which only Rask.Wasm's browser build writes.
  # A change that reaches the tests and not Rask.Wasm (one to Rask.Server, say) would build no bundle
  # on a fresh runner, so whenever a test project is in the set, Rask.Wasm is too.
  scope_build="$scope_projects"
  # A here-string, not `printf | grep -q`: under pipefail grep -q's early exit kills printf with SIGPIPE.
  # shellcheck disable=SC2086  # deliberate word split: the set is one project per word
  if grep -qE '\.Tests/[^/]+\.csproj$' <<<"$(printf '%s\n' $scope_projects)"; then
    scope_build="$(printf '%s\n' $scope_projects src/Rask.Wasm/Rask.Wasm.csproj | LC_ALL=C sort -u)"
  fi
  {
    echo '<Project DefaultTargets="Build">'
    echo '  <ItemGroup>'
    printf '%s\n' $scope_build | while read -r p; do
      [ -n "$p" ] && echo "    <ScopedProject Include=\"$root/$p\" />"
    done
    echo '  </ItemGroup>'
    echo '  <Target Name="Build">'
    # The session id is what `dotnet build -restore` passes too. Without a global property that differs,
    # Build reuses the evaluation Restore made BEFORE it wrote the NuGet imports, so a never-restored test
    # project (any fresh worktree) builds without Microsoft.NET.Test.Sdk's targets: no runtimeconfig, no
    # testhost, and the run aborts with "Could not find testhost". Measured: 22 files out -> 81.
    echo '    <MSBuild Projects="@(ScopedProject)" Targets="Restore" Properties="MSBuildRestoreSessionId=$([System.Guid]::NewGuid())" />'
    echo '    <MSBuild Projects="@(ScopedProject)" Targets="Build" BuildInParallel="true" />'
    echo '  </Target>'
    echo '</Project>'
  } >"$scope_proj"

  echo "==> Build (Release; affected projects only$build_note)"
  # shellcheck disable=SC2086  # deliberate word split: no flag at all when the analyzers run
  dotnet build "$scope_proj" -c Release -m:"$lane_slots" \
    -p:RaskWasm=false -p:WasmBuildNative=false -p:MinVerSkip=true \
    -p:RaskSpaBuild=false $analyzer_flags $coverage_flags
  rm -f "$scope_proj"
else

echo "==> Build once (Release; no WASM bundle$build_note)"
# -m:$lane_slots is the lever that actually bounds this gate. Left at MSBuild's default it takes every
# logical core, and three of these running from three worktrees is how the machine reached 35 worker
# nodes on 14 cores, load average 98, 0.0% idle -- at which point every timing-sensitive test in all
# three runs was untrustworthy. This was the only gate in the repo without an -m cap; the others all
# pass -m:1.
# RaskWasm / RaskSpaBuild off: this gate runs UNIT tests, and not one of them needs a published
# WebAssembly bundle — the browser E2E gate publishes those. The gate's real cost is the test run.
# shellcheck disable=SC2086  # deliberate word split: no flag at all when the analyzers run
dotnet build Rask.slnx -c Release -m:"$lane_slots" \
  -p:RaskWasm=false -p:WasmBuildNative=false -p:MinVerSkip=true \
  -p:RaskSpaBuild=false $analyzer_flags

fi
rask_phase "build (Release)"
# THE BUILD CACHE (scripts/lib/build_cache.sh): a unit shard that compiled its projects shares what the build wrote, for
# a later run of the very same inputs — packed here, before a test writes anything; gates.yml uploads it.
if [ -n "$unit_shard" ] && [ "$skip_build" = 0 ] && [ -n "$scope_projects" ] && [ -n "${RASK_BUILD_PACK:-}" ]; then
  echo "==> Sharing the build (scripts/lib/build_cache.sh pack)"
  "$root/scripts/lib/build_cache.sh" pack "$RASK_BUILD_PACK" || echo "    (not shared: a later run builds these again)"
  rask_phase "build shared"
fi
if [ "$unit_part" = "reached" ]; then
  echo "==> Every project the change reaches compiles (RASK_UNIT_PART=reached): no tests here."
  exit 0
fi
if [ "$unit_part" = "prebuild" ] && [ "$analyze_changed" = 0 ]; then
  echo "==> Built for the run's unit shards (RASK_UNIT_PART=prebuild): no tests here."
  exit 0
fi

# What each analysed project cost, out of the shard's binary log replayed at the verbosity that carries
# the compiler's -p:ReportAnalyzer table: scripts/lib/analyzer-shards.txt is dealt by these numbers.
if [ -n "$analyzer_binlog" ] && [ -f "$analyzer_binlog" ]; then
  if [ "$analyze_changed" = 1 ]; then
    echo "==> Analyzer seconds per project, the projects the change touched"
  else
    echo "==> Analyzer seconds per project, shard $analyzer_shard of $shard_count (re-deal scripts/lib/analyzer-shards.txt by these)"
  fi
  analyzer_log="${analyzer_binlog%.binlog}.log"
  if dotnet msbuild "$analyzer_binlog" -noconlog "-flp:logfile=$analyzer_log;verbosity=detailed;performancesummary" >/dev/null; then
    python3 "$root/scripts/lib/analyzer_report.py" "$analyzer_log" || true
    # Where the build's own time went, by target and task: a compile that is long for reasons no analyzer or
    # generator explains (Rask.Data.Tests: 6.7 s of generators, ten minutes of build) shows up here.
    echo "==> The build's slowest targets and tasks, summed over projects (MSBuild performance summary)"
    awk '/Target Performance Summary:/ { kind = "target"; next } /Task Performance Summary:/ { kind = "task"; next }
         kind != "" && $2 == "ms" { printf "%10d ms  %-6s %s\n", $1, kind, $3 }' "$analyzer_log" \
      | sort -rn | head -12 || true
  else
    echo "    (the binary log did not replay; no report)"
  fi
  rm -f "$analyzer_binlog" "$analyzer_log"
  rask_phase "analyzer report"
fi

# The generated TypeScript is compiled by tsgo, which the test fetches itself as a checksum-verified
# binary at a pinned version, cached per user. So the type CHECK needs no node and always runs. Nothing
# to exclude any more: it used to be skipped when npx was absent, and a check whose first question is
# "is the tooling here?" is one that eventually answers no and stops running — which is how a generator
# emitting malformed TypeScript would ship green.
tsc_filter=""

echo "==> Unit & integration tests (excludes the browser E2E)"
# Every run below goes through rask_dotnet_test, which also reads the TRX files back and fails a run
# whose host died or that reported fewer tests than xUnit discovered — a crashed host still prints
# `Passed!` for the tests it reached (#1308).
# shellcheck source=lib/dotnet-test.sh
. "$root/scripts/lib/dotnet-test.sh"

# --blame-crash, which rask_dotnet_test passes: when a test host dies below the managed layer, the run
# reports "Test host process crashed" with no exception, no stack and not even the name of the test
# that was running — and since the solution runs ~40 assemblies at once, the last lines of console output belong to whichever OTHER
# assembly happened to be writing, which is how #769 spent an investigation on Rask.Server.Tests over a
# crash in an assembly that reported more tests than Rask.Server.Tests has. Blame writes a per-host
# sequence file naming the test in flight and collects a dump, so the next occurrence is diagnosable
# instead of merely observed. It costs nothing on a green run.
set +e
# The FULL slot count, not half of it. The halving assumed (assemblies in flight) x (2 threads each)
# would square the budget; measured back-to-back on this 14-core box, that reasoning cost more than it
# saved — the same suite runs in 284s at -m:4 and 128s at -m:8, a 2.2x difference on the phase that is
# about two thirds of a warm gate.
#
# The oversubscription the halving feared is real but bounded: xUnit threads are mostly blocked on I/O
# and on each other, not saturating a core apiece. Checked for the failure mode that would matter —
# timing-sensitive tests going red under load is this repository's most expensive kind of noise — with
# repeat full runs at the higher count, both green.
#
# If timing flakes do start tracking this, halve it back rather than chasing the individual tests: a
# suite that only passes at low parallelism is telling you something, and it is cheaper to believe it.
test_slots="$lane_slots"
[ "$test_slots" -lt 1 ] && test_slots=1

# It stays `dotnet test Rask.slnx`, and NOT the 51 built DLLs handed to one vstest run. That looks like
# the obvious next saving — the browser gate already invokes its assembly directly, and a solution run
# re-evaluates 105 projects to discover 51 test assemblies — so here is the measurement, to stop it
# being tried a third time.
#
# It is SLOWER: 146s for the DLL list against 129s for the solution, same 51 assemblies, same box,
# back to back. MSBuild running eight test projects in parallel, each in its own testhost, beats one
# vstest process scheduling 51 assemblies at RunConfiguration.MaxCpuCount=8.
#
# And it is WRONG, which matters more. `MetadataUpdater.IsSupported` is a per-PROCESS feature switch
# read from the assembly's own runtimeconfig.json, and two projects set MetadataUpdaterSupport=true
# precisely because the SDK turns it off in Release — tests/Rask.Server.HotReload.Tests and
# tests/Rask.Wasm.Tests. A solution run gives each project its own testhost and so its own
# runtimeconfig; one vstest invocation over many DLLs shares testhosts, and the switch then belongs to
# whichever assembly booted the host. Six hot-reload tests failed, including the two named
# `The_feature_switch_is_on_in_this_assembly` — guards that exist so those files cannot pass vacuously
# with the switch off. They did their job on this experiment.

if [ -n "$unit_part" ] && [ -z "$unit_shard" ] && [ -z "$analyzer_tests" ]; then
  echo "==> Tests: not in the $unit_part part — the unit K/N jobs run them."
  unit_status=0
elif [ -n "$scope_projects" ]; then
  # The affected TEST projects, handed to the same traversal shape as the build. VSTest is invoked
  # per project so each assembly keeps its own testhost and therefore its own runtimeconfig.json —
  # the MetadataUpdaterSupport point above applies here exactly as it does to the solution run, so
  # this must never collapse into one vstest invocation over several DLLs.
  # `*.Tests` selects the test projects; `*.E2E.Tests` is then taken back out, because that suffix
  # matches BOTH and an end-to-end suite is not part of a commit-time gate. The benchmarks need no
  # exclusion of their own — tests/Rask.Benchmarks* does not end in `.Tests` at all.
  scope_tests="$(printf '%s\n' $scope_projects | grep -E '\.Tests/[^/]+\.csproj$' | grep -v '\.E2E\.Tests/' || true)"
  # An analyzer shard runs only the test projects dealt to it (unit shard 0, above); the rest are the unit shards'.
  [ -z "$analyzer_tests" ] || scope_tests="$analyzer_tests"
  # A unit shard runs its runs: a project, or one half of a project run in two (above).
  [ -z "$unit_shard" ] || scope_tests="$unit_runs"

  if [ -z "$scope_tests" ]; then
    echo "==> No test project is reachable from the staged change — nothing to run."
    unit_status=0
  else
    echo "==> Unit & integration tests ($(printf '%s\n' "$scope_tests" | grep -c .) affected assembly/assemblies)"
    unit_status=0

    # A project that already passed on a tree nothing has reached it from since is not run again.
    # A second scoped run minutes later on the same tree would otherwise repeat the first in full.
    # scripts/lib/gate_stamps.py asks the scoper, so "reached" means exactly what it means for
    # the scope above; anything it cannot narrow is run. RASK_GATE_REUSE=0 runs everything.
    gate_tree=""
    gate_salt="$(dotnet --version 2>/dev/null)|Release"
    if [ "${RASK_GATE_REUSE:-1}" != "0" ]; then
      gate_tree="$(python3 "$root/scripts/lib/gate_stamps.py" tree "$root" 2>/dev/null || true)"
    fi
    if [ -n "$gate_tree" ]; then
      scope_reused="$(printf '%s\n' $scope_tests | grep -v '#' | python3 "$root/scripts/lib/gate_stamps.py" reuse "$root" "$gate_tree" "$gate_salt" || true)"
      if [ -n "$scope_reused" ]; then
        echo "==> Reused $(printf '%s\n' "$scope_reused" | grep -c .) pass(es) recorded on an unchanged tree (RASK_GATE_REUSE=0 to run them):"
        printf '        %s\n' $scope_reused
        scope_tests="$(printf '%s\n' $scope_tests | grep -vxF "$scope_reused" || true)"
      fi
    fi

    # All at once, and safe to be: --no-build means nothing here writes to bin/ or obj/, so the only
    # thing these share is the machine. Each
    # keeps its own `dotnet test` and so its own testhost and runtimeconfig — see the
    # MetadataUpdaterSupport note above.
    scope_pids=()
    scope_logs=()
    scope_ran=()
    for tp in $scope_tests; do
      scope_log="${TMPDIR:-/tmp}/rask-scoped-test-$$-$(basename "$(dirname "$tp")").log"

      (
        test_began=$SECONDS
        test_exit=0
        tp_proj="${tp%%#*}"
        tp_name="$(basename "$tp_proj" .csproj)"
        tp_split=()
        tp_filter=()
        if [ "$tp" != "$tp_proj" ]; then
          tp_half="${tp#*#}"
          tp_dll="$(compgen -G "$root/$(dirname "$tp_proj")/bin/Release/*/$tp_name.dll" | head -1 || true)"
          tp_split=(--split "$tp_name" "$tp_half" "$tp_dll")
          tp_filter=(--filter "$(python3 "$root/scripts/lib/unit_split.py" filter "$tp_name" "$tp_half")")
          echo "==> $tp_name, half $tp_half of 2 (scripts/lib/unit-splits.txt)"
        fi
        rask_dotnet_test "$root/artifacts/test-results/$tp_name" ${tp_split[@]+"${tp_split[@]}"} -- \
          "$root/$tp_proj" -c Release --no-build -m:1 ${tp_filter[@]+"${tp_filter[@]}"} || test_exit=$?
        echo "$((SECONDS - test_began))" >"$scope_log.secs"
        exit "$test_exit"
      ) >"$scope_log" 2>&1 &
      scope_pids+=("$!")
      scope_logs+=("$scope_log")
      scope_ran+=("$tp")
    done

    # Output is captured per assembly and replayed whole as each one ENDS, rather than interleaved.
    # FAIL FAST: the first assembly that fails stops the others (their test_watch.py ends each tree), and
    # the tail of each stopped one's log is shown — a [Long Running Test] line there names what it was
    # still running. RASK_TEST_FAIL_FAST=0 lets every assembly finish (scripts/lib/dotnet-test.sh).
    scope_passed=""
    scope_done=()
    scope_left=${#scope_pids[@]}
    scope_stopped=""
    while [ "$scope_left" -gt 0 ]; do
      for i in "${!scope_pids[@]}"; do
        [ -z "${scope_done[$i]:-}" ] || continue
        [ -n "$scope_stopped" ] || ! kill -0 "${scope_pids[$i]}" 2>/dev/null || continue
        scope_done[i]=1
        scope_left=$((scope_left - 1))
        tp="${scope_ran[$i]}"
        scope_log="${scope_logs[$i]}"
        scope_name="$(basename "$(dirname "$tp")")"
        [ "$tp" = "${tp%%#*}" ] || scope_name="$scope_name (half ${tp#*#})"
        if [ -n "$scope_stopped" ] && kill -0 "${scope_pids[$i]}" 2>/dev/null; then
          pkill -TERM -P "${scope_pids[$i]}" 2>/dev/null
          wait "${scope_pids[$i]}" 2>/dev/null
          echo "==> $scope_name: stopped after $scope_stopped failed. The tail of its log:"
          tail -n 40 "$scope_log"
        elif wait "${scope_pids[$i]}"; then
          scope_passed="$scope_passed $tp"
          cat "$scope_log"
        else
          unit_status=$?
          cat "$scope_log"
          [ "${RASK_TEST_FAIL_FAST:-1}" = "0" ] || scope_stopped="$scope_name"
        fi
        rask_alongside "$(cat "$scope_log.secs" 2>/dev/null || echo 0)" "$scope_name"
        rm -f "$scope_log" "$scope_log.secs"
      done
      [ "$scope_left" -eq 0 ] || [ -n "$scope_stopped" ] || sleep 1
    done

    if [ -n "$gate_tree" ] && [ -n "$scope_passed" ]; then
      # shellcheck disable=SC2086
      printf '%s\n' $scope_passed | { grep -v '#' || true; } | python3 "$root/scripts/lib/gate_stamps.py" record "$root" "$gate_tree" "$gate_salt"
    fi

    # The test-result cache: a marker for each suite that PASSED, and beside it the suite's own coverage, which a
    # run that skips it counts instead (gates.yml uploads artifacts/coverage-pass/ as `testcov-<part>`, then saves
    # the markers). A failed or stopped suite leaves nothing.
    # Each suite's coverage is read side by side (one Cobertura file each, a second or more of XML apiece: unit 4's
    # seven read one after another were 10 s of the run's last gate, ci run 50499863327); the markers are then written
    # in the suites' order, each only if its coverage was written.
    pass_dir="$(mktemp -d)"
    pass_pids=()
    n=0
    for tp in $scope_passed; do
      n=$((n + 1))
      pass_key="$(rask_cache_key_of "$tp")"
      [ -n "$pass_key" ] || continue
      if [ "${RASK_COVERAGE:-}" = "1" ]; then
        ( python3 "$root/scripts/lib/coverage.py" shard "$root/artifacts/test-results" \
            "$root/artifacts/coverage-pass/$pass_key.json" --part "$unit_part" --project "$(basename "$(dirname "$tp")")" \
            >/dev/null && printf '%s\n' "$pass_key" >"$pass_dir/$n" ) &
        pass_pids+=("$!")
      else
        printf '%s\n' "$pass_key" >"$pass_dir/$n"
      fi
    done
    for pid in ${pass_pids[@]+"${pass_pids[@]}"}; do wait "$pid" || true; done
    for i in $(seq 1 "$n"); do
      [ ! -s "$pass_dir/$i" ] || rask_cache_record "$(cat "$pass_dir/$i")"
    done
    rm -rf "$pass_dir"
  fi
else
  # Excluded by the PROJECT-SHAPED suffix, not by one suite's name. Every end-to-end suite lives in a
  # `*.E2E.Tests` project and therefore a `*.E2E.Tests.*` namespace, so this one pattern covers all of
  # them — Rask.Site.E2E.Tests, Rask.Cli.E2E.Tests — and covers the next one without anybody
  # remembering to widen it. Naming a single suite here is how a newly-added E2E project silently
  # starts running inside the unit gate — which once cost it 14.9s of `dotnet publish` on every commit.
  # Every test of an end-to-end assembly is filtered out here on purpose, so those alone are exempt from
  # the verdict's "every discovered test ran" count; they keep its crash and outcome checks.
  unit_status=0
  rask_dotnet_test "$root/artifacts/test-results/all" --count-exempt '\.E2E\.Tests$' -- \
    Rask.slnx -c Release --no-build -m:"$test_slots" \
    --filter "FullyQualifiedName!~.E2E.Tests.$tsc_filter" || unit_status=$?
fi
rask_phase "tests"

# The shard's coverage, out of the Cobertura files its run just wrote beside the TRX (scripts/lib/coverage.py):
# its table in the job summary, and artifacts/coverage/<part>.json for the coverage job to merge across shards
# and hold against the floor — a unit shard's, and an analyzer shard's that runs unit shard 0's projects
# (Rask.Data.Tests). Only on a green run — a red one is cancelling the run anyway.
if [ "${RASK_COVERAGE:-}" = "1" ] && { [ -n "$unit_shard" ] || [ -n "$analyzer_tests" ]; } \
  && [ "$unit_status" -eq 0 ] && [ -d "$root/artifacts/test-results" ]; then
  python3 "$root/scripts/lib/coverage.py" shard "$root/artifacts/test-results" "$root/artifacts/coverage/$unit_part.json" \
    --part "$unit_part" || unit_status=$?
  rask_phase "coverage"
fi

set -e

# The same hint the browser gate prints, for the same reason. This suite has WebSocket and timing
# tests of its own, and #850 records one being blamed for a change that could not have caused it —
# the real cause was a browser gate holding the machine while this ran.
if [ "$unit_status" -ne 0 ]; then
  # shellcheck source=lib/e2e-concurrency.sh
  . "$root/scripts/lib/e2e-concurrency.sh"
  browser_gates="$(rask_other_e2e_runs | tr '\n' ' ')"

  if [ -n "${browser_gates// /}" ]; then
    {
      echo
      echo "run-unit-local: a browser E2E gate was running on this machine during this run."
      for pid in $browser_gates; do
        elapsed="$(ps -o etime= -p "$pid" 2>/dev/null | tr -d ' ')"
        cmd="$(ps -o command= -p "$pid" 2>/dev/null | cut -c1-120)"
        [ -n "$elapsed" ] && echo "                pid $pid, running for ${elapsed}: $cmd"
      done
      echo
      echo "             Re-run alone before investigating. A timing-sensitive failure here under a"
      echo "             live browser suite has already cost one investigation into a test the change"
      echo "             under review could not reach."
    } >&2
  fi

  exit "$unit_status"
fi

# By hand alone: in CI the `format` gate runs it once for the whole run.
if [ -z "$unit_part" ]; then
  echo "==> Formatting check (every file)"
  dotnet run scripts/format.cs || { echo "run-unit-local: fix it with 'dotnet run scripts/format.cs -- --fix'." >&2; exit 1; }
  rask_phase "formatting check"
fi

# An analyzer shard that analysed every project dealt to it, and passed: its marker.
if [ -n "$shard_key" ]; then
  shard_dealt="$(rask_shard_projects <(rask_format_deal "$shard_list" "$root/Rask.slnx") "$shard_list" "$analyzer_shard" | LC_ALL=C sort -u)"
  if [ -n "$shard_dealt" ] && [ -z "$(LC_ALL=C comm -23 <(printf '%s\n' "$shard_dealt") <(printf '%s\n' $shard_build | LC_ALL=C sort -u))" ]; then
    rask_cache_record "$shard_key"
  fi
fi

echo "==> Format + unit gate passed."
