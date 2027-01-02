#!/usr/bin/env bash
# The TEMPLATE gate: scaffold every template `rask new` offers, build what it wrote, publish the server
# template in Release, and run it in a browser.
#
# Opt-in, like every other heavyweight here (CLI build, watch, deploy, installer) and for the same
# reason: it packs this commit's Rask packages, then restores and builds each scaffolded project, which is
# minutes. CI runs it as its "templates" job (.github/workflows/gates.yml); run it by hand to reproduce it.
#
#   scripts/run-template-e2e.sh                          the whole gate
#   scripts/run-template-e2e.sh --template=<key>[,<key>]  only those templates' cases (RASK_TEMPLATE_ONLY)
#   scripts/run-template-e2e.sh --filter=<vstest filter>  only the tests the filter names
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

only=""
filter=""
for arg in "$@"; do
  case "$arg" in
    --template=*) only="${arg#--template=}" ;;
    --filter=*)   filter="${arg#--filter=}" ;;
    *) echo "usage: $0 [--template=<key>[,<key>…]] [--filter=<vstest filter>]" >&2; exit 2 ;;
  esac
done

# shellcheck source=lib/dotnet-env.sh
. "$root/scripts/lib/dotnet-env.sh"
cd "$root"

export RASK_TEMPLATE_E2E=1
export RASK_CLI_BUILD_E2E=1   # the local-feed plumbing is shared with the CLI build gate

# A gate-private package cache. The feed is packed at this commit's version and MinVer stamps the same
# version for an uncommitted tree, so a shared global cache would serve a stale copy of a package this
# run just built — the trap recorded in CliBuildE2E.EvictFromGlobalCache.
export NUGET_PACKAGES="$root/artifacts/template-gate-packages"
mkdir -p "$NUGET_PACKAGES"

if [ -n "$only" ]; then
  # Read by the theory data (TemplateSelection): a VSTest filter cannot name one case of a theory.
  export RASK_TEMPLATE_ONLY="$only"
  echo "==> Template gate, template(s) $only."
else
  echo "==> Template gate."
fi

args=(test tests/Rask.Templates.E2E.Tests/Rask.Templates.E2E.Tests.csproj -c Release
      -p:MinVerSkip=true --logger "console;verbosity=normal")   # normal: each case's time is in the log

if [ -n "$filter" ]; then
  args+=(--filter "$filter")
  echo "    filter: $filter (NOT the full gate)"
fi

# THE BUILD CACHE (scripts/lib/build_cache.sh, family `templates`): with RASK_PREBUILT=1 an earlier run's build of these
# very inputs is in place, verified file by file; its packages resolve into this gate's own folder ($NUGET_PACKAGES), not
# part of the pack, so they are restored, and the tests run on that build. Otherwise the gate builds, shares what it
# wrote (RASK_BUILD_PACK) before a test writes anything, and runs the tests on it.
project=tests/Rask.Templates.E2E.Tests/Rask.Templates.E2E.Tests.csproj
if [ "${RASK_PREBUILT:-}" = "1" ]; then
  echo "    build: none — an earlier run built these very inputs (scripts/lib/build_cache.sh, verified)"
  dotnet restore "$project" -p:MinVerSkip=true
else
  dotnet build "$project" -c Release -p:RunAnalyzers=false -p:MinVerSkip=true
  if [ -n "${RASK_BUILD_PACK:-}" ]; then
    echo "==> Sharing the build (scripts/lib/build_cache.sh pack)"
    "$root/scripts/lib/build_cache.sh" pack "$RASK_BUILD_PACK" || echo "    (not shared: a later run builds these again)"
  fi
fi
args+=(--no-build)
output="$(mktemp)"
dotnet "${args[@]}" 2>&1 | tee "$output"
# A run that reports no tests at all ran none: `dotnet test` exits 0 on a project it does not see as a test project.
if ! grep -qE '^[[:space:]]*Total tests: [1-9]' "$output"; then
  echo "run-template-e2e: no test ran — \`dotnet test\` reported no total. A gate that runs nothing is not a gate." >&2
  exit 1
fi
# The cases read RASK_TEMPLATE_E2E to run at all: a run where they all skipped is red (scripts/lib/opted_in_ran.sh). A
# --filter run is not the full gate and may select none of them.
if [ -z "$filter" ]; then
  # shellcheck source=lib/opted_in_ran.sh
  . "$root/scripts/lib/opted_in_ran.sh"
  rask_opted_in_ran "run-template-e2e" RASK_TEMPLATE_E2E "$output" TemplateBuildE2ETests || exit 1
fi
echo "==> Template gate passed."
