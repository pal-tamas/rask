#!/usr/bin/env bash
# gate-inputs: scripts/upstream/(follow|issue|main-already-red|report)\.sh$
# What upstream-follow.yml leans on, against a fake `gh` that answers from saved API replies:
# follow.sh names its followers and refuses one it does not have; issue.sh --close closes only the open
# issue of that exact title; main-already-red.sh calls a red main's only when EVERY red gate is red on
# main too — in its last decided ci push run, or in its last decided full run unless a newer ci run passed
# it — and anything else must open the follower's issue.
#
# This decides, with nobody reading it, whether a person is asked. Calling upstream's red main's would
# silence a broken release; the other way round is the daily false alarm it replaces.
#
# Usage:  scripts/tests/upstream-follow.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
tmp="$(mktemp -d -t rask-upstream-follow.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

failures=0
check() {
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s (expected %s, got %s)\n' "$1" "$2" "$3" >&2; failures=$((failures + 1)); fi
}

# The fake: `gh api <url> --jq <expr>` runs jq over $FAKE/<url as a file name>.json; `gh issue list` prints
# $FAKE/issues.json; every call is logged.
mkdir -p "$tmp/bin"
cat > "$tmp/bin/gh" <<'FAKE'
#!/usr/bin/env bash
echo "$*" >> "$FAKE/calls"
case "$1" in
  api)
    shift; url=""; expr="."
    while [ $# -gt 0 ]; do
      case "$1" in --paginate) ;; --jq) expr="$2"; shift ;; *) url="$1" ;; esac
      shift
    done
    jq -r "$expr" "$FAKE/$(printf '%s' "${url%%\?*}" | tr -c 'A-Za-z0-9\n' '_').json" ;;
  issue)
    if [ "$2" = list ]; then cat "$FAKE/issues.json"; fi ;;
esac
FAKE
chmod +x "$tmp/bin/gh"
export PATH="$tmp/bin:$PATH" FAKE="$tmp/fake" GITHUB_REPOSITORY=o/r
reply() { mkdir -p "$FAKE"; printf '%s' "$2" > "$FAKE/$(printf '%s' "$1" | tr -c 'A-Za-z0-9\n' '_').json"; }
jobs() { local out='{"jobs":[' sep=''; for j in "$@"; do out+="$sep{\"name\":\"${j%=*}\",\"conclusion\":\"${j##*=}\"}"; sep=','; done; printf '%s]}' "$out"; }

echo "==> upstream follow"

listed="$("$root/scripts/upstream/follow.sh" --list)"
check "--list names MDN and CLDR"             2 "$(grep -cxE 'mdn|cldr' <<<"$listed")"
status=0; "$root/scripts/upstream/follow.sh" no-such 2>/dev/null || status=$?
check "an unknown follower is refused"        2 "$status"
check "Flux is measured in its own job, not listed" 0 "$(grep -cxE 'flux|flux-parity' <<<"$listed" || true)"

rm -rf "$FAKE"; mkdir -p "$FAKE"
printf '[{"number":7,"title":"Upstream: mdn could not be followed","state":"CLOSED"},{"number":9,"title":"Upstream: mdn could not be followed!","state":"OPEN"}]' > "$FAKE/issues.json"
"$root/scripts/upstream/issue.sh" --close "Upstream: mdn could not be followed" "Followed"
check "--close leaves a closed or other-titled issue" 0 "$(grep -c '^issue close' "$FAKE/calls" || true)"
printf '[{"number":8,"title":"Upstream: mdn could not be followed","state":"OPEN"}]' > "$FAKE/issues.json"
"$root/scripts/upstream/issue.sh" --close "Upstream: mdn could not be followed" "Followed"
check "--close closes the open one"           "issue close 8 --comment Followed" "$(grep '^issue close' "$FAKE/calls")"

# verdict <our jobs> <ci conclusion> <ci jobs> [<full conclusion> <full jobs> [<ci created> <full created>]]
verdict() {
  rm -rf "$FAKE"
  reply repos/o/r/actions/runs/1/jobs "$1"
  reply repos/o/r/actions/workflows/ci.yml/runs "{\"workflow_runs\":[{\"id\":2,\"conclusion\":\"cancelled\",\"created_at\":\"2026-11-09T15:00:00Z\"},{\"id\":3,\"conclusion\":\"$2\",\"created_at\":\"${6:-2026-11-09T13:56:00Z}\"}]}"
  reply repos/o/r/actions/runs/3/jobs "$3"
  reply repos/o/r/actions/workflows/full.yml/runs "{\"workflow_runs\":[{\"id\":4,\"conclusion\":\"${4:-success}\",\"created_at\":\"${7:-2026-11-09T13:56:30Z}\"}]}"
  reply repos/o/r/actions/runs/4/jobs "${5:-$(jobs)}"
  if "$root/scripts/upstream/main-already-red.sh" 1 "mdn / " >/dev/null; then echo main; else echo upstream; fi
}

ours="$(jobs 'mdn / follow=success' 'mdn / gates / benchmarks=failure' 'mdn / gates / templates=failure' 'cldr / gates / unit (1/2)=failure')"
check "every red gate red on main is main's"  main     "$(verdict "$ours" failure "$(jobs 'gates / benchmarks=failure' 'gates / templates=failure' 'gates / unit (1/2)=success')")"
check "one red gate main has not is upstream's" upstream "$(verdict "$ours" failure "$(jobs 'gates / benchmarks=failure' 'gates / templates=success')")"
check "a green main makes every red upstream's" upstream "$(verdict "$ours" success "$(jobs)")"
check "a red outside the gates is the follower's" upstream "$(verdict "$(jobs 'mdn / land=failure')" failure "$(jobs 'gates / benchmarks=failure')")"

# main's ci is scoped: a gate it did not reach is red on main only as full saw it (2026-11-09, CLI build + templates).
reds="$(jobs 'gates / benchmarks=failure' 'gates / templates=failure')"
check "a gate the scoped ci skipped and full failed is main's" main \
  "$(verdict "$ours" success "$(jobs 'gates / benchmarks=skipped' 'gates / templates=skipped')" failure "$reds")"
check "red in ci and red in full together are main's" main \
  "$(verdict "$ours" failure "$(jobs 'gates / benchmarks=failure' 'gates / templates=skipped')" failure "$(jobs 'gates / templates=failure')")"
check "full's red a newer ci passed is upstream's" upstream \
  "$(verdict "$ours" success "$(jobs 'gates / benchmarks=success' 'gates / templates=skipped')" failure "$reds" 2026-11-10T09:00:00Z 2026-11-09T13:56:30Z)"
check "full's red an OLDER ci passed is still main's" main \
  "$(verdict "$ours" success "$(jobs 'gates / benchmarks=success' 'gates / templates=success')" failure "$reds" 2026-11-09T12:00:00Z 2026-11-09T13:56:30Z)"

echo "==> upstream follow: an upstream that did not answer is not nothing moved (#1263)"

# follow.sh over a registry of three fake followers: 0 nothing moved, 75 did not answer, 1 broken.
agg="$tmp/agg"
mkdir -p "$agg/scripts/upstream"
cp "$root/scripts/upstream/follow.sh" "$agg/scripts/upstream/"
for f in moved:0 down:75 broken:1; do
  printf '#!/usr/bin/env bash\necho %s >> "%s/ran"\nexit %s\n' "${f%%:*}" "$agg" "${f##*:}" > "$agg/scripts/upstream/${f%%:*}.sh"
  chmod +x "$agg/scripts/upstream/${f%%:*}.sh"
done
printf '{"followers":[%s]}' \
  '{"name":"moved","kind":"regenerate","run":"scripts/upstream/moved.sh"},{"name":"down","kind":"regenerate","run":"scripts/upstream/down.sh"},{"name":"broken","kind":"regenerate","run":"scripts/upstream/broken.sh"}' \
  > "$agg/scripts/upstream/followers.json"
exited() { "$@" && echo 0 || echo $?; }
check "one follower whose upstream did not answer exits 75"   75 "$(exited "$agg/scripts/upstream/follow.sh" down)"
rm -f "$agg/ran"
check "...and the ones after it are still followed"           75 "$(exited "$agg/scripts/upstream/follow.sh" down moved)"
check "...both of them"                                       "down moved" "$(tr '\n' ' ' < "$agg/ran" | sed 's/ $//')"
check "a broken follower is a failure, whatever else did not answer" 1 "$(exited "$agg/scripts/upstream/follow.sh" down broken)"
check "nothing moved is 0"                                    0 "$(exited "$agg/scripts/upstream/follow.sh" moved)"

# report.sh: what the report job does with the follower's issue.
# report <unanswered> <followed> <gated> <landed> — the issue.sh / gh calls it made
report() {
  rm -rf "$FAKE"; mkdir -p "$FAKE"
  printf '[{"number":12,"title":"Upstream: tiptap could not be followed","state":"OPEN"}]' > "$FAKE/issues.json"
  FOLLOWER=tiptap RUN=https://run/5 SHA="" BRANCH="" UNANSWERED="$1" FOLLOWED="$2" GATED="$3" LANDED="$4" \
    GITHUB_RUN_ID=5 RUNNER_TEMP="$tmp" "$root/scripts/upstream/report.sh" >/dev/null
  grep -E '^issue (close|comment|reopen|edit|create)' "$FAKE/calls" | cut -d' ' -f1-3 || true
}
check "upstream did not answer: the open issue gets a note and stays open" "issue comment 12" "$(report true success skipped skipped)"
check "nothing moved, upstream answering: the open issue closes"            "issue close 12"   "$(report "" success skipped skipped)"
check "what moved landed: the open issue closes"                            "issue close 12"   "$(report "" success success success)"
printf '[]' > "$FAKE/issues.json"
rm -f "$FAKE/calls"
FOLLOWER=tiptap RUN=https://run/5 UNANSWERED=true FOLLOWED=success GATED=skipped LANDED=skipped GITHUB_RUN_ID=5 RUNNER_TEMP="$tmp" \
  "$root/scripts/upstream/report.sh" >/dev/null
check "upstream did not answer and no issue is open: none is opened" 0 "$(grep -cE '^issue (comment|create|reopen|edit)' "$FAKE/calls" || true)"

if [ "$failures" -gt 0 ]; then
  echo "upstream follow: $failures check(s) failed" >&2
  exit 1
fi
echo "upstream follow: all checks passed"
