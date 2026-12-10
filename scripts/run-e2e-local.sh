#!/usr/bin/env bash
# The browser E2E gate.
#
# The browser-journey E2E (tests/Rask.Site.E2E.Tests and tests/Rask.Server.E2E.Tests, Playwright). CI
# runs this script as its "browser E2E" job on every push (.github/workflows/gates.yml), and it runs
# the same way by hand. No git hook runs it.
#
# Usage:  scripts/run-e2e-local.sh
# Skip:   RASK_SKIP_E2E=1
set -euo pipefail

if [ "${RASK_SKIP_E2E:-}" = "1" ]; then
  echo "run-e2e-local: RASK_SKIP_E2E=1 — skipping."
  exit 0
fi

root="$(git rev-parse --show-toplevel)"
# shellcheck source=lib/dotnet-env.sh
. "$root/scripts/lib/dotnet-env.sh"
cd "$root"

# How much of this machine may this gate take?
#
# The port collision was fixed in #626, but two suites on one machine still contend for resources, and
# the way that surfaces is the expensive one: a plausible-looking red in one or both runs, minutes after
# the contention, with nothing in the log pointing back at it. It has already cost one unexplained
# timeout across two worktrees that were coordinating and still both believed the machine was idle.
#
# The answer is no longer one all-or-nothing lane held for the whole run. This gate spends most of its
# time building and publishing — measured at 9m30s of a 10m12s run before `dotnet test` even started —
# and that work shares a machine perfectly well; it is the browser suite that cannot. So the budget in
# scripts/lib/machine-lane.sh is claimed in two steps: the build and publishes below run alongside
# whatever else is going on, and rask_e2e_await_slots (further down, just before the suite) is the one
# point that waits. Everything about HOW that waiting is ordered, and why it is decided by process
# rather than by a lockfile, lives in machine-lane.sh and lane-claim.sh rather than being restated here.
#
# The two anchored lines it prints — "run-e2e-local: still queued after …" and "run-e2e-local: refused
# to start …" — are contracts: scripts/lib/build-failure.sh greps for them to tell a busy machine from
# a broken branch, and rewording either silently reclassifies a contended run as a genuine failure.
#
# Sourced unconditionally, though the WAIT itself is skipped under CI: the contention hint on a failing
# suite at the end of this script needs rask_other_heavy_builds either way, and a helper that exists
# only on one branch of an `if` is a "command not found" waiting for the first CI run.
# shellcheck source=lib/e2e-concurrency.sh
. "$root/scripts/lib/e2e-concurrency.sh"
# The slot budget this gate now claims against, rather than taking the whole machine for its whole
# run. Sources e2e-concurrency.sh itself, so the line above is redundant in effect and kept in place
# because the contention hint at the end of this script names that file as where its helper lives.
# shellcheck source=lib/machine-lane.sh
. "$root/scripts/lib/machine-lane.sh"

# The wait itself, and what it prints: shared with the devtools gate, so the two can never disagree about
# when a browser suite may start.
# shellcheck source=lib/e2e-admission.sh
. "$root/scripts/lib/e2e-admission.sh"

# RASK_E2E_QUEUE=0 is answered before the build, where refusing still saves it (scripts/lib/e2e-admission.sh).
rask_e2e_refuse_before_build


# shellcheck source=lib/build-failure.sh
. "$root/scripts/lib/build-failure.sh"

# shellcheck source=lib/playwright.sh
. "$root/scripts/lib/playwright.sh"

# There is no wasm-tools check here any more, and its absence is deliberate. It existed because one
# sample published with a native relink so it could run SQLite in the browser; that app is gone, every
# build and publish below passes -p:WasmBuildNative=false, and nothing in the E2E path relinks. Left in,
# it would refuse to run the gate on a machine that can run it perfectly well.
#
# WasmBuildNative=false: build against the prebuilt .NET-WASM runtime — the same mode the fixture serves
# and the unit gate uses. Unset, InvariantGlobalization forces the relink, and the two steps below would
# disagree about the mode while writing the same obj/: the fingerprinted _framework assets drift out of
# sync with the SRI hashes the boot import map pins, the browser blocks the mismatched asset, and the
# runtime hangs at "Loading… 96%". One consistent mode = no drift, and it skips the slow, flaky relink.
# Both steps pass it for that reason, which is why it is repeated rather than set once.
#
# Serial (-m:1) rides on the PUBLISH now, not on a solution build. The reason is unchanged — the nested
# WASM publish double-builds Rask.Core.dll — but the step it has to guard moved: the publish is what
# compiles the graph now that no solution build precedes it, so putting the cap anywhere else would
# leave that race uncovered. It is the same serialisation as before over 39 projects instead of 105.
#
# THE GRAPH, NOT THE SOLUTION. This used to be `dotnet build Rask.slnx -m:1` — 105 projects, serially,
# on one core, before a single browser opened. The suite does not need them. Rask.Site.E2E.Tests
# has NO ProjectReference at all (it is a leaf that drives a served bundle over HTTP), and every
# fixture in it boots exactly one app: `src/Rask.Site`. Transitively that is 39 projects. The other
# 66 — every unit-test assembly, all three benchmark projects, the CLI — were compiled by this gate
# and then never loaded by it, and the unit gate builds and RUNS them anyway.
#
# Order is load-bearing, and it is why the publish comes first. The E2E project's own
# _RaskBundleBrowserFixtures target calls ResolveTypeScriptToolTask, whose UsingTask resolves
# src/Rask.Core/build/Rask.TypeScript.Tasks.dll by ASSEMBLY FILE — a gitignored artifact that only a
# build of src/Rask.TypeScript.Tasks puts there. That project is inside the site's graph, so
# publishing the site bootstraps it; building the leaf first in a fresh worktree would not find it.
#
# What is not proved here: that the whole solution compiles. That is the unit gate's job
# (scripts/run-unit-local.sh, its own CI job on the same push). The one thing this gate builds that
# the unit gate does not is the WASM bundle (the unit gate passes -p:RaskWasm=false) — and that IS the
# site publish below, which is the artifact the suite actually drives.
echo "==> The site the E2E fixtures boot (Release, serial, prebuilt WASM runtime)"
# The one app the browser suite drives: the published site bundle, served by a plain static host the
# way GitHub Pages serves it. It used to be eight publishes across eight samples; there is one site now.
#
# Teed and classified by error kind: this is the first thing to fail when the machine cannot build
# browser targets, and reporting that as a broken journey sends people to debug a test that is fine
# (#718). `set -o pipefail` above is what makes the pipeline report dotnet's status rather than tee's.
# The publish is inside the teed/classified pair now; it used to run bare, so the one step most likely
# to hit a workload problem was the one step whose failure got no verdict at all.
build_log="$(mktemp -t rask-e2e-build.XXXXXX)"
# rask_lane_release rides along here rather than in a second trap, because a bare `trap ... EXIT`
# REPLACES any handler already installed — a separate release trap added later would silently destroy
# this one and leak the build log, or vice versa. Releasing is harmless when no claim was ever made,
# so this is safe on every exit path including the early ones above.
trap 'rm -f "$build_log"; rask_lane_release' EXIT

# No --no-restore any more: nothing restores the solution ahead of this step now, so the flag would
# have this publish resolve against whatever an earlier gate happened to leave in obj/.
#
# MinVerSkip=true, which the unit gate and the benchmark gate already pass and this one did not. That
# disagreement was expensive in a way neither gate could see. MinVer stamps the commit HEIGHT and the
# commit SHA into AssemblyInformationalVersion, so with it on, every project's generated AssemblyInfo.cs
# changes on EVERY COMMIT — and every project whose version flag differs from the last gate to touch
# obj/ is recompiled from scratch. The three gates were therefore rebuilding each other's output in a
# loop: commit (skip=true, all 105) -> push (skip unset, the whole graph again) -> benchmarks
# (skip=true, back again). Agreeing on one value is what makes any of them incremental.
#
# Safe here on both of the counts that made it unsafe elsewhere. The recorded hazard is a MinVer
# fallback version breaking a published app launched OUT-OF-PROCESS whose routes live in a separate
# assembly (FileNotFoundException from __RaskRoutesRegistry's cctor). This suite launches no such
# thing: ExampleAppFixture — the only out-of-process host runner — has no derived class left, and the
# one fixture in use, WasmExampleAppFixture, serves a published browser-WASM bundle from an in-process
# static-file host. WASM apps load every assembly from the bundle, so the version identity never has
# to resolve. If an out-of-process host fixture is ever reintroduced, this flag has to come back off.
build_status=0
# One core by default, for the double build of Rask.Core.dll described above — on a shared developer
# machine. CI sets RASK_BUILD_SLOTS to the runner's cores: pages.yml has published this same project
# in parallel on every push, and a runner has nothing else competing for the output.
#
# RASK_E2E_SUITE=site|server runs one of the two suites this gate holds and builds only what that one
# needs; unset, a hand run gets both. CI gives the Rask.Server journeys a job of their own, so the
# four site shards stop building a project only one of them ran.
suite="${RASK_E2E_SUITE:-}"
case "$suite" in
  ""|site|server) ;;
  *) echo "run-e2e-local: RASK_E2E_SUITE must be site or server, not '$suite'." >&2; exit 1 ;;
esac

# RASK_E2E_SITE splits the site suite's publish from its journeys, so CI publishes the site ONCE and
# every browser shard drives that one bundle (.github/workflows/gates.yml: the `site` job uploads it,
# each shard downloads it to where the publish writes it). Each shard used to publish it again: five to
# eight minutes, five times over, for the same bytes.
#
#   publish    publish the site and stop: no test project, no browser, no journey
#   prebuilt   skip the publish and drive the bundle already at src/Rask.Site/bin/Release/net11.0-browser/publish
#   (unset)    both, which is what a hand run wants
site_step="${RASK_E2E_SITE:-}"
case "$site_step" in
  ""|publish|prebuilt) ;;
  *) echo "run-e2e-local: RASK_E2E_SITE must be publish or prebuilt, not '$site_step'." >&2; exit 1 ;;
esac
site_wwwroot="src/Rask.Site/bin/Release/net11.0-browser/publish/wwwroot"

# RunAnalyzers=false on all three: the unit gate's `build` part is the one job that pays for the
# analyzers, warnings-as-errors, over this same source. Here they bought a second verdict for about a
# minute of every shard (Rask.Core for the browser: 67 s with them, 22 s without, on a CI runner).
# Source generators are not analyzers and still run; so does the trimmer, whose IL warnings are its own.
if [ "$suite" != "server" ] && [ "$site_step" = "prebuilt" ]; then
  if [ ! -f "$site_wwwroot/index.html" ]; then
    echo "run-e2e-local: RASK_E2E_SITE=prebuilt, but there is no published site at $site_wwwroot." >&2
    echo "             Publish it first: RASK_E2E_SITE=publish scripts/run-e2e-local.sh" >&2
    exit 1
  fi
  echo "    (RASK_E2E_SITE=prebuilt: driving the site already published at $site_wwwroot)"
elif [ "$suite" != "server" ] && [ "$site_step" = "publish" ] && [ "${RASK_PRERENDER_BESIDE:-1}" = "1" ]; then
  # THE PRERENDER COMPANION BESIDE THE PUBLISH (owner, 2026-12-10). The publish prerenders its pages with a desktop
  # companion of the site (src/Rask.Wasm/build/Rask.Wasm.Prerender.targets), which it compiled AFTER the browser
  # build — three of train 20's seven publish minutes (ci run 48544126038) — though it needs nothing that build
  # makes. Here it compiles in a copy of the checkout (its own obj/ and bin/: the two builds share project
  # references, and two MSBuilds in one obj/ race), beside the browser publish; then the pages are rendered with
  # it, asked for by name (RaskPrerenderCompanionPrebuilt). RASK_PRERENDER_BESIDE=0 publishes the old way.
  companion_src="${TMPDIR:-/tmp}/rask-companion-$$"
  # Its own bin/, not an -o: -o is a global OutputPath every project it references takes too, and the build tasks
  # those load from their own bin/ (Rask.Dom.Tasks for Rask.Core) are then not where their targets look (MSB4062,
  # ci run 48552798206). The publish's own companion build may use -o: there the browser build made them first.
  companion_out="$companion_src/src/Rask.Site/obj/rask-prerender/bin/Release/"
  companion_log="${TMPDIR:-/tmp}/rask-companion-$$.log"
  site_props=(-c Release -p:WasmBuildNative=false -p:MinVerSkip=true -p:RunAnalyzers=false --nologo)
  rm -rf "$companion_src" "$companion_out"
  # A worktree, not a bare copy of the files: the site embeds each guide's history out of `git log -- docs`
  # (src/Rask.Site/GuideHistory.targets), and a copy with no git would prerender every guide without its date.
  # The files as they are on disk go over it, so a local run's uncommitted change is the one prerendered.
  git worktree add --detach --force -q "$companion_src" HEAD
  git ls-files -z --cached --others --exclude-standard | tar -c -f - --null -T - 2>/dev/null | tar -x -f - -C "$companion_src"
  (
    cd "$companion_src" \
      && dotnet msbuild src/Rask.Site/Rask.Site.csproj -restore -t:RaskGeneratePrerenderCompanion -p:Configuration=Release \
        -p:WasmBuildNative=false -p:MinVerSkip=true -p:RunAnalyzers=false -nologo -v:minimal -nodeReuse:false \
      && dotnet build src/Rask.Site/obj/rask-prerender/Rask.Site.Prerender.csproj "${site_props[@]}" \
        -m:"${RASK_BUILD_SLOTS:-1}" -nodeReuse:false -v:minimal
  ) >"$companion_log" 2>&1 &
  companion_pid=$!
  echo "==> The prerender companion, compiling beside the publish in $companion_src"
  dotnet publish src/Rask.Site "${site_props[@]}" -m:"${RASK_BUILD_SLOTS:-1}" -p:RaskPrerender=false 2>&1 \
    | tee "$build_log" || build_status=$?
  companion_status=0
  wait "$companion_pid" || companion_status=$?
  echo "==> The prerender companion: $( [ "$companion_status" = 0 ] && echo built || echo "FAILED ($companion_status)" ) — its log:"
  sed 's/^/    /' "$companion_log" | tail -40
  if [ "$build_status" -eq 0 ] && [ "$companion_status" -ne 0 ]; then build_status=$companion_status; fi
  # The one target framework folder it built (net11.0 for net11.0-browser).
  companion_dll="$(find "$companion_out" -name Rask.Site.Prerender.dll -path '*/Release/*' 2>/dev/null | head -1)"
  if [ "$build_status" -eq 0 ] && [ -z "$companion_dll" ]; then
    echo "run-e2e-local: the prerender companion built, but there is no Rask.Site.Prerender.dll under $companion_out." >&2
    build_status=1
  fi
  companion_out="$(dirname "$companion_dll")/"
  # The folder the publish wrote: msbuild asked for a target by name works its PublishDir out as a build does
  # (with the runtime identifier in it), not as `dotnet publish` did, so it is handed over as the publish said it.
  publish_dir="$(sed -n 's/^ *Rask\.Site -> \(.*\/publish\/\)$/\1/p' "$build_log" | tail -1)"
  if [ "$build_status" -eq 0 ] && [ -z "$publish_dir" ]; then
    echo "run-e2e-local: the publish never said where it wrote the site ('Rask.Site -> …/publish/')." >&2
    build_status=1
  fi
  if [ "$build_status" -eq 0 ]; then
    echo "==> Prerendering the published site's pages with it"
    dotnet msbuild src/Rask.Site/Rask.Site.csproj -t:RaskPrerenderPages -p:Configuration=Release -p:WasmBuildNative=false \
      -p:MinVerSkip=true -p:RunAnalyzers=false -p:RaskPrerenderCompanionPrebuilt=true \
      -p:RaskPrerenderCompanionOutput="$companion_out" -p:PublishDir="$publish_dir" -nologo -v:minimal -nodeReuse:false 2>&1 \
      | tee -a "$build_log" || build_status=$?
  fi
  git worktree remove --force "$companion_src" 2>/dev/null || rm -rf "$companion_src"
elif [ "$suite" != "server" ]; then
  dotnet publish src/Rask.Site -c Release -m:"${RASK_BUILD_SLOTS:-1}" -p:WasmBuildNative=false -p:MinVerSkip=true -p:RunAnalyzers=false --nologo 2>&1 \
    | tee "$build_log" || build_status=$?
fi

if [ "$site_step" = "publish" ]; then
  if [ "$build_status" -ne 0 ] && [ "${RASK_GATE_WRAPPED:-}" != "1" ]; then
    rask_explain_build_failure "$(rask_build_failure_kind "$build_log")" "E2E gate" "FAILED — the site does not publish."
  fi
  [ "$build_status" -eq 0 ] && echo "==> Site published to $site_wwwroot (RASK_E2E_SITE=publish: no journeys run)."
  exit "$build_status"
fi

if [ "$build_status" -eq 0 ] && [ "$suite" != "server" ]; then
  echo "==> Build the browser-journey project (leaf; bundles BrowserFixtures/*.ts with esbuild)"
  dotnet build tests/Rask.Site.E2E.Tests/Rask.Site.E2E.Tests.csproj \
    -c Release -p:WasmBuildNative=false -p:MinVerSkip=true -p:RunAnalyzers=false --nologo 2>&1 \
    | tee -a "$build_log" || build_status=$?
fi

if [ "$build_status" -eq 0 ] && [ "$suite" != "site" ]; then
  # The Rask.Server journeys host their app IN this test process (Kestrel on a loopback port), so the
  # MinVerSkip caveat above holds for them too: no out-of-process host has to resolve a version identity.
  echo "==> Build the Rask.Server browser-journey project"
  dotnet build tests/Rask.Server.E2E.Tests/Rask.Server.E2E.Tests.csproj \
    -c Release -p:MinVerSkip=true -p:RunAnalyzers=false --nologo 2>&1 \
    | tee -a "$build_log" || build_status=$?
fi

if [ "$build_status" -ne 0 ]; then
  # A caller that captures this output and delivers the verdict itself sets RASK_GATE_WRAPPED=1 — a
  # direct run gets the explanation here, a wrapped one is not told twice.
  if [ "${RASK_GATE_WRAPPED:-}" != "1" ]; then
    echo >&2
    rask_explain_build_failure \
      "$(rask_build_failure_kind "$build_log")" \
      "E2E gate" \
      "FAILED — the E2E graph does not compile."
  fi
  exit "$build_status"
fi

# This used to shell out to `pwsh <path>/playwright.ps1 install chromium`, and skipped itself whenever
# pwsh was missing. On Linux that is the common case, not the edge one — PowerShell is in neither
# Fedora's nor Debian's repositories — so the gate printed a skip notice into thousands of build lines
# and the suite then failed with a missing-browser error that named the browsers rather than the skip.
#
# The ps1 was never doing any work: six lines that load Microsoft.Playwright.dll and call its Main. The
# package ships the real driver alongside it, so rask_playwright_driver finds that and we run it
# directly. See scripts/lib/playwright.sh for why `npx playwright install` is not an equivalent shortcut.
echo "==> Ensure Playwright browsers are installed"
# Resolve in the condition, install in the body — deliberately, not stylistically. `set -e` is suspended
# inside an `if` condition, so running the install there would swallow a failed download into the else
# branch and let the gate continue having installed nothing. Only the lookup belongs in the condition,
# where "not found" genuinely is not fatal; the install then runs under `set -e` and stops the gate.
pw_project="tests/Rask.Site.E2E.Tests"
[ "$suite" = "server" ] && pw_project="tests/Rask.Server.E2E.Tests"   # the only one built in that case
if pw_driver="$(rask_playwright_driver "$pw_project/bin/Release")"; then
  pw_node="$(printf '%s\n' "$pw_driver" | sed -n 1p)"
  pw_cli="$(printf '%s\n' "$pw_driver" | sed -n 2p)"
  "$pw_node" "$pw_cli" install chromium
else
  echo "   (skipped auto-install: no bundled Playwright driver under"
  echo "    tests/Rask.Site.E2E.Tests/bin/Release — build the E2E project once, then:"
  echo "      scripts/playwright.sh install chromium)"
fi

# RASK_E2E_FILTER narrows the run while you are iterating on ONE journey. The publishes above still
# happen — they are what makes the bundles the tests boot — but a single journey then costs one run
# instead of the whole suite. Unset (the gate's own case) it runs everything, which is the only
# setting CI should ever use.
#
#   RASK_E2E_FILTER='FullyQualifiedName~WasmExampleTests' scripts/run-e2e-local.sh
# The one point in this gate that serialises. Everything above — the preflight, the solution build,
# the eight sample publishes — ran with a partial claim alongside whatever else the machine was doing.
rask_e2e_await_slots

e2e_filter="${RASK_E2E_FILTER:-FullyQualifiedName~Rask.Site.E2E.Tests}"
if [ -n "${RASK_E2E_FILTER:-}" ]; then
  echo "==> Browser journey E2E (FILTERED: $e2e_filter)"
  echo "    Not the full gate. Clear RASK_E2E_FILTER before trusting a green run."
else
  echo "==> Browser journey E2E (Rask.Site.E2E.Tests)"
fi
# Not bare, and `set -e` is why this needs saying: this used to be the script's last statement, so a
# red suite propagated dotnet's exit code with no layer above it — unlike the build step, which is
# explained. That is where #850's cost actually sits. The suite is timing-sensitive; under a competing
# build it fails in ways indistinguishable from real bugs, and the hours go on treating a load flake
# as a defect. Naming the suspicion at the moment of failure is the cheapest thing that attacks that,
# and it adds a line rather than making a decision, so it has no false-positive cost.
set +e
e2e_status=0
# A filter that names nothing makes `dotnet test` print "No test matches" and exit 0 — a green run that
# ran no test. One suite matching nothing is normal (one filter goes to both), so a run only fails when
# no suite ran a single test.
test_log="$(mktemp)"
matched=0
rask_e2e_note_matches() {
  if ! grep -q "No test matches the given testcase filter" "$test_log"; then
    matched=1
  fi
}
if [ "$suite" != "server" ]; then
  dotnet test tests/Rask.Site.E2E.Tests/bin/Release/net11.0/Rask.Site.E2E.Tests.dll \
    --filter "$e2e_filter" \
    --logger "console;verbosity=normal" | tee "$test_log"
  e2e_status=${PIPESTATUS[0]}
  rask_e2e_note_matches
fi

# Server-rendered live pages in a real browser — what the WebAssembly site above cannot exercise: the
# runtime a Rask.Server app ships, its WebSocket, and the HTTP fallback for networks that refuse one.
# Run even when the site suite failed, so one red run reports both; the first failure decides the exit.
server_filter="${RASK_E2E_FILTER:-FullyQualifiedName~Rask.Server.E2E.Tests}"
server_status=0
if [ "$suite" != "site" ]; then
  echo "==> Browser journey E2E (Rask.Server.E2E.Tests)"
  dotnet test tests/Rask.Server.E2E.Tests/bin/Release/net11.0/Rask.Server.E2E.Tests.dll \
    --filter "$server_filter" \
    --logger "console;verbosity=normal" | tee "$test_log"
  server_status=${PIPESTATUS[0]}
  rask_e2e_note_matches
fi
if [ "$e2e_status" -eq 0 ]; then
  e2e_status=$server_status
fi
rm -f "$test_log"
if [ "$e2e_status" -eq 0 ] && [ "$matched" -eq 0 ]; then
  echo "run-e2e-local: no test matched '$e2e_filter' in any suite — nothing ran, so this is not a pass." >&2
  e2e_status=1
fi
set -e

if [ "$e2e_status" -ne 0 ]; then
  # Sampled AFTER the failure rather than during it. A competing build lasts minutes, so it is very
  # likely still there; a sampler running alongside the suite would be more machinery and would itself
  # be load the gate does not need.
  competing="$(rask_other_heavy_builds | tr '\n' ' ')"

  if [ -n "${competing// /}" ]; then
    {
      echo
      echo "run-e2e-local: a heavy build was running on this machine during this suite."
      for pid in $competing; do
        elapsed="$(ps -o etime= -p "$pid" 2>/dev/null | tr -d ' ')"
        cmd="$(ps -o command= -p "$pid" 2>/dev/null | cut -c1-120)"
        [ -n "$elapsed" ] && echo "               pid $pid, running for ${elapsed}: $cmd"
      done
      echo
      echo "            These journeys and the WebSocket tests are timing-sensitive, and contention"
      echo "            reads as a plausible failure with nothing in the log pointing back at it."
      echo "            RE-RUN THIS SUITE ALONE before investigating the failure above — it may be"
      echo "            real, and this line does not claim otherwise. It only says the run was not"
      echo "            clean enough to conclude that it is."
    } >&2
  fi

  exit "$e2e_status"
fi

echo
if [ -n "${RASK_E2E_FILTER:-}" ]; then
  echo "==> Browser E2E passed — FILTERED run ($e2e_filter), not the full gate."
else
  echo "==> Browser E2E passed."
fi
