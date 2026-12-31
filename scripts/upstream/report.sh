#!/usr/bin/env bash
# The follower's own issue, after its run (upstream-follow.yml's report job): closed when what moved landed, or when
# upstream answered and nothing moved; left open when upstream did not answer, since then nothing is known about it;
# opened when what moved could not land, saying what a person has to do — unless every gate it failed is red on main too,
# when it waits instead. It waits as well when main moved under it or a ci/** run of ours was on its way.
#
# An upstream that did not answer (a follower's exit 75, scripts/upstream/upstream.py UNANSWERED) is not "nothing
# moved": 2026-12-10, npm's 502 for one tiptap package closed #1263 while a move the coverage gate had held back still
# waited. Now an open issue gets a note and stays open; none is opened for an outage, and the next run tries again.
#
# Reads: FOLLOWER, RUN (this run's URL), SHA and BRANCH (the follow job's commit, empty when nothing moved),
# UNANSWERED (true when upstream did not answer), WAITS (true when main moved or a car of ours was on its way), SAID (the
# last lines of the regeneration), FOLLOWED / GATED / LANDED (the jobs' results), GITHUB_RUN_ID, GITHUB_REPOSITORY,
# RUNNER_TEMP; GH_TOKEN with issues: write, checks: read and contents: write (the upstream-waits/ marker).
# Writes: decided=true to GITHUB_OUTPUT when the follower came to a verdict, which one that waits, was cancelled or got
# no answer did not (scripts/upstream/watch.cs, silent).
#
# Usage:  scripts/upstream/report.sh
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
title="Upstream: $FOLLOWER could not be followed"
ok() { [ "$1" = success ] || [ "$1" = skipped ]; }
decided() { echo "decided=true" >> "${GITHUB_OUTPUT:-/dev/null}"; }
wait_for_main() {
  # Through the API: this checkout is main's tip alone, and may have no object for the follower's commit.
  local refs="repos/$GITHUB_REPOSITORY/git/refs" at="${SHA:-${GITHUB_SHA:-}}"
  gh api -X POST "$refs" -f ref="refs/heads/upstream-waits/$FOLLOWER" -f sha="$at" >/dev/null 2>&1 ||
    gh api -X PATCH "$refs/heads/upstream-waits/$FOLLOWER" -f sha="$at" -F force=true >/dev/null
  echo "::notice::$FOLLOWER waits: $1 It is followed again when main's ci passes, or within three hours."
}

if [ "$FOLLOWED" = cancelled ] || [ "$GATED" = cancelled ] || [ "$LANDED" = cancelled ]; then
  echo "::notice::$FOLLOWER was stopped before it was done: a ci/** run of ours started (upstream.yml, yield, left its mark), or somebody cancelled the run."
  exit 0
fi

if [ "$FOLLOWED" = success ] && [ "${UNANSWERED:-}" = true ]; then
  "$here/issue.sh" --note "$title" "Upstream did not answer, so nothing is known about what moved; the next run tries again: $RUN"
  echo "::notice::upstream of $FOLLOWER did not answer: its issue stays as it is, and the next run tries again."
  exit 0
fi

if [ "${WAITS:-}" = true ]; then
  wait_for_main "main moved under it, or a ci/** run of ours was on its way."
  exit 0
fi

if [ -n "${SHA:-}" ] && [ "$GATED" = success ] && [ "$LANDED" = skipped ]; then
  echo "::notice::$FOLLOWER: a rerun lands nothing. The next run follows it afresh."
  exit 0
fi

if [ "$FOLLOWED" = success ] && ok "$GATED" && ok "$LANDED"; then
  "$here/issue.sh" --close "$title" "Followed: $RUN"
  decided
  exit 0
fi

if [ "$GATED" = failure ] && "$here/main-already-red.sh" "$GITHUB_RUN_ID" "$FOLLOWER / "; then
  wait_for_main "every gate it failed is red on main too."
  exit 0
fi

# The red gates, each with the first thing it said (the RED GATE annotation: the failed test or the compiler's errors).
red_gates() {
  gh api --paginate "repos/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID/jobs?per_page=100" --jq \
    ".jobs[] | select(.conclusion == \"failure\" and (.name | startswith(\"$FOLLOWER / \")) and (.name | contains(\"gates / \"))) | [.id, .html_url, (.name | sub(\".*gates / \"; \"\"))] | @tsv" |
    while IFS=$'\t' read -r id url gate; do
      echo "- [$gate]($url)"
      # Its own line, and never the end of the report: an annotation GitHub does not give leaves the link.
      said="$(gh api "repos/$GITHUB_REPOSITORY/check-runs/$id/annotations" --jq '[.[] | select(.annotation_level == "failure") | .message][0] // ""' 2>/dev/null || true)"
      if [ -n "$said" ]; then printf '\n```\n%s\n```\n\n' "$(head -c 1500 <<<"$said")"; fi
    done
}

body="${RUNNER_TEMP:-/tmp}/upstream-report-$FOLLOWER.md"
{
  if [ "$FOLLOWED" != success ]; then
    echo "\`$FOLLOWER\` moved and could not be regenerated ($RUN). It stopped on:"
    printf '\n```\n%s\n```\n\n' "${SAID:-nothing was said; the log has it}"
    echo "**To do:** run \`scripts/upstream/follow.sh $FOLLOWER\` on main and make the generator take what is new, or decide"
    echo "what it leaves to a person. Land that as a car; the next run follows the rest."
  elif [ "$GATED" = failure ]; then
    echo "What moved upstream of \`$FOLLOWER\` is refused by these gates, which main passes ($RUN):"
    echo
    red_gates
    echo
    echo "**To do:** take the regenerated tree (\`git fetch origin $BRANCH && git switch --detach FETCH_HEAD\`), run the gate's"
    echo "script (\`contributing/gates.md\`), change what the new release asks for, and land it with the regenerated files as a car."
  else
    echo "What moved upstream of \`$FOLLOWER\` passed every gate and could not be landed: $RUN"
    echo
    echo "**To do:** read its \`land\` job. When main has the commit and only its verdict is missing:"
    echo "\`gh workflow run ci.yml -R $GITHUB_REPOSITORY --ref main\`. Otherwise the next run follows it again."
  fi
  echo
  echo "<sub>Opened by \`.github/workflows/upstream-follow.yml\`, which updates this issue rather than opening another, and closes it when $FOLLOWER lands.</sub>"
} > "$body"
"$here/issue.sh" "$title" "$body"
decided
