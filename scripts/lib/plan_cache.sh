#!/usr/bin/env bash
# gates.yml's plan, second step: what the test-result cache takes off the plan, and the run's one unit build.
# docs/development-workflow.md, "The test-result cache".
#
# Reads the gates the first step picked (GATES, SITE_GATES, MODE, RANGE, COVERAGE) and the policy
# (CACHE: skip | record, scripts/lib/test_cache.py policy), and writes to $GITHUB_OUTPUT:
#
#   gates          the gates outside the unit shards still to run (a gate whose inputs passed is dropped)
#   unit_gates     the unit shards still to run — a job of their own, `unit-gate`, which waits for `build`
#   site_gates     the browser shards still to run (none left, and the site is not published)
#   build          the test projects the unit shards will test: `build` compiles them once for all of them
#                  (empty unless RASK_UNIT_BUILD_ONCE=1: each shard builds its own, for the wall time)
#   coverage       false also when the coverage gate's whole input — the tree — already passed it
#   cached_coverage true when a skipped suite's coverage was restored (the coverage job merges it)
#   coverage_job   false when the gate scripts job merges the coverage instead (its gate carries coverage_after)
#   hits           "<key> <run> <sha>" of every suite skipped, for the shards (RASK_CACHE_HITS)
#
# Where the policy skips (main, a train, a release):
#   - a unit shard's test projects are skipped one by one (run-unit-local.sh, RASK_UNIT_PLAN=1, asking GitHub);
#     a shard left with none is not started, and each skipped suite's coverage is restored here;
#   - an analyzer shard is skipped whole when every project dealt to it passed with these inputs;
#   - every other gate (browser shards, benchmarks, CLI, templates, providers, the release gates) is one key over
#     the whole tree: skipped only when the very same tree passed it, under the same SDK and runner image;
#   - the coverage gate likewise, on the tree.
# Each skip says so: "skipped: identical inputs passed in run <id> (<sha>)".
#
# Usage:  GATES=… SITE_GATES=… MODE=… RANGE=… COVERAGE=… CACHE=… scripts/lib/plan_cache.sh
#         (needs RUNNER_TEMP or TMPDIR; with CACHE=skip, gh, GH_TOKEN and GITHUB_REPOSITORY)
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
lib="$root/scripts/lib"
dir="${RUNNER_TEMP:-${TMPDIR:-/tmp}}/rask-cache"
mkdir -p "$dir"
: >"$dir/hits.tsv"
cache="${CACHE:-record}"
summary="${GITHUB_STEP_SUMMARY:-/dev/null}"
skipped_rows=""

say_skip() {  # <gate or suite> <run> <sha>
  echo "$1 skipped: identical inputs passed in run $2 ($3)"
  skipped_rows="$skipped_rows| $1 | [$2](${GITHUB_SERVER_URL:-https://github.com}/${GITHUB_REPOSITORY:-}/actions/runs/$2) | \`${3:0:12}\` |
"
}

# tree_hit <kind> <flavour> -> "<run>\t<sha>" when the whole tree passed it
tree_hit() {
  local key
  [ "$cache" = "skip" ] || return 0
  key="$(python3 "$lib/test_cache.py" tree "$root" --kind "$1" --flavour "$2")"
  printf '%s\n' "$key" | python3 "$lib/test_cache.py" lookup | awk -F'\t' '{ print $2 "\t" $3; exit }'
}

unit_env=(RASK_UNIT_PLAN=1 RASK_NO_CHECKS=1 RASK_UNIT_ZERO_HOME=5 RASK_FORMAT_SCOPE=range RASK_SCOPE_RANGE="${RANGE:-}" RASK_CACHE_DIR="$dir" RASK_CACHE_LOOKUP=api)
[ "${MODE:-full}" != "scoped" ] || unit_env+=(RASK_TEST_SCOPE=affected)
[ "$cache" != "skip" ] || unit_env+=(RASK_CACHE=skip)
# Unit shard 5 tests unit shard 0's projects, on every run (run-unit-local.sh, RASK_UNIT_ZERO_HOME; gates.yml).

# Every gate's question asked at once, its answer kept by the gate's place in the list, and read in order below: one
# after another they took a minute of every run's critical path (train 20, ci run 48544126038: 62 s, of which each
# unit shard's lookups 5-24 s). Each answer is its own process and file; what they share in $dir they append to.
asked="$dir/asked"
rm -rf "$asked"
mkdir -p "$asked"
i=0
while IFS= read -r gate; do
  [ -n "$gate" ] || continue
  i=$((i + 1))
  part="$(jq -r '.part // ""' <<<"$gate")"
  case "$part" in
    unit-*)
      ( env "${unit_env[@]}" RASK_UNIT_PART="$part" RASK_COVERAGE=1 scripts/run-unit-local.sh --lane-slots 1 \
          >"$asked/$i" 2>&1 || true ) &
      ;;
    analyzers-*)
      [ "$cache" != "skip" ] || ( env "${unit_env[@]}" RASK_UNIT_PART="$part" \
          RASK_COVERAGE="$([ "${COVERAGE:-true}" = true ] && echo 1)" scripts/run-unit-local.sh --lane-slots 1 \
          >"$asked/$i" 2>&1 || true ) &
      ;;
    *)
      ( tree_hit gate "$gate" >"$asked/$i" 2>/dev/null || true ) &
      ;;
  esac
done < <(jq -c '.[]' <<<"${GATES:-[]}")
# The browser shards' and the coverage job's lookups beside the rest: one after another they were 6 s of the plan,
# the whole run's critical path (ci run 50499863327).
j=0
while IFS= read -r gate; do
  [ -n "$gate" ] || continue
  j=$((j + 1))
  ( tree_hit gate "$gate" >"$asked/site-$j" 2>/dev/null || true ) &
done < <(jq -c '.[]' <<<"${SITE_GATES:-[]}")
if [ "${COVERAGE:-true}" = "true" ]; then
  ( tree_hit coverage "merge --check" >"$asked/coverage" 2>/dev/null || true ) &
fi
wait

kept="[]"
unit_kept="[]"
build=""
light_tests=""
i=0
while IFS= read -r gate; do
  [ -n "$gate" ] || continue
  i=$((i + 1))
  name="$(jq -r .name <<<"$gate")"
  part="$(jq -r '.part // ""' <<<"$gate")"
  case "$part" in
    unit-*)
      said="$(cat "$asked/$i")"
      grep -E ' skipped: identical inputs passed in run ' <<<"$said" | sed 's/^ *//' || true
      if ! grep -qx 'plan: this part has work' <<<"$said"; then
        echo "gates: $name not started — $(grep '^==> ' <<<"$said" | tail -1 | cut -c5-)"
        continue
      fi
      build="$build $(sed -n 's/^plan: test //p' <<<"$said" | tr '\n' ' ')"
      [ "$part" = "unit-1" ] || light_tests="$light_tests
$(sed -n 's/^plan: test //p' <<<"$said")"
      unit_kept="$(jq -c --argjson gate "$gate" '. + [$gate]' <<<"$unit_kept")"
      continue
      ;;
    analyzers-*)
      if [ "$cache" = "skip" ]; then
        said="$(cat "$asked/$i")"
        grep -E ' skipped: identical inputs passed in run ' <<<"$said" | sed 's/^ *//' || true
        if ! grep -qx 'plan: this part has work' <<<"$said"; then
          echo "gates: $name not started — $(grep '^==> ' <<<"$said" | tail -1 | cut -c5-)"
          continue
        fi
      fi
      ;;
    *)
      hit="$(cat "$asked/$i")"
      if [ -n "$hit" ]; then
        say_skip "$name" "$(cut -f1 <<<"$hit")" "$(cut -f2 <<<"$hit")"
        continue
      fi
      ;;
  esac
  kept="$(jq -c --argjson gate "$gate" '. + [$gate]' <<<"$kept")"
done < <(jq -c '.[]' <<<"${GATES:-[]}")

site_kept="[]"
j=0
while IFS= read -r gate; do
  [ -n "$gate" ] || continue
  j=$((j + 1))
  hit="$(cat "$asked/site-$j")"
  if [ -n "$hit" ]; then
    say_skip "$(jq -r .name <<<"$gate")" "$(cut -f1 <<<"$hit")" "$(cut -f2 <<<"$hit")"
    continue
  fi
  site_kept="$(jq -c --argjson gate "$gate" '. + [$gate]' <<<"$site_kept")"
done < <(jq -c '.[]' <<<"${SITE_GATES:-[]}")

coverage="${COVERAGE:-true}"
if [ "$coverage" = "true" ]; then
  hit="$(cat "$asked/coverage")"
  if [ -n "$hit" ]; then
    say_skip "coverage" "$(cut -f1 <<<"$hit")" "$(cut -f2 <<<"$hit")"
    coverage=false
  fi
fi

# The suites the shards skipped, from the shards' own lines, for the summary.
while IFS=$'\t' read -r key run sha; do
  [ -n "$key" ] || continue
  skipped_rows="$skipped_rows| \`$key\` | [$run](${GITHUB_SERVER_URL:-https://github.com}/${GITHUB_REPOSITORY:-}/actions/runs/$run) | \`${sha:0:12}\` |
"
done < <(sort -u "$dir/hits.tsv")

cached_coverage=false
if compgen -G "$dir/coverage/*.json" >/dev/null; then
  cached_coverage=true
  mkdir -p "$root/artifacts/coverage-cached"
  cp "$dir"/coverage/*.json "$root/artifacts/coverage-cached/"
fi

# FEWER, BIGGER JOBS on a car (owner, 2026-12-10): a light unit shard is a minute or two of build and tests after
# one of checkout and SDK, so a car's shards other than unit 1 (the heaviest, five minutes of tests) run as one
# job, unit-2+3+4, all cores busy, still done before unit 1 — when they are light: a scoped car reaching at most
# JOIN_MAX of their test projects. All 24 of them in one job took 13.7 minutes (ci run 48519595974), longer than
# the whole run; the train, and a car that reaches most of the tree, keep them apart for the wall time. The joined
# job restores the browser cache if any shard in it does (unit 3/4: Rask.Testing.Playwright.Tests drives Chromium).
join_max="${RASK_UNIT_JOIN_MAX:-8}"
light_count="$(printf '%s\n' "$light_tests" | grep -c . || true)"
if [ "${LANE:-}" = "fast" ] && [ "${MODE:-full}" = "scoped" ] && [ "$light_count" -le "$join_max" ]; then
  unit_kept="$(jq -c '
    [.[] | select(.part != "unit-1")] as $light
    | if ($light | length) < 2 then .
      else ($light | map(.part | ltrimstr("unit-")) | join("+")) as $joined
        | [.[] | select(.part == "unit-1")]
          + [$light[0] + {part: ("unit-" + $joined), name: ("unit " + $joined + "/" + ($light[0].name | split("/") | last))}
             + (if any($light[]; .browser == true) then {browser: true} else {} end)]
      end' <<<"$unit_kept")"
fi
build="$(printf '%s\n' $build | grep . | LC_ALL=C sort -u | tr '\n' ' ' | sed 's/ $//' || true)"
# EVERY UNIT SHARD BUILDS ITS OWN (owner, 2026-12-10: "it must get faster still"). Built once, the shards waited for
# one runner to compile every test project: 6.6 minutes of a whole-set car's 17.5 (ci run 48540997924), 3.5 of
# train 20's (ci run 48544126038), where unit 1 built its own 30 projects in 140 s. Each shard compiling its own
# closure beside the others is never later than that wait, so the run's wall time no longer waits on one build;
# the compile is paid per shard (job minutes), and on a car its build job compiles only what it analyses.
# RASK_UNIT_BUILD_ONCE=1 brings the one build back (scripts/lib/unit_build.py, await_build.sh: kept, verified).
if [ "${RASK_UNIT_BUILD_ONCE:-}" != "1" ] && [ -n "$build" ]; then
  echo "build: each unit shard builds its own projects — no one build to wait for"
  build=""
fi

# The salt every unit key here was taken under; each unit shard prints its own (gates.yml): a skip needs them equal.
[ "$cache" != "skip" ] || echo "cache: unit keys salted $(python3 "$lib/test_cache.py" salt --kind test --flavour coverage=1 | sha256sum | cut -c1-12) — $(python3 "$lib/test_cache.py" salt --kind test --flavour coverage=1 | grep -v '^version\|^kind\|^flavour' | tr '\n' ' ')"
echo "cache: $cache — $(jq length <<<"$kept") gate(s), $(jq length <<<"$unit_kept") unit shard(s), $(jq length <<<"$site_kept") browser shard(s) still to run"
[ -z "$build" ] || echo "build: one build of $(wc -w <<<"$build" | tr -d ' ') test project(s) for the unit shards"
if [ -n "$skipped_rows" ]; then
  {
    echo "### Test-result cache: skipped, identical inputs already passed"
    echo
    echo "| suite or key | passed in run | commit |"
    echo "|---|---|---|"
    printf '%s' "$skipped_rows"
  } >>"$summary"
fi

# THE COVERAGE MERGE RIDES ON THE GATE SCRIPTS JOB (2026-12-20, CI under five minutes): the coverage job started after
# the last unit shard, waited for a runner, set up and merged — 25 s on the end of every warm run (ci run 50684842489),
# and a twenty-first job. The `gate scripts` job ends minutes before the unit shards: it waits for them, then merges and
# holds the floor itself (gates.yml), and the coverage job does not start. Not when an analyzer shard runs (a cold run,
# more gates than runners: a job idling for one would hold a runner others queue for), nor without the gate scripts job.
coverage_job="$coverage"
if [ "$coverage" = "true" ] && [ "$(jq length <<<"$unit_kept")" -gt 0 ] \
  && jq -e 'any(.[]; .part == "checks") and all(.[]; (.part // "") | startswith("analyzers-") | not)' <<<"$kept" >/dev/null; then
  kept="$(jq -c --argjson units "$(jq -c '[.[].name]' <<<"$unit_kept")" \
    'map(if .part == "checks" then . + {coverage: true, coverage_after: $units} else . end)' <<<"$kept")"
  coverage_job=false
  echo "coverage: merged by the gate scripts job once the unit shards end — no coverage job"
fi

if [ -n "${GITHUB_OUTPUT:-}" ]; then
  {
    echo "coverage_job=$coverage_job"
    echo "gates=$kept"
    echo "unit_gates=$unit_kept"
    echo "site_gates=$site_kept"
    echo "build=$build"
    echo "coverage=$coverage"
    echo "cached_coverage=$cached_coverage"
    echo "hits<<RASK_CACHE_HITS_END"
    sort -u "$dir/hits.tsv"
    echo "RASK_CACHE_HITS_END"
  } >>"$GITHUB_OUTPUT"
fi
