#!/usr/bin/env bash
# Test for scripts/lib/prune_ci_branches.sh -- which ci/** branches and caches does the cleanup delete?
#
# A landed ci/** branch goes; one still being proved stays (deleting it would drop a change nobody landed);
# a stale one goes only under --stale; main and non-ci branches are never named. gh is a stub that logs.
#
# Usage:  scripts/tests/prune-ci-branches.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
failures=0

git init -q --bare -b main "$work/origin.git"
git clone -q "$work/origin.git" "$work/clone" 2>/dev/null
cd "$work/clone"
git config user.email t@example.invalid; git config user.name t
commit() { GIT_COMMITTER_DATE="$1" GIT_AUTHOR_DATE="$1" git commit -q --allow-empty -m "$2"; }
commit "$(date -u +%Y-%m-%dT%H:%M:%S)" base
git push -q origin HEAD:main
git checkout -q -b landed; commit "$(date -u +%Y-%m-%dT%H:%M:%S)" landed
git push -q origin HEAD:refs/heads/ci/landed HEAD:main
git checkout -q -b open main; commit "$(date -u +%Y-%m-%dT%H:%M:%S)" open
git push -q origin HEAD:refs/heads/ci/open HEAD:refs/heads/feature
git checkout -q -b old main; commit "2020-01-01T00:00:00" old
git push -q origin HEAD:refs/heads/ci/old
git fetch -q origin

mkdir "$work/bin"
cat > "$work/bin/gh" <<'STUB'
#!/usr/bin/env bash
echo "$*" >> "$GH_LOG"
case "$*" in
  *"actions/caches?"*) printf '11\trefs/heads/ci/gone\tnuget-v3-x\n12\trefs/heads/feature\tnuget-v3-y\n13\trefs/pull/7/merge\tz\n14\trefs/heads/ci/gone\trask-pass-v1-test-abc-r1-0000\n' ;;
  *"workflows/ci.yml/runs?branch=ci/landed&status=in_progress"*) echo 77 ;;
  *"workflows/ci.yml/runs?branch="*) ;;
esac
STUB
chmod +x "$work/bin/gh"

run() { : > "$work/gh.log"; PATH="$work/bin:$PATH" GH_LOG="$work/gh.log" GITHUB_REPOSITORY=o/r GITHUB_STEP_SUMMARY="" \
  "$root/scripts/lib/prune_ci_branches.sh" "$@" >/dev/null; }
expect() { # <name> <yes|no> <pattern>
  if grep -q -- "$3" "$work/gh.log"; then got=yes; else got=no; fi
  if [ "$got" = "$2" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s\n' "$1" >&2; failures=$((failures + 1)); fi
}

echo "==> prune_ci_branches: after a push to main"
run
expect "a landed ci/ branch is deleted" yes "DELETE repos/o/r/git/refs/heads/ci/landed"
expect "a ci/ branch not yet landed stays" no "heads/ci/open"
expect "a stale ci/ branch stays without --stale" no "heads/ci/old"
expect "a non-ci branch is never named" no "heads/feature"
expect "a gone branch's cache is deleted" yes "DELETE repos/o/r/actions/caches/11"
expect "a live branch's cache stays" no "actions/caches/12"
expect "a pull request's cache stays" no "actions/caches/13"
expect "a gone branch's test-result marker stays (a later train reads it)" no "actions/caches/14"
expect "a deleted branch's running ci run is cancelled" yes "run cancel 77"
expect "...and nothing of a branch that stays" no "runs?branch=ci/open"

echo "==> prune_ci_branches: the weekly sweep"
run --stale 14
expect "a stale ci/ branch is deleted under --stale" yes "DELETE repos/o/r/git/refs/heads/ci/old"
expect "a fresh unlanded ci/ branch still stays" no "heads/ci/open"

[ "$failures" -eq 0 ] || { echo "prune-ci-branches: $failures failure(s)" >&2; exit 1; }
echo "prune-ci-branches: all passed"
