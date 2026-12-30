#!/usr/bin/env bash
# Tests for scripts/lib/coverage.py -- the per-package coverage figure out of the unit shards, and its ratchet.
#
# Two test projects in two shards each cover part of Rask.Core; the merged figure is their union, a package
# outside src/ is left out, and the ratchet fails a drop only when every test project behind the floor ran.
#
# Usage:  scripts/tests/coverage.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(git rev-parse --show-toplevel)"
cov="$root/scripts/lib/coverage.py"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
unset GITHUB_STEP_SUMMARY
export RASK_COVERAGE_SLACK=0   # its packages are four lines long; slack would hide every drop

failures=0
checked=0
ok()   { checked=$((checked + 1)); printf '  ok   %s\n' "$1"; }
fail() { checked=$((checked + 1)); failures=$((failures + 1)); printf '  FAIL %s\n%s\n' "$1" "${2:-}" | sed '2,$s/^/       /' >&2; }
same() { if [ "$2" = "$3" ]; then ok "$1"; else fail "$1" "got:      $2
expected: $3"; fi; }

# cobertura <file> <hits on lines 1..4, space separated> <branch coverage of line 1, e.g. 1/2>
cobertura() {
  mkdir -p "$(dirname "$1")"
  # shellcheck disable=SC2086  # deliberate word split: the four hit counts
  set -- "$1" $2 "$3"
  cat >"$1" <<XML
<?xml version="1.0" encoding="utf-8"?>
<coverage><packages>
 <package name="Rask.Core"><classes>
  <class name="Rask.A" filename="/home/runner/work/rask/rask/src/Rask.Core/A.cs"><methods><method name="F"><lines>
   <line number="1" hits="$2" branch="True" condition-coverage="50% ($6)"/></lines></method></methods>
   <lines>
    <line number="1" hits="$2" branch="True" condition-coverage="x% ($6)"/>
    <line number="2" hits="$3"/>
    <line number="3" hits="$4"/>
    <line number="4" hits="$5"/>
   </lines>
  </class>
 </classes></package>
 <package name="Lib.Elsewhere"><classes><class name="L" filename="/x/L.cs"><lines><line number="1" hits="0"/></lines></class></classes></package>
</packages></coverage>
XML
}

figure() { python3 -I -c "import json,sys; p=json.load(open(sys.argv[1]))['packages']; print(sys.argv[2] in p and '%s %s %s' % (p[sys.argv[2]]['line'], p[sys.argv[2]]['branch'], ','.join(p[sys.argv[2]]['tests'])) or 'absent')" "$@"; }

echo "==> coverage: a shard folds its test projects, the merge unions the shards"
cobertura "$work/r1/Rask.Core.Tests/g1/coverage.cobertura.xml" "1 1 0 0" "1/2"
cobertura "$work/r2/Rask.Old.Tests/g2/coverage.cobertura.xml" "0 0 1 0" "2/2"
python3 -I "$cov" shard "$work/r1" "$work/shards/unit-1.json" --part unit-1 >/dev/null
python3 -I "$cov" shard "$work/r2" "$work/shards/unit-2.json" --part unit-2 >/dev/null
python3 -I "$cov" merge "$work/shards" "$work/merged.json" --baseline "$work/none.json" >/dev/null
same "a line is covered when any test project hit it; branches are the best one project's" \
  "$(figure "$work/merged.json" Rask.Core)" "75.0 100.0 Rask.Core.Tests,Rask.Old.Tests"
same "an assembly not built from src/ is no package" "$(figure "$work/merged.json" Lib.Elsewhere)" "absent"

echo "==> coverage: the halves of a split suite union their branches exactly"
# branches <file> <hits of line 1's first branch> <of its second>: coverlet's coverage.json beside a Cobertura file.
branches() {
  cat >"$1" <<JSON
{"Rask.Core.dll": {"/home/runner/work/rask/rask/src/Rask.Core/A.cs": {"Rask.A": {"System.Void Rask.A::F()": {
  "Lines": {"1": 1},
  "Branches": [{"Line": 1, "Offset": 7, "EndOffset": 9, "Path": 0, "Ordinal": 0, "Hits": $2},
               {"Line": 1, "Offset": 7, "EndOffset": 14, "Path": 1, "Ordinal": 1, "Hits": $3}]}}}}}
JSON
}
cobertura "$work/h1/Rask.Core.Tests/g1/coverage.cobertura.xml" "1 1 1 1" "1/2"
branches "$work/h1/Rask.Core.Tests/g1/coverage.json" 1 0
cobertura "$work/h2/Rask.Core.Tests/g2/coverage.cobertura.xml" "1 1 1 1" "1/2"
branches "$work/h2/Rask.Core.Tests/g2/coverage.json" 0 1
python3 -I "$cov" shard "$work/h1" "$work/halves/unit-5.json" --part unit-5 >/dev/null
python3 -I "$cov" shard "$work/h2" "$work/halves/unit-6.json" --part unit-6 >/dev/null
python3 -I "$cov" merge "$work/halves" "$work/halves.json" --baseline "$work/none.json" >/dev/null
same "two halves covering one branch each cover both" "$(figure "$work/halves.json" Rask.Core)" "100.0 100.0 Rask.Core.Tests"
branches "$work/h2/Rask.Core.Tests/g2/coverage.json" 1 0
python3 -I "$cov" shard "$work/h2" "$work/halves/unit-6.json" --part unit-6 >/dev/null
python3 -I "$cov" merge "$work/halves" "$work/halves.json" --baseline "$work/none.json" >/dev/null
same "...and the same branch twice is one" "$(figure "$work/halves.json" Rask.Core)" "100.0 50.0 Rask.Core.Tests"
rm "$work/h2/Rask.Core.Tests/g2/coverage.json"
cobertura "$work/h2/Rask.Core.Tests/g2/coverage.cobertura.xml" "1 1 1 1" "2/2"
python3 -I "$cov" shard "$work/h2" "$work/halves/unit-6.json" --part unit-6 >/dev/null
python3 -I "$cov" merge "$work/halves" "$work/halves.json" --baseline "$work/none.json" >/dev/null
same "...and a project that only counts its branches still counts" "$(figure "$work/halves.json" Rask.Core)" "100.0 100.0 Rask.Core.Tests"
python3 -I "$cov" settings --branches "$work/s" | xargs grep -c '<Format>cobertura,json</Format>' >"$work/fmt" || true
same "a half's runsettings asks for coverage.json beside Cobertura" "$(cat "$work/fmt")" "1"

echo "==> coverage: a file named under two source roots is one file"
mkdir -p "$work/repo/src/Rask.Core"
: >"$work/repo/src/Rask.Core/B.cs"
rooted() {
  mkdir -p "$(dirname "$1")"
  cat >"$1" <<XML
<?xml version="1.0" encoding="utf-8"?>
<coverage><sources><source>/nowhere/</source><source>$2</source></sources><packages>
 <package name="Rask.Core"><classes><class name="Rask.B" filename="$3"><lines>
  <line number="1" hits="$4"/><line number="2" hits="0"/>
 </lines></class></classes></package>
</packages></coverage>
XML
}
rooted "$work/r5/Rask.Core.Tests/g/coverage.cobertura.xml" "$work/repo/src/Rask.Core/" "B.cs" 1
rooted "$work/r5/Rask.Old.Tests/g/coverage.cobertura.xml" "$work/repo/" "src/Rask.Core/B.cs" 0
python3 -I "$cov" shard "$work/r5" "$work/roots/unit-1.json" >/dev/null
python3 -I "$cov" merge "$work/roots" "$work/roots.json" --baseline "$work/none.json" >/dev/null
same "the two reports fold into one file's two lines" "$(figure "$work/roots.json" Rask.Core | cut -d' ' -f1)" "50.0"

echo "==> coverage: raise only ever raises"
python3 -I "$cov" raise "$work/merged.json" --baseline "$work/base.json" >/dev/null
same "the first raise records the figure and the tests behind it" "$(figure "$work/base.json" Rask.Core)" "75.0 100.0 Rask.Core.Tests,Rask.Old.Tests"
cobertura "$work/r3/Rask.Core.Tests/g3/coverage.cobertura.xml" "1 0 0 0" "1/2"
python3 -I "$cov" shard "$work/r3" "$work/low/unit-1.json" >/dev/null
python3 -I "$cov" merge "$work/low" "$work/low.json" --baseline "$work/none.json" >/dev/null
python3 -I "$cov" raise "$work/low.json" --baseline "$work/base.json" >/dev/null
same "a lower figure leaves the floor where it was" "$(figure "$work/base.json" Rask.Core | cut -d' ' -f1-2)" "75.0 100.0"
python3 -I "$cov" raise "$work/low.json" --baseline "$work/base.json" --allow-drop Rask.Core >/dev/null
same "--allow-drop lowers the one package named" "$(figure "$work/base.json" Rask.Core | cut -d' ' -f1-2)" "25.0 50.0"
python3 -I "$cov" raise "$work/merged.json" --baseline "$work/base.json" >/dev/null

echo "==> coverage: the ratchet"
python3 -I "$cov" merge "$work/shards" "$work/m.json" --baseline "$work/base.json" --check >/dev/null
same "the same figure holds" "$?" "0"
cobertura "$work/r4/Rask.Old.Tests/g4/coverage.cobertura.xml" "0 0 0 0" "0/2"
mkdir -p "$work/drop"; cp "$work/shards/unit-1.json" "$work/drop/"
python3 -I "$cov" shard "$work/r4" "$work/drop/unit-2.json" >/dev/null
python3 -I "$cov" merge "$work/drop" "$work/m.json" --baseline "$work/base.json" --check >/dev/null 2>&1
same "a drop with every test project behind the floor run fails" "$?" "1"
python3 -I "$cov" merge "$work/low" "$work/m.json" --baseline "$work/base.json" --check >/dev/null 2>&1
same "a scoped run that ran only some of them is not checked" "$?" "0"
# The floor names Rask.Core.Tests alone, but Rask.Old.Tests measures too and references Rask.Core (the real graph):
# the list is short (code only it covers came after the last raise), and a run without it measured less.
cat >"$work/short.json" <<'JSON'
{"packages": {"Rask.Core": {"line": 75.0, "branch": 100.0, "tests": ["Rask.Core.Tests"]},
              "Rask.Old": {"line": 0.0, "branch": 0.0, "tests": ["Rask.Old.Tests"]}}}
JSON
python3 -I "$cov" merge "$work/low" "$work/m.json" --baseline "$work/short.json" --check >/dev/null 2>&1
same "a floor whose list misses a measuring test project that references it is not checked without it" "$?" "0"
python3 -I "$cov" merge "$work/drop" "$work/m.json" --baseline "$work/short.json" --check >/dev/null 2>&1
same "with that project run too, the same floor is checked" "$?" "1"
mkdir -p "$work/empty"
python3 -I "$cov" merge "$work/empty" "$work/m.json" --baseline "$work/base.json" --check >/dev/null 2>&1
same "a run with no unit test project passes, measuring nothing" "$?" "0"

echo
if [ "$failures" -ne 0 ]; then
  echo "coverage.test: $failures of $checked FAILED" >&2
  exit 1
fi
echo "coverage.test: all $checked passed"
