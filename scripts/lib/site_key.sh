#!/usr/bin/env bash
# The site publish's cache key, and the run that already published those inputs (.github/workflows/gates.yml: the
# `site` job, and the `prerender companion` job, which builds nothing for a site that is not published again).
#
# A SITE ALREADY PUBLISHED FROM THESE INPUTS is not published again (owner, 2026-12-10; seven minutes of train 20's
# critical path): the key is Rask.Site's every input file (scripts/lib/test_cache.py union, kind `site`), the SDK and
# runner, and the newest commit of docs/ — the guides' dates come out of its log (src/Rask.Site/GuideHistory.targets).
# The shards then download that run's `site-wwwroot`. Only where tests may be skipped (REUSE=true, the plan's
# `reuse`); the daily full run and a no-cache run publish again.
#
# Usage: scripts/lib/site_key.sh   (env GH_TOKEN, GITHUB_REPOSITORY, REUSE)
# Prints `key=<key>`, and `run=<id>` when that run's site-wwwroot is still there: lines for $GITHUB_OUTPUT.
set -euo pipefail

SITE_DOCS_HEAD="$(git log -1 --no-merges --format=%H -- docs)"
export SITE_DOCS_HEAD
key="$(echo src/Rask.Site/Rask.Site.csproj | python3 scripts/lib/test_cache.py union . --kind site --env SITE_DOCS_HEAD)"
echo "key=$key"
echo "site publish: key $key" >&2
if [ "${REUSE:-}" = "true" ]; then
  hit="$(printf '%s\n' "$key" | python3 scripts/lib/test_cache.py lookup | head -1)"
  run="$(cut -f2 <<<"$hit")"
  if [ -n "$run" ] && gh api "repos/$GITHUB_REPOSITORY/actions/runs/$run/artifacts?name=site-wwwroot" \
       --jq '[.artifacts[] | select(.expired | not)] | length' 2>/dev/null | grep -qx '[1-9][0-9]*'; then
    echo "site publish skipped: identical inputs were published in run $run ($(cut -f3 <<<"$hit")) — the shards drive that site." >&2
    echo "::notice title=test cache::site publish skipped: identical inputs were published in run $run" >&2
    echo "run=$run"
  fi
fi
