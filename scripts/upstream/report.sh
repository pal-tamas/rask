#!/usr/bin/env bash
# The follower's own issue, after its run (upstream-follow.yml's report job): closed when what moved landed, or when
# upstream answered and nothing moved; left open when upstream did not answer, since then nothing is known about it;
# opened when what moved could not land — unless every gate it failed is red on main too, when it waits instead.
#
# An upstream that did not answer (a follower's exit 75, scripts/upstream/upstream.py UNANSWERED) is not "nothing
# moved": 2026-12-10, npm's 502 for one tiptap package closed #1263 while a move the coverage gate had held back still
# waited. Now an open issue gets a note and stays open; none is opened for an outage, and the next run tries again.
#
# Reads: FOLLOWER, RUN (this run's URL), SHA and BRANCH (the follow job's commit, empty when nothing moved),
# UNANSWERED (true when upstream did not answer), FOLLOWED / GATED / LANDED (the jobs' results), GITHUB_RUN_ID,
# GITHUB_REPOSITORY, RUNNER_TEMP; GH_TOKEN with issues: write and contents: write (the upstream-waits/ marker).
#
# Usage:  scripts/upstream/report.sh
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
title="Upstream: $FOLLOWER could not be followed"
ok() { [ "$1" = success ] || [ "$1" = skipped ]; }

if [ "$FOLLOWED" = success ] && [ "${UNANSWERED:-}" = true ]; then
  "$here/issue.sh" --note "$title" "Upstream did not answer, so nothing is known about what moved; the next run tries again: $RUN"
  echo "::notice::upstream of $FOLLOWER did not answer: its issue stays as it is, and the next run tries again."
  exit 0
fi

if [ "$FOLLOWED" = success ] && ok "$GATED" && ok "$LANDED"; then
  "$here/issue.sh" --close "$title" "Followed: $RUN"
  exit 0
fi

if [ "$GATED" = failure ] && "$here/main-already-red.sh" "$GITHUB_RUN_ID" "$FOLLOWER / "; then
  # Through the API: this checkout is main's tip alone, and has no object for the follower's commit.
  refs="repos/$GITHUB_REPOSITORY/git/refs"
  gh api -X POST "$refs" -f ref="refs/heads/upstream-waits/$FOLLOWER" -f sha="$SHA" >/dev/null 2>&1 ||
    gh api -X PATCH "$refs/heads/upstream-waits/$FOLLOWER" -f sha="$SHA" -F force=true >/dev/null
  echo "::notice::$FOLLOWER waits for main: every gate it failed is red on main too. upstream.yml follows it again when main's ci passes."
  exit 0
fi

body="${RUNNER_TEMP:-/tmp}/upstream-report-$FOLLOWER.md"
{
  echo "What moved upstream of \`$FOLLOWER\` could not land: $RUN"
  echo
  if [ -n "${BRANCH:-}" ]; then
    echo "The regenerated tree is on \`$BRANCH\`. The red job names the gate script to run against it;"
    echo "fix forward on main (or the follower), and the next run lands a fresh regeneration."
  else
    echo "It failed before there was anything to gate: \`scripts/upstream/follow.sh $FOLLOWER\` reproduces it."
  fi
  echo
  echo "<sub>Opened by \`.github/workflows/upstream-follow.yml\`, which updates this issue rather than opening another, and closes it when $FOLLOWER lands.</sub>"
} > "$body"
"$here/issue.sh" "$title" "$body"
