#!/usr/bin/env bash
# The CLI build gate — does the code the CLI writes actually compile?
#
# Every other CLI test asserts on generated *strings*. These are the only tests that pack this commit's
# Rask packages to a local feed, drop a generated project on disk, restore it against that feed, and run
# a real `dotnet build -warnaserror` over the result. They cover every `rask new` template and flag
# combination, and the whole tutorial (tests/Rask.Tutorial.Tests), typed into a scaffold.
#
# They are opt-in because they pack 15 packages and run several full builds — far too slow for the
# inner loop. CI runs this script as its "CLI build" job on every push (.github/workflows/gates.yml),
# so a scaffolding break is caught before a nightly is published rather than in a beginner's terminal.
#
# Usage:  scripts/run-cli-build-e2e.sh
# Skip:   RASK_SKIP_CLI_BUILD_E2E=1
set -euo pipefail

if [ "${RASK_SKIP_CLI_BUILD_E2E:-}" = "1" ]; then
  echo "run-cli-build-e2e: RASK_SKIP_CLI_BUILD_E2E=1 — skipping."
  exit 0
fi

root="$(git rev-parse --show-toplevel)"
# shellcheck source=lib/dotnet-env.sh
. "$root/scripts/lib/dotnet-env.sh"
cd "$root"

# shellcheck source=lib/build-failure.sh
. "$root/scripts/lib/build-failure.sh"
# shellcheck source=lib/opted_in_ran.sh
. "$root/scripts/lib/opted_in_ran.sh"

# The gates read this to decide whether to run; without it every case reports SKIPPED.
export RASK_CLI_BUILD_E2E=1

# Everything below is teed here so a failure can be classified by ERROR KIND before this gate blames
# anyone. It used to report every failure as "the code the CLI writes doesn't compile", which is a lie
# when the machine cannot build browser targets at that moment — see scripts/lib/build-failure.sh.
#
# A caller that captures the same log and delivers the verdict itself sets RASK_GATE_WRAPPED=1, so a
# direct run gets an explanation and a wrapped one is not told twice.
log="$(mktemp -t rask-cli-build-gate.XXXXXX)"
trap 'rm -f "$log"' EXIT

# `|| status=$?` rather than letting `set -e` fire: this gate has to reach the classification below.
# `set -o pipefail` (set above) is what makes `dotnet … | tee` report dotnet's status rather than tee's —
# without it every run through a pipe reads as a pass.
status=0

# A package cache of the gate's OWN, and the reason is that this gate MUTATES one.
#
# CliBuildE2E.EvictFromGlobalCache deletes ~/.nuget/packages/<pkg>/<version> for all 22 Rask packages it
# packs. That eviction is load-bearing — without it a restore reuses a previously-cached nupkg of the same
# version and the gate silently tests stale bits, which is worse than no gate (#534). But MinVer stamps
# the SAME version for the same commit in every worktree, so pointing it at the machine-global cache means
# one gate run can delete the packages another worktree's build is restoring at that moment. A test may
# not reach outside its own sandbox to delete shared state.
#
# The build below restores into it too. It used the normal cache, and then the pack inside the tests
# restored the same projects into this one: every project.assets.json changed under the compiler, and
# the framework this step had just built was built a second time (about 150 s of the CI job).
# artifacts/ is gitignored.
gate_packages="$root/artifacts/cli-gate-packages"
mkdir -p "$gate_packages"

echo "==> Build the CLI E2E test project (Release)"
# MinVerSkip is deliberately NOT set: the gate packs the Rask packages and reads the packed version off
# the nupkg filename, so MinVer must stamp a real version here.
#
# The project the tests below run, because they run with --no-build. It references Rask.Cli, which embeds the
# template trees; Rask.Cli.Tests does not reference it. Building that project instead left this one's copy of
# Rask.Cli as stale as its last build. The gate then scaffolded from old templates against freshly packed packages,
# and failed on an API the templates had already moved past. It would pass just as readily on templates that no
# longer exist.
#
# THE BUILD CACHE (scripts/lib/build_cache.sh): with RASK_PREBUILT=1 an earlier run's build of these very inputs is in
# place, verified file by file; the gate that built shares what it wrote (RASK_BUILD_PACK) before its tests run. No
# test reads the CLI's own version: every scaffold pins the version of the feed it builds against.
if [ "${RASK_PREBUILT:-}" = "1" ]; then
  echo "    (none — an earlier run built these very inputs: scripts/lib/build_cache.sh, verified)" | tee "$log"
  # Its packages, though: the build resolved them into this gate's own package folder, which is not part of the pack,
  # and without them `dotnet test` evaluates no test SDK and runs nothing (ci run 50327725582: zero tests, exit 0).
  NUGET_PACKAGES="$gate_packages" \
  dotnet restore tests/Rask.Cli.E2E.Tests/Rask.Cli.E2E.Tests.csproj 2>&1 | tee -a "$log" || status=$?
else
  NUGET_PACKAGES="$gate_packages" \
  dotnet build tests/Rask.Cli.E2E.Tests/Rask.Cli.E2E.Tests.csproj -c Release -p:RunAnalyzers=false -m:"${RASK_BUILD_SLOTS:-1}" 2>&1 | tee "$log" || status=$?
  if [ "$status" -eq 0 ] && [ -n "${RASK_BUILD_PACK:-}" ]; then
    echo "==> Sharing the build (scripts/lib/build_cache.sh pack)"
    "$root/scripts/lib/build_cache.sh" pack "$RASK_BUILD_PACK" || echo "    (not shared: a later run builds these again)"
  fi
fi

if [ "$status" -eq 0 ]; then
  echo "==> CLI build gates (scaffold output + tutorial walk-through must compile)"
  # The gates share a single packed feed, built lazily on first use by one `dotnet pack`
  # (CliBuildE2E.PackLocalFeedAsync). RASK_BUILD_SLOTS sizes it and the build above: one core on a
  # shared machine, the runner's own in CI.
  #
  # The filter matches the SUFFIX every E2E class here shares, not a list of names. It used to name
  # them, and a class whose name the list did not happen to contain was simply never run -- silently,
  # while the gate reported success. Every class it now selects gates itself on its own env var and
  # skips when that is unset, so widening it costs nothing. CliGateFilterTests keeps this honest.
  #
  # RASK_CLI_SHARD=1|2|3 (2026-12-19, CI under five minutes): a job each. Shards 1 and 3 run the classes named here, shard 2
  # every E2ETests class but those, so a new or renamed class lands in 2 by itself and cannot fall between them. The tutorial
  # walk is minutes of one build after another, so it gets the classes that leave it the cores.
  cli_shard_one="TutorialChapterBuildE2ETests TemplateImagePdfShellE2ETests TemplateImageRestoreE2ETests"
  # The classes shard 2 runs that read RASK_CLI_BUILD_E2E: each must pass a test (rask_opted_in_ran, below).
  cli_shard_two="ProjectGeneratorBuildE2ETests TailwindPublishBuildE2ETests ReleasePublishDebuggerE2ETests"
  # Shard 3 publishes the scaffold inside its own image, minutes that only a whole run has (gates.yml, "when": "whole").
  cli_shard_three="TemplateImageStartsE2ETests"
  filter="FullyQualifiedName~E2ETests"
  opted_in="$cli_shard_one $cli_shard_two $cli_shard_three"
  case "${RASK_CLI_SHARD:-}" in
    "") ;;
    1) filter="$(printf 'FullyQualifiedName~.%s.|' $cli_shard_one)"; filter="${filter%|}"; opted_in="$cli_shard_one" ;;
    2) filter="FullyQualifiedName~E2ETests$(printf '&FullyQualifiedName!~.%s.' $cli_shard_one $cli_shard_three)"; opted_in="$cli_shard_two" ;;
    3) filter="FullyQualifiedName~.$cli_shard_three."; opted_in="$cli_shard_three" ;;
    *) echo "run-cli-build-e2e: RASK_CLI_SHARD must be 1, 2, 3 or unset — not '$RASK_CLI_SHARD'." >&2; exit 2 ;;
  esac
  [ -z "${RASK_CLI_SHARD:-}" ] || echo "    shard ${RASK_CLI_SHARD} of 3: $filter"
  NUGET_PACKAGES="$gate_packages" \
  dotnet test tests/Rask.Cli.E2E.Tests/Rask.Cli.E2E.Tests.csproj -c Release --no-build \
    --filter "$filter" \
    --logger "console;verbosity=normal" 2>&1 | tee -a "$log" || status=$?
fi

if [ "$status" -ne 0 ]; then
  if [ "${RASK_GATE_WRAPPED:-}" != "1" ]; then
    echo >&2
    rask_explain_build_failure \
      "$(rask_build_failure_kind "$log")" \
      "CLI build gate" \
      "FAILED — the code the CLI writes doesn't compile." \
      "A scaffolded project built, but a gate assertion failed — read the failure above."
  fi
  exit "$status"
fi

# A case that did not run is not a case that passed, and "Skipped" scrolls past in a log this long.
# The env-gating every case carries is already satisfied here (RASK_CLI_BUILD_E2E=1, exported above), so
# a skip inside THIS gate is rare and worth a sentence — it means something declined to run for a reason
# nobody has looked at yet. Reported rather than fatal: some skips are legitimately environmental, and an
# allow-list of "expected" ones is exactly the sort of thing that quietly stops meaning anything.
# A run that reports no tests at all ran none: `dotnet test` exits 0 on a project it does not see as a test project.
if ! grep -qE '^[[:space:]]*Total tests: [1-9]' "$log"; then
  echo "run-cli-build-e2e: no test ran — \`dotnet test\` reported no total. A gate that runs nothing is not a gate." >&2
  exit 1
fi
# shellcheck disable=SC2086  # deliberate word split: the class names
rask_opted_in_ran "run-cli-build-e2e" RASK_CLI_BUILD_E2E "$log" $opted_in || exit 1
skipped="$(grep -E '^[[:space:]]*Skipped ' "$log" || true)"
if [ -n "$skipped" ]; then
  echo
  echo "==> $(printf '%s\n' "$skipped" | wc -l | tr -d ' ') case(s) SKIPPED — a gate that does not run is not a gate:"
  printf '%s\n' "$skipped" | sed 's/^[[:space:]]*/    /'
fi

echo
echo "==> CLI build gate passed."
