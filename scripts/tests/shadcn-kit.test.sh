#!/usr/bin/env bash
# gate-inputs: scripts/shadcn/|scripts/docs/parts\.cs|src/Rask\.Core/Charts/Engine/|src/Rask\.Core/Resources/rask-hooks/lib/|src/Rask\.Ui/|src/Rask\.Site\.Kit/|llms\.txt$
# scripts/shadcn/generate.cs over the committed snapshot: the parts with their comments, the stylesheets, the icons, the scripts, the examples
# and the kit's part of llms.txt in the tree are what it writes, byte for byte, and a snapshot somebody edited by hand stops it before it writes anything.
#
# And Rask.Core's chart engine draws shadcn's charts as recharts does, mark by mark (scripts/shadcn/charts.cs).
#
# Nothing of shadcn's is fetched: the snapshot is in the repository, with the commit and a SHA-256 for every file.
#
# Usage:  scripts/tests/shadcn-kit.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$root"
. "$root/scripts/lib/dotnet-env.sh"
tmp="$(mktemp -d -t rask-shadcn.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

# A copy of what the generator reads and writes: other tests read the tree meanwhile. It works on the folder it is run in.
mkdir "$tmp/tree"
git ls-files -z --cached --others --exclude-standard scripts/shadcn src/Rask.Ui src/Rask.Site.Kit src/Rask.Core/Resources/rask-hooks/lib llms.txt | while IFS= read -r -d '' f; do [ ! -f "$f" ] || printf '%s\0' "$f"; done \
  | tar -c --null -T - -f - | tar -x -C "$tmp/tree" -f -
probe="scripts/shadcn/snapshot/shadcn/ui/label.tsx"

# The generator takes shadcn's TypeScript apart with the esbuild the framework's own build fetches and verifies.
[ -n "$(find "$HOME/.rask/typescript/esbuild" -name esbuild -type f 2>/dev/null | head -1)" ] \
  || dotnet build src/Rask.Core/Rask.Core.csproj -c Release --nologo -v q -p:RunAnalyzers=false

failures=0
check() {
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s (expected %s, got %s)\n' "$1" "$2" "$3" >&2; failures=$((failures + 1)); fi
}
status() { if (cd "$tmp/tree" && dotnet run "$root/scripts/shadcn/generate.cs" -- --check) >"$tmp/log" 2>&1; then echo 0; else echo $?; fi; }

echo "==> shadcn kit"
got="$(status)"
[ "$got" = 0 ] || cat "$tmp/log" >&2
check "the committed kit is what the snapshot gives (else: dotnet run scripts/shadcn/generate.cs)" 0 "$got"

printf '\n// changed\n' >> "$tmp/tree/$probe"
check "a snapshot file changed by hand is refused" 1 "$(status)"
check "  by name" 1 "$(grep -c "STOP $probe is not the file the snapshot was taken with" "$tmp/log" || true)"

got="$(if dotnet run scripts/shadcn/charts.cs >"$tmp/log" 2>&1; then echo 0; else echo $?; fi)"
[ "$got" = 0 ] || cat "$tmp/log" >&2
check "every chart recharts drew is drawn the same, to a fiftieth of a pixel (one: dotnet run scripts/shadcn/charts.cs -- <name>)" 0 "$got"

if [ "$failures" -gt 0 ]; then
  echo "shadcn-kit: $failures check(s) FAILED." >&2
  exit 1
fi
echo "shadcn-kit: all checks passed."
