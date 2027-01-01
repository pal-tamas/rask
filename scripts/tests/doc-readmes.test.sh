#!/usr/bin/env bash
# A package's NUGET.md is what its guide says (scripts/docs/readme.cs --check), over the pages scripts/docs/pages.cs writes. Red on a file edited by hand,
# or on a guide that changed and whose NUGET.md was not written again:
#   dotnet run scripts/docs/pages.cs -- artifacts/docs && dotnet run scripts/docs/readme.cs
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
cd "$root"
dotnet run scripts/docs/pages.cs -- artifacts/docs >/dev/null
if dotnet run scripts/docs/readme.cs -- --check; then
  echo "  ok   every package readme is what its guide says"
  echo "doc-readmes: 1 check passed."
else
  echo "  FAIL a package readme is not what its guide says" >&2
  exit 1
fi
