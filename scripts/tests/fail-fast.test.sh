#!/usr/bin/env bash
# Tests for scripts/lib/fail_fast.sh — what a red gate says about itself, and how a gate is stopped when another
# one went red, against a fake `curl` that answers the two REST calls the watch makes.
#
#   red   names the gate: an annotation and summary with the first compiler errors (deduplicated) or the first
#         failed test with the lines under it, the command for the whole log, the red-gate file; nothing for a
#         gate the watch stopped.
#   run   passes the command's status through, keeps its log, hides the token from it, and — once the red-gate
#         artifact exists — stops it, ending red with a `stopped (not red)` annotation naming the red gate.
#
# Usage:  scripts/tests/fail-fast.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
script="$root/scripts/lib/fail_fast.sh"
tmp="$(mktemp -d -t rask-fail-fast-test.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

failures=0
fail() { echo "  FAIL $*" >&2; failures=$((failures + 1)); }
ok() { echo "  ok   $*"; }
expect() { # name haystack needle
  if grep -qF -- "$3" <<<"$2"; then ok "$1"; else fail "$1: no '$3' in: $2"; fi
}
check() { # name test...
  local name="$1"
  shift
  if "$@"; then ok "$name"; else fail "$name"; fi
}
refute() { # name haystack needle
  if grep -qF -- "$3" <<<"$2"; then fail "$1: unexpected '$3' in: $2"; else ok "$1"; fi
}

# A fresh runner: its temp, summary and output files.
# A gate running this inside a re-run (attempt 2 and on) must not see its own attempt here: the fakes are attempt 1's.
unset GITHUB_RUN_ATTEMPT
runner() {
  rm -rf "$tmp/runner"
  mkdir -p "$tmp/runner/temp"
  export RUNNER_TEMP="$tmp/runner/temp" GITHUB_STEP_SUMMARY="$tmp/runner/summary" GITHUB_OUTPUT="$tmp/runner/output"
  : > "$GITHUB_STEP_SUMMARY"
  : > "$GITHUB_OUTPUT"
}
export GITHUB_RUN_ID=42 GITHUB_REPOSITORY=owner/repo GITHUB_API_URL=http://api.invalid
# A gate job runs this test with fail fast on: none of its settings may leak into the cases.
unset RASK_FAIL_FAST RASK_FAIL_FAST_POLL FAIL_FAST_TOKEN JOB_ID GATE_NAME

echo "red: compiler errors"
runner
printf '%s\n' 'Build started' \
  '/w/src/A.cs(3,1): error CS1002: ; expected [/w/src/A.csproj]' \
  '/w/src/B.cs(9,5): error RS0016: Symbol X is not part of the declared public API [/w/src/B.csproj]' \
  'Build FAILED.' \
  '/w/src/A.cs(3,1): error CS1002: ; expected [/w/src/A.csproj]' > "$RUNNER_TEMP/gate.log"
out="$(RASK_FAIL_FAST=1 JOB_ID=777 bash "$script" red 'unit 1/4')"
expect "annotation titled" "$out" '::error title=RED GATE: unit 1/4::RED GATE: unit 1/4 — its first errors:%0A'
expect "first error" "$out" '/w/src/A.cs(3,1): error CS1002: ; expected%0A/w/src/B.cs(9,5): error RS0016'
expect "the whole log's command" "$out" 'gh run view --job 777 --repo owner/repo --log-failed'
refute "no project suffix" "$out" '[/w/src/A.csproj]'
check "deduplicated" [ "$(grep -o 'error CS1002' <<<"$out" | wc -l | tr -d ' ')" = 1 ]
expect "summary" "$(cat "$GITHUB_STEP_SUMMARY")" '## Red gate: unit 1/4'
expect "red=true" "$(cat "$GITHUB_OUTPUT")" 'red=true'
expect "artifact file" "$(cat "$RUNNER_TEMP/red-gate/red-gate.txt")" 'error RS0016'

echo "red: a failed test"
runner
printf '%s\n' '  Passed A.B(line: "/src/C.cs(12,3): error CS0103:"···) [3 ms]' \
  '  Failed Rask.Core.Tests.Thing.Renders_the_title [12 ms]' \
  '  Error Message:' \
  '   Assert.Equal() Failure: Strings differ' \
  'Failed!  - Failed: 1, Passed: 9' > "$RUNNER_TEMP/gate.log"
printf 'a line with a null \000 byte\n' >> "$RUNNER_TEMP/gate.log"
out="$(bash "$script" red 'unit 2/4' 2>/dev/null)"
refute "a passed test is not the red" "$out" 'CS0103'
expect "the failed test" "$out" 'Failed Rask.Core.Tests.Thing.Renders_the_title [12 ms]'
expect "its message" "$out" 'Assert.Equal() Failure: Strings differ'
expect "the run's command without a job id" "$out" 'gh run view 42 --repo owner/repo --log-failed'
refute "no artifact without fail fast" "$(cat "$GITHUB_OUTPUT")" 'red=true'
check "no red-gate file without fail fast" [ ! -e "$RUNNER_TEMP/red-gate" ]

echo "red: a gate script test"
runner
printf '%s\n' 'affected-projects: 42 checks, 0 failed.' \
  '  ok   a run cancelled because a gate failed is a red base' \
  '  ok   the FAIL line of a passing check' \
  '  FAIL names the red gate: no such line' \
  'run-unit-local: gate script test FAILED: scripts/tests/x.test.sh' > "$RUNNER_TEMP/gate.log"
out="$(bash "$script" red 'analyzers 1/5')"
expect "the FAIL line" "$out" 'FAIL names the red gate: no such line'
expect "the failed test script" "$out" 'gate script test FAILED: scripts/tests/x.test.sh'
refute "no passing check" "$out" 'ok   a run cancelled'
refute "no passing check naming FAIL" "$out" 'of a passing check'
refute "no '0 failed'" "$out" '0 failed'

echo "red: a gate that never started"
runner
out="$(bash "$script" red 'unit 3/4')"
expect "says the setup failed" "$out" 'The gate never started'

echo "red: a gate the watch stopped"
runner
echo 'unit 1/4' > "$RUNNER_TEMP/fail-fast-stopped"
echo 'error CS1002: x' > "$RUNNER_TEMP/gate.log"
out="$(RASK_FAIL_FAST=1 bash "$script" red 'templates')"
check "says nothing" [ -z "$out" ]
expect "red=false" "$(cat "$GITHUB_OUTPUT")" 'red=false'

echo "run: status, log, token"
runner
set +e
out="$(FAIL_FAST_TOKEN=secret GATE_NAME=g bash "$script" run 'echo "token=${FAIL_FAST_TOKEN:-none}"; exit 3')"
status=$?
set -e
check "status passed through ($status)" [ "$status" = 3 ]
expect "output shown" "$out" 'token=none'
expect "log kept" "$(cat "$RUNNER_TEMP/gate.log")" 'token=none'

echo "run: stopped by another red gate"
runner
mkdir -p "$tmp/bin"
cat > "$tmp/bin/curl" <<'EOF'
#!/usr/bin/env bash
headers=/dev/null
while [ "$#" -gt 1 ]; do [ "$1" = -D ] && headers="$2"; shift; done
url="$1"
printf 'HTTP/2 200\r\netag: "e1"\r\n\r\n' > "$headers"
case "$url" in
  # Attempt 1 went red; a re-run (attempt 2) has no red of its own.
  */artifacts?name=red-gate-1) echo '{"total_count":1,"artifacts":[{"name":"red-gate-1"}]}' ;;
  */artifacts*) echo '{"total_count":0,"artifacts":[]}' ;;
  */jobs*) echo '{"jobs":[
    {"name":"gates / providers","conclusion":"failure","steps":[{"name":"providers","conclusion":"failure","completed_at":"2026-12-03T12:40:57Z"}]},
    {"name":"gates / unit 1/4","conclusion":null,"steps":[{"name":"unit 1/4","conclusion":"failure","completed_at":"2026-12-03T12:40:43Z"}]},
    {"name":"gates / templates","conclusion":null,"steps":[{"name":"templates","conclusion":"success","completed_at":"2026-12-03T12:39:00Z"}]}]}' ;;
esac
EOF
chmod +x "$tmp/bin/curl"
set +e
started=$SECONDS
out="$(PATH="$tmp/bin:$PATH" RASK_FAIL_FAST=1 RASK_FAIL_FAST_POLL=1 FAIL_FAST_TOKEN=t GATE_NAME=templates \
  bash "$script" run 'echo started; sleep 60; echo finished')"
status=$?
set -e
check "ends red ($status)" [ "$status" = 1 ]
check "stopped within seconds ($((SECONDS - started)) s)" [ $((SECONDS - started)) -lt 30 ]
expect "names the red gate" "$out" '::error title=templates stopped (not red)::templates stopped (not red): gates / unit 1/4 failed first'
refute "the command was stopped" "$out" 'finished'
expect "summary says stopped" "$(cat "$GITHUB_STEP_SUMMARY")" 'stopped by fail fast, not red itself'
set +e
runner
out="$(PATH="$tmp/bin:$PATH" GITHUB_RUN_ATTEMPT=2 RASK_FAIL_FAST=1 RASK_FAIL_FAST_POLL=1 FAIL_FAST_TOKEN=t GATE_NAME=templates \
  bash "$script" run 'echo started; sleep 3; echo finished')"
status=$?
set -e
check "a re-run of failed jobs is not stopped by the attempt it re-runs ($status)" [ "$status" = 0 ]
expect "...and runs its gate to the end" "$out" 'finished'
# The step's output is open as long as any process writes to it, and GitHub ends the step only then: the watch's
# `sleep` must not outlive the command (it held every gate's end up to RASK_FAIL_FAST_POLL, ci run 50734076014).
# The command substitution waits the same way, for every writer, so an hour's poll that held it would hold it an hour:
# the run's own ceiling below would end it, red. Twenty times: the command ends in any instant of the watch's loop, its
# sleep's fork included (ci run 50803703708), and no run leaves its sleep behind. Never a stopwatch: twenty runs took
# 21 s on a loaded runner, against a 20 s bound (ci run 51799623199).
set +e
runner
held=0
for _ in $(seq 20); do
  out="$(PATH="$tmp/bin:$PATH" GITHUB_RUN_ATTEMPT=2 RASK_FAIL_FAST=1 RASK_FAIL_FAST_POLL=3599 FAIL_FAST_TOKEN=t GATE_NAME=templates \
    timeout 600 bash "$script" run 'echo done')"
  [ $? = 0 ] || held=$((held + 1))
done
left="$(pgrep -f 'sleep 3599')"
set -e
check "the step's output closes when the command ends, not when the watch's sleep does (20 runs, $held held)" [ "$held" = 0 ]
check "no run leaves the watch's sleep behind (${left:-none})" [ -z "$left" ]

echo "check: a gate already red"
runner
set +e
out="$(PATH="$tmp/bin:$PATH" RASK_FAIL_FAST=1 FAIL_FAST_TOKEN=t GATE_NAME='browser E2E 2/4' bash "$script" check)"
status=$?
set -e
check "ends red ($status)" [ "$status" = 1 ]
expect "names the red gate, not one it stopped" "$out" 'browser E2E 2/4 stopped (not red): gates / unit 1/4 failed first'
check "red says nothing after it" [ -z "$(RASK_FAIL_FAST=1 bash "$script" red 'browser E2E 2/4')" ]

echo "check: fail fast off"
runner
set +e
PATH="$tmp/bin:$PATH" GATE_NAME=g bash "$script" check
status=$?
set -e
check "passes ($status)" [ "$status" = 0 ]

if [ "$failures" -gt 0 ]; then
  echo "fail-fast: $failures failed" >&2
  exit 1
fi
echo "fail-fast: all passed"
