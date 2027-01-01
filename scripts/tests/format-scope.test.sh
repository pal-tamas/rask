#!/usr/bin/env bash
# gate-inputs: scripts/lib/analyzer-shards\.txt$|Rask\.slnx$
# Table test for scripts/lib/format-scope.sh — which changes move the rules, and which analyzer shard a project is.
#
# The direction that matters: a rule change taken for none lands with projects nobody analysed under it. Keep such a row when in
# doubt. And a project in no shard is a project no analyzer reads on the train.
#
# Usage:  scripts/tests/format-scope.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck source=../lib/format-scope.sh
. "$root/scripts/lib/format-scope.sh"
failures=0
checked=0

# scope <changed path...> -> the path that moves the rules
scope() {
  printf '%s\n' "$@" | rask_rules_moved
}

# expect <name> <answer> <changed path...>
expect() {
  name="$1"; want="$2"; shift 2
  checked=$((checked + 1))
  got="$(scope "$@")"
  if [ "$got" = "$want" ]; then
    printf '  ok   %-52s -> %s\n' "$name" "${got:-(nothing)}"
  else
    printf '  FAIL %-52s -> %s (expected %s)\n' "$name" "${got:-(nothing)}" "${want:-(nothing)}" >&2
    failures=$((failures + 1))
  fi
}

echo "==> format-scope.sh"
expect "code moves no rule"                              ""                      src/Rask.Mail/Mail.cs docs/x.md
expect "the root .editorconfig does"                     ".editorconfig"         src/A.cs .editorconfig
expect "a nested .editorconfig too"                      "tests/.editorconfig"   tests/.editorconfig
expect "a .globalconfig"                                 "src/rask.globalconfig" src/rask.globalconfig
expect "the build props wire the analyzers"              "Directory.Build.props" Directory.Build.props
expect "...at any depth"                                 "src/Directory.Build.targets" src/Directory.Build.targets
expect "the package pins hold the analyzer versions"     "Directory.Packages.props" src/A.cs Directory.Packages.props
expect "the SDK ships analyzers"                         "global.json"           global.json
# Two thousand paths are more than a pipe holds: the one that writes them has to come to its end.
checked=$((checked + 1))
if (set -o pipefail; { echo .editorconfig; for i in $(seq 1 2000); do echo "src/Rask.Some.Project.With.A.Long.Name/Components/File$i.cs"; done; } | rask_rules_moved > /dev/null); then
  echo "  ok   a rule change ahead of thousands of files does not break the pipe"
else
  echo "  FAIL a rule change ahead of thousands of files breaks the pipe of what names them" >&2
  failures=$((failures + 1))
fi
expect "a project file is not a rule change"             ""                      src/A/A.csproj src/A.cs
expect "a props file of one project is not either"       ""                      src/Rask.Pdf/build/Rask.Pdf.props

# --- which analyzer shard a project is -------------------------------------------------------------
# check <name> <want> <got>
check() {
  checked=$((checked + 1))
  if [ "$2" = "$3" ]; then
    printf '  ok   %-52s -> %s\n' "$1" "${3:-(nothing)}"
  else
    printf '  FAIL %-52s -> %s (expected %s)\n' "$1" "${3:-(nothing)}" "${2:-(nothing)}" >&2
    failures=$((failures + 1))
  fi
}

echo "==> whose a file is (rask_format_owner, a fixture deal)"
fixture="$(mktemp)"
deal="$(mktemp)"
trap 'rm -f "$fixture" "$deal"' EXIT
printf '1\tsrc/Rask.A/\tsrc/Rask.A/Rask.A.csproj\n2\tsrc/Rask.AB/\tsrc/Rask.AB/Rask.AB.csproj\n3\ttests/Rask.A.Tests/\ttests/Rask.A.Tests/Rask.A.Tests.csproj\n' >"$fixture"
owner() { printf '%s\n' "$1" | rask_format_owner "$fixture" | cut -f1,3 | tr '\t' ' '; }
check "a file is its project's shard"                    "1 src/Rask.A/Rask.A.csproj"   "$(owner src/Rask.A/Deep/X.cs)"
check "...by directory, never by name prefix"            "2 src/Rask.AB/Rask.AB.csproj" "$(owner src/Rask.AB/X.cs)"
check "a test project is its own shard's"                "3 tests/Rask.A.Tests/Rask.A.Tests.csproj" "$(owner tests/Rask.A.Tests/XTests.cs)"
check "a file in no project's directory is nobody's"     "0 "                           "$(owner tests/Shared/X.cs)"
# The real deal: every project in Rask.slnx is in one shard, and no project's directory holds another's.
echo "==> the shards (scripts/lib/analyzer-shards.txt, Rask.slnx)"
shard_list="$root/scripts/lib/analyzer-shards.txt"
rask_format_deal "$shard_list" "$root/Rask.slnx" >"$deal"
shard_n="$(awk '!/^#/ && NF >= 2 && $2 > n { n = $2 } END { print n + 0 }' "$shard_list")"
[ "$shard_n" -ge 1 ] || shard_n=1
idle=""
for shard in $(seq 1 "$shard_n"); do
  [ -n "$(rask_shard_projects "$deal" "$shard_list" "$shard")" ] || idle="$idle $shard"
done
check "every shard has a project"                        "" "$(echo $idle)"
check "...but one that analyses only half of a project"  "Rask.Site" "$(rask_analyzer_halves "$shard_list" 6)"
check "...whose home shard keeps it"                     "4" "$(awk -F'\t' '$3 == "src/Rask.Site/Rask.Site.csproj" { print $1 }' "$deal")"
solution_dirs="$(grep -oE 'Path="[^"]*\.csproj"' "$root/Rask.slnx" | sed -E 's/^Path="//; s/[^/]*\.csproj"$//' | LC_ALL=C sort)"
check "between them, every project in Rask.slnx, once"   "$solution_dirs" "$(cut -f2 "$deal" | LC_ALL=C sort)"
check "...and no project directory inside another"       "" \
  "$(printf '%s\n' "$solution_dirs" | awk '{ for (i = 1; i < NR; i++) if (index($0, d[i]) == 1 || index(d[i], $0) == 1) print d[i] " " $0; d[NR] = $0 }')"

echo
if [ "$failures" -gt 0 ]; then
  echo "format-scope: $failures of $checked checks FAILED." >&2
  exit 1
fi
echo "format-scope: $checked checks passed."
