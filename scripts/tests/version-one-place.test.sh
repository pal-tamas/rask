#!/usr/bin/env bash
# One place decides a commit's version, and every workflow that names one reads it there (2027-01-01).
#
# rask.sh showed v0.24.1-alpha.0.1175 while the packages were at .45xx: pages.yml let MinVer count the height (its first-parent walk), and the nightly
# counts every commit the tag does not reach (scripts/lib/nightly_version.py), so the same commit had two numbers. The site now publishes under
# scripts/lib/published_version.py, which asks nightly_version.py and the feed; this holds the workflows to it and the script to its rule.
#
# Usage:  scripts/tests/version-one-place.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(git rev-parse --show-toplevel)"
failures=0
ok()   { printf '  ok   %s\n' "$1"; }
fail() { failures=$((failures + 1)); printf '  FAIL %s\n' "$1" >&2; }
has()  { if grep -q -- "$2" "$root/$1"; then ok "$3"; else fail "$3"; fi; }

echo "==> the workflows read the version from the one place"
has .github/workflows/pages.yml "scripts/lib/published_version.py" "pages asks published_version.py"
has .github/workflows/pages.yml 'MinVerVersionOverride="${{ steps.version.outputs.version }}"' "pages publishes under it"
has .github/workflows/pages.yml "names its version" "pages reads the published site back"
has scripts/lib/nightly_pack.sh "nightly_version.py" "the nightly packs under nightly_version.py"
has scripts/lib/published_version.py "from nightly_version import" "published_version.py asks nightly_version.py"

echo "==> the read-back names the version where the page does"
has src/Rask.Site/Features/Home/HomePage.cs 'home.js?v=' "the start page names its version in its script's address"
has .github/workflows/pages.yml 'home.js?v=$VERSION\\"' "pages looks for that address, closing quote and all"
page='<script src="/home.js?v=0.24.1-alpha.0.1275" defer></script>'
if grep -qF 'home.js?v=0.24.1-alpha.0.1275"' <<<"$page" && ! grep -qF 'home.js?v=0.24.1-alpha.0.127"' <<<"$page" && ! grep -qF 'home.js?v=0.24.1-alpha.0.9999"' <<<"$page"; then ok "the whole version is found, a shorter one and a wrong one are not"; else fail "the read-back's match"; fi

echo "==> what the feed has decides what is shown"
shown="$(python3 -I - "$root/scripts/lib" <<'PY'
import sys
sys.path.insert(0, sys.argv[1])
from published_version import shown
feed = ["0.24.1-alpha.0.4500", "0.24.1-alpha.0.4503", "0.24.0", "0.25.0-alpha.0.9"]
print(shown("0.24.1-alpha.0.4503", feed))   # published: its own
print(shown("0.24.1-alpha.0.4505", feed))   # not yet: the newest below it, of its own line
print(shown("0.24.1-alpha.0.4400", ["0.24.1-alpha.0.4500"]))   # nothing below it: its own
PY
)"
if [ "$shown" = "0.24.1-alpha.0.4503
0.24.1-alpha.0.4503
0.24.1-alpha.0.4400" ]; then ok "its own, else the newest below it, else its own"; else fail "published_version.shown: $shown"; fi

if [ "$failures" -ne 0 ]; then echo "$failures failed" >&2; exit 1; fi
