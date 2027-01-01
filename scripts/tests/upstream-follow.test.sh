#!/usr/bin/env bash
# gate-inputs: scripts/upstream/((follow|issue|main-already-red|report)\.sh|(watch|chain)\.cs|followers\.json)$
# What upstream.yml leans on, against a fake `gh` that answers from saved API replies:
# follow.sh names its followers and refuses one it does not have; issue.sh --close closes only the open
# issue of that exact title; main-already-red.sh calls a red main's only when EVERY red gate is red on
# main too — in its last decided ci push run, or in its last decided full run unless a newer ci run passed
# it — and anything else must open the follower's issue.
#
# watch.cs names who has to look, says when what moved may go beside a ci/** run of ours, makes way for one that starts, and says when
# followers have not looked for days. chain.cs makes one chain of everything that waits.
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
    shift; url=""; expr="."; write=""
    while [ $# -gt 0 ]; do
      case "$1" in --paginate) ;; --jq) expr="$2"; shift ;; -X) write=1; shift ;; -f|-F) shift ;; *) url="$1" ;; esac
      shift
    done
    [ -z "$write" ] || exit 0
    [ -f "$FAKE/$(printf '%s' "${url%%\?*}" | tr -c 'A-Za-z0-9\n' '_').json" ] || exit 1
    jq -r "$expr" "$FAKE/$(printf '%s' "${url%%\?*}" | tr -c 'A-Za-z0-9\n' '_').json" ;;
  issue)
    if [ "$2" = list ]; then cat "$FAKE/issues.json"; fi
    while [ $# -gt 0 ]; do if [ "$1" = --body-file ]; then cp "$2" "$FAKE/body"; fi; shift; done ;;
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
  '{"name":"moved","run":"scripts/upstream/moved.sh"},{"name":"down","run":"scripts/upstream/down.sh"},{"name":"broken","run":"scripts/upstream/broken.sh"}' \
  > "$agg/scripts/upstream/followers.json"
exited() { "$@" && echo 0 || echo $?; }
check "one follower whose upstream did not answer exits 75"   75 "$(exited "$agg/scripts/upstream/follow.sh" down)"
rm -f "$agg/ran"
check "...and the ones after it are still followed"           75 "$(exited "$agg/scripts/upstream/follow.sh" down moved)"
check "...both of them"                                       "down moved" "$(tr '\n' ' ' < "$agg/ran" | sed 's/ $//')"
check "a broken follower is a failure, whatever else did not answer" 1 "$(exited "$agg/scripts/upstream/follow.sh" down broken)"
check "nothing moved is 0"                                    0 "$(exited "$agg/scripts/upstream/follow.sh" moved)"

# follow.sh --kept: a follower that changed another's file is stopped before its commit.
git -C "$agg" init -q
printf '{"followers":[{"name":"moved","run":"x","outputs":["src/*.g.cs","CHANGELOG.md"]}]}' > "$agg/scripts/upstream/followers.json"
mkdir -p "$agg/src/deep"; touch "$agg/src/a.g.cs" "$agg/src/b.cs" "$agg/CHANGELOG.md"
git -C "$agg" add -A && git -C "$agg" -c user.name=t -c user.email=t@t commit -qm t
echo 1 > "$agg/src/a.g.cs"; echo 1 > "$agg/src/deep/new.g.cs"; echo 1 > "$agg/CHANGELOG.md"
check "its own files, a new one among them, are its to change" 0 "$(exited "$agg/scripts/upstream/follow.sh" --kept moved)"
echo 1 > "$agg/src/b.cs"; echo 1 > "$agg/stray"
check "a file that is not among its outputs stops it, named" "2 1" \
  "$("$agg/scripts/upstream/follow.sh" --kept moved | grep -cE 'src/b\.cs$|stray$') $("$agg/scripts/upstream/follow.sh" --kept moved >/dev/null && echo 0 || echo $?)"

dotnet build "$root/scripts/upstream/watch.cs" -o "$tmp/watch" >"$tmp/build.log" 2>&1 || { tail -20 "$tmp/build.log" >&2; echo "upstream watch: it did not build" >&2; exit 1; }
export UPSTREAM_WATCH="$tmp/watch/watch.dll" GH_PAUSE=0 YIELD_EVERY=0

# report.sh: what the report job does with the follower's issue.
# report <unanswered> <followed> <gated> <landed> [<sha> [<waits>]] — the issue.sh / gh calls it made, the mark it wrote or took away, then "decided"
issues='[{"number":12,"title":"Upstream: images could not be followed","state":"OPEN"}]'
report() {
  rm -rf "$FAKE"; mkdir -p "$FAKE"
  printf '%s' "$issues" > "$FAKE/issues.json"
  reply repos/o/r/actions/runs/5/jobs '{"jobs":[{"id":77,"html_url":"https://job/77","name":"images alone / unit 1/6","conclusion":"failure"},{"id":78,"html_url":"https://job/78","name":"gates / unit 9/9","conclusion":"failure"}]}'
  reply repos/o/r/check-runs/77/annotations '[{"annotation_level":"failure","message":"RED GATE: unit 1/6: UiEditorTests.It_opens"}]'
  reply repos/o/r/actions/workflows/ci.yml/runs '{"workflow_runs":[{"id":3,"conclusion":"success","created_at":"2026-11-09T13:56:00Z"}]}'
  reply repos/o/r/actions/workflows/full.yml/runs '{"workflow_runs":[]}'
  reply repos/o/r/commits/main '{"commit":{"tree":{"sha":"t"}}}'
  : > "$tmp/output"; : > "$FAKE/calls"
  FOLLOWER=images RUN=https://run/5 SHA="${5:-}" BRANCH="${5:+upstream/images/5}" UNANSWERED="$1" FOLLOWED="$2" GATED="$3" LANDED="$4" WAITS="${6:-false}" \
    SAID="the growth is 9000 bytes" GITHUB_RUN_ID=5 UNDER="images alone" GITHUB_OUTPUT="$tmp/output" RUNNER_TEMP="$tmp" "$root/scripts/upstream/report.sh" >/dev/null
  { grep -E '^issue (close|comment|reopen|edit|create)' "$FAKE/calls" | cut -d' ' -f1-3 || true
    grep -oE 'upstream-waits/[a-z-]+' "$FAKE/calls" | sort -u || true
    if grep -qx 'decided=true' "$tmp/output"; then echo decided; fi; } | tr '\n' ' ' | sed 's/ $//'
}
check "upstream did not answer: the open issue gets a note and stays open" "issue comment 12"         "$(report true success skipped skipped)"
check "nothing moved, upstream answering: the open issue closes"            "issue close 12 upstream-waits/images decided" "$(report "" success skipped skipped)"
check "what moved landed: the open issue closes"                            "issue close 12 upstream-waits/images decided" "$(report "" success success success abc)"
check "main moved, or a car of ours was on its way: it waits, no issue"     "upstream-waits/images"    "$(report "" success success success abc true)"
check "...and so when main moved while it was generated"                    "upstream-waits/images"    "$(report "" success skipped skipped "" true)"
check "a rerun lands nothing, and says nothing"                             ""                         "$(report "" success success skipped abc)"
check "a run stopped for a car of ours asks nobody"                         ""                         "$(report "" success cancelled skipped abc)"
check "a gate main passes is a person's: the issue is opened"               "issue reopen 12 issue edit 12 upstream-waits/images decided" "$(report "" success failure skipped abc)"
check "...naming the gate, what it said and what to do"                     3 "$(grep -cE '\[unit 1/6\]\(https://job/77\)|RED GATE: unit 1/6: UiEditorTests.It_opens|^\*\*To do:\*\* take the regenerated tree' "$FAKE/body")"
check "a generator that stopped is a person's too"                          "issue reopen 12 issue edit 12 upstream-waits/images decided" "$(report "" failure skipped skipped)"
check "...naming what it stopped on and what to do"                         2 "$(grep -cE '^the growth is 9000 bytes$|^\*\*To do:\*\* run `scripts/upstream/follow.sh images`' "$FAKE/body")"
issues='[]'
check "upstream did not answer and no issue is open: none is opened"        ""                         "$(report true success skipped skipped)"

echo "==> upstream watch: every follower looks every day, and what moved goes when it may"
watch() { (cd "$root" && dotnet "$tmp/watch/watch.dll" "$@") >"$tmp/said" 2>&1 && echo 0 || echo $?; }
ago() { python3 -c 'import datetime, sys; print((datetime.datetime.now(datetime.timezone.utc) - datetime.timedelta(hours=float(sys.argv[1]))).strftime("%Y-%m-%dT%H:%M:%SZ"))' "$1"; }
export WATCH_HOUR=12
# ours <status> <conclusion> <hours ago> [<branch standing at the run's commit>]
ours() {
  rm -rf "$FAKE"; mkdir -p "$FAKE"
  reply repos/o/r/actions/runs "{\"workflow_runs\":[
    {\"id\":1,\"status\":\"in_progress\",\"conclusion\":null,\"head_branch\":\"main\",\"head_sha\":\"m\",\"updated_at\":\"$(ago 0)\",\"path\":\".github/workflows/ci.yml\"},
    {\"id\":2,\"status\":\"$1\",\"conclusion\":\"$2\",\"head_branch\":\"ci/car\",\"head_sha\":\"abc\",\"updated_at\":\"$(ago "$3")\",\"path\":\".github/workflows/full.yml\"}]}"
  reply repos/o/r/git/matching-refs/heads/ci/ "$(jq -nc --arg branch "${4:-}" '[$branch | select(length > 0) | {ref: "refs/heads/\(.)", object: {sha: "abc"}}]')"
  reply repos/o/r/commits/main '{"commit":{"tree":{"sha":"t"}}}'
}
# waits <follower> <hours>
waits() {
  reply repos/o/r/git/matching-refs/heads/upstream-waits/ "[{\"ref\":\"refs/heads/upstream-waits/$1\",\"object\":{\"sha\":\"w\"}}]"
  reply repos/o/r/git/commits/w "{\"committer\":{\"date\":\"$(ago "$2")\"}}"
}
ours completed failure 1 ci/car
check "a red car is on nobody's way, and main's own run is not ours" 0 "$(watch may)"
ours in_progress "" 0 ci/car
check "a ci/** run that is going: what moved waits"         3 "$(watch may)"
check "...but not between 01:00 and 05:00 UTC"              "0 0 3" "$(WATCH_HOUR=1 watch may) $(WATCH_HOUR=4 watch may) $(WATCH_HOUR=5 watch may)"
waits mdn 23
check "...nor once it has waited for a day: not yet"        3 "$(watch may)"
waits mdn 25
check "...now"                                              0 "$(watch may)"
ours queued "" 0 ci/car
check "a ci/** run that is queued as well"                  3 "$(watch may)"
ours completed success 1 ci/car
check "a car that passed and has not landed"                3 "$(watch may)"
ours completed success 1
check "...one that landed (its branch is gone) is done"     0 "$(watch may)"
ours completed success 13 ci/car
check "...one nobody landed for half a day is not waited for" 0 "$(watch may)"
ours completed success 1 ci/car
reply repos/o/r/actions/runs "$(jq --arg now "$(ago 0)" '.workflow_runs += [.workflow_runs[1] | .id = 3 | .conclusion = "cancelled" | .updated_at = $now]' "$FAKE/repos_o_r_actions_runs.json")"
check "...a run cancelled since is no verdict: the car still waits to land" 3 "$(watch may)"
rm -rf "$FAKE"; mkdir -p "$FAKE"
check "GitHub not answering is no leave"                    3 "$(watch may)"

ours in_progress "" 0 ci/car
waits mdn 5
check "a mark that stands keeps its day"                    "0 0" "$(watch wait mdn) $(grep -c 'X POST' "$FAKE/calls" || true)"
check "...and a new one is a commit of its own"             "0 2" "$(watch wait images) $(grep -cE 'X POST repos/o/r/git/(commits|refs)' "$FAKE/calls" || true)"

followers_jobs() { jobs_json "$@" > "$FAKE/repos_o_r_actions_runs_5_jobs.json"; }
jobs_json() { local out='{"jobs":[' sep=''; for j in "$@"; do out+="$sep{\"name\":\"${j%=*}\",\"status\":\"${j##*=}\"}"; sep=','; done; printf '%s]}' "$out"; }
cancelled() { grep -c '^run cancel 5 --repo o/r$' "$FAKE/calls" || true; }
ours in_progress "" 0 ci/car
followers_jobs 'mdn=completed' 'chain=completed' 'gates / unit 1/6=in_progress' 'yield=in_progress'
check "a car that starts under the gates: the run ends"     "0 1" "$(watch yield 5) $(cancelled)"
# what <the run's jobs, while they go on>: it looks again and again, and the jobs end only after its third look.
goes_on() {
  followers_jobs "$@"
  (until [ "$(cat "$FAKE/calls" 2>/dev/null | grep -c 'runs/5/jobs')" -ge 3 ]; do sleep 0.1; done
   jobs_json 'mdn=completed' 'yield=in_progress' > "$tmp/done.json"; mv "$tmp/done.json" "$FAKE/repos_o_r_actions_runs_5_jobs.json") &
  echo "$(watch yield 5) $(cancelled)"
  wait
}
ours in_progress "" 0 ci/car
check "a look goes on beside it"                            "0 0" "$(goes_on 'mdn=in_progress' 'yield=in_progress')"
ours in_progress "" 0 ci/car
check "a landing is not cut in half by it"                  "0 0" "$(goes_on 'gates / unit 1/6=queued' 'land=in_progress')"
ours in_progress "" 0 ci/car; waits mdn 25
check "gates that have waited for a day go on"              "0 0" "$(goes_on 'gates / unit 1/6=in_progress')"

# looked <hours since the list changed> <upstream.yml's state> <nightly.yml's state> <the names a run looked for> <watch's arguments>
looked() {
  rm -rf "$FAKE"; mkdir -p "$FAKE"
  printf '[]' > "$FAKE/issues.json"
  reply repos/o/r/commits "[{\"commit\":{\"committer\":{\"date\":\"$(ago "$1")\"}}}]"
  reply repos/o/r/actions/workflows/upstream.yml "{\"state\":\"$2\"}"
  reply repos/o/r/actions/workflows/nightly.yml "{\"state\":\"$3\"}"
  reply repos/o/r/actions/workflows/upstream.yml/runs '{"workflow_runs":[{"id":5,"conclusion":"success"}]}'
  reply repos/o/r/actions/runs/5/jobs "$(for name in $4; do printf '%s\n' "$name"; done | jq -Rn '{jobs: ([inputs | {name: ., steps: [{name: "Looked", conclusion: "success"}]}] + [{name: "shadcn", steps: [{name: "Looked", conclusion: "skipped"}]}])}')"
  [ -z "${WAITING:-}" ] || waits $WAITING
  watch "${@:5}"
}
all="$(tr '\n' ' ' <<<"$listed")"
created() { grep -c '^issue create' "$FAKE/calls" || true; }
body() { grep -cE "$1" "$FAKE/body" || true; }
check "due names who has not looked"   "0 mdn" "$(looked 200 active active "${all/mdn /}" due) $(cat "$tmp/said")"
check "...and nobody once all have"                         "0 " "$(looked 200 active active "$all" due) $(cat "$tmp/said")"
check "...and everybody when GitHub does not say"           "$(wc -l <<<"$listed" | tr -d ' ')" "$(rm -rf "$FAKE"; mkdir -p "$FAKE"; watch due >/dev/null; wc -l < "$tmp/said" | tr -d ' ')"
check "every follower looked: nothing is said"              "0 0" "$(looked 200 active active "$all" silent 36) $(created)"
check "one that has not is named"                           "0 1" "$(looked 200 active active "${all/mdn /}" silent 36) $(body '^No look at their upstream for 36 hours: `mdn`\.')"
check "a switched-off workflow is said, with the way back"  "0 1" "$(looked 200 disabled_manually active "$all" silent 36) $(body '^gh workflow enable upstream\.yml -R o/r$')"
check "...nightly.yml, which asks the same, as well"        "0 1" "$(looked 200 active disabled_inactivity "$all" silent 36) $(body '^gh workflow enable nightly\.yml -R o/r$')"
check "what moved and never lands is named"                 "0 1" "$(WAITING='cldr 73' looked 200 active active "$all" silent 36) $(body '^Something moved and has waited to land for 72 hours: `cldr`\.')"
check "a list younger than that is given its days"          "0 0" "$(looked 5 active active "" silent 36) $(created)"

echo "==> upstream chain: everything that waits, one commit each"
dotnet build "$root/scripts/upstream/chain.cs" -o "$tmp/chain" >"$tmp/build.log" 2>&1 || { tail -20 "$tmp/build.log" >&2; echo "upstream chain: it did not build" >&2; exit 1; }
git init -q --bare "$tmp/origin.git"
git clone -q "$tmp/origin.git" "$tmp/repo" 2>/dev/null
(
  cd "$tmp/repo"
  git config user.name t; git config user.email t@t; git checkout -q -b main
  mkdir -p scripts/upstream
  printf '{"followers":[{"name":"one"},{"name":"two"},{"name":"meets"},{"name":"had"},{"name":"looked"}]}' > scripts/upstream/followers.json
  printf '# Changelog\n' > CHANGELOG.md; echo 1 > one; echo 1 > two; echo 1 > had
  git add -A; git commit -qm main; git push -q origin main
  found() { git checkout -q -B found main; shift; "$@"; git add -A; git commit -qm "chore: follow upstream ($name)"; git push -q origin "found:refs/heads/upstream/$name/7"; [ "$name" = looked ] || git push -q origin "main:refs/heads/upstream-waits/$name"; }
  name=one; found _ sh -c 'echo 2 > one; echo "- one" >> CHANGELOG.md'
  name=two; found _ sh -c 'echo 2 > two; echo "- two" >> CHANGELOG.md'
  name=meets; found _ sh -c 'echo 3 > one'
  name=had; found _ sh -c 'echo 2 > had'
  name=looked; found _ sh -c 'echo 2 > looked'
  git checkout -q main; echo 2 > had; git commit -qam "had already"
)
rm -rf "$FAKE"; mkdir -p "$FAKE"
chain() { : > "$tmp/out"; (cd "$tmp/repo" && GITHUB_OUTPUT="$tmp/out" dotnet "$tmp/chain/chain.dll" "$@") >"$tmp/said" 2>&1 || cat "$tmp/said" >&2; }
put() { sed -n "s/^$1=//p" "$tmp/out"; }
chain make
check "what goes onto main and onto each other is one chain" '["one","two"]' "$(put names)"
check "...a commit each, both their lines in the changelog"  "2 3" "$(git -C "$tmp/repo" rev-list --count "$(put base)..$(put sha)") $(wc -l < "$tmp/repo/CHANGELOG.md" | tr -d ' ')"
check "...each named with its own commit, and with the chain as far as it" "$(git -C "$tmp/repo" ls-remote origin refs/heads/upstream/two/7 | cut -f1) $(put sha)" \
  "$(put commits | jq -r '.[1] | "\(.own) \(.chained)"')"
check "one that meets another's lines waits, and what main has or does not wait is left out" 1 "$(grep -c '^meets: does not go onto' "$tmp/said")"
git -C "$tmp/repo" push -q origin --delete upstream-waits/one upstream-waits/two upstream-waits/meets upstream-waits/had; git -C "$tmp/repo" reset -q --hard origin/main
chain make
check "with nobody waiting there is nothing to gate"         "[] " "$(put names) $(put sha)"

commits='[{"follower":"mdn"},{"follower":"tools"},{"follower":"shadcn"}]'
# blame <commits> <the run's jobs>: alone | beside | before
blame() { local of="$1"; shift; reply repos/o/r/actions/runs/5/jobs "$(jobs "$@")"; chain blame 5 "$of"; echo "$(put alone)|$(put beside)|$(put before)"; }
reply repos/o/r/actions/runs/5/jobs "$(jobs 'gates / unit 1/6=failure' 'gates / devtools E2E + WASM E2E=failure' 'gates / format=success' 'tools=failure')"
chain reds 5
check "the gates that refused, as gates.yml's only takes them" '^unit.1.6$|^devtools.E2E...WASM.E2E$' "$(put reds)"
check "who is red alone is refused, and nobody else"         "tools||"           "$(blame "$commits" 'gates / unit 1/6=failure' 'mdn alone / unit 1/6=success' 'tools alone / unit 1/6=failure' 'shadcn alone / unit 1/6=success')"
check "two of them may be"                                   "mdn tools||"       "$(blame "$commits" 'mdn alone / unit 1/6=failure' 'tools alone / templates=failure')"
check "red only together: the first the chain is red with, and those before it" "|shadcn|mdn tools" "$(blame "$commits" 'mdn beside / unit 1/6=success' 'tools beside / unit 1/6=success' 'shadcn beside / unit 1/6=failure')"
check "...and not those after it, which are red with it"     "|tools|mdn"        "$(blame "$commits" 'tools beside / unit 1/6=failure' 'shadcn beside / unit 1/6=failure')"
check "one in the chain is the one"                          "mdn||"             "$(blame '[{"follower":"mdn"}]' 'gates / unit 1/6=failure')"
check "a gate that changed its mind refuses nobody"          "||"                "$(blame "$commits" 'gates / unit 1/6=failure' 'mdn alone / unit 1/6=success')"

if [ "$failures" -gt 0 ]; then
  echo "upstream follow: $failures check(s) failed" >&2
  exit 1
fi
echo "upstream follow: all checks passed"
