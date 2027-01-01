#!/usr/bin/env bash
# The colours of the docs' code (src/Rask.Site.Kit/Generated/colours.txt) are what the pages say now: scripts/docs/colour.cs --check, over the pages
# scripts/docs/pages.cs writes. Red when a fenced block was written or changed and the colours were not made again:
#   dotnet run scripts/docs/pages.cs -- artifacts/docs && dotnet run scripts/docs/colour.cs
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
cd "$root"
dotnet run scripts/docs/pages.cs -- artifacts/docs >/dev/null
if dotnet run scripts/docs/colour.cs -- --check; then
  echo "  ok   every block of code has its colours"
  echo "doc-colours: 1 check passed."
else
  echo "  FAIL the colours are not what the pages say now" >&2
  exit 1
fi
