#!/usr/bin/env bash
# gate-inputs: scripts/lib/proven_by\.sh$
# scripts/lib/proven_by.sh — when main's ci run may take a ci/** branch run's verdict on the same commit instead
# of running the gates again — against a fake `gh` that answers from saved API replies and a throwaway
# repository.
#
# Lopsided like every scoping decision: a "proven" too many lands a change no gate checked until the daily
# whole run; one too few only costs a main run's runners.
#
# Usage:  scripts/tests/proven-by.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
tmp="$(mktemp -d -t rask-proven-by.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

failures=0
check() {
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s (expected "%s", got "%s")\n' "$1" "$2" "$3" >&2; failures=$((failures + 1)); fi
}

# The fake: `gh api <url> --jq <expr>` runs jq over $FAKE/<url without its per_page, as a file name>.json,
# or answers {} when nothing was saved for it.
mkdir -p "$tmp/bin"
cat > "$tmp/bin/gh" <<'FAKE'
#!/usr/bin/env bash
case "$1" in
  api)
    shift; url=""; expr="."
    while [ $# -gt 0 ]; do
      case "$1" in --paginate) ;; --jq) expr="$2"; shift ;; *) url="$1" ;; esac
      shift
    done
    file="$FAKE/$(printf '%s' "$url" | sed 's/[?&]per_page=.*//' | tr -c 'A-Za-z0-9\n' '_').json"
    if [ -f "$file" ]; then jq -r "$expr" "$file"; else jq -r "$expr" <<<'{}'; fi ;;
esac
FAKE
chmod +x "$tmp/bin/gh"
export PATH="$tmp/bin:$PATH" FAKE="$tmp/fake" GITHUB_REPOSITORY=o/r
reply() { mkdir -p "$FAKE"; printf '%s' "$2" > "$FAKE/$(printf '%s' "$1" | tr -c 'A-Za-z0-9\n' '_').json"; }

# A repository with main at m1 -> m2 -> m3 (the commit landing).
repo="$tmp/repo"
git init -q "$repo"
cd "$repo"
git -c user.name=t -c user.email=t@t commit -q --allow-empty -m m1; m1="$(git rev-parse HEAD)"
git -c user.name=t -c user.email=t@t commit -q --allow-empty -m m2; m2="$(git rev-parse HEAD)"
git -c user.name=t -c user.email=t@t commit -q --allow-empty -m m3; m3="$(git rev-parse HEAD)"

runs_at() { reply "repos/o/r/actions/workflows/ci.yml/runs?head_sha=$m3&event=push&status=success" "$1"; }
base_job() { reply "repos/o/r/actions/runs/$1/jobs" "{\"jobs\":[{\"name\":\"base\",\"id\":$2},{\"name\":\"gates / build\",\"id\":9}]}"; }
scope() { reply "repos/o/r/check-runs/$1/annotations" "[{\"title\":\"scope\",\"message\":\"$2\"}]"; }
proven() { "$root/scripts/lib/proven_by.sh" "$@"; }

echo "==> proven_by.sh"

check "no branch run at the commit: not proven" "" "$(proven "$m3" "$m2")"

runs_at '{"workflow_runs":[{"id":7,"head_branch":"ci/topic","conclusion":"success"}]}'
base_job 7 70
scope 70 "from $m2"
check "a branch run from main's own base proves it" "7" "$(proven "$m3" "$m2")"
scope 70 "from $m1"
check "a branch run from before main's base proves it" "7" "$(proven "$m3" "$m2")"
scope 70 "from $m2"
check "a branch run that holds less than main's change does not" "" "$(proven "$m3" "$m1")"
check "main's whole set is not proven by a scoped branch run" "" "$(proven "$m3" "")"

scope 70 "whole set"
check "a branch run of the whole set proves anything" "7" "$(proven "$m3" "")"

# A car's fast lane skipped the heavy gates it did not touch: only a train's (full lane) run proves a landing.
reply "repos/o/r/check-runs/70/annotations" "[{\"title\":\"scope\",\"message\":\"from $m2\"},{\"title\":\"lane\",\"message\":\"fast — a car proves what it touched; the train runs every gate\"}]"
check "a car's fast-lane run proves nothing" "" "$(proven "$m3" "$m2")"
scope 70 "from $m2"
check "...while the same run without the lane does" "7" "$(proven "$m3" "$m2")"

rm -rf "$FAKE"
runs_at '{"workflow_runs":[{"id":8,"head_branch":"main","conclusion":"success"}]}'
base_job 8 80
scope 80 "whole set"
check "main's own earlier run is no branch's proof" "" "$(proven "$m3" "$m2")"

rm -rf "$FAKE"
runs_at '{"workflow_runs":[{"id":7,"head_branch":"ci/topic","conclusion":"success"}]}'
base_job 7 70
check "a branch run that recorded no scope does not" "" "$(proven "$m3" "$m2")"

runs_at '{"workflow_runs":[{"id":6,"head_branch":"ci/other","conclusion":"success"},{"id":7,"head_branch":"ci/topic","conclusion":"success"}]}'
base_job 6 60
scope 60 "from $m2"
check "the first branch run that proves it answers" "6" "$(proven "$m3" "$m2")"

echo
if [ "$failures" -ne 0 ]; then
  echo "proven-by: $failures check(s) FAILED." >&2
  exit 1
fi
echo "proven-by: every check passed."
