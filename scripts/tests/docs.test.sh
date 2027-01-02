#!/usr/bin/env bash
# gate-inputs: src/.*\.cs$|docs/|(^|/)NUGET\.md$|README\.md$|src/Rask\.Site\.Kit/Code/|tests/Rask\.(Tutorial\.Tests|Ui\.Sample)/
# What is made from the code for the docs: the package readmes and the colours of the code are what the guides say now, what
# scripts/docs/pages.cs takes for a lesson, and that no two pages ask for one place.
#
# ONE test, because all of it starts with pages.cs, and the gate runs its tests side by side. `dotnet run` builds a single-file script into one
# folder of the machine, whoever asks: three tests running it at once had its assembly replaced while another started it ("Failed to create
# CoreCLR", exit code 137, or CS2012), in 5 rounds of 12.
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
cd "$root"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
failures=0
checks=0

check() {
  checks=$((checks + 1))
  if [ "$2" = "$3" ]; then echo "  ok   $1"; else
    echo "  FAIL $1 (expected $2, got $3)" >&2
    cat "$tmp/log" >&2
    failures=$((failures + 1))
  fi
}

status() { "$@" >"$tmp/log" 2>&1 && echo 0 || echo $?; }

# --- the files the code makes are what it says now (all of them again: dotnet run scripts/docs.cs) ---------------------------------------------
check "the guides make their pages" 0 "$(status dotnet run scripts/docs/pages.cs -- artifacts/docs)"
check "every package readme is what its guide says" 0 "$(status dotnet run scripts/docs/readme.cs -- --check)"
check "every block of code has its colours" 0 "$(status dotnet run scripts/docs/colour.cs -- --check)"

# --- what is a lesson, and where a page stands: in a copy of the working tree ------------------------------------------------------------------
pages() { (cd "$tmp/tree" && status dotnet run "$root/scripts/docs/pages.cs" -- "$tmp/out"); }

mkdir "$tmp/tree"
(git ls-files -z src docs tests/Rask.Tutorial.Tests | while IFS= read -r -d '' f; do [ ! -f "$f" ] || printf '%s\0' "$f"; done \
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

# --- no script is run by two of these tests: side by side they build it into one folder --------------------------------------------------------
# A test that runs a script out of a copy of the tree has a folder of its own for it; a script only named, in quotes or a comment, is not run.
run_by() {
  awk '!/^ *#/ {
    line = $0
    while (match(line, /dotnet run ("\$root\/)?scripts\/[A-Za-z0-9_\/.-]+\.cs/)) {
      quoted = RSTART > 1 && substr(line, RSTART - 1, 1) == "\""
      script = substr(line, RSTART, RLENGTH); sub(/.*scripts/, "scripts", script)
      if (!quoted) print script, FILENAME
      line = substr(line, RSTART + RLENGTH)
    }
  }' scripts/tests/*.test.sh | sort -u
}
: >"$tmp/log"
check "no two tests run the same script" "" "$(run_by | awk '{ print $1 }' | uniq -d)"
check "...which is asked of every one that runs any" yes "$(run_by | grep -q '^scripts/docs/pages.cs scripts/tests/docs.test.sh' && run_by | grep -q '^scripts/format.cs scripts/tests/format.test.sh' && echo yes || echo no)"

[ "$failures" -eq 0 ] || exit 1
echo "docs.test: all $checks passed."
