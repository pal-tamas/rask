# shellcheck shell=bash
# Whether the tests a gate opts into actually RAN (owner, 2026-12-21: never a silent skip in CI).
#
#   rask_opted_in_ran <gate> <variable> <log> <Class>...
#
# A gate script owns the variable its tests read to run at all (RASK_CLI_BUILD_E2E, RASK_TEMPLATE_E2E, RASK_WATCH_E2E,
# RASK_STORAGE_PROVIDERS, RASK_DEPLOY_E2E): without it every one of them reports SKIPPED, `dotnet test` exits 0 and the
# gate is green having proved nothing. So after its run the gate asks its own console log (`--logger
# "console;verbosity=normal"`, which prints one "Passed <Namespace.Class.Method>" line a test) for at least one passed
# test of each class it opts into, and fails naming each class that passed none — a gate that lost its variable, a
# filter that lost a class, a class renamed past the list. Returns 0 when every class passed a test, 1 otherwise.
rask_opted_in_ran() {
  local gate="$1" variable="$2" log="$3"
  shift 3
  local class passed missing=()
  for class in "$@"; do
    passed="$(grep -cE "^[[:space:]]*Passed [^[:space:]]*\.${class}\.[^[:space:]]" "$log" 2>/dev/null || true)"
    [ "${passed:-0}" -gt 0 ] || missing+=("$class")
  done
  if [ "${#missing[@]}" -eq 0 ]; then
    echo "==> $gate: every class it opts into ran ($*)."
    return 0
  fi
  echo "$gate: no test of ${missing[*]} passed — they read $variable to run, and a gate whose tests all skip proved" \
    "nothing. Is $variable still exported, and does the filter still select them?" >&2
  return 1
}
