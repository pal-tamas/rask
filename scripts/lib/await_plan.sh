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
# The site job waits for the `prerender companion` job the same way (scripts/lib/await_plan.sh "prerender companion"):
# that job compiles the companion that renders the pages on a runner of its own, beside the browser publish.
#
# Usage: scripts/lib/await_plan.sh [job]   (default plan)
#   env GH_TOKEN, GITHUB_REPOSITORY, GITHUB_RUN_ID, GITHUB_RUN_ATTEMPT
#       AWAIT_PLAN_EVERY  seconds between asks (default 5)
#       AWAIT_PLAN_FOR    seconds to wait at most (default 900, the plan's own 15-minute timeout)
# Exit 0: the job succeeded. 3: it ended any other way (for the plan: the site then publishes nothing). 4: it never
# ended.
set -uo pipefail

job="${1:-plan}"
# The name as a jq string literal: gh's --jq takes no --arg.
job_json="$(printf '%s' "$job" | jq -R .)"
every="${AWAIT_PLAN_EVERY:-5}"
limit="${AWAIT_PLAN_FOR:-900}"
began=$SECONDS
said=""
while :; do
  # In a reusable workflow the job is "<caller job> / plan"; called on its own, "plan".
  state="$(gh api "repos/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID/attempts/${GITHUB_RUN_ATTEMPT:-1}/jobs?per_page=100" \
    --jq "[.jobs[] | select(.name == $job_json or (.name | endswith(\" / \" + $job_json)))][0] | \"\\(.status) \\(.conclusion // \"\")\"" 2>/dev/null || true)"
  case "$state" in
    "completed success")
      echo "await_plan: the $job succeeded after $((SECONDS - began)) s."
      exit 0 ;;
    completed\ *)
      echo "await_plan: the $job ended ${state#completed }."
      exit 3 ;;
  esac
  if [ "$state" != "$said" ]; then
    echo "await_plan: the $job is ${state:-not listed yet}; waiting."
    said="$state"
  fi
  if [ $((SECONDS - began)) -ge "$limit" ]; then
    echo "await_plan: the $job did not end within $limit s." >&2
    exit 4
  fi
  sleep "$every"
done
