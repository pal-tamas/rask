#!/usr/bin/env bash
# Cancels every ci run still queued or going on a branch that no longer exists: a landed or abandoned ci/**
# branch has nothing left to prove, and its run would hold runners the next verdict is waiting for (the
# account runs twenty jobs at once). A newer push to the same branch already cancels the older run
# (ci.yml, concurrency); this is the other half — the branch deleted. A branch name pushed again before this
# runs keeps its run on the new head (see below).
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

# The delete event carries no sha, and the workflow can start minutes late on congested runners. A branch name
# can be pushed again meanwhile (the merge train reuses ci/train): its new run is on the CURRENT head and must
# stay. So when the branch exists again, only the runs on any other head — the deleted branch's — are cancelled.
current=""
if out="$(gh api "repos/$repo/git/ref/heads/$branch" --jq '.object.sha' 2>&1)"; then
  current="$out"
elif printf '%s' "$out" | grep -qiE '404|not found'; then
  current=""
else
  echo "cancel: could not tell whether $branch exists again ($out) — left alone"
  exit 0
fi

for status in queued in_progress waiting pending requested; do
  while IFS=$'\t' read -r id sha; do
    [ -n "$id" ] || continue
    if [ -n "$current" ] && [ "$sha" = "$current" ]; then
      echo "cancel: ci run $id is on the head of the re-pushed $branch — left alone"
      continue
    fi
    if gh run cancel "$id" --repo "$repo" >/dev/null 2>&1; then
      echo "cancel: ci run $id on the deleted branch $branch"
    fi
  done < <(gh api "repos/$repo/actions/workflows/ci.yml/runs?branch=$branch&status=$status&per_page=50" \
             --jq '.workflow_runs[] | [.id, .head_sha] | @tsv' 2>/dev/null || true)
done
