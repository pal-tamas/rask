#!/usr/bin/env bash
# Builds the site's prerender companion on its own, without the browser publish (owner, 2026-12-11):
# .github/workflows/gates.yml's `prerender companion` job, beside the `site` job's publish, on a runner of its own —
# built after the browser build on the publish's four cores it was three of the publish's seven minutes, and beside
# it on the same cores it saved nothing (ci run 48562579010). scripts/lib/prerender_prebuilt.sh renders with it.
#
# The companion project is generated as the publish generates it — RaskGeneratePrerenderCompanion with the publish's
# global properties, which run the targets that shape the app's items first (RaskGeneratePrerenderCompanionDependsOn:
# PrepareForBuild for the guides' dates, the scoped-CSS exclusions) — and built as the publish builds it, but into
# its own bin/: an -o is a global OutputPath every project it references takes too, and the build tasks those load
# from their own bin/ are then not where their targets look (MSB4062, ci run 48552798206). The publish's own build
# takes -o because the browser build made them first.
#
# Usage: scripts/lib/build_prerender_companion.sh <out-dir>   (the companion and everything it needs, flat)
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$root"
out="${1:?usage: build_prerender_companion.sh <out-dir>}"
# shellcheck source=dotnet-env.sh
. "$root/scripts/lib/dotnet-env.sh"

# The TypeScript task project is built first, alone: it copies its DLL into src/Rask.Core/build/, which the tsgo step of any project that compiles scoped
# TypeScript loads, and a clean tree that reaches that step before the graph has built it meets MSB4062. Rask.Old's reference used to have it built first, by accident.
echo "==> The prerender companion: the TypeScript task project first"
dotnet build src/Rask.TypeScript.Tasks -c Release -p:MinVerSkip=true --nologo -v:minimal -nodeReuse:false

echo "==> The prerender companion: generated as the publish generates it"
dotnet msbuild src/Rask.Site/Rask.Site.csproj -restore -t:RaskGeneratePrerenderCompanion -p:Configuration=Release \
  -p:WasmBuildNative=false -p:MinVerSkip=true -p:RunAnalyzers=false -nologo -v:minimal -nodeReuse:false
echo "==> The prerender companion: built (analyzers off — they change no byte of it)"
dotnet build src/Rask.Site/obj/rask-prerender/Rask.Site.Prerender.csproj -c Release -p:MinVerSkip=true -p:RunAnalyzers=false \
  --nologo -v:minimal -nodeReuse:false
dll="$(find src/Rask.Site/obj/rask-prerender/bin/Release -name Rask.Site.Prerender.dll | head -1)"
[ -n "$dll" ] || { echo "build_prerender_companion: the build wrote no Rask.Site.Prerender.dll" >&2; exit 1; }
mkdir -p "$out"
cp -a "$(dirname "$dll")/." "$out/"
echo "==> The prerender companion: $(find "$out" -type f | wc -l | tr -d ' ') files in $out"
