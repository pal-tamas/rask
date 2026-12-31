#!/usr/bin/env bash
# Fail fast WITHOUT cancelling the run: gates.yml's gate steps run under this (contributing/ci.md,
# "Fail fast").
#
#   fail_fast.sh run <command>   Runs a gate's command (bash -c), its output also kept in $RUNNER_TEMP/gate.log
#                                for `red`. With RASK_FAIL_FAST=1 it watches the run for the `red-gate` artifact
#                                a red gate uploads, and stops the command when one appears: the job ends red,
#                                its annotation saying which gate failed first and that this one was only stopped.
#   fail_fast.sh check           Before a gate's setup: with RASK_FAIL_FAST=1, ends the job at once — stopped, as
#                                above — when a gate of the run is red already (a job that waited for a runner
#                                while one went red; one REST call).
#   fail_fast.sh red <gate>      After a failed gate step: names the red gate — an ::error annotation and the job
#                                summary carry the first error lines of its log and the command that prints the
#                                whole of it — and, with RASK_FAIL_FAST=1, writes $RUNNER_TEMP/red-gate for the
#                                `red-gate` artifact (red=true to $GITHUB_OUTPUT). Nothing for a gate `run` stopped.
#
# Why not `gh run cancel`, as until 2026-12-03: GitHub ends a run `cancelled` once anything asks to cancel it,
# whatever its jobs concluded — the red gate's job too, and a job that failed after the cancel changes nothing
# (probe runs 47092781762 and 47092781770). A red gate then read exactly like a run cancelled from outside, and
# was rerun instead of fixed (runs 47088574558, 47085098027). Nothing here cancels: a red gate's job and its run
# end `failure`. Inside one matrix GitHub's own fail-fast (strategy.fail-fast) cancels the siblings and keeps the
# run's `failure` (probe run 47092781817); this watch is for the jobs outside it — the other matrix, `site`.
#
# The watch polls one REST URL with its ETag: an unchanged answer is a 304, which costs no rate limit, and the
# answer only changes when the red-gate artifact appears. RASK_FAIL_FAST_POLL (seconds, default 15).
# Needs curl, jq, FAIL_FAST_TOKEN (actions: read; never passed on to the command) and the runner's GITHUB_* env.
set -uo pipefail

tmp="${RUNNER_TEMP:-/tmp}"
log="$tmp/gate.log"
stopped="$tmp/fail-fast-stopped"

# The red gate a stopped one names: of this run's jobs (the newest attempt's), the one whose step failed FIRST —
# a gate fail fast stopped fails a step too, later (ci run 47103795555 named both).
red_jobs() {
  curl -fsS -H "Authorization: Bearer $FAIL_FAST_TOKEN" -H 'Accept: application/vnd.github+json' \
    "$GITHUB_API_URL/repos/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID/jobs?filter=latest&per_page=100" 2>/dev/null \
    | jq -r '[.jobs[] | {name, at: ([.steps[]? | select(.conclusion == "failure") | .completed_at // ""] | min)}
        | select(.at != null)] | sort_by(.at) | first | .name // empty' 2>/dev/null
}

# red_gate_seen [etag file] -> true when this ATTEMPT's red-gate artifact exists (red-gate-<run attempt>: a run's
# artifacts outlive its attempts, so "Re-run failed jobs" would otherwise be stopped by the red it is re-running). With an etag file the request is
# conditional on the answer it last saw (a 304 costs no rate limit), and the file keeps the newest ETag.
red_gate_seen() {
  local etag_file="${1:-}" etag="" headers body code
  [ -z "$etag_file" ] || etag="$(cat "$etag_file" 2>/dev/null)"
  headers="$(mktemp)"
  body="$(curl -sS --max-time 20 -D "$headers" -H "Authorization: Bearer $FAIL_FAST_TOKEN" -H 'Accept: application/vnd.github+json' \
    ${etag:+-H "If-None-Match: $etag"} \
    "$GITHUB_API_URL/repos/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID/artifacts?name=red-gate-${GITHUB_RUN_ATTEMPT:-1}" 2>/dev/null)" || { rm -f "$headers"; return 1; }
  code="$(awk 'NR == 1 { sub(/\r$/, ""); print $2 }' "$headers")"
  [ -z "$etag_file" ] || [ "$code" != 200 ] \
    || awk -F': ' 'tolower($1) == "etag" { sub(/\r$/, "", $2); print $2 }' "$headers" > "$etag_file"
  rm -f "$headers"
  [ "$code" = 200 ] && [ "$(jq -r '.total_count // 0' <<<"$body" 2>/dev/null)" -gt 0 ] 2>/dev/null
}

# Records which gate is red, for the stopped job's annotation and for `red`, which then says nothing.
mark_stopped() {
  local red
  red="$(red_jobs)"
  echo "${red:-another gate}" > "$stopped"
  echo "fail fast: ${red:-another gate} failed in this run — stopping this gate."
}

say_stopped() {
  local red
  red="$(cat "$stopped")"
  echo "::error title=$GATE_NAME stopped (not red)::$GATE_NAME stopped (not red): $red failed first, and fail fast stopped this gate — read $red's log, not this one."
  echo "**$GATE_NAME** was stopped by fail fast, not red itself: **$red** failed first." >> "${GITHUB_STEP_SUMMARY:-/dev/null}"
}

watch() {
  local group="$1" etag_file
  # Its sleep is a child it waits on, so a stop leaves nothing running: the TERM's trap runs at once in `wait`, ends
  # the sleep and reaps it. $! names the sleep from the moment its fork is done (`: &` first: never the run's tail).
  # A lookup in flight holds the trap until it answers, which --max-time bounds (red_gate_seen).
  : &
  trap 'kill "$!" 2>/dev/null; wait "$!" 2>/dev/null; exit 0' TERM
  etag_file="$(mktemp)"
  while sleep "${RASK_FAIL_FAST_POLL:-15}" & wait "$!"; do
    red_gate_seen "$etag_file" || continue
    mark_stopped
    kill -TERM -- "-$group" 2>/dev/null
    return
  done
}

check() {
  rm -f "$stopped"
  [ "${RASK_FAIL_FAST:-}" = 1 ] && [ -n "${FAIL_FAST_TOKEN:-}" ] || return 0
  red_gate_seen || return 0
  mark_stopped
  say_stopped
  exit 1
}

run() {
  local command="$1" pid watcher="" tailer status
  : > "$log"
  rm -f "$stopped"
  # Its own session, so a stop ends the whole tree (dotnet, test hosts, browsers) — and so the runner's own
  # cancel (a matrix sibling went red) reaches it through the trap below.
  env -u FAIL_FAST_TOKEN setsid bash -c "$command" >>"$log" 2>&1 </dev/null &   # appended to, as the watch does
  pid=$!
  trap 'kill -TERM -- "-$pid" 2>/dev/null' INT TERM
  # -s 0.2: tail looks whether the command is gone only that often (GNU tail's default is a second, which every gate's
  # end waited out, and which made twenty one-line commands take 21 s, ci run 50862866227).
  tail -n +1 -f -s 0.2 --pid="$pid" "$log" &
  tailer=$!
  if [ "${RASK_FAIL_FAST:-}" = 1 ] && [ -n "${FAIL_FAST_TOKEN:-}" ]; then
    # Into the gate's log, which the tail above shows, never onto this step's output itself: a process holding that
    # open holds the step open, and the watch's `sleep` can outlive the command by up to RASK_FAIL_FAST_POLL.
    watch "$pid" >>"$log" 2>&1 </dev/null &
    watcher=$!
  fi
  wait "$pid"
  status=$?
  # The watcher writes to the log, not to this step's output (above): GitHub ends a step only when every process
  # writing to its output has, and the watch's `sleep` held every gate's end up to RASK_FAIL_FAST_POLL (15 s) when it
  # did (ci run 50734076014: the coverage merge ended 5 s after its check). Killing the watcher and the children pgrep
  # listed raced the next fork of its sleep (ci run 50803703708); the watcher ends its own sleep now (watch), and this
  # waits until it has.
  if [ -n "$watcher" ]; then
    kill "$watcher" 2>/dev/null
    wait "$watcher" 2>/dev/null
  fi
  wait "$tailer" 2>/dev/null
  if [ -f "$stopped" ]; then
    sleep 2
    kill -KILL -- "-$pid" 2>/dev/null   # what ignored the TERM
    say_stopped
    exit 1
  fi
  exit "$status"
}

# Percent-encodes a workflow command's message (%, CR, LF) so its lines survive as one annotation.
encode() { sed -e 's/%/%25/g' -e 's/\r/%0D/g' | awk 'NR > 1 { printf "%%0A" } { printf "%s", $0 }'; }

red() {
  local gate="$1" plain errors view
  if [ -f "$stopped" ]; then
    echo "red=false" >> "${GITHUB_OUTPUT:-/dev/null}"
    exit 0
  fi
  # Without the tests that passed: a compiler's error in the name of one, a case of a theory, was named as the red. And
  # without the null bytes a test wrote, which make grep call the whole log binary and print none of it.
  plain="$(tr -d '\000' < "$log" 2>/dev/null | sed 's/\x1b\[[0-9;]*[A-Za-z]//g' | grep -avE '^[[:space:]]*Passed [A-Za-z_]' || true)"
  # The first errors, by kind: the compiler's (deduplicated — MSBuild repeats them in its summary), else the
  # first failed test and the lines under it (test_watch.py's FAILED, its message and stack), else any line
  # saying error or failed, else the log's tail.
  errors="$(grep -oE '[^ ]*: (fatal )?error [A-Z]+[0-9]+:.*' <<<"$plain" | sed -E 's/ \[[^]]*\]$//' | awk '!seen[$0]++' | head -8)"
  if [ -z "$errors" ]; then
    errors="$(grep -m1 -A10 -E '^\s+Failed \S.*\[[^]]*[0-9] ?(ms|s|m|h)\]\s*$|\[FAIL\]\s*$|\[FATAL ERROR\]|Test Run Aborted|Test host process crashed' <<<"$plain")"
  fi
  # A gate script test's `FAIL <check>` lines and run-unit-local's `gate script test FAILED: <test>`; then any
  # error line. Never a passing check's `ok … failed …`, which a loose match on "failed" takes first.
  [ -n "$errors" ] || errors="$(grep -E '(^|[[:space:]])(FAIL|FAILED)([[:space:]:]|$)' <<<"$plain" | grep -vE '^[[:space:]]*ok[[:space:]]' | head -10)"
  [ -n "$errors" ] || errors="$(grep -m8 -E '(^|[[:space:]])(error|ERROR|Error|fatal)(:|[[:space:]][A-Z]+[0-9]+:)' <<<"$plain")"
  [ -n "$errors" ] || errors="$(tail -n 12 <<<"$plain")"
  [ -f "$log" ] || errors="The gate never started: a step before it (checkout, setup) failed — that step's log says why."
  [ -n "$errors" ] || errors="(the step printed nothing)"
  view="gh run view $GITHUB_RUN_ID --repo $GITHUB_REPOSITORY --log-failed"
  [ -z "${JOB_ID:-}" ] || view="gh run view --job $JOB_ID --repo $GITHUB_REPOSITORY --log-failed"

  # `gh run view` prints an annotation's message and not its title, so the message names the gate too.
  echo "::error title=RED GATE: $gate::$(printf 'RED GATE: %s — its first errors:\n%s\n\nThe whole log: %s\nNever rerun a red run: fix what it names.\n' "$gate" "$errors" "$view" | encode)"
  {
    echo "## Red gate: $gate"
    echo
    echo "The job **$gate** failed. Its first errors:"
    echo
    echo '```'
    printf '%s\n' "$errors"
    echo '```'
    echo
    echo "The whole log: \`$view\`. A red run is fixed, never rerun."
  } >> "${GITHUB_STEP_SUMMARY:-/dev/null}"
  if [ "${RASK_FAIL_FAST:-}" = 1 ]; then
    mkdir -p "$tmp/red-gate"
    printf '%s\n\n%s\n' "$gate" "$errors" > "$tmp/red-gate/red-gate.txt"
    echo "red=true" >> "${GITHUB_OUTPUT:-/dev/null}"
  fi
}

case "${1:-}" in
  run) GATE_NAME="${GATE_NAME:-this gate}" run "${2:?usage: fail_fast.sh run <command>}" ;;
  check) GATE_NAME="${GATE_NAME:-this gate}" check ;;
  red) red "${2:?usage: fail_fast.sh red <gate>}" ;;
  *) echo "usage: fail_fast.sh run <command> | check | red <gate>" >&2; exit 2 ;;
esac
