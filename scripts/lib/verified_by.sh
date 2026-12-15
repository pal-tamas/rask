#!/usr/bin/env bash
# Has this exact commit already passed its gates? release.yml asks before a tag runs any (owner, 2026-12-10: never
# re-run what passed — a release on a verified commit only stamps the version, packs and publishes).
#
# Writes to $GITHUB_OUTPUT (and says on stdout):
#   push_run=<id>  a run that passed the PUSH set at this commit as a full gate: a push run of ci.yml on main, a
#                  train (ci/train-*) or a release rehearsal (ci/release/**) that succeeded — never a car's fast
#                  lane, which skips the heavy gates — or a `main verdict` dispatch on main, or the daily full run.
#   all_run=<id>   a run that passed the RELEASE-ONLY gates too (deploy, installer, storage providers, watch): a
#                  ci.yml push run on ci/release/** (it runs set `all`), or an earlier release.yml run of this commit
#                  whose gates job succeeded.
# Empty when there is none: the release runs the gates as before. With push_run alone it runs only the
# release-only gates (set `release`); with all_run, none.
#
# A run that succeeded is sound proof here for the same reason main may take a train's verdict
# (scripts/lib/proven_by.sh): ci.yml's fail fast ends a run red at its first red gate, so `success` means every gate
# it planned passed, and a scoped plan is a plan over the change since a commit main already verified.
#
# Usage:  scripts/lib/verified_by.sh <commit>   (needs gh and GITHUB_REPOSITORY; best effort: no answer runs the gates)
set -euo pipefail

sha="${1:?usage: verified_by.sh <commit>}"
repo="$GITHUB_REPOSITORY"
api() { gh api "$@" 2>/dev/null || true; }

push_run=""
all_run=""
while IFS=$'\t' read -r id branch event title; do
  [ -n "$id" ] || continue
  case "$event:$branch" in
    push:ci/release/*)
      [ -n "$all_run" ] || all_run="$id"
      [ -n "$push_run" ] || push_run="$id"
      ;;
    push:main | push:ci/train-*)
      [ -n "$push_run" ] || push_run="$id"
      ;;
    workflow_dispatch:main)
      case "$title" in "main verdict $sha") [ -n "$push_run" ] || push_run="$id" ;; esac
      ;;
  esac
done <<<"$(api "repos/$repo/actions/workflows/ci.yml/runs?head_sha=$sha&status=success&per_page=50" \
  --jq '.workflow_runs[] | select(.conclusion == "success") | [.id, (.head_branch // ""), .event, (.display_title // "")] | @tsv')"

if [ -z "$push_run" ]; then
  push_run="$(api "repos/$repo/actions/workflows/full.yml/runs?head_sha=$sha&status=success&per_page=5" \
    --jq '[.workflow_runs[] | select(.conclusion == "success")][0].id // empty')"
fi

if [ -z "$all_run" ]; then
  # A release of this commit before (a re-run, a second tag on it) whose gates passed.
  for id in $(api "repos/$repo/actions/workflows/release.yml/runs?head_sha=$sha&per_page=20" --jq '.workflow_runs[].id'); do
    [ "$id" != "${GITHUB_RUN_ID:-}" ] || continue
    ok="$(api "repos/$repo/actions/runs/$id/jobs?per_page=100" \
      --jq '[.jobs[] | select(.name | startswith("gates / "))] | length > 0 and all(.[]; .conclusion == "success" or .conclusion == "skipped")')"
    if [ "$ok" = "true" ]; then all_run="$id"; break; fi
  done
fi

if [ -n "$all_run" ]; then
  say="verified by run $all_run: $sha already passed every gate, the release-only ones included — no test runs; the release only stamps the version, packs and publishes."
elif [ -n "$push_run" ]; then
  say="verified by run $push_run: $sha already passed the push gates — only the release-only gates run (deploy, installer, storage providers, watch)."
else
  say="$sha passed no full gate run yet — the release runs every gate."
fi
echo "$say"
[ -z "${GITHUB_STEP_SUMMARY:-}" ] || echo "$say" >>"$GITHUB_STEP_SUMMARY"
if [ -n "${GITHUB_OUTPUT:-}" ]; then
  { echo "push_run=$push_run"; echo "all_run=$all_run"; } >>"$GITHUB_OUTPUT"
fi
