#!/usr/bin/env bash
# The test-result cache, as scripts/run-unit-local.sh asks it (sourced). scripts/lib/test_cache.py computes the keys
# and talks to GitHub; this decides, logs and records. docs/development-workflow.md, "The test-result cache".
#
#   RASK_CACHE          skip | record | (unset: off — a hand run neither skips nor records anything)
#                       test_cache.py policy says which: skip on main, a train, a release; record everywhere else.
#   RASK_CACHE_DIR      where this job keeps its keys (keys.tsv), the markers to save (markers.txt), and in the
#                       plan the coverage restored for the suites it skips (coverage/)
#   RASK_CACHE_LOOKUP   api: ask GitHub (the plan job), restoring each skipped suite's coverage from the run that
#                       passed it; otherwise only the hits the plan found (RASK_CACHE_HITS, a file of
#                       "<key> <run> <sha>" lines) count, and a key the plan did not see is run. A gate job asks
#                       GitHub nothing.
#
# A suite is skipped only when its key has a marker AND (in the plan) its coverage came back: a skipped suite
# still counts for the coverage gate, with the figures of the run that passed it.

# The scripts that build a unit or analyzer shard and set its properties: what a build or analyzer key holds of
# scripts/ (test_cache.py, RASK_BUILD_WITH). scripts/lib/build_cache.sh reads the same list. An analyzer build also
# reads scripts/lib/analyzer-shards.txt (Directory.Build.targets: which projects RaskAnalyzerShard analyses).
RASK_UNIT_BUILD_SCRIPTS="scripts/run-unit-local.sh scripts/lib/dotnet-env.sh scripts/lib/dotnet-test.sh scripts/lib/format-scope.sh scripts/lib/machine-lane.sh scripts/lib/test-cache.sh scripts/lib/e2e-concurrency.sh"
rask_cache_on() { [ -n "${RASK_CACHE:-}" ] && [ -n "${RASK_CACHE_DIR:-}" ]; }

# What a test key's flavour holds beyond its files: coverage on or off changes the build (DeterministicSourcePaths)
# and what a pass leaves behind.
rask_cache_flavour() { echo "coverage=${RASK_COVERAGE:-0}"; }

# rask_cache_hits <keys file> -> "<key>\t<run>\t<sha>" for each key with a marker.
rask_cache_hits() {
  local lib
  lib="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
  if [ "${RASK_CACHE_LOOKUP:-}" = "api" ]; then
    python3 "$lib/test_cache.py" lookup <"$1" || true
  elif [ -n "${RASK_CACHE_HITS:-}" ] && [ -f "$RASK_CACHE_HITS" ]; then
    awk -F'\t' 'NR == FNR { want[$1] = 1; next } ($1 in want) && NF >= 3 { print $1 "\t" $2 "\t" $3 }' "$1" "$RASK_CACHE_HITS"
  fi
}

# rask_cache_filter <kind> <projects, one per line> -> the projects still to run, on stdout. Logs each skip, and
# remembers every key for rask_cache_record. Off, or recording only: every project runs.
rask_cache_filter() {
  local kind="$1" list="$2" lib keys tmp hits restored project key run sha
  if ! rask_cache_on || [ -z "$list" ]; then printf '%s\n' "$list" | grep . || true; return 0; fi
  lib="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
  mkdir -p "$RASK_CACHE_DIR"
  keys="$(printf '%s\n' "$list" | grep . | python3 "$lib/test_cache.py" keys "$root" --kind "$kind" --flavour "$(rask_cache_flavour)")"
  printf '%s\n' "$keys" >>"$RASK_CACHE_DIR/keys.tsv"
  if [ "$RASK_CACHE" != "skip" ]; then printf '%s\n' "$list" | grep . || true; return 0; fi

  tmp="$(mktemp)"
  printf '%s\n' "$keys" | cut -f2 >"$tmp"
  hits="$(rask_cache_hits "$tmp")"
  if [ -n "$hits" ] && [ "${RASK_CACHE_LOOKUP:-}" = "api" ] && [ "$kind" = "test" ] && [ "${RASK_COVERAGE:-}" = "1" ]; then
    # A skipped suite's coverage comes from the run that passed it; one that does not come back is run.
    restored="$(printf '%s\n' "$hits" | python3 "$lib/test_cache.py" restore --out "$RASK_CACHE_DIR/coverage" || true)"
    hits="$(printf '%s\n' "$hits" | awk -F'\t' 'NR == FNR { ok[$1] = 1; next } ($1 in ok)' <(printf '%s\n' "$restored") -)"
  fi
  [ -z "$hits" ] || printf '%s\n' "$hits" >>"$RASK_CACHE_DIR/hits.tsv"
  rm -f "$tmp"

  while IFS=$'\t' read -r project key; do
    [ -n "$project" ] || continue
    if IFS=$'\t' read -r _ run sha < <(printf '%s\n' "$hits" | awk -F'\t' -v k="$key" '$1 == k' | head -1) && [ -n "${run:-}" ]; then
      echo "    $(basename "$(dirname "$project")") skipped: identical inputs passed in run $run ($sha)" >&2
      run=""
    else
      printf '%s\n' "$project"
    fi
  done <<<"$keys"
}

# rask_cache_key <kind> <projects, one per line> -> one key over all their inputs (an analyzer shard's).
rask_cache_key() {
  local lib
  lib="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
  printf '%s\n' "$2" | grep . | RASK_BUILD_WITH="$RASK_UNIT_BUILD_SCRIPTS scripts/lib/analyzer-shards.txt" \
    python3 "$lib/test_cache.py" union "$root" --kind "$1" --flavour "$(rask_cache_flavour)"
}

# rask_cache_hit <key> -> "<run>\t<sha>" when it has a marker (and the policy skips), else nothing.
rask_cache_hit() {
  local tmp
  rask_cache_on && [ "$RASK_CACHE" = "skip" ] || return 0
  mkdir -p "$RASK_CACHE_DIR"
  tmp="$(mktemp)"
  echo "$1" >"$tmp"
  rask_cache_hits "$tmp" | awk -F'\t' -v k="$1" '$1 == k { print $2 "\t" $3; exit }'
  rm -f "$tmp"
}

# rask_cache_record <key> -> the marker this job saves for it (.github/actions/mark-passed). Only after a pass.
rask_cache_record() {
  local lib
  rask_cache_on || return 0
  lib="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
  mkdir -p "$RASK_CACHE_DIR"
  python3 "$lib/test_cache.py" marker "$1" >>"$RASK_CACHE_DIR/markers.txt"
}

# rask_cache_key_of <project> -> the key rask_cache_filter computed for it in this job.
rask_cache_key_of() {
  [ -f "${RASK_CACHE_DIR:-/nonexistent}/keys.tsv" ] || return 0
  awk -F'\t' -v p="$1" '$1 == p { k = $2 } END { if (k != "") print k }' "$RASK_CACHE_DIR/keys.tsv"
}
