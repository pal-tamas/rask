#!/usr/bin/env bash
# gate-inputs: tests/Rask\.Cli\.Tests/CliBuildE2E\.cs|\.github/workflows/gates\.yml
# The run's one feed (scripts/lib/pack_feed.sh): the CLI build and template gates take the packages the `shared feed`
# job packed, so the script must pack exactly what CliBuildE2E.PackLocalFeedAsync would — the same packages, the same
# `dotnet pack` — and the gates must be wired to wait for it and hand it on (RASK_CLI_FEED).
#
# Usage:  scripts/tests/pack-feed.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
cs="$root/tests/Rask.Cli.Tests/CliBuildE2E.cs"
gates="$root/.github/workflows/gates.yml"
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

echo "==> the script packs CliBuildE2E's packages"
listed="$(awk '/FeedPackages =/ { on = 1; next } on && /\];/ { exit } on' "$cs" | grep -c '^[[:space:]]*"')"
projects="$(cd "$root" && scripts/lib/pack_feed.sh projects)"
check "one project per listed package" "$listed" "$(printf '%s\n' "$projects" | grep -c .)"
check "...each one a project that exists" "" "$(printf '%s\n' "$projects" | while read -r p; do [ -f "$root/$p" ] || echo "$p"; done)"
check "...the shared core from its own project (PackageId Rask)" "src/Rask.Core/Rask.Core.csproj" "$(printf '%s\n' "$projects" | head -1)"
check "...and nothing listed twice" "$(printf '%s\n' "$projects" | grep -c .)" "$(printf '%s\n' "$projects" | sort -u | grep -c .)"

echo "==> with the same dotnet pack"
holds "the C# packs over a solution of the list with these properties" \
  grep -q 'pack \\"{solution}\\" -c Release -o \\"{feed}\\" -m:{slots} -p:ShouldUnsetParentConfigurationAndPlatform=false' "$cs"
holds "...and so does the script" \
  grep -q 'dotnet pack "$solution" -c Release -o "$out" -m:"${RASK_BUILD_SLOTS:-1}" -p:ShouldUnsetParentConfigurationAndPlatform=false' "$root/scripts/lib/pack_feed.sh"
holds "a feed from RASK_CLI_FEED is held to the same assertions (they follow the if/else)" \
  sh -c "awk '/RASK_CLI_FEED/ { r = NR } /AssertEveryPackageWasPackedAtOneVersion\\(feed, version\\);/ { a = NR } END { exit !(r && a && r < a) }' '$cs'"

echo "==> the wiring"
holds "the shared feed job exists" grep -q '^  feed:$' "$gates"
holds "...the CLI build gates take the feed" grep -q '"run": "RASK_CLI_SHARD=1 scripts/run-cli-build-e2e.sh", "feed": true' "$gates"
holds "...both of them" grep -q '"name": "CLI build 2/2", "wasm": true, "run": "RASK_CLI_SHARD=2 scripts/run-cli-build-e2e.sh", "feed": true' "$gates"
holds "...and the one that starts the scaffolded image" grep -q '"run": "RASK_CLI_SHARD=3 scripts/run-cli-build-e2e.sh && scripts/run-devhost-linux-local.sh", "feed": true' "$gates"
holds "...and so does the template gate" grep -q '"name": "templates", "wasm": true, "run": "scripts/run-template-e2e.sh", "feed": true' "$gates"
holds "...waiting for the job by its name" grep -q 'run: scripts/lib/await_plan.sh "shared feed"' "$gates"
holds "...and handing it on to the tests" grep -q "RASK_CLI_FEED: \${{ matrix.gate.feed && format('{0}/feed', runner.temp) || '' }}" "$gates"

echo
[ "$failures" = 0 ] && { echo "pack-feed: all $checked passed."; exit 0; }
echo "pack-feed: $failures of $checked failed." >&2
exit 1
