#!/usr/bin/env bash
# What scripts/docs/pages.cs takes for a lesson (every folder of tests/Rask.Tutorial.Tests but the two a build leaves there),
# and that no two pages ask for one place.
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
failures=0

check() {
  if [ "$2" = "$3" ]; then echo "  ok   $1"; else
    echo "  FAIL $1 (expected $2, got $3)" >&2
    cat "$tmp/log" >&2
    failures=$((failures + 1))
  fi
}

# The pages of a copy of the working tree; answers the exit code.
pages() { (cd "$tmp/tree" && dotnet run "$root/scripts/docs/pages.cs" -- "$tmp/out") >"$tmp/log" 2>&1 && echo 0 || echo $?; }

mkdir "$tmp/tree"
(cd "$root" && git ls-files -z src docs tests/Rask.Tutorial.Tests | while IFS= read -r -d '' f; do [ ! -f "$f" ] || printf '%s\0' "$f"; done \
  | tar -c --null -T - -f -) | tar -x -C "$tmp/tree" -f -

mkdir -p "$tmp/tree/tests/Rask.Tutorial.Tests/bin/Release" "$tmp/tree/tests/Rask.Tutorial.Tests/obj"
echo "// written by the build" >"$tmp/tree/tests/Rask.Tutorial.Tests/obj/Built.cs"
check "a built tutorial makes the same pages" 0 "$(pages)"

mkdir "$tmp/tree/tests/Rask.Tutorial.Tests/12-nameless"
echo "namespace Shop;" >"$tmp/tree/tests/Rask.Tutorial.Tests/12-nameless/Nothing.cs"
check "a lesson without its <page> is refused" 1 "$(pages)"
check "...by name" 1 "$(grep -c '12-nameless: one of its files begins with' "$tmp/log")"

rm -r "$tmp/tree/tests/Rask.Tutorial.Tests/12-nameless"

sed -i.bak 's/address="query" \(.*\) order="[0-9]*"/address="query" \1 order="1"/' "$tmp/tree/src/Rask.Core/Querying/Query.cs"
check "two pages at one place of a group are refused" 1 "$(pages)"
check "...both named" 1 "$(grep -c 'Query.cs.* both ask for place 1 of "Data"' "$tmp/log")"

[ "$failures" -eq 0 ] || exit 1
echo "doc-pages.test: ok"
