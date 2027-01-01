#!/usr/bin/env bash
# gate-inputs: scripts/format\.cs$|(^|/)\.editorconfig$
# The formatting check (scripts/format.cs) turns red for each kind of fault, and only for them: in a repository of its own, a
# file per kind. A check that looks at no file passes everything — `--include src`, without the slash, did.
#
# Usage:  scripts/tests/format.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
mkdir -p "$tmp/scripts" "$tmp/src/A" "$tmp/tests/B" "$tmp/src/Rask.Templates/server" "$tmp/src/A/obj/Debug"
cp "$root/.editorconfig" "$root/global.json" "$tmp/"
cp "$root/scripts/format.cs" "$tmp/scripts/"
printf '<Project>\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n</Project>\n' >"$tmp/Directory.Build.props"
cp "$root/Directory.Packages.props" "$tmp/"
git -C "$tmp" init -q
echo obj/ >"$tmp/.gitignore"

good='using System.Text;
using Zed;

namespace X;

internal static class P
{
    internal static int Of(int count) => count > 1 ? 2 : 3;
}
'
fault() { printf '%b' "$2" >"$tmp/$1"; }
fault src/A/Good.cs "$good"
fault src/A/Imports.cs "${good/using System.Text;
using Zed;/using Zed;
using System.Text;}"
fault src/A/Indent.cs "${good/    internal/  internal}"
fault tests/B/Space.cs "${good/count > 1/count>1}"
fault src/A/Brace.cs "${good/class P
/class P }"
fault src/A/LastLine.cs "${good%
}"
fault src/A/LineEnd.cs "${good//
/\\r\\n}"
fault src/A/Asked.cs "${good/    internal/#if DEBUG
  internal static int A=1;
#endif
    internal}"
fault src/A/obj/Debug/Built.cs "${good/    internal/  internal}"
fault src/Rask.Templates/server/Theirs.cs "${good/    internal/  internal}"

checked=0 failures=0
check() {
  checked=$((checked + 1))
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s: %s (expected %s)\n' "$1" "$3" "$2" >&2; failures=$((failures + 1)); fi
}

echo "==> format.cs"
said="$(cd "$tmp" && dotnet run scripts/format.cs 2>&1)"; status=$?
check "faults make it red" 2 "$status"
named="$(grep -oE '(src|tests)/[A-Za-z./]+\.cs' <<<"$said" | LC_ALL=C sort -u | tr '\n' ' ')"
check "each faulty file is named, and no other" \
  "src/A/Asked.cs src/A/Brace.cs src/A/Imports.cs src/A/Indent.cs src/A/LastLine.cs src/A/LineEnd.cs tests/B/Space.cs " "$named"
(cd "$tmp" && dotnet run scripts/format.cs -- --fix >/dev/null 2>&1)
(cd "$tmp" && dotnet run scripts/format.cs >/dev/null 2>&1); check "what --fix wrote is right" 0 "$?"
check "...and is the file as it should be" "$good" "$(cat "$tmp/src/A/Imports.cs")
"

[ "$failures" -eq 0 ] || { printf '%s\n' "$said" | tail -20 >&2; echo "format: $failures of $checked checks FAILED." >&2; exit 1; }
echo "format: $checked checks passed."
