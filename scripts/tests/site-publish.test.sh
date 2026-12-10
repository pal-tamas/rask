#!/usr/bin/env bash
# gate-inputs: scripts/run-e2e-local\.sh|src/Rask\.Wasm/build/Rask\.Wasm\.Prerender\.targets
# The site publish with its prerender companion compiled BESIDE it (owner, 2026-12-10): run-e2e-local.sh,
# RASK_E2E_SITE=publish. Over a copy of the repository with a fake `dotnet` that records what it was asked, where.
#
# Usage:  scripts/tests/site-publish.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
for name in "${!RASK_@}"; do unset "$name"; done
tmp="$(mktemp -d -t rask-site-publish.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

failures=0
checked=0
check() {
  checked=$((checked + 1))
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s (expected "%s", got "%s")\n' "$1" "$2" "$3" >&2; failures=$((failures + 1)); fi
}
holds() {
  checked=$((checked + 1))
  local name="$1"; shift
  if "$@" >/dev/null 2>&1; then printf '  ok   %s\n' "$name"; else printf '  FAIL %s\n' "$name" >&2; failures=$((failures + 1)); fi
}
# No auto maintenance: a detached repack under the test's own git calls (build-once.test.sh says why).
g() { git -C "$1" -c user.name=t -c user.email=t@t -c commit.gpgsign=false -c core.hooksPath=/dev/null \
  -c maintenance.auto=false -c gc.auto=0 "${@:2}"; }

repo="$tmp/repo"
mkdir -p "$repo" "$tmp/bin" "$tmp/t"
( cd "$root" && git ls-files -z --cached --others --exclude-standard | tar -c -f - --null -T - 2>/dev/null ) | tar -x -f - -C "$repo"
g "$repo" init -q && g "$repo" add -A && g "$repo" commit -qm tree
# The fake dotnet: one line per call, "<dir> :: <args>"; a companion build leaves its dll in its own bin/ (no -o),
# unless FAKE_COMPANION_FAILS; the publish takes FAKE_PUBLISH_SECONDS, to show the companion builds while it runs.
cat >"$tmp/bin/dotnet" <<'FAKE'
#!/usr/bin/env bash
echo "$(date +%s) $(pwd -P) :: $*" >>"$FAKE_CALLS"
case "$*" in
  *"build src/Rask.Site/obj/rask-prerender/"*)
    [ -z "${FAKE_COMPANION_FAILS:-}" ] || exit 3
    mkdir -p src/Rask.Site/obj/rask-prerender/bin/Release/net11.0
    touch src/Rask.Site/obj/rask-prerender/bin/Release/net11.0/Rask.Site.Prerender.dll ;;
  publish*) sleep "${FAKE_PUBLISH_SECONDS:-0}"
    [ -n "${FAKE_PUBLISH_SILENT:-}" ] || echo "  Rask.Site -> $(pwd -P)/src/Rask.Site/bin/Release/net11.0-browser/publish/" ;;
esac
case "$1" in --version) echo 11.0.101 ;; esac
exit 0
FAKE
chmod +x "$tmp/bin/dotnet"
export FAKE_CALLS="$tmp/calls"

publish() {  # env... -> exit status; the calls in $FAKE_CALLS, the log in $tmp/out
  : >"$FAKE_CALLS"
  ( cd "$repo" && env PATH="$tmp/bin:$PATH" TMPDIR="$tmp/t" RASK_E2E_SITE=publish "$@" scripts/run-e2e-local.sh >"$tmp/out" 2>&1 )
}
call() { grep -- "$1" "$FAKE_CALLS" | head -1; }

echo "==> the companion compiles in its own copy, beside the publish"
publish FAKE_PUBLISH_SECONDS=2; status=$?
check "the publish passes" "0" "$status"
here="$(cd "$repo" && pwd -P)"
holds "the browser publish runs in the checkout, prerendering nothing itself" \
  grep -qF "$here :: publish src/Rask.Site -c Release -p:WasmBuildNative=false -p:MinVerSkip=true -p:RunAnalyzers=false --nologo -m:1 -p:RaskPrerender=false" "$FAKE_CALLS"
gen="$(call 'RaskGeneratePrerenderCompanion')"
build="$(call 'build src/Rask.Site/obj/rask-prerender/Rask.Site.Prerender.csproj')"
holds "the companion is generated outside the checkout" sh -c "[ -n '$gen' ] && ! printf '%s' '$gen' | grep -qF ' $here :: '"
holds "...and built there, analyzers off" sh -c "printf '%s' '$build' | grep -q -- '-p:RunAnalyzers=false'"
holds "...into its own bin/, not an -o every reference would take too (MSB4062, ci run 48552798206)" \
  sh -c "! printf '%s' '$build' | grep -q -- ' -o '"
holds "...in a git worktree (the guides' dates come out of git log)" grep -q "companion, compiling beside the publish" "$tmp/out"
started_publish="$(call ' :: publish ' | cut -d' ' -f1)"
started_build="$(printf '%s' "$build" | cut -d' ' -f1)"
holds "...while the publish runs, not after it" test "$started_build" -lt "$((started_publish + 2))"
pages="$(call 'RaskPrerenderPages')"
holds "the pages are rendered in the checkout, with the companion prebuilt" \
  sh -c "printf '%s' '$pages' | grep -qF ' $here :: ' && printf '%s' '$pages' | grep -q -- '-p:RaskPrerenderCompanionPrebuilt=true -p:RaskPrerenderCompanionOutput=.*rask-companion-[0-9]*/src/Rask.Site/obj/rask-prerender/bin/Release/net11.0/'"
holds "...into the folder the publish said it wrote, not the build's runtime-identifier one (ci run 48556310704)" \
  sh -c "printf '%s' '$pages' | grep -qF -- '-p:PublishDir=$here/src/Rask.Site/bin/Release/net11.0-browser/publish/ '"
check "...last" "$pages" "$(tail -1 "$FAKE_CALLS")"
check "the companion's worktree is gone afterwards" "1" "$(g "$repo" worktree list | wc -l | tr -d ' ')"

echo "==> a companion that does not build fails the publish"
publish FAKE_COMPANION_FAILS=1; status=$?
holds "the publish fails" test "$status" -ne 0
check "...and renders no page" "" "$(call 'RaskPrerenderPages')"
holds "...printing the companion's log" grep -q "The prerender companion: FAILED" "$tmp/out"

echo "==> a publish that never says where it wrote fails, rather than prerender somewhere else"
publish FAKE_PUBLISH_SILENT=1; status=$?
holds "the publish fails" test "$status" -ne 0
check "...and renders no page" "" "$(call 'RaskPrerenderPages')"
holds "...saying why" grep -q "the publish never said where it wrote the site" "$tmp/out"

echo "==> RASK_PRERENDER_BESIDE=0: the old way, one publish that prerenders"
publish RASK_PRERENDER_BESIDE=0; status=$?
check "one call, the publish" "1" "$(grep -c . "$FAKE_CALLS")"
holds "...prerendering itself" sh -c "! grep -q 'RaskPrerender=false' '$FAKE_CALLS'"

echo "==> the targets"
targets="$root/src/Rask.Wasm/build/Rask.Wasm.Prerender.targets"
holds "a prebuilt companion is not built again" grep -q "Condition=\" '\$(RaskPrerenderCompanionPrebuilt)' != 'true' \"/>" "$targets"
holds "the companion asked for by name runs PrepareForBuild first, for the resources a target adds (ci run 48558736674)" \
  grep -q "<RaskGeneratePrerenderCompanionDependsOn>GetAssemblyAttributes;PrepareForBuild;" "$targets"
holds "...and a missing one is an error" grep -q "RaskPrerenderCompanionPrebuilt=true, but there is no" "$targets"

echo
[ "$failures" = 0 ] && { echo "site-publish: all $checked passed."; exit 0; }
echo "site-publish: $failures of $checked failed." >&2
exit 1
