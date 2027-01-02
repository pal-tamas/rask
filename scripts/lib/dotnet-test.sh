# shellcheck shell=bash
# The ONE way a gate runs `dotnet test` over test projects, and what it takes to call that run green.
#
#   rask_dotnet_test <results-dir> [--count-exempt ERE] [--split NAME HALF DLL] -- <dotnet test arguments...>
#
# Returns dotnet test's own status when it failed, and 1 when it passed but scripts/lib/test_verdict.py
# finds the TRX files short: a host that died (stack overflow, FailFast, Environment.Exit), an aborted
# run, or fewer results than xUnit discovered test cases (#1308, where `Passed! ... 707` was printed
# for a suite of 903). Each test project writes its TRX under <results-dir>/<project>/ through
# RaskTestResults (tests/Directory.Build.props), so projects run side by side never share a file;
# <results-dir> is emptied first, so a stale file from an earlier run can never stand in for this one.
#
# --blame-crash names the test in flight when a host dies below the managed layer. --blame-hang-timeout
# turns a hung test into a failure that names it within minutes (5, mini dumps): no unit test runs that
# long, and one that legitimately does is one to split. xUnit.LongRunningTestSeconds prints every test
# still running after a minute, so a hang the blame collector cannot see (no test in flight) is named
# too. The whole run is bounded as well (scripts/lib/test_watch.py, RASK_TEST_RUN_TIMEOUT, 22 minutes):
# until 2026-11-25 a run the 15-minute hang timeout did not end ate the CI job's 40 minutes, and GitHub
# keeps no log of a job its timeout cancelled. RASK_TEST_HANG_TIMEOUT and RASK_TEST_DUMP_TYPE override
# both, as the gate's own self-test does (scripts/tests/test-host-crash.test.sh).
#
# FAIL FAST: the first failing test (or dead host) stops the run, after the few seconds its message and
# stack take to print — nobody waits for the rest of a run that is already red. RASK_TEST_FAIL_FAST=0
# runs everything, to see every failure at once.
#
# COVERAGE (RASK_COVERAGE=1, the unit shards in CI): coverlet's collector instruments the Rask assemblies in each
# test project's output and writes coverage.cobertura.xml beside its TRX (tests/coverage.runsettings says what is
# measured; scripts/lib/coverage.py folds the files into one figure per package). It rides on the run the gate
# makes anyway — no test runs twice for it.
#
# --split NAME HALF DLL: the run is one half of a test project run in two (scripts/lib/unit_split.py, whose --filter
# the caller passes). xUnit's discovery count is the whole assembly's, so unit_split.py check holds it instead, as the
# sum of the halves; coverage is written branch by branch too (coverage.json), so the two halves union exactly.
#
# NOT for an E2E gate that runs a built DLL: `-p:` reaches MSBuild only, and those gates name their
# filter explicitly, which the discovery count does not see.

rask_dotnet_test() {
  local results="$1"; shift
  local exempt=""
  local split=()
  if [ "${1:-}" = "--count-exempt" ]; then
    exempt="$2"; shift 2
  fi
  if [ "${1:-}" = "--split" ]; then
    split=("$2" "$3" "$4"); shift 4
    exempt="^${split[0]//./\\.}\$"
  fi
  [ "${1:-}" = "--" ] && shift

  local lib
  lib="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

  rm -rf "$results"
  mkdir -p "$results"

  local dump="${RASK_TEST_DUMP_TYPE:-mini}"
  local watch=(--deadline "$((${RASK_TEST_RUN_TIMEOUT:-22} * 60))")
  [ "${RASK_TEST_FAIL_FAST:-1}" = "0" ] || watch+=(--fail-fast)

  local coverage=()
  local branches=()
  [ "${#split[@]}" -eq 0 ] || branches=(--branches)
  [ "${RASK_COVERAGE:-}" != "1" ] || coverage=(--collect "XPlat Code Coverage" --settings "$(python3 "$lib/coverage.py" settings ${branches[@]+"${branches[@]}"} "$results" "$@")")

  local status=0
  # The inline RunSettings after `--` must stay LAST: everything after it is a RunSettings key=value,
  # which is also why `-- --filter-class X` is silently ignored. xUnit.DiagnosticMessages makes the
  # adapter print the discovery count the verdict checks against, and the long-running lines.
  python3 "$lib/test_watch.py" "${watch[@]}" -- dotnet test "$@" \
    --blame-crash \
    --blame-crash-dump-type "$dump" \
    --blame-hang-timeout "${RASK_TEST_HANG_TIMEOUT:-5m}" \
    --blame-hang-dump-type "$dump" \
    -p:RaskTestResults="$results" \
    --logger "console;verbosity=normal" \
    --logger "trx;LogFileName=results.trx" \
    ${coverage[@]+"${coverage[@]}"} \
    -- xUnit.DiagnosticMessages=true xUnit.LongRunningTestSeconds=60 || status=$?

  local red=()
  [ "$status" -eq 0 ] || red=(--already-red)
  if [ -n "$exempt" ]; then
    python3 "$lib/test_verdict.py" "$results" ${red[@]+"${red[@]}"} --count-exempt "$exempt" || [ "$status" -ne 0 ] || status=1
  else
    python3 "$lib/test_verdict.py" "$results" ${red[@]+"${red[@]}"} || [ "$status" -ne 0 ] || status=1
  fi
  if [ "${#split[@]}" -gt 0 ] && [ "$status" -eq 0 ]; then
    python3 "$lib/unit_split.py" check "${split[0]}" "${split[1]}" "$results" "${split[2]}" || status=1
  fi
  return "$status"
}
