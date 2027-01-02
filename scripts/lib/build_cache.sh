#!/usr/bin/env bash
# BUILD ONCE, SHARED BY EXACT INPUTS (owner, 2026-12-18): a gate that compiles projects takes their outputs from an
# earlier run that compiled the very same inputs, instead of compiling them again. About 55% of every gate job was
# compiling a graph some job had compiled before (ci run 50302573349).
#
# The KEY is a compile's exact inputs (scripts/lib/test_cache.py union, kind `build`): every file that can reach the
# projects but the workflows, hooks and gate scripts — with the gate's own build script and what it sources, which set
# the properties —, Directory.*, the package pins, the SDK, the runner OS, the flavour (the properties) and, for a
# graph that reaches Rask.Site, the guides' git log. The PACK is every file the build wrote under src/ and tests/, with
# a manifest of each file's SHA-256 (scripts/lib/unit_build.py). A gate whose key an earlier run's MARKER names (a
# test-result cache entry, `rask-pass-v1-build-…`) downloads that run's `build-<hash>` artifact, verifies it against
# its own checkout's key file by file, and runs its tests on it (RASK_PREBUILT=1: the script compiles nothing); any
# doubt, and it builds, as before. A gate that built packs what its build wrote (before its tests write anything) and
# shares it: the artifact, then the marker. The daily full run (full.yml) and a no-cache run never take a pack.
#
# Which gates, and what each one builds (a FAMILY): the gate's `build` field in gates.yml, or a unit shard's part.
#
#   build_cache.sh lookup              env GATE (the matrix entry, JSON), REUSE, GH_TOKEN, GITHUB_REPOSITORY
#                                      -> GITHUB_OUTPUT lines: key, projects, pack, and run + artifact on a hit
#   build_cache.sh restore <pack>      env GATE, as lookup -> exit 0 when the pack is this checkout's build
#   build_cache.sh pack <out>          env GATE, RASK_BUILD_KEY, RASK_BUILD_PROJECTS (lookup's) -> the pack of what
#                                      the build wrote
set -euo pipefail
root="$(git rev-parse --show-toplevel)"
lib="$root/scripts/lib"

gate="${GATE:-}"
[ -n "$gate" ] || { echo "build_cache: GATE (the gate's matrix entry) is not set" >&2; exit 2; }
part="$(jq -r '.part // ""' <<<"$gate")"
family="$(jq -r '.build // ""' <<<"$gate")"
case "$part" in unit-[0-9]*) family="unit" ;; esac

# family -> the projects (one per line), the flavour, and the scripts that build them (RASK_BUILD_WITH).
# Two families joined by `+` (bench+devtools: two gates sharing one job) are one family: their projects, their flavours
# joined the same way, and both builds' scripts.
with="scripts/lib/dotnet-env.sh"
all_projects=""
all_flavours=""
IFS='+' read -r -a families <<<"$family"
[ "${#families[@]}" -gt 0 ] || families=("")
for family in "${families[@]}"; do
projects=""
flavour=""
case "$family" in
  unit)
    # The shard's own test projects, as the plan and the shard compute them (run-unit-local.sh, RASK_UNIT_PLAN).
    # Inside the shard (pack), the ones lookup named: RASK_BUILD_PROJECTS.
    if [ -n "${RASK_BUILD_PROJECTS:-}" ]; then
      projects="$(printf '%s\n' $RASK_BUILD_PROJECTS)"
    else
      said="$(cd "$root" && RASK_UNIT_PLAN=1 RASK_UNIT_PART="$part" scripts/run-unit-local.sh --lane-slots 1 2>&1 || true)"
      projects="$(sed -n 's/^plan: test //p' <<<"$said" | LC_ALL=C sort -u)"
    fi
    flavour="unit coverage=${RASK_COVERAGE:-}"
    # shellcheck source=test-cache.sh
    with="$(. "$lib/test-cache.sh" && echo "$RASK_UNIT_BUILD_SCRIPTS")"
    ;;
  providers)
    projects="tests/Rask.Providers.E2E.Tests/Rask.Providers.E2E.Tests.csproj
tests/Rask.Auth.IntKey.E2E.Tests/Rask.Auth.IntKey.E2E.Tests.csproj
tests/Rask.Auth.LongKey.E2E.Tests/Rask.Auth.LongKey.E2E.Tests.csproj"
    flavour="providers"
    with="$with scripts/run-providers-local.sh"
    ;;
  devtools)
    # The WASM fixture's Debug publish (with the kit) and the journeys' own project.
    projects="tests/Rask.DevTools.Fixture.Wasm/Rask.DevTools.Fixture.Wasm.csproj
tests/Rask.DevTools.E2E.Tests/Rask.DevTools.E2E.Tests.csproj"
    flavour="devtools"
    with="$with scripts/run-devtools-e2e-local.sh scripts/lib/build-failure.sh scripts/lib/e2e-admission.sh scripts/lib/e2e-concurrency.sh scripts/lib/machine-lane.sh scripts/lib/playwright.sh"
    ;;
  wasm-e2e)
    # The WASM fixtures' Release publishes and the journeys' own project.
    projects="tests/Rask.Wasm.Fixture.Wasm/Rask.Wasm.Fixture.Wasm.csproj
tests/Rask.Wasm.Fixture.OnePage/Rask.Wasm.Fixture.OnePage.csproj
tests/Rask.Wasm.E2E.Tests/Rask.Wasm.E2E.Tests.csproj"
    flavour="wasm-e2e"
    with="$with scripts/run-wasm-e2e-local.sh scripts/lib/build-failure.sh scripts/lib/e2e-admission.sh scripts/lib/e2e-concurrency.sh scripts/lib/machine-lane.sh scripts/lib/playwright.sh"
    ;;
  bench)
    # The two benchmark apps, and Rask.Server and Rask.Wasm, whose Release client bundles the bundle-size gate measures
    # (run-benchmarks-local.sh builds them before it shares the build): their inputs are the key's too.
    projects="tests/Rask.Benchmarks/Rask.Benchmarks.csproj
tests/Rask.Benchmarks.VsBlazor/Rask.Benchmarks.VsBlazor.csproj
src/Rask.Server/Rask.Server.csproj
src/Rask.Wasm/Rask.Wasm.csproj"
    flavour="bench"
    with="$with scripts/run-benchmarks-local.sh"
    ;;
  templates)
    projects="tests/Rask.Templates.E2E.Tests/Rask.Templates.E2E.Tests.csproj"
    flavour="templates"
    with="$with scripts/run-template-e2e.sh"
    ;;
  cli)
    projects="tests/Rask.Cli.E2E.Tests/Rask.Cli.E2E.Tests.csproj"
    flavour="cli"
    with="$with scripts/run-cli-build-e2e.sh scripts/lib/build-failure.sh"
    ;;
  e2e-site|e2e-server)
    # The browser journeys' own project: the site they drive is the `site` job's (site_key.sh), downloaded into
    # src/Rask.Site/bin/…/publish before the gate runs, and never part of a pack.
    projects="tests/Rask.Site.E2E.Tests/Rask.Site.E2E.Tests.csproj"
    [ "$family" = e2e-site ] || projects="tests/Rask.Server.E2E.Tests/Rask.Server.E2E.Tests.csproj"
    flavour="$family"
    with="$with scripts/run-e2e-local.sh scripts/lib/build-failure.sh scripts/lib/e2e-concurrency.sh scripts/lib/e2e-admission.sh scripts/lib/machine-lane.sh scripts/lib/playwright.sh"
    export RASK_BUILD_PACK_EXCLUDE="src/Rask.Site/bin/Release/net11.0-browser/publish/"
    ;;
  "")
    echo "build_cache: the gate names no build family" >&2
    exit 2
    ;;
  *)
    echo "build_cache: unknown build family '$family'" >&2
    exit 2
    ;;
esac
all_projects="$all_projects
$projects"
all_flavours="${all_flavours:+$all_flavours+}$flavour"
done
projects="$(printf '%s\n' $all_projects | grep . | LC_ALL=C sort -u || true)"
flavour="$all_flavours"
with="$(printf '%s\n' $with | awk '!seen[$0]++' | tr '\n' ' ' | sed 's/ $//')"
family="$(jq -r '.build // ""' <<<"$gate")"
case "$part" in unit-[0-9]*) family="unit" ;; esac
export RASK_BUILD_WITH="$with"

key_of() { printf '%s\n' $projects | python3 "$lib/unit_build.py" key "$root" "$flavour"; }

case "${1:-}" in
  lookup)
    if [ -z "$projects" ]; then
      echo "build cache: $family builds nothing here" >&2
      exit 0
    fi
    key="$(key_of)"
    echo "key=$key"
    echo "projects=$(printf '%s\n' $projects | tr '\n' ' ' | sed 's/ $//')"
    # One gate of a family shares what it built (the gate's `pack`; every unit shard, each its own projects).
    pack=false
    if [ "$family" = unit ] || [ "$(jq -r '.pack // false' <<<"$gate")" = true ]; then pack=true; fi
    echo "pack=$pack"
    echo "artifact=build-${key##*-}"
    echo "build cache: $family, key $key over $(printf '%s\n' $projects | grep -c .) project(s)" >&2
    if [ "${REUSE:-}" != "true" ]; then
      echo "build cache: not taken here (the daily full run, a no-cache run, a pull request) — this gate builds" >&2
      exit 0
    fi
    hit="$(printf '%s\n' "$key" | python3 "$lib/test_cache.py" lookup | head -1)"
    run="$(cut -f2 <<<"$hit")"
    if [ -n "$run" ] && gh api "repos/$GITHUB_REPOSITORY/actions/runs/$run/artifacts?name=build-${key##*-}" \
         --jq '[.artifacts[] | select(.expired | not)] | length' 2>/dev/null | grep -qx '[1-9][0-9]*'; then
      echo "build cache: identical inputs were built in run $run ($(cut -f3 <<<"$hit")) — taking that build, verified" >&2
      echo "run=$run"
    else
      echo "build cache: no earlier build of these inputs — this gate builds$([ "$pack" != true ] || echo ', and shares it')" >&2
    fi
    ;;
  restore)
    printf '%s\n' $projects | python3 "$lib/unit_build.py" restore "$root" "$flavour" "$2"
    ;;
  pack)
    [ -n "${RASK_BUILD_KEY:-}" ] || { echo "build_cache: RASK_BUILD_KEY is not set" >&2; exit 2; }
    printf '%s\n' $projects | python3 "$lib/unit_build.py" pack "$root" "$flavour" "$2" "$RASK_BUILD_KEY"
    ;;
  *)
    echo "usage: build_cache.sh lookup | restore <pack> | pack <out>" >&2
    exit 2
    ;;
esac
