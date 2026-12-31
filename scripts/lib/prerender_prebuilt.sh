#!/usr/bin/env bash
# Renders the published site's pages with a prerender companion built beforehand, on another runner (owner,
# 2026-12-11): .github/workflows/gates.yml's `prerender companion` job compiles it while the `site` job publishes
# the browser bundle (RASK_PRERENDER_LATER=1), and hands it over as the `prerender-companion` artifact — three of the
# publish's seven minutes, until then spent after the browser build on the same four cores.
#
# The pass is the publish's own (Rask.Wasm.Prerender.targets, RaskPrerenderPages), asked for by name with
# RaskPrerenderCompanionPrebuilt=true: the companion is not built again, and a missing one is an error. The publish's
# global properties are the ones passed here, so the pass reads the same RaskPathBase, RaskSiteUrl and trailing-slash
# setting; PublishDir is the folder the publish wrote — asked for by name, MSBuild would put the runtime identifier
# in it (ci run 48556310704).
#
# Usage: scripts/lib/prerender_prebuilt.sh   (after RASK_E2E_SITE=publish RASK_PRERENDER_LATER=1 scripts/run-e2e-local.sh,
#        with the companion in src/Rask.Site/obj/rask-prerender-bin/)
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$root"
# shellcheck source=dotnet-env.sh
. "$root/scripts/lib/dotnet-env.sh"

publish_dir="$root/src/Rask.Site/bin/Release/net11.0-browser/publish/"
companion="$root/src/Rask.Site/obj/rask-prerender-bin/Rask.Site.Prerender.dll"
[ -f "$publish_dir/wwwroot/index.html" ] || { echo "prerender_prebuilt: no published site at $publish_dir — publish it first" >&2; exit 2; }
[ -f "$companion" ] || { echo "prerender_prebuilt: no prerender companion at $companion" >&2; exit 2; }

echo "==> Prerendering the published site's pages with the companion built on its own runner"
dotnet msbuild src/Rask.Site/Rask.Site.csproj -t:RaskPrerenderPages -p:Configuration=Release -p:WasmBuildNative=false \
  -p:MinVerSkip=true -p:RunAnalyzers=false -p:RaskPrerenderCompanionPrebuilt=true \
  -p:RaskSiteHomePrebuilt="$(dirname "$companion")/home" -p:PublishDir="$publish_dir" \
  -nologo -v:minimal -nodeReuse:false
