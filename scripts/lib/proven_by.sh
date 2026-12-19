#!/usr/bin/env bash
# Has this exact commit already passed its gates on a ci/** branch, over a change at least as wide as the one
# main's run would check? Prints that run's id, or nothing (main's run then runs its gates as before).
#
# Every change is proved on ci/<topic> before it lands (land-on-main), and when main has not moved meanwhile
# the commit pushed to main IS the commit that run passed. Running the same gates over it again doubled the
# runners every change held: the main run queued behind the next branch's run for the twenty slots the
# account has, and a verdict that had already been given took 20-30 minutes to be given again (2026-12-01).
#
# Sound only when the branch run checked at least main's change, so it must have been:
#   - a push run of ci.yml on a ci/** branch, at this very commit, that passed whole (fail-fast cancels a red
#     one, so `success` means every gate it planned passed);
#   - measured from a commit main's own base descends from, or the whole set. Its plan (once its base job) records
#     which as an annotation titled `scope` ("whole set" or "from <sha>"). main's base is the head of its newest
#     earlier run that started its gates (green_base.sh main); when a superseded run's commit lies between
#     the two, the branch's range does not hold it, and main runs its gates.
#   - not a car's FAST LANE (ci.yml: a ci/** branch other than ci/train-* and ci/release/**; its plan (once its base job)
#     records an annotation titled `lane`): that run skipped the heavy gates a car did not touch, and main must not take
#     it for theirs. A train's run (the full lane) is what proves a landing.
# The daily whole run (full.yml) and release.yml run every gate unscoped, as before.
#
# Usage:  scripts/lib/proven_by.sh <commit> <main's base, or empty for the whole set>
#         (needs gh, GITHUB_REPOSITORY and the history; best effort: no answer means "not proven")
set -euo pipefail

sha="${1:?usage: proven_by.sh <commit> <base>}"
base="${2:-}"
repo="$GITHUB_REPOSITORY"
api() { gh api "$@" 2>/dev/null || true; }

for id in $(api "repos/$repo/actions/workflows/ci.yml/runs?head_sha=$sha&event=push&status=success&per_page=20" \
              --jq '.workflow_runs[] | select(((.head_branch // "") | startswith("ci/")) and .conclusion == "success") | .id'); do
  # The job that records the scope and lane: the plan since 2026-12-19 (scripts/lib/find_base.sh), the `base` job before.
  job="$(api "repos/$repo/actions/runs/$id/jobs?per_page=100" --jq '.jobs[] | select(.name == "gates / plan" or .name == "base") | .id' | head -1)"
  [ -n "$job" ] || continue
  annotations="$(api "repos/$repo/check-runs/$job/annotations")"
  [ -n "$annotations" ] || annotations='[]'
  if jq -e 'any(.[]; .title == "lane" and (.message | startswith("fast")))' <<<"$annotations" >/dev/null 2>&1; then
    continue
  fi
  scope="$(jq -r '.[] | select(.title == "scope") | .message' <<<"$annotations" | head -1)"
  case "$scope" in
    "whole set")
      echo "$id"
      exit 0
      ;;
    "from "*)
      from="${scope#from }"
      if [ -n "$base" ] && git merge-base --is-ancestor "$from" "$base" 2>/dev/null; then
        echo "$id"
        exit 0
      fi
      ;;
  esac
done
