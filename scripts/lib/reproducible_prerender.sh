#!/usr/bin/env bash
# THE SAME COMMIT PUBLISHES THE SAME BYTES: runs the site's prerender pass a second time, in a new process, over a
# copy of the wwwroot the publish just wrote, and fails on any file that comes out different.
#
# Why a second process rather than a second render in the test run: the Ui kit numbers its generic controls and the
# runtime its callbacks from counters that live for the whole process (ui-tooltip-7, a gesture's rid), so two
# renders in ONE process differ by design while two publishes do not — and the publish is what has to be stable:
# rask.sh's ETags, the CI cache-skip, and a prerender companion built on another runner. A page's element-ref ids
# are the part that used to differ between publishes; they now count from a seed of the page's address in a static
# prerender (src/Rask.Core/ElementRefIds.cs), and this is the check that keeps every other source out too.
#
# Only the pass runs again — the companion the publish already built, not a second `dotnet publish` — so it costs
# what the pass costs (about a minute for the site's ~220 pages), not the publish's seven. The copy's own
# index.html is already a rendered page; the pass reads the untouched shell from 404.html then (#1036), which is the
# shell the first pass read. The endpoint manifest beside the real wwwroot is left alone: the copy has none beside
# it, and its Last-Modified values are file times, not content.
#
# The wall clock is part of the proof: a pass reads the last commit's time as Clock.Now and Clock.Today
# (RASK_PRERENDER_CLOCK, set by the publish from `git log -1 --format=%cI`), so the same commit writes the same bytes on
# any day. The second pass therefore runs with the wall clock a day on (`faketime`, from libfaketime; the job installs it) and
# must still match. Without faketime the pass runs on the real clock and says so; RASK_REQUIRE_FAKETIME=1 makes that red.
#
# Usage: scripts/lib/reproducible_prerender.sh [site-project-dir]   (default src/Rask.Site; run after its publish)
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
# shellcheck source=dotnet-env.sh
. "$root/scripts/lib/dotnet-env.sh"

site="$root/${1:-src/Rask.Site}"
name="$(basename "$site")"
www="$site/bin/Release/net11.0-browser/publish/wwwroot"
companion="$site/obj/rask-prerender-bin/$name.Prerender.dll"

[ -d "$www" ] || { echo "reproducible prerender: no published wwwroot at $www — publish the site first" >&2; exit 2; }
[ -f "$companion" ] || { echo "reproducible prerender: no prerender companion at $companion" >&2; exit 2; }

# The pass's inputs, as the publish hands them over (Rask.Wasm.Prerender.targets): read back from the project
# rather than repeated here, so the two cannot drift.
property() { dotnet msbuild "$site" -getProperty:"$1" -p:Configuration=Release; }
path_base="$(property RaskPathBase)"
site_url="$(property RaskSiteUrl)"
trailing="$(property RaskSiteTrailingSlash)"

scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
again="$scratch/wwwroot"
cp -a "$www" "$again"

# The clock the publish pinned its pass at: the property when the app sets one, else the last commit's time.
clock="$(property RaskPrerenderClock)"
[ -n "$clock" ] || clock="$(git -C "$site" log -1 --format=%cI 2>/dev/null || true)"

# A day on, so a page that read the wall clock instead of the commit's time differs.
shifted=()
if command -v faketime >/dev/null 2>&1; then
  shifted=(faketime -f "+1d")
  export FAKETIME_DONT_FAKE_MONOTONIC=1
elif [ "${RASK_REQUIRE_FAKETIME:-}" = "1" ]; then
  echo "reproducible prerender: RASK_REQUIRE_FAKETIME is set and faketime is not installed (apt-get install faketime)" >&2
  exit 2
else
  echo "reproducible prerender: no faketime here, so the second pass runs on today's wall clock (apt-get install faketime)"
fi

started=$SECONDS
(
  cd "$site"
  RASK_PRERENDER_OUT="$again" RASK_PRERENDER_PATH_BASE="$path_base" RASK_PRERENDER_SITE_URL="$site_url" \
    RASK_PRERENDER_TRAILING_SLASH="$trailing" RASK_PRERENDER_CLOCK="$clock" "${shifted[@]}" dotnet "$companion" > "$scratch/pass.log"
) || { cat "$scratch/pass.log" >&2; echo "reproducible prerender: the second pass failed" >&2; exit 1; }
written="$(grep -o 'result written=[0-9]*' "$scratch/pass.log" | tail -1 || true)"

if ! differ="$(diff -rq "$www" "$again")"; then
  count="$(grep -c . <<<"$differ" || true)"
  echo "::error title=reproducible prerender::$count file(s) differ between two prerender passes of one commit"
  head -20 <<<"$differ"
  first="$(grep -m1 -o '^Files [^ ]*\.html and' <<<"$differ" | sed -e 's/^Files //' -e 's/ and$//' || true)"
  if [ -n "$first" ]; then
    echo "--- the first page's difference:"
    diff <(tr '>' '\n' < "$first") <(tr '>' '\n' < "$again/${first#"$www"/}") | head -20 || true
  fi
  exit 1
fi

echo "reproducible prerender: a second pass ($written, $((SECONDS - started)) s, clock ${clock:-real}${shifted:+, wall clock a day on}) wrote the same bytes as the publish"
