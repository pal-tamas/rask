#!/usr/bin/env bash
# Waits for this ci run's published site (the `site` job's `site-wwwroot` artifact) and puts it at <dir>.
#
# The browser shards used to start only once the site was published (needs: site): about seven minutes of
# publish, and only then each shard's checkout, SDK setup and the build of its own test project, a further
# two or three minutes on the run's longest path. They start with the plan now, do all of that beside the
# publish, and call this — through scripts/run-e2e-local.sh, RASK_E2E_SITE_FETCH — just before the journeys.
#
# Ends 1 when the `site publish` job ended without publishing (its own failure cancels the run anyway), or
# after RASK_SITE_WAIT seconds (default 1800).
#
# Usage:  scripts/lib/fetch_site.sh <dir>   (needs gh, GITHUB_REPOSITORY and GITHUB_RUN_ID)
set -euo pipefail

dir="${1:?usage: fetch_site.sh <dir>}"
repo="${GITHUB_REPOSITORY:?}"
run="${GITHUB_RUN_ID:?}"
deadline=$((SECONDS + ${RASK_SITE_WAIT:-1800}))

polls=0
while :; do
  polls=$((polls + 1))
  # The artifacts API, not `gh run download`: the run is still going, and the zip is what the API hands out.
  id="$(gh api "repos/$repo/actions/runs/$run/artifacts?name=site-wwwroot" --jq '.artifacts[0].id // empty' 2>/dev/null || true)"
  if [ -n "$id" ]; then
    mkdir -p "$dir"
    zip="$(mktemp -t rask-site.XXXXXX)"
    gh api "repos/$repo/actions/artifacts/$id/zip" > "$zip"
    unzip -q -o "$zip" -d "$dir"
    rm -f "$zip"
    echo "fetch_site: the published site is at $dir"
    exit 0
  fi
  state=""
  [ $((polls % 3)) -ne 0 ] || state="$(gh api "repos/$repo/actions/runs/$run/jobs?per_page=100" \
    --jq '.jobs[] | select(.name | endswith("site publish")) | "\(.status) \(.conclusion // "")"' 2>/dev/null | head -1 || true)"
  case "$state" in
    "completed success") ;;   # finished: the artifact is moments away
    completed*) echo "fetch_site: the site publish ended ${state#completed } — no site to drive." >&2; exit 1 ;;
  esac
  [ "$SECONDS" -lt "$deadline" ] || { echo "fetch_site: no published site after ${RASK_SITE_WAIT:-1800} s." >&2; exit 1; }
  sleep 30
done
