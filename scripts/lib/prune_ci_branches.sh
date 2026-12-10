#!/usr/bin/env bash
# Deletes the ci/** branches that have landed — whose head main already contains — and the Actions caches
# of branches that no longer exist. Prints each thing it removes; never touches main or any other branch.
#
#   scripts/lib/prune_ci_branches.sh            landed ci/** branches only (ci.yml, after a push to main)
#   scripts/lib/prune_ci_branches.sh --stale N  also ci/** branches with no commit for N days (ci-sweep.yml)
#
# Needs gh with contents: write and actions: write, GITHUB_REPOSITORY, and origin fetched with its ci/** heads.
set -euo pipefail

stale_days=""
[ "${1:-}" = "--stale" ] && stale_days="${2:?--stale needs a day count}"
repo="${GITHUB_REPOSITORY:?}"
now=$(date +%s)
removed=0

git fetch -q origin main '+refs/heads/ci/*:refs/remotes/origin/ci/*' 2>/dev/null || git fetch -q origin main
while read -r sha ref; do
  [ -n "$ref" ] || continue
  branch="${ref#refs/remotes/origin/}"
  why=""
  if git merge-base --is-ancestor "$sha" origin/main; then
    why="landed on main"
  elif [ -n "$stale_days" ] && [ $(( (now - $(git log -1 --format=%ct "$sha")) / 86400 )) -ge "$stale_days" ]; then
    why="no commit for ${stale_days}+ days"
  fi
  [ -n "$why" ] || continue
  if gh api -X DELETE "repos/$repo/git/refs/heads/$branch" >/dev/null 2>&1; then
    echo "deleted branch $branch ($why)"; removed=$((removed + 1))
    # Its run, if one is still queued or going, has nothing left to prove (cancel_branch_runs.sh).
    "$(dirname "${BASH_SOURCE[0]}")/cancel_branch_runs.sh" "$branch" || true
  fi
done < <(git for-each-ref --format='%(objectname) %(refname)' 'refs/remotes/origin/ci/')

# The caches a deleted branch left: they count toward the repository's 10 GB and nothing reads them again — save the
# test-result cache's markers (scripts/lib/test_cache.py), which a later train reads whichever branch wrote them:
# a few hundred bytes each, gone after seven days unread like any cache entry.
live="$(git ls-remote --heads origin | awk '{print $2}')"
while IFS=$'\t' read -r id ref key; do
  case "$ref" in refs/heads/*) ;; *) continue ;; esac
  case "${key:-}" in rask-pass-v1-*) continue ;; esac
  grep -qxF "$ref" <<<"$live" && continue
  gh api -X DELETE "repos/$repo/actions/caches/$id" >/dev/null 2>&1 && { echo "deleted cache $id ($ref is gone)"; removed=$((removed + 1)); }
done < <(gh api --paginate "repos/$repo/actions/caches?per_page=100" --jq '.actions_caches[] | "\(.id)\t\(.ref)\t\(.key)"' 2>/dev/null || true)

echo "prune: $removed removed"
[ -z "${GITHUB_STEP_SUMMARY:-}" ] || echo "prune: $removed removed" >> "$GITHUB_STEP_SUMMARY"
