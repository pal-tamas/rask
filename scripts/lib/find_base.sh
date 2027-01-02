#!/usr/bin/env bash
# Where a ci.yml run measures its change from, and in which lane it runs: the decision gates.yml's plan job makes first
# (input `find`) for ci.yml. It was a `base` job of its own until 2026-12-19, a runner and about twenty seconds before
# every plan (CI under five minutes).
#
# Writes to $GITHUB_OUTPUT:
#   scope  affected (measured from sha) | full (the whole set)
#   sha    the commit the change is measured from, or empty
#   lane   fast (a car: a push to ci/** but not ci/train-* or ci/release/**, or a dispatch asking for it) | full
# and records both as annotations titled `scope` ("whole set" or "from <sha>") and `lane` ("fast — …"), which
# scripts/lib/proven_by.sh reads back off an earlier run's plan job.
#
# Usage: scripts/lib/find_base.sh   (env EVENT REF ACTOR PR_BASE ASKED_BASE ASKED_LANE GH_TOKEN GITHUB_RUN_ID
#                                    GITHUB_REPOSITORY GITHUB_OUTPUT; the history checked out)
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

sha=""
if [ "${EVENT:-}" = "pull_request" ] && [ "${ACTOR:-}" != "dependabot[bot]" ]; then
  sha="${PR_BASE:-}"
elif [ "${EVENT:-}" = "workflow_dispatch" ]; then
  sha="${ASKED_BASE:-}"
elif [ "${EVENT:-}" = "push" ] && [ "${REF:-}" = "refs/heads/main" ]; then
  sha="$("$here/green_base.sh" main "$GITHUB_RUN_ID")"
elif [ "${EVENT:-}" = "push" ] && [[ "${REF:-}" != refs/heads/ci/release/* ]]; then
  sha="$("$here/green_base.sh" branch)"
fi

if [ -n "$sha" ]; then
  echo "base: scoped, measured from $sha"
  echo "::notice title=scope::from $sha"
  scope=affected
else
  echo "base: the whole set"
  echo "::notice title=scope::whole set"
  scope=full
fi

lane=full
if { [ "${EVENT:-}" = "push" ] && [[ "${REF:-}" == refs/heads/ci/* ]] \
     && [[ "${REF:-}" != refs/heads/ci/train-* ]] && [[ "${REF:-}" != refs/heads/ci/release/* ]]; } \
   || { [ "${EVENT:-}" = "workflow_dispatch" ] && [ "${ASKED_LANE:-}" = "fast" ]; }; then
  lane=fast
  echo "::notice title=lane::fast — a car proves what it touched; the train runs every gate"
fi

{
  echo "scope=$scope"
  echo "sha=$sha"
  echo "lane=$lane"
} >> "${GITHUB_OUTPUT:-/dev/stdout}"
