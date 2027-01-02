#!/usr/bin/env bash
# Tests for scripts/lib/unit_split.py -- a unit test project run in two halves on two shards.
#
# The halves' VSTest filters are complements by class, and each half's run is held to its own count: xUnit's listing
# split by the same rule, the halves summing to the listing, the listing equal to the TRX's discovery count, and the
# half's results at least its count. A class unit-splits.txt names that the assembly lost fails, as does a half that
# came back short.
#
# Usage:  scripts/tests/unit-split.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(git rev-parse --show-toplevel)"
split="$root/scripts/lib/unit_split.py"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

failures=0
checked=0
same() {
  checked=$((checked + 1))
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else failures=$((failures + 1)); printf '  FAIL %s\n       got:      %s\n       expected: %s\n' "$1" "$2" "$3" >&2; fi
}

export RASK_UNIT_SPLITS="$work/unit-splits.txt"
cat >"$RASK_UNIT_SPLITS" <<'TXT'
# project shard class
Demo.Tests 3 Demo.B   # a comment
Demo.Tests 3 Demo.D
TXT
# Five test cases in four classes; Demo.BB is not Demo.B.
cat >"$work/listing.json" <<'JSON'
[{"Class":"Demo.A","Method":"One"},{"Class":"Demo.B","Method":"Two"},{"Class":"Demo.B","Method":"Three"},
 {"Class":"Demo.BB","Method":"Four"},{"Class":"Demo.D","Method":"Five"}]
JSON
# trx <dir> <discovered> <results>
trx() {
  mkdir -p "$1/g"
  cat >"$1/g/results.trx" <<XML
<?xml version="1.0" encoding="utf-8"?>
<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
 <ResultSummary outcome="Completed"><Counters total="$3" passed="$3"/>
  <Output><StdOut>[xUnit.net 00:00:00.10]   Discovered: Demo.Tests (${2} test cases to be run)</StdOut></Output>
 </ResultSummary>
</TestRun>
XML
}

echo "==> unit split: the halves"
same "the shard of each project's second half" "$(python3 -I "$split" halves)" "$(printf 'Demo.Tests\t3')"
same "half 2 is the classes named" "$(python3 -I "$split" filter Demo.Tests 2)" "FullyQualifiedName~Demo.B.|FullyQualifiedName~Demo.D."
same "half 1 is every other class" "$(python3 -I "$split" filter Demo.Tests 1)" "FullyQualifiedName!~Demo.B.&FullyQualifiedName!~Demo.D."

echo "==> unit split: each half's count"
trx "$work/h1" 5 2
python3 -I "$split" check Demo.Tests 1 "$work/h1" "$work/listing.json" >/dev/null 2>&1
same "half 1 with its two results passes" "$?" "0"
trx "$work/h2" 5 3
python3 -I "$split" check Demo.Tests 2 "$work/h2" "$work/listing.json" >/dev/null 2>&1
same "half 2 with its three results passes" "$?" "0"
trx "$work/short" 5 2
python3 -I "$split" check Demo.Tests 2 "$work/short" "$work/listing.json" >/dev/null 2>&1
same "a half that came back short fails" "$?" "1"
trx "$work/drift" 6 2
python3 -I "$split" check Demo.Tests 1 "$work/drift" "$work/listing.json" >/dev/null 2>&1
same "a discovery count the listing does not match fails" "$?" "1"
echo "Demo.Tests 3 Demo.Gone" >>"$RASK_UNIT_SPLITS"
python3 -I "$split" check Demo.Tests 1 "$work/h1" "$work/listing.json" >/dev/null 2>&1
same "a class the assembly no longer has fails" "$?" "1"
echo "Demo.Tests 4 Demo.A" >>"$RASK_UNIT_SPLITS"
python3 -I "$split" halves >/dev/null 2>&1
same "a project's second half on two shards is refused" "$?" "1"

echo
if [ "$failures" -ne 0 ]; then
  echo "unit-split.test: $failures of $checked FAILED" >&2
  exit 1
fi
echo "unit-split.test: all $checked passed"
