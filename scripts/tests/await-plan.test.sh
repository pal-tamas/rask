#!/usr/bin/env bash
# gate-inputs: scripts/lib/(await_plan|site_key|prerender_prebuilt|build_prerender_companion)\.sh|scripts/run-e2e-local\.sh|\.github/workflows/gates\.yml
# The site job's wait for the plan (scripts/lib/await_plan.sh): over a fake `gh` that answers the jobs API from a
# script of states, one per ask.
#
# Usage:  scripts/tests/await-plan.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
tmp="$(mktemp -d -t rask-await-plan.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

failures=0
checked=0
check() {
  checked=$((checked + 1))
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s (expected "%s", got "%s")\n' "$1" "$2" "$3" >&2; failures=$((failures + 1)); fi
}

# The fake gh: each call prints the jobs JSON of the next line of $FAKE_STATES ("<name>|<status>|<conclusion>", or
# "-" for a run that lists no job yet), and pipes it through the --jq it was given, as gh does.
mkdir -p "$tmp/bin"
cat >"$tmp/bin/gh" <<'FAKE'
#!/usr/bin/env bash
n=$(($(cat "$FAKE_COUNT" 2>/dev/null || echo 0) + 1)); echo "$n" >"$FAKE_COUNT"
line="$(sed -n "${n}p" "$FAKE_STATES")"; [ -n "$line" ] || line="$(tail -1 "$FAKE_STATES")"
echo "$*" >>"$FAKE_ARGS"
jq_filter=""; while [ $# -gt 0 ]; do [ "$1" = "--jq" ] && jq_filter="$2"; shift; done
if [ "$line" = "-" ]; then json='{"jobs":[]}'
else IFS='|' read -r name status conclusion <<<"$line"
  json="$(jq -n --arg n "$name" --arg s "$status" --arg c "$conclusion" \
    '{jobs: [{name: "gates / planner", status: "queued", conclusion: null}, {name: $n, status: $s, conclusion: (if $c == "" then null else $c end)}]}')"
fi
jq -r "$jq_filter" <<<"$json"
FAKE
chmod +x "$tmp/bin/gh"

wait_for() {  # states... -> exit status; the output in $tmp/out (JOB: the job waited for, default the plan)
  printf '%s\n' "$@" >"$tmp/states"; rm -f "$tmp/count" "$tmp/args"
  env PATH="$tmp/bin:$PATH" FAKE_STATES="$tmp/states" FAKE_COUNT="$tmp/count" FAKE_ARGS="$tmp/args" \
    GITHUB_REPOSITORY=o/r GITHUB_RUN_ID=7 GITHUB_RUN_ATTEMPT=2 AWAIT_PLAN_EVERY=0 AWAIT_PLAN_FOR="${LIMIT:-30}" \
    bash "$root/scripts/lib/await_plan.sh" ${JOB:+"$JOB"} >"$tmp/out" 2>&1
}

echo "==> the plan succeeds"
wait_for "-" "gates / plan|queued|" "gates / plan|in_progress|" "gates / plan|completed|success"; status=$?
check "the wait ends 0" "0" "$status"
check "...after asking until the plan ended" "4" "$(cat "$tmp/count")"
check "...each time this run's attempt's jobs" "0" "$(grep -vc 'actions/runs/7/attempts/2/jobs' "$tmp/args")"
check "...not the job whose name only begins with plan" "1" "$(grep -c 'the plan succeeded' "$tmp/out")"

echo "==> called on its own, the job is plain \"plan\""
wait_for "plan|completed|success"; status=$?
check "the wait ends 0" "0" "$status"

echo "==> the site waits for the prerender companion the same way"
check "another job's success is not the companion's" "4" "$(LIMIT=0 JOB="prerender companion" wait_for "gates / plan|completed|success"; echo $?)"
JOB="prerender companion" wait_for "gates / prerender companion|in_progress|" "gates / prerender companion|completed|success"; status=$?
check "the companion's success ends the wait" "0" "$status"
JOB="prerender companion" wait_for "gates / prerender companion|completed|failure"; status=$?
check "...and its failure ends it 3" "3" "$status"

echo "==> the plan fails or is cancelled"
wait_for "gates / plan|in_progress|" "gates / plan|completed|failure"; status=$?
check "the wait ends 3: nothing to publish" "3" "$status"
wait_for "gates / plan|completed|cancelled"; status=$?
check "...cancelled too" "3" "$status"

echo "==> the plan never ends"
LIMIT=0 wait_for "gates / plan|in_progress|"; status=$?
check "the wait gives up: 4" "4" "$status"

echo "==> the workflow"
gates="$root/.github/workflows/gates.yml"
site="$(sed -n '/^  site:$/,/^  companion:$/p' "$gates")"
# Since 2026-12-19 the site job needs the plan: it runs only when the plan selects a browser shard and found no earlier
# run that published the site (`site_run`), so a run that takes one holds no runner to find that out.
check "the site job needs the plan" "1" "$(grep -c '^    needs: plan$' <<<"$site")"
check "...and runs only for a site no earlier run published" "1" \
  "$(grep -c "^    if: needs.plan.outputs.site_gates != '\[\]' && needs.plan.outputs.site_run == ''$" <<<"$site")"
check "the plan looks the site up" "1" "$(grep -c 'site_run: \${{ steps.taken.outputs.site_run }}' "$gates")"
check "the browser shards still start only when the plan selects them" "1" \
  "$(sed -n '/^  site-gate:$/,/^    name:/p' "$gates" | grep -c "needs.plan.outputs.site_gates != '\[\]'")"
check "...after the site job, or with none when the plan found the site" "1" \
  "$(sed -n '/^  site-gate:$/,/^    name:/p' "$gates" | grep -c "needs.site.result == 'skipped' && needs.plan.outputs.site_run != ''")"
check "...driving the site the plan found when there is no site job" "1" \
  "$(grep -c 'SITE_RUN: \${{ needs.site.outputs.run || needs.plan.outputs.site_run }}' "$gates")"

companion="$(sed -n '/^  companion:$/,/^  gate:$/p' "$gates")"
check "the companion job needs the plan too, and runs when the site job does" "2" \
  "$(grep -cE "^    needs: plan$|^    if: needs.plan.outputs.site_gates != '\[\]' && needs.plan.outputs.site_run == ''$" <<<"$companion")"
check "...is named as the site waits for it" "1" "$(grep -c '^    name: prerender companion$' <<<"$companion")"
check "...and hands the companion over as the artifact the site downloads" "2" "$(grep -c 'name: prerender-companion$' "$gates")"
check "...without asking again whether the site was published: the plan's answer is both jobs'" "0" "$(grep -c 'site_key.sh' <<<"$companion")"
check "the site's publish renders no page itself" "1" "$(grep -c "RASK_PRERENDER_LATER: '1'" <<<"$site")"
check "...and the pages are proven the same bytes after they are rendered" "1" \
  "$(awk '/name: Prerender the pages/ { p = NR } /name: Prove the publish reproducible/ && p { print "after"; exit }' <<<"$site" | grep -c after)"

echo
[ "$failures" = 0 ] && { echo "await-plan: all $checked passed."; exit 0; }
echo "await-plan: $failures of $checked failed." >&2
exit 1
