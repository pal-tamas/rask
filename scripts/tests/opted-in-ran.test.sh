#!/usr/bin/env bash
# gate-inputs: scripts/lib/opted_in_ran\.sh|scripts/run-(cli-build-e2e|template-e2e|watch-e2e|deploy-e2e-local|storage-providers-local|devhost-linux-local)\.sh|scripts/run-providers-local\.sh
# The gates that own an opt-in variable go red when the tests they opt into did not run (owner, 2026-12-21: never a
# silent skip in CI), and the provider gate refuses a server it does not know.
#
#   rask_opted_in_ran (scripts/lib/opted_in_ran.sh): a class with no passed test fails, by name.
#   each gate, against a fake `dotnet` whose tests pass only when the gate's variable reaches them: green as written;
#   red once a copy of it no longer exports that variable — the gate that lost its variable.
#   run-providers-local.sh: RASK_PROVIDERS_SERVERS with a name it does not know stops it before anything builds.
#
# Usage:  scripts/tests/opted-in-ran.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
failures=0
checked=0
holds() {
  checked=$((checked + 1))
  local name="$1"; shift
  if "$@" >/dev/null 2>&1; then printf '  ok   %s\n' "$name"; else printf '  FAIL %s\n' "$name" >&2; failures=$((failures + 1)); fi
}
fails() {
  checked=$((checked + 1))
  local name="$1"; shift
  if "$@" >/dev/null 2>&1; then printf '  FAIL %s (it passed)\n' "$name" >&2; failures=$((failures + 1)); else printf '  ok   %s\n' "$name"; fi
}

tmp="$(mktemp -d -t rask-opted-in.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

# shellcheck source=../lib/opted_in_ran.sh
. "$root/scripts/lib/opted_in_ran.sh"

echo "==> rask_opted_in_ran"
cat >"$tmp/ran.log" <<'EOF'
  Passed Rask.Cli.E2E.Tests.ProjectGeneratorBuildE2ETests.A_scaffold_builds(template: "web") [12 s]
  Skipped Rask.Cli.E2E.Tests.WatchHotReloadE2ETests.Editing_a_render_body_reaches_the_open_session [1 ms]
  Passed Rask.Cli.E2E.Tests.TailwindPublishBuildE2ETests.It_publishes [3 s]
  Passed Rask.Cli.E2E.Tests.DeployHostE2ETestsElsewhere.Not_the_class [1 s]
EOF
holds "every class with a passed test: green" rask_opted_in_ran gate RASK_X "$tmp/ran.log" ProjectGeneratorBuildE2ETests TailwindPublishBuildE2ETests
fails "a class whose tests only skipped: red" rask_opted_in_ran gate RASK_X "$tmp/ran.log" ProjectGeneratorBuildE2ETests WatchHotReloadE2ETests
fails "a class whose name only begins another's: red" rask_opted_in_ran gate RASK_X "$tmp/ran.log" DeployHostE2ETests
fails "a class the log never names: red" rask_opted_in_ran gate RASK_X "$tmp/ran.log" TemplateBuildE2ETests
fails "no log at all: red" rask_opted_in_ran gate RASK_X "$tmp/missing.log" TemplateBuildE2ETests
said="$(rask_opted_in_ran run-x RASK_WATCH_E2E "$tmp/ran.log" ProjectGeneratorBuildE2ETests WatchHotReloadE2ETests 2>&1 || true)"
holds "...naming the class and the variable" sh -c 'case "$1" in *"no test of WatchHotReloadE2ETests passed"*RASK_WATCH_E2E*) exit 0 ;; *) exit 1 ;; esac' _ "$said"

# The fake tools. `dotnet test` prints one case of each class in FAKE_CLASSES: Passed when the gate's variable
# (FAKE_VAR) reached it as 1, as the real cases' Assert.SkipUnless reads it, and Skipped otherwise. Everything else
# the gates run — build, restore, docker, curl — succeeds and does nothing.
mkdir -p "$tmp/bin"
cat >"$tmp/bin/dotnet" <<'EOF'
#!/usr/bin/env bash
[ "${1:-}" = test ] || exit 0
if [ "${!FAKE_VAR:-}" = 1 ]; then verb=Passed; else verb=Skipped; fi
n=0
for class in $FAKE_CLASSES; do
  echo "  $verb Rask.Fake.Tests.$class.A_case [1 ms]"
  n=$((n + 1))
done
echo "Total tests: $n"
EOF
printf '#!/usr/bin/env bash\nexit 0\n' >"$tmp/bin/docker"
printf '#!/usr/bin/env bash\nexit 0\n' >"$tmp/bin/curl"
printf '#!/usr/bin/env bash\nexit 0\n' >"$tmp/bin/certutil"
chmod +x "$tmp/bin/dotnet" "$tmp/bin/docker" "$tmp/bin/curl" "$tmp/bin/certutil"

# A copy of the scripts beside a link to the real lib, so a gate can be run without its variable and the tree stays
# untouched.
mkdir -p "$tmp/copy/scripts"
ln -s "$root/scripts/lib" "$tmp/copy/scripts/lib"

# gate <script> <variable> <classes> [env…]: runs the gate as written, then a copy with its variable's line removed.
gate() {
  local script="$1" variable="$2" classes="$3"
  shift 3
  local run=(env -u CI -u GITHUB_ACTIONS -u RASK_PREBUILT -u RASK_BUILD_PACK -u RASK_CLI_SHARD -u RASK_GATE_WRAPPED
    -u RASK_SKIP_CLI_BUILD_E2E -u RASK_SKIP_WATCH_E2E -u RASK_SKIP_DEPLOY_E2E "$variable=0"
    PATH="$tmp/bin:$PATH" FAKE_VAR="$variable" FAKE_CLASSES="$classes" "$@")

  cp "$root/scripts/$script" "$tmp/copy/scripts/$script"
  holds "$script: green when its tests ran" sh -c 'cd "$1" && shift && "$@"' _ "$root" "${run[@]}" bash "$tmp/copy/scripts/$script"

  grep -vE "^[[:space:]]*(export )?$variable=1([[:space:]]|$)" "$root/scripts/$script" >"$tmp/copy/scripts/$script"
  holds "...which sets $variable itself" sh -c '! cmp -s "$1" "$2"' _ "$root/scripts/$script" "$tmp/copy/scripts/$script"
  fails "...and red without it, every test skipped" sh -c 'cd "$1" && shift && "$@"' _ "$root" "${run[@]}" bash "$tmp/copy/scripts/$script"
}

echo "==> each gate that owns a variable"
cli_one="TutorialChapterBuildE2ETests TemplateImagePdfShellE2ETests TemplateImageRestoreE2ETests"
cli_two="ProjectGeneratorBuildE2ETests TailwindPublishBuildE2ETests ReleasePublishDebuggerE2ETests"
cli_three="TemplateImageStartsE2ETests"
gate run-cli-build-e2e.sh RASK_CLI_BUILD_E2E "$cli_one $cli_two $cli_three"
gate run-cli-build-e2e.sh RASK_CLI_BUILD_E2E "$cli_one" RASK_CLI_SHARD=1
gate run-cli-build-e2e.sh RASK_CLI_BUILD_E2E "$cli_two" RASK_CLI_SHARD=2
gate run-cli-build-e2e.sh RASK_CLI_BUILD_E2E "$cli_three" RASK_CLI_SHARD=3
gate run-template-e2e.sh RASK_TEMPLATE_E2E "TemplateBuildE2ETests"
gate run-watch-e2e.sh RASK_WATCH_E2E "WatchHotReloadE2ETests"
gate run-deploy-e2e-local.sh RASK_DEPLOY_E2E "DeployHostE2ETests"
gate run-storage-providers-local.sh RASK_STORAGE_PROVIDERS "ProviderSmokeTests"
gate run-devhost-linux-local.sh RASK_DEVHOST_E2E "DevHostLinuxE2ETests DevHostRunsE2ETests" GITHUB_ACTIONS=true

echo "==> a CLI shard whose class went missing is red"
cp "$root/scripts/run-cli-build-e2e.sh" "$tmp/copy/scripts/run-cli-build-e2e.sh"
fails "shard 2 with a class of shard 2 gone" sh -c 'cd "$1" && shift && "$@"' _ "$root" env -u CI -u GITHUB_ACTIONS -u RASK_PREBUILT \
  PATH="$tmp/bin:$PATH" FAKE_VAR=RASK_CLI_BUILD_E2E FAKE_CLASSES="ProjectGeneratorBuildE2ETests TailwindPublishBuildE2ETests" \
  RASK_CLI_SHARD=2 bash "$tmp/copy/scripts/run-cli-build-e2e.sh"

echo "==> RASK_PROVIDERS_SERVERS"
# A leg the script does not know stops it right after the servers are read, so a server it knows is told apart from
# one it refuses without anything built.
providers() { (cd "$root" && env RASK_PROVIDERS_LEG=no-such-leg RASK_PROVIDERS_SERVERS="$1" bash scripts/run-providers-local.sh 2>&1); }
for known in "" "postgres" "sqlserver" "postgres,sqlserver" " PostgreS , sqlserver "; do
  holds "'$known' is read, and the leg is what stops it" sh -c 'case "$1" in *"unknown RASK_PROVIDERS_LEG"*) exit 0 ;; *) exit 1 ;; esac' _ "$(providers "$known")"
done
for unknown in "postgress" "postgres,mysql" "postgres,,sqlserver"; do
  said="$(providers "$unknown")"
  holds "'$unknown' is refused by name" sh -c 'case "$1" in *"RASK_PROVIDERS_SERVERS="*"which is no server here"*) exit 0 ;; *) exit 1 ;; esac' _ "$said"
done

echo
[ "$failures" = 0 ] && { echo "opted-in-ran: all $checked passed."; exit 0; }
echo "opted-in-ran: $failures of $checked failed." >&2
exit 1
