#!/usr/bin/env bash
# Publishes the site (src/Rask.Site), the one way there is: pages.yml calls this for what readers get, and the browser gate (scripts/run-e2e-local.sh) for what
# its journeys run on, so the journeys see what goes out.
#
# They were two commands until 2027-01-02. The gate took the runtime as it comes (-p:WasmBuildNative=false) and pages linked it anew, where .NET trims in a nested
# publish of its own: the app that went out carried 343 KB more than the one the journeys had run on, and nothing said so.
#
# Usage: scripts/lib/publish_site.sh [arguments for dotnet publish …]
set -euo pipefail

cd "$(git rev-parse --show-toplevel)"
dotnet publish src/Rask.Site -c Release -p:RunAnalyzers=false "$@"

# What writes the pages is the publish's and not the reader's. The trimmer leaves it out only when it is told that the texts are fetched
# (src/Rask.Site/DocPages.targets), and that got lost once without a word.
# By the manifest the pages name and not by the folder: a folder published into before still holds files of that time.
site=src/Rask.Site/bin/Release/net11.0-browser/publish/wwwroot
manifest="$(cat "$site/404.html" "$site/index.html" 2>/dev/null | grep -oE '_framework/dotnet\.[a-z0-9]{10}\.js' | sort -u || true)"
if [ -z "$manifest" ] || [ ! -f "$site/$manifest" ]; then
  echo "publish_site: the pages in $site name no one boot manifest ('$manifest'), so nothing says what the app carries." >&2
  exit 1
fi

# What the app carries is held to a list (scripts/site-assemblies.txt): a library that came back, one that went, and a kit that holds the Markdown of its pages
# are red here, and not found by a reader's download.
dotnet run scripts/site-assemblies.cs -- "$site"
