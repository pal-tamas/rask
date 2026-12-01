#!/usr/bin/env bash
# Cancels every ci run still queued or going on a branch that no longer exists: a landed or abandoned ci/**
# branch has nothing left to prove, and its run would hold runners the next verdict is waiting for (the
# account runs twenty jobs at once). A newer push to the same branch already cancels the older run
# (ci.yml, concurrency); this is the other half — the branch deleted.
#
# Called by scripts/lib/prune_ci_branches.sh for each branch it deletes (GitHub starts no workflow for what
# the workflow token deletes) and by ci-cancel-deleted.yml for a branch anyone else deletes.
#
# Usage:  scripts/lib/cancel_branch_runs.sh <branch>   (needs gh with actions: write and GITHUB_REPOSITORY)
set -euo pipefail

branch="${1:?usage: cancel_branch_runs.sh <branch>}"
repo="${GITHUB_REPOSITORY:?}"

case "$branch" in
  ci/*) ;;
  *) echo "cancel: $branch is no ci/** branch — left alone"; exit 0 ;;
esac

for status in queued in_progress waiting pending requested; do
  for id in $(gh api "repos/$repo/actions/workflows/ci.yml/runs?branch=$branch&status=$status&per_page=50" \
                --jq '.workflow_runs[].id' 2>/dev/null || true); do
    if gh run cancel "$id" --repo "$repo" >/dev/null 2>&1; then
      echo "cancel: ci run $id on the deleted branch $branch"
    fi
  done
done
