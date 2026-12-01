#!/usr/bin/env bash
# Waits for a ci run's `analyzers K/N` jobs (the build, warnings as errors, cut by project) and its `unit K/N`
# jobs (the unit tests, one shard each) and says whether its commit may be published. (A `build` job of its
# own compiled the same projects again with the analyzers off until 2026-12-01.) nightly.yml's `prepare` job runs it after the pack, so the pack
# and the build overlap.
#
#   go=true    every analyzer shard and every unit shard passed — the rest of the run may still be going, and a
#              sibling the fail-fast step cancelled afterwards changes nothing (restore at 1.0: wait for
#              the whole run; docs/development-workflow.md, "Loosened until 1.0")
#   go=true    the run passed with no analyzer shard: a scoped run that reached no code, or one proven on its
#              ci/ branch (ci.yml, scripts/lib/proven_by.sh)
#   go=false   an analyzer or unit shard failed or was cancelled, or the run ended without an analyzer shard and
#              did not pass, or the wait ran out
#
# Writes go= to $GITHUB_OUTPUT and why to stdout and the run page. Always exits 0 on a verdict: a red build
# is ci's to report, not the nightly's.
#
# Usage:  scripts/lib/nightly_wait.sh <ci run id>   (needs gh and GITHUB_REPOSITORY)
#         RASK_NIGHTLY_WAIT (seconds, default 3600) and RASK_NIGHTLY_POLL (default 20) bound it.
set -euo pipefail

run="${1:?usage: nightly_wait.sh <ci run id>}"
repo="$GITHUB_REPOSITORY"
deadline=$((SECONDS + ${RASK_NIGHTLY_WAIT:-3600}))

verdict() {
  echo "$2"
  [ -z "${GITHUB_STEP_SUMMARY:-}" ] || echo "$2" >> "$GITHUB_STEP_SUMMARY"
  [ -z "${GITHUB_OUTPUT:-}" ] || echo "go=$1" >> "$GITHUB_OUTPUT"
  exit 0
}

while :; do
  # The latest attempt's jobs: a re-run of a red shard that passes counts. The analyzer shards (the build)
  # and the unit shards decide together: one line, the worst of them all — a red or cancelled one, else one
  # still running, else "success"; nothing when the run has no analyzer shard.
  build="$(gh api --paginate "repos/$repo/actions/runs/$run/jobs?per_page=100" \
    --jq '.jobs[] | select((.name | startswith("gates / analyzers ")) or (.name | startswith("gates / unit "))) | "\(.name)\t\(.status) \(.conclusion // "")"' 2>/dev/null \
    | awk -F'\t' '
        $1 ~ /^gates \/ analyzers / { seen = 1 }
        { if ($2 != "completed success" && $2 != "completed skipped" && $2 ~ /^completed/) { if (!red) red = $1 " ended " substr($2, 11) } else if ($2 !~ /^completed/) running = 1 }
        END {
          if (!seen) exit
          if (red) print "red " red
          else if (running) print "running"
          else print "completed success"
        }' || true)"
  case "$build" in
    "completed success") verdict true "ci run $run: every analyzer shard (the build) and every unit shard passed." ;;
    red*) verdict false "Nothing published: in ci run $run, ${build#red gates / }." ;;
    "")
      read -r status conclusion <<<"$(gh api "repos/$repo/actions/runs/$run" \
        --jq '"\(.status) \(.conclusion // "")"' 2>/dev/null || true)" || true
      if [ "${status:-}" = "completed" ]; then
        [ "${conclusion:-}" = "success" ] && verdict true "ci run $run passed, with no build to wait for."
        verdict false "Nothing published: ci run $run ended ${conclusion:-unknown}, with no build."
      fi
      ;;
  esac
  [ "$SECONDS" -lt "$deadline" ] || verdict false "Nothing published: ci run $run's build did not finish in time."
  sleep "${RASK_NIGHTLY_POLL:-20}"
done
