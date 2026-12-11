#!/usr/bin/env bash
# The site job's wait for the plan (.github/workflows/gates.yml, `site`).
#
# THE SITE PUBLISH TAKES ITS RUNNER FIRST (owner, 2026-12-11). It heads the run's longest chain (publish, then the
# browser shards), yet it asked for a runner in the same instant as the 18 other gates the plan fans out to, and with
# the account's twenty runners shared with main's pages and nightly runs it was the one left waiting: four minutes
# on ci run 48763355794. So it no longer `needs: plan`: it starts with the plan, holds its runner, and waits here for
# the plan to end. The plan's verdict for it (does the run publish at all, the cache policy) comes as the plan's
# `plan-site` artifact, which the next step downloads.
#
# Usage: scripts/lib/await_plan.sh
#   env GH_TOKEN, GITHUB_REPOSITORY, GITHUB_RUN_ID, GITHUB_RUN_ATTEMPT
#       AWAIT_PLAN_EVERY  seconds between asks (default 5)
#       AWAIT_PLAN_FOR    seconds to wait at most (default 900, the plan's own 15-minute timeout)
# Exit 0: the plan succeeded. 3: it ended any other way (the site then publishes nothing). 4: it never ended.
set -uo pipefail

every="${AWAIT_PLAN_EVERY:-5}"
limit="${AWAIT_PLAN_FOR:-900}"
began=$SECONDS
said=""
while :; do
  # In a reusable workflow the job is "<caller job> / plan"; called on its own, "plan".
  state="$(gh api "repos/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID/attempts/${GITHUB_RUN_ATTEMPT:-1}/jobs?per_page=100" \
    --jq '[.jobs[] | select(.name == "plan" or (.name | endswith(" / plan")))][0] | "\(.status) \(.conclusion // "")"' 2>/dev/null || true)"
  case "$state" in
    "completed success")
      echo "await_plan: the plan succeeded after $((SECONDS - began)) s."
      exit 0 ;;
    completed\ *)
      echo "await_plan: the plan ended ${state#completed } — the site publishes nothing."
      exit 3 ;;
  esac
  if [ "$state" != "$said" ]; then
    echo "await_plan: the plan is ${state:-not listed yet}; waiting."
    said="$state"
  fi
  if [ $((SECONDS - began)) -ge "$limit" ]; then
    echo "await_plan: the plan did not end within $limit s." >&2
    exit 4
  fi
  sleep "$every"
done
