#!/usr/bin/env bash
# A unit shard's wait for the run's one build (gates.yml, `unit-gate`; owner, 2026-12-10) — on the train, main and a
# release; a car has no one build to wait for, its shards build their own (scripts/lib/plan_cache.sh).
#
# The shards start with the plan, beside the build job rather than after it: their checkout and SDK setup (a minute
# and a half) overlap the build, and they go on the moment its pack is uploaded — before the job's formatter, which
# runs after the upload. The build job says the pack is ready with a marker artifact, `unit-build-from-<run>`,
# naming the run whose `unit-build` pack it is (this run, or an earlier one with the same build inputs).
#
# Writes PREBUILT_RUN=<run> to $GITHUB_ENV when a pack is ready, and nothing when there is none to wait for (the
# build job ended without one — cancelled, or skipped): the shard then builds its own projects, as before there was a
# pack. Fails when the build job FAILED: its log names the compile error, and the shard would only repeat it.
#
# Usage:  scripts/lib/await_build.sh        (GH_TOKEN, GITHUB_REPOSITORY, GITHUB_RUN_ID)
#         RASK_AWAIT_POLL (seconds, default 10), RASK_AWAIT_MAX (seconds, default 1800)
set -uo pipefail

repo="${GITHUB_REPOSITORY:?}"
run="${GITHUB_RUN_ID:?}"
poll="${RASK_AWAIT_POLL:-10}"
deadline=$((SECONDS + ${RASK_AWAIT_MAX:-1800}))

# Any attempt's marker will do: a re-run of failed jobs does not run a green build job again, and every pack is
# verified against this checkout before it is used (scripts/lib/unit_build.py restore). The newest attempt's first.
ready() {  # -> the run named by a ready marker, if one is up
  gh api "repos/$repo/actions/runs/$run/artifacts?per_page=100" \
    --jq '.artifacts[] | select(.expired | not) | .name | select(startswith("unit-build-from-"))' 2>/dev/null \
    | sed -nE 's/^unit-build-from-([0-9]+)-a([0-9]+)$/\2 \1/p' | sort -rn | head -1 | cut -d' ' -f2
}
build_job() {  # -> "<status> <conclusion>" of the build job, as the run's newest attempt has it
  gh api "repos/$repo/actions/runs/$run/jobs?per_page=100" \
    --jq '.jobs[] | select((.name | endswith("unit build")) or (.name | endswith("build + changed analyzers"))) | "\(.status) \(.conclusion // "")"' \
    2>/dev/null | head -1
}

echo "await_build: waiting for this run's build to hand on its pack"
started=$SECONDS
while :; do
  from="$(ready)"
  if [ -n "$from" ]; then
    echo "await_build: the pack is ready after $((SECONDS - started)) s — run $from's build."
    [ -z "${GITHUB_ENV:-}" ] || echo "PREBUILT_RUN=$from" >> "$GITHUB_ENV"
    exit 0
  fi
  read -r status conclusion <<<"$(build_job)" || true
  if [ "${status:-}" = "completed" ]; then
    # The marker may land a moment before the job's own status: ask once more.
    from="$(ready)"
    if [ -n "$from" ]; then
      echo "await_build: the pack is ready — run $from's build."
      [ -z "${GITHUB_ENV:-}" ] || echo "PREBUILT_RUN=$from" >> "$GITHUB_ENV"
      exit 0
    fi
    case "${conclusion:-}" in
      failure)
        echo "::error title=the build failed::The run's build job failed — read its log; this shard would only compile the same error again."
        exit 1 ;;
      *)
        echo "await_build: the build job ended ${conclusion:-without a conclusion} and handed on no pack — this shard builds its own projects."
        exit 0 ;;
    esac
  fi
  if [ "$SECONDS" -ge "$deadline" ]; then
    echo "await_build: no pack after $((SECONDS - started)) s — this shard builds its own projects."
    exit 0
  fi
  sleep "$poll"
done
