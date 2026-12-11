#!/usr/bin/env bash
# Test for scripts/lib/cancel_branch_runs.sh -- which ci runs does a deleted ci/** branch cancel?
#
# The delete workflow can start minutes late, and the same branch name may be pushed again meanwhile (the
# merge train reuses ci/train). Then only the runs on other heads are the deleted branch's; the run on the
# current head is the new push's and stays. A branch that is really gone loses every run. gh is a stub
# that logs; REF_SHA says what the branch ref lookup answers (a sha, "404", or "boom" for another failure).
#
# Usage:  scripts/tests/cancel-branch-runs.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
failures=0

mkdir "$work/bin"
cat > "$work/bin/gh" <<'STUB'
#!/usr/bin/env bash
echo "$*" >> "$GH_LOG"
case "$*" in
  *"git/ref/heads/"*)
    case "$REF_SHA" in
      404) echo "gh: Not Found (HTTP 404)" >&2; exit 1 ;;
      boom) echo "gh: HTTP 502" >&2; exit 1 ;;
      *) echo "$REF_SHA" ;;
    esac ;;
  *"status=in_progress"*) printf '101\told000\n102\tnew111\n' ;;
  *"status=queued"*) printf '103\told000\n' ;;
esac
STUB
chmod +x "$work/bin/gh"

run() { # <branch> <REF_SHA>
  : > "$work/gh.log"
  PATH="$work/bin:$PATH" GH_LOG="$work/gh.log" GITHUB_REPOSITORY=o/r REF_SHA="$2" \
    "$root/scripts/lib/cancel_branch_runs.sh" "$1" >/dev/null
}
expect() { # <name> <yes|no> <pattern>
  if grep -q -- "$3" "$work/gh.log"; then got=yes; else got=no; fi
  if [ "$got" = "$2" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s\n' "$1" >&2; failures=$((failures + 1)); fi
}

echo "==> cancel_branch_runs: the branch is gone"
run ci/train 404
expect "every run is cancelled (101)" yes "run cancel 101"
expect "every run is cancelled (102)" yes "run cancel 102"
expect "every run is cancelled (103)" yes "run cancel 103"

echo "==> cancel_branch_runs: the name was pushed again"
run ci/train new111
expect "the run on the current head stays" no "run cancel 102"
expect "a stale run is cancelled (101)" yes "run cancel 101"
expect "a stale run is cancelled (103)" yes "run cancel 103"

echo "==> cancel_branch_runs: the lookup fails some other way"
run ci/train boom
expect "nothing is cancelled" no "run cancel"

echo "==> cancel_branch_runs: not a ci/** branch"
run feature 404
expect "nothing is asked" no "gh"

[ "$failures" -eq 0 ] || { echo "cancel-branch-runs: $failures failure(s)" >&2; exit 1; }
echo "cancel-branch-runs: all passed"
