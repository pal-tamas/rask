#!/usr/bin/env bash
# gate-inputs: README\.md$|NUGET\.md$
# Table test for the Counter sample — the first Rask code almost anyone reads.
#
# It is written in two places, and each of them is somebody's front door:
#   README.md    the repository landing page
#   NUGET.md     packed into every published package, so the nuget.org page
#
# Nothing pinned them to each other, and they drifted. So this asserts the two are the SAME CODE; the README's copy is
# written from tests/Rask.Ui.Sample/CounterPage.cs, which compiles (scripts/docs/readme.cs), and mirrored in tests/Rask.Generators.Tests/DocSnippetTests.cs. The site's home page shows the files it is
# compiled from (tests/Rask.Site.Todo.Tests/Todos), so it has nothing to be held to.
#
# Usage:  scripts/tests/front-doors.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
cd "$root"

failures=0
checked=0

check() {
    local name="$1" expected="$2" actual="$3"
    checked=$((checked + 1))
    if [ "$actual" = "$expected" ]; then
        printf '  ok   %-52s\n' "$name"
    else
        printf '  FAIL %-52s\n' "$name" >&2
        printf '       expected:\n%s\n       actual:\n%s\n' "$expected" "$actual" >&2
        failures=$((failures + 1))
    fi
}

# The markdown copies: the fenced block from the [Route] line to the closing brace.
markdown_counter() {
    awk '/^\[Route\("\/counter"\)\]$/{f=1} f{print} f&&/^}$/{exit}' "$1"
}

readme="$(markdown_counter README.md)"
nuget="$(markdown_counter NUGET.md)"

echo "==> the Counter sample is the same code on every front door"

# Guard the extractors themselves. A silently empty match would make every comparison below pass,
# which is the failure mode this whole file exists to prevent.
check "the README block was found"           yes "$([ -n "$readme" ] && printf yes || printf no)"
check "the NUGET.md block was found"         yes "$([ -n "$nuget" ]  && printf yes || printf no)"
check "the README block is a whole class"    yes \
    "$(grep -q '^}$' <<<"$readme" && printf yes || printf no)"

check "NUGET.md matches the README"          "$readme" "$nuget"

# Both are written by scripts/docs/readme.cs from the Counter that compiles (tests/Rask.Ui.Sample/CounterPage.cs), so that is what they must show.
compiled="$(markdown_counter tests/Rask.Ui.Sample/CounterPage.cs | sed 's/CounterPage/Counter/')"
check "the compiled Counter was found"       yes "$([ -n "$compiled" ] && printf yes || printf no)"
check "the README shows the compiled Counter" "$compiled" "$readme"

# --- gate wiring ---------------------------------------------------------------------------------
echo
echo "==> gate wiring"

check "pre-commit invokes this test" yes \
    "$(grep -q 'scripts/tests/front-doors\.test\.sh' .githooks/pre-commit && printf yes || printf no)"

front_door_filter="$(sed -n "s/^front_doors='\(.*\)'$/\1/p" .githooks/pre-commit)"
check "the front-door filter is still where we think" yes \
    "$([ -n "$front_door_filter" ] && printf yes || printf no)"

matches_front_doors() {
    grep -qE "$front_door_filter" <<<"$1" && printf yes || printf no
}
check "a README-only commit runs this guard"   yes "$(matches_front_doors README.md)"
check "a NUGET.md-only commit runs this guard" yes "$(matches_front_doors NUGET.md)"

check "CI runs the unit gate, and so this file" yes \
    "$(grep -q 'scripts/run-unit-local\.sh' .github/workflows/gates.yml && printf yes || printf no)"
check "CI is not narrowed by a path filter" "" \
    "$(grep -nE '^ *paths(-ignore)?:' .github/workflows/ci.yml .github/workflows/gates.yml || true)"

echo
if [ "$failures" -gt 0 ]; then
    echo "front-doors.test.sh: $failures of $checked checks FAILED." >&2
    echo "The Counter sample differs between the README and NUGET.md." >&2
    echo "They are one sample in two places — update both, or none." >&2
    exit 1
fi

echo "front-doors.test.sh: $checked checks passed."
