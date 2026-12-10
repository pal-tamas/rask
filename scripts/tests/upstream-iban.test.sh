#!/usr/bin/env bash
# gate-inputs: scripts/upstream/(iban-registry\.py|upstream\.py|iban/)|src/Rask\.Core/Values/Ibans/IbanCountries\.g\.cs$
# scripts/upstream/iban-registry.py, run in a copy of the files it reads and writes: the committed table is what the
# pinned registry makes; a byte changed in the registry, a row gone or an example that does not hold stops it before it
# writes; and a pin over a year old exits 1, which is the follower's yearly reminder to download the registry again.
#
# The registry is fetched by a person, never by the script (SWIFT answers a script 403), so nothing here is fetched.
#
# Usage:  scripts/tests/upstream-iban.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
tmp="$(mktemp -d -t rask-iban.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

files=(scripts/upstream/upstream.py scripts/upstream/iban-registry.py scripts/upstream/iban/IBAN_Registry.txt
       src/Rask.Core/Values/Ibans/IbanCountries.g.cs)
fresh() {
  rm -rf "$tmp/tree"
  for f in "${files[@]}"; do mkdir -p "$tmp/tree/$(dirname "$f")"; cp "$root/$f" "$tmp/tree/$f"; done
}
run() { RASK_IBAN_TODAY="${today:-2026-12-10}" python3 "$tmp/tree/scripts/upstream/iban-registry.py" "$@" >"$tmp/out" 2>&1; }

failures=0
check() {
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s (expected %s, got %s)\n' "$1" "$2" "$3" >&2; failures=$((failures + 1)); fi
}
status() { if run "$@"; then echo 0; else echo $?; fi; }
same() { cmp -s "$tmp/tree/$1" "$root/$1" && echo same || echo changed; }

echo "==> upstream iban-registry"

fresh
check "the committed table is what the pinned registry makes" 0 "$(status --check)"
check "a run on the pin writes the same table" 0 "$(status)"
check "  byte for byte" same "$(same src/Rask.Core/Values/Ibans/IbanCountries.g.cs)"
check "every country of the registry is in it" 89 "$(grep -c '^        new("' "$tmp/tree/src/Rask.Core/Values/Ibans/IbanCountries.g.cs")"
check "Hungary as the registry gives it" 1 \
  "$(grep -cF 'new("HU", "nnnnnnnnnnnnnnnnnnnnnnnn", 0, 3, 3, 4, "HU42117730161111101800000000"),' "$tmp/tree/src/Rask.Core/Values/Ibans/IbanCountries.g.cs")"
check "no contact details ride along" 0 "$(grep -c 'Andorra\|aba@aba.ad\|Nicosia' "$tmp/tree/src/Rask.Core/Values/Ibans/IbanCountries.g.cs" || true)"

fresh
printf '// stale\n' >"$tmp/tree/src/Rask.Core/Values/Ibans/IbanCountries.g.cs"
check "a table the pin does not make fails --check" 1 "$(status --check)"
check "  and a run writes it back" 0 "$(status)"
check "  byte for byte" same "$(same src/Rask.Core/Values/Ibans/IbanCountries.g.cs)"

fresh
today=2027-12-10
check "a pin exactly a year old still passes" 0 "$(status)"
today=2027-12-11
check "a pin over a year old asks for a new download" 1 "$(status)"
check "  saying where SWIFT serves it" 1 "$(grep -c 'download the TXT from swift.com' "$tmp/out")"
check "  and still regenerating the table" same "$(same src/Rask.Core/Values/Ibans/IbanCountries.g.cs)"
check "  while --check only compares" 0 "$(status --check)"
unset today

fresh
printf 'x' >>"$tmp/tree/scripts/upstream/iban/IBAN_Registry.txt"
check "a registry whose bytes are not the pin's stops it" 1 "$(status)"
check "  naming the hash" 1 "$(grep -c 'not the pinned' "$tmp/out")"
check "  and writes nothing" same "$(same src/Rask.Core/Values/Ibans/IbanCountries.g.cs)"

# A registry of another shape, with the pin moved to it as the hand refresh would: each refused before it writes.
reshaped() {
  fresh
  python3 - "$tmp/tree" "$1" <<'PY'
import hashlib, pathlib, re, sys
tree, case = pathlib.Path(sys.argv[1]), sys.argv[2]
registry = tree / "scripts/upstream/iban/IBAN_Registry.txt"
text = registry.read_bytes().decode("cp1252")
if case == "row":
    text = re.sub(r"(?m)^IBAN length\t[^\r\n]*\r?\n", "", text)
elif case == "example":
    text = text.replace("HU42117730161111101800000000", "HU42117730161111101800000001")
elif case == "structure":
    text = text.replace("HU2!n3!n4!n1!n15!n1!n", "HU2!n3!n4!n1!n15!n2!n")
data = text.encode("cp1252")
registry.write_bytes(data)
script = tree / "scripts/upstream/iban-registry.py"
script.write_text(re.sub(r'PINNED_SHA256 = "\w+"', f'PINNED_SHA256 = "{hashlib.sha256(data).hexdigest()}"', script.read_text()))
PY
}
reshaped row
check "a registry missing a row it reads stops it" 1 "$(status)"
check "  naming the row" 1 "$(grep -c "no row 'IBAN length'" "$tmp/out")"
check "  and writes nothing" same "$(same src/Rask.Core/Values/Ibans/IbanCountries.g.cs)"
reshaped example
check "an example whose check digits do not hold stops it" 1 "$(status)"
check "  and writes nothing" same "$(same src/Rask.Core/Values/Ibans/IbanCountries.g.cs)"
reshaped structure
check "an IBAN structure that is not the BBAN's stops it" 1 "$(status)"
check "  and writes nothing" same "$(same src/Rask.Core/Values/Ibans/IbanCountries.g.cs)"

if [ "$failures" -gt 0 ]; then
  echo "upstream iban-registry: $failures check(s) failed" >&2
  exit 1
fi
echo "upstream iban-registry: all checks passed"
