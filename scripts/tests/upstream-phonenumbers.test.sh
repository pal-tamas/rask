#!/usr/bin/env bash
# gate-inputs: scripts/upstream/(phonenumbers|upstream)\.py$|scripts/upstream/followers\.json$|src/Rask\.Core/Phones/PhoneMetadata\.g\.cs$|src/Rask\.Core/build/phonenumbers/
# scripts/upstream/phonenumbers.py against saved answers (RASK_UPSTREAM_FIXTURES), in a copy of the files it writes:
# the latest stable libphonenumber release is written with its tag and commit and its licence; --check holds the tree
# to it; a prerelease, a licence that is no longer Apache 2.0, or growth past the owner's budget moves nothing; growth
# within the budget is noted in CHANGELOG.md; an upstream that does not answer exits 75 and moves nothing.
#
# Usage:  scripts/tests/upstream-phonenumbers.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
tmp="$(mktemp -d -t rask-phonenumbers.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

metadata=src/Rask.Core/Phones/PhoneMetadata.g.cs
licence=src/Rask.Core/build/phonenumbers/LICENSE.txt
files=(scripts/upstream/upstream.py scripts/upstream/phonenumbers.py scripts/upstream/followers.json CHANGELOG.md "$metadata" "$licence")
fresh() {
  rm -rf "$tmp/tree" "$tmp/saved"
  mkdir -p "$tmp/saved"
  for f in "${files[@]}"; do mkdir -p "$tmp/tree/$(dirname "$f")"; cp "$root/$f" "$tmp/tree/$f"; done
}
answer() { printf '%s' "$2" > "$tmp/saved/$(cd "$root/scripts/upstream" && python3 -c 'import sys, upstream; print(upstream.fixture_name(sys.argv[1]))' "$1")"; }
run() { RASK_UPSTREAM_FIXTURES="$tmp/saved" python3 "$tmp/tree/scripts/upstream/phonenumbers.py" "$@" >"$tmp/out" 2>&1; }
budget() { jq --argjson b "$1" '(.followers[] | select(.name == "phonenumbers") | .maxGrowthBytes) = $b' "$root/scripts/upstream/followers.json" > "$tmp/tree/scripts/upstream/followers.json"; }
unchanged() { for f in "$@"; do cmp -s "$tmp/tree/$f" "$root/$f" || echo "$f"; done; }

failures=0
check() {
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s (expected %s, got %s)\n' "$1" "$2" "$3" >&2; failures=$((failures + 1)); fi
}

territory() {  # id, calling code, extra attributes
  printf '<territory id="%s" countryCode="%s" internationalPrefix="00" %s><availableFormats><numberFormat pattern="(\\d{2})(\\d{3})(\\d{4})" nationalPrefixFormattingRule="$NP $FG"><leadingDigits>[2-9]</leadingDigits><format>$1 $2 $3</format></numberFormat></availableFormats><generalDesc><nationalNumberPattern>[2-9]\\d{8}</nationalNumberPattern></generalDesc><fixedLine><possibleLengths national="[8-9]"/><exampleNumber>212345678</exampleNumber><nationalNumberPattern>2\\d{8}</nationalNumberPattern></fixedLine><mobile><possibleLengths national="9"/><exampleNumber>301234567</exampleNumber><nationalNumberPattern>3\\d{8}</nationalNumberPattern></mobile></territory>' "$1" "$2" "$3"
}
# `release TAG [territories] [licence]` answers GitHub for TAG, its commit, its metadata and its licence.
release() {
  local body="" i
  body+="$(territory HU 36 'nationalPrefix="06"')$(territory US 1 'mainCountryForCode="true"')$(territory CA 1 '')"
  body+="$(territory RU 7 'mainCountryForCode="true"')$(territory KZ 7 'leadingDigits="7"')$(territory AT 43 'nationalPrefix="0"')"
  body+="$(territory 001 800 '')"
  for i in $(seq 1 "${2:-240}"); do body+="$(territory "X$i" "$((200 + i))" '')"; done
  answer "https://api.github.com/repos/google/libphonenumber/releases/latest" "{\"tag_name\":\"$1\"}"
  answer "https://api.github.com/repos/google/libphonenumber/commits/$1" '{"sha":"0123456789abcdef0123456789abcdef01234567"}'
  answer "https://raw.githubusercontent.com/google/libphonenumber/$1/resources/PhoneNumberMetadata.xml" \
    "<phoneNumberMetadata><territories>$body</territories></phoneNumberMetadata>"
  answer "https://raw.githubusercontent.com/google/libphonenumber/$1/LICENSE" "${3:-Apache License Version 2.0, January 2004}"
}

echo "==> upstream phonenumbers"
fresh
budget 1000000
release v99.0.1
run
check "a new release is written"                         1 "$(grep -cF 'from google/libphonenumber v99.0.1 (commit 0123456789abcdef0123456789abcdef01234567)' "$tmp/tree/$metadata")"
check "...one line to a region, HU's prefixes in its own" 1 "$(grep -c '^HU;36;00;06;06;' "$tmp/tree/$metadata")"
check "...the national prefix put into the format"        1 "$(grep -c '^HU;.*;06 \$1 \$2 \$3;\$1 \$2 \$3$' "$tmp/tree/$metadata")"
check "...a range of lengths spelt out"                   1 "$(grep -c '^HU;.*;2\\d{8};8,9;212345678;' "$tmp/tree/$metadata")"
check "...with its licence and attribution"               1 "$(grep -cF 'libphonenumber v99.0.1 (commit 0123456789abcdef0123456789abcdef01234567)' "$tmp/tree/$licence")"
check "--check passes on what it wrote"                   passed "$(run --check && echo passed)"

fresh
release v99.0.1
check "--check fails on another release's metadata"       stale "$(run --check || echo stale)"

fresh
release v99.1.0-rc1
check "a prerelease is refused"                           refused "$(run || echo refused)"
check "...and moves nothing"                              "" "$(unchanged "${files[@]}")"

fresh
release v99.0.1 240 "MIT License"
check "a licence that is no longer Apache 2.0 is refused" refused "$(run || echo refused)"
check "...and moves nothing"                              "" "$(unchanged "${files[@]}")"

fresh
budget 0
release v99.0.1
run
release v99.0.2 400
check "growth past the owner's budget is refused"         refused "$(run || echo refused)"
check "...saying so"                                      1 "$(grep -c "past the owner's 0" "$tmp/out")"
check "...and moves nothing more"                         1 "$(grep -cF 'v99.0.1 (commit' "$tmp/tree/$metadata")"

fresh
budget 1000000
release v99.0.1
run
release v99.0.2 400
run
check "growth within the budget lands"                    1 "$(grep -cF 'v99.0.2 (commit' "$tmp/tree/$metadata")"
check "...noted in CHANGELOG.md"                          1 "$(grep -c '^- Phone metadata follows libphonenumber v99.0.2: [0-9]* bytes more' "$tmp/tree/CHANGELOG.md")"

fresh
# 75, not 0: "nothing moved" would close the follower's issue and drop the branch an earlier run left (#1263).
check "an upstream that does not answer says so: 75"      75 "$(run; echo $?)"
check "...but --check does not fail on it"                passed "$(run --check && echo passed)"
check "...and moves nothing"                              "" "$(unchanged "${files[@]}")"

[ "$failures" -eq 0 ] || { echo "upstream phonenumbers: $failures failed" >&2; exit 1; }
echo "upstream phonenumbers: ok"
