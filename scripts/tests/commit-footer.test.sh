#!/usr/bin/env bash
# A commit whose header says `!` says what to write instead in a `BREAKING CHANGE:` footer, which scripts/changelog.cs prints.
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
# shellcheck source=../lib/conventional-commit.sh
. "$root/scripts/lib/conventional-commit.sh"
failures=0

check() {
  if [ "$2" = "$3" ]; then echo "  ok   $1"; else echo "  FAIL $1 (expected $2, got $3)" >&2; failures=$((failures + 1)); fi
}

answer() { if printf '%s' "$1" | rask_commit_footer_error >/dev/null; then echo 0; else echo 1; fi; }

check "a plain commit needs no footer" 0 "$(answer $'feat(x): a change\n\nbody')"
check "a ! header with its footer is complete" 0 "$(answer $'feat(x)!: a change\n\nBREAKING CHANGE: write Y instead')"
check "a ! header without one is refused" 1 "$(answer $'feat(x)!: a change\n\nbody')"
check "a footer with no words is refused" 1 "$(answer $'feat(x)!: a change\n\nBREAKING CHANGE: ')"

if [ "$failures" -gt 0 ]; then echo "commit-footer.test.sh: $failures failed." >&2; exit 1; fi
echo "commit-footer.test.sh: 4 checks passed."
