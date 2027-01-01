#!/usr/bin/env bash
# THE RUN'S ONE FEED (2026-12-18): the Rask packages the CLI build and template gates scaffold against, packed ONCE and
# handed to both (RASK_CLI_FEED, tests/Rask.Cli.Tests/CliBuildE2E.cs), instead of packed again inside each gate's tests
# — four of the template gate's nine minutes (ci run 50318060237). The list is CliBuildE2E.FeedPackages and the command
# is its own `dotnet pack` (scripts/tests/pack-feed.test.sh holds the two together).
#
# The version is the feed's key, not MinVer's commit height: 0.0.0-ci.<key>, where the key is the packed projects'
# compile inputs (test_cache.py union, kind `build`, flavour `feed`). So a later run whose packed inputs are the same
# takes this feed (gates.yml, `feed`), and nothing the gates assert depends on which prerelease it is: every package
# is held to one version, its siblings named at it, and the global cache is cleared of it before use.
#
#   pack_feed.sh projects          the feed's projects, one per line
#   pack_feed.sh key               the feed's key (env RASK_BUILD_WITH is set here)
#   pack_feed.sh pack <out> <key>  pack the feed into <out> at version 0.0.0-ci.<first 16 of the key's hash>
set -euo pipefail
root="$(git rev-parse --show-toplevel)"
cd "$root"
source_file="tests/Rask.Cli.Tests/CliBuildE2E.cs"
export RASK_BUILD_WITH="scripts/lib/pack_feed.sh scripts/lib/dotnet-env.sh $source_file"

projects() {
  # The ids between `FeedPackages =` and the array's end; each project is src/<id>/<id>.csproj, or the project that
  # declares <PackageId><id></PackageId> (CliBuildE2E.ProjectFor).
  awk '/FeedPackages =/ { on = 1; next } on && /\];/ { exit } on' "$source_file" \
    | sed -n 's/^[[:space:]]*"\([A-Za-z0-9.]*\)",.*/\1/p' \
    | while read -r id; do
        if [ -f "src/$id/$id.csproj" ]; then
          echo "src/$id/$id.csproj"
        else
          grep -l "<PackageId>$id</PackageId>" src/*/*.csproj | head -1
        fi
      done
}

case "${1:-}" in
  projects) projects ;;
  key) projects | python3 scripts/lib/unit_build.py key "$root" feed ;;
  pack)
    out="$2" key="$3"
    version="0.0.0-ci.$(printf '%s' "${key##*-}" | cut -c1-16)"
    # shellcheck source=dotnet-env.sh
    . scripts/lib/dotnet-env.sh
    mkdir -p "$out"
    solution="$(mktemp -d)/feed.slnx"
    { echo "<Solution>"; projects | sed 's|.*|  <Project Path="'"$root"'/&" />|'; echo "</Solution>"; } >"$solution"
    echo "==> Packing the feed at $version ($(projects | grep -c .) packages)"
    dotnet pack "$solution" -c Release -o "$out" -m:"${RASK_BUILD_SLOTS:-1}" -p:ShouldUnsetParentConfigurationAndPlatform=false \
      -p:RunAnalyzers=false -p:MinVerVersionOverride="$version"
    ls "$out"/*.nupkg >/dev/null
    ;;
  *) echo "usage: pack_feed.sh projects | key | pack <out> <key>" >&2; exit 2 ;;
esac
