#!/usr/bin/env bash
# Provider gate — the provider suites (tests/Rask.Providers.E2E.Tests) against real SQL Server and PostgreSQL servers.
#
# Everything else about the database runs on SQLite. What only a server can prove is what Rask writes or translates
# per provider: collations, row and named locks, sequences, the DDL the conventions write, decimal scale, constraint
# violations, the jobs claim, session settings, bulk insert, and migrations' provider SQL.
#
# The servers are the suite's own: Testcontainers starts one SQL Server and two PostgreSQL servers (the newest and the
# floor) per run, on first use, and stops them at the end (tests/Rask.Providers.E2E.Tests/ProviderServer.cs). In CI
# (CI / GITHUB_ACTIONS set) that just happens; on a dev machine the server facts report SKIPPED unless
# RASK_PROVIDERS_LOCAL=1 says Docker may be used, so this runs the SQLite legs alone there by default. There is no
# hand-started server to point a leg at: a container or nothing. SQL Server's image is amd64-only (it segfaults under
# emulation on Apple Silicon).
#
# Run by CI on every push that reaches the data stack (.github/workflows/gates.yml, "providers") and in the daily
# full run; registered in scripts/run-all-gates.sh.
#
# Usage:  scripts/run-providers-local.sh
#         RASK_PROVIDERS_LOCAL=1 scripts/run-providers-local.sh    # start the containers here too (needs Docker)
# Skip:   RASK_SKIP_PROVIDERS_E2E=1
set -euo pipefail

if [ "${RASK_SKIP_PROVIDERS_E2E:-}" = "1" ]; then
  echo "run-providers-local: RASK_SKIP_PROVIDERS_E2E=1 — skipping."
  exit 0
fi

root="$(git rev-parse --show-toplevel)"
# shellcheck source=lib/dotnet-env.sh
. "$root/scripts/lib/dotnet-env.sh"
cd "$root"

# Three processes, not one: EF Core refuses a process its twenty-first internal service provider
# (ManyServiceProvidersCreatedWarning), each distinct options shape is one, and SQLite, PostgreSQL and SQL Server
# together are past twenty. So the SQL Server tests (a SqlServer class, or a sql_server fact) run in a process of their
# own that may use only SQL Server, and everything else in one that may use only PostgreSQL (RASK_PROVIDERS_SERVERS) —
# twice: on the newest PostgreSQL, and on the oldest Rask supports (RASK_PROVIDERS_POSTGRES=floor, docs/data.md).
# The suite is built once; the three legs then run --no-build on that output side by side, each against its own
# container, each into a log of its own printed once all are done. A failing leg never stops another: every server's
# conformance is reported on every run, and the gate fails at the end if any leg did.
# The split is by NAME, so a fact that is not SQL Server's never says "sql_server" (not even "postgresql_server").
suite=tests/Rask.Providers.E2E.Tests/Rask.Providers.E2E.Tests.csproj
# Four processes, not three: EF Core refuses a process its 21st internal service provider (one per distinct options
# shape, for the life of the process), and SQLite's shapes and PostgreSQL's together came within one of that, so a new
# shape on either failed whichever test opened the next context (full 46255337158, ci 46366977637). Apart, each has
# room. The PostgreSQL classes run on both servers; SQLite and the suites that name no provider run once, against the
# newest PostgreSQL for any leg of theirs that asks for one.
sql_server_tests="FullyQualifiedName~SqlServer|FullyQualifiedName~sql_server"
postgres_tests="(FullyQualifiedName~Postgres|FullyQualifiedName~postgres)&FullyQualifiedName!~SqlServer&FullyQualifiedName!~sql_server"
other_tests="FullyQualifiedName!~SqlServer&FullyQualifiedName!~sql_server&FullyQualifiedName!~Postgres&FullyQualifiedName!~postgres"

# The numbered accounts' suites: an app declares ONE user type, so the int-keyed and the long-keyed app are projects of their
# own (tests/Rask.Auth.IntKey.E2E.Tests, tests/Rask.Auth.LongKey.E2E.Tests). Each runs both servers in one process — a
# few options shapes, far from EF Core's twenty-first — on the newest PostgreSQL.
auth_suites=(
  tests/Rask.Auth.IntKey.E2E.Tests/Rask.Auth.IntKey.E2E.Tests.csproj
  tests/Rask.Auth.LongKey.E2E.Tests/Rask.Auth.LongKey.E2E.Tests.csproj
)

# RASK_PROVIDERS_SERVERS (ProviderServer.cs) names the servers a process may use; each leg below sets its own. A name it
# does not know is refused here, before anything builds, as the suite refuses it: misspelt, it would skip every fact of
# the server it meant with nothing red (owner, 2026-12-21).
IFS=',' read -r -a named_servers <<<"${RASK_PROVIDERS_SERVERS:-}"
for one in ${named_servers[@]+"${named_servers[@]}"}; do
  one="$(printf '%s' "$one" | tr -d '[:space:]' | tr '[:upper:]' '[:lower:]')"
  case "$one" in
    postgres|sqlserver) ;;
    *) echo "run-providers-local: RASK_PROVIDERS_SERVERS=${RASK_PROVIDERS_SERVERS} names '$one', which is no server here: say a comma list of postgres, sqlserver." >&2; exit 2 ;;
  esac
done

# ONE LEG A JOB (RASK_PROVIDERS_LEG, gates.yml's six "providers" gates): sqlserver-1..3 (the SQL Server classes dealt in
# scripts/lib/provider-shards.txt, shard 3 the rest), pg-newest, pg-floor, sqlite-auth (SQLite, the suites that name no
# provider, and the numbered accounts' suites). Unset, every leg runs here, side by side, as before.
# Several legs, space-separated, run side by side in one job: each against its own container, on one build.
only="${RASK_PROVIDERS_LEG:-}"
for one in $only; do
  case "$one" in
    sqlserver-1|sqlserver-2|sqlserver-3|pg-newest|pg-floor|sqlite-auth) ;;
    *) echo "run-providers-local: unknown RASK_PROVIDERS_LEG '$one'" >&2; exit 2 ;;
  esac
done
wants() { [ -z "$only" ] || [[ " $only " == *" $1 "* ]]; }

# A SQL Server shard's filter: the leg's, and the classes dealt it — or, for the last, every class not dealt the others.
deal="$root/scripts/lib/provider-shards.txt"
sql_server_shard() {
  local k="$1" classes
  if [ "$k" -lt 3 ]; then
    classes="$(awk -v k="$k" '!/^[[:space:]]*(#|$)/ && $2 == k { printf "%sFullyQualifiedName~.%s.", sep, $1; sep="|" }' "$deal")"
    printf '(%s)&(%s)' "$sql_server_tests" "$classes"
  else
    classes="$(awk '!/^[[:space:]]*(#|$)/ { printf "%sFullyQualifiedName!~.%s.", sep, $1; sep="&" }' "$deal")"
    printf '(%s)&%s' "$sql_server_tests" "$classes"
  fi
}

# THE IMAGES, PULLED FIRST (2026-12-19): each leg's test classes start their containers side by side, and Testcontainers
# pulls a missing image on the first start that asks for it; two starts racing for the same unpulled image ended in
# "No such image: postgres:19.0-alpine" when the container was created (ci run 50479028080). Here every image the
# selected legs use is pulled once, before any test, beside the build, and a pull that fails fails the gate saying so.
# The images are ProviderServer.cs's (tests/Rask.Providers.E2E.Tests), read from it so the two cannot drift.
images=""
if [ -n "${CI:-}${GITHUB_ACTIONS:-}" ] || [ "${RASK_PROVIDERS_LOCAL:-}" = "1" ]; then
  server_cs="$root/tests/Rask.Providers.E2E.Tests/ProviderServer.cs"
  image_of() { sed -n "s/.*$1 = \"\([^\"]*\)\";.*/\1/p" "$server_cs" | head -1; }
  pg_newest="$(image_of PostgresNewest)"
  pg_floor="$(image_of PostgresFloor)"
  mssql="$(sed -n 's/.*new MsSqlBuilder("\([^"]*\)").*/\1/p' "$server_cs" | head -1)"
  { [ -n "$pg_newest" ] && [ -n "$pg_floor" ] && [ -n "$mssql" ]; } \
    || { echo "run-providers-local: the images could not be read from $server_cs" >&2; exit 1; }
  if wants sqlite-auth || wants pg-newest; then images="$images $pg_newest"; fi
  if wants sqlite-auth || wants pg-floor; then images="$images $pg_floor"; fi
  if wants sqlite-auth || wants sqlserver-1 || wants sqlserver-2 || wants sqlserver-3; then images="$images $mssql"; fi
fi
pull_pids=()
pull_logs="$(mktemp -d -t rask-pulls.XXXXXX)"
for image in $images; do
  docker pull -q "$image" >"$pull_logs/$(echo "$image" | tr '/:' '__')" 2>&1 &
  pull_pids+=("$!")
done

# THE BUILD CACHE (scripts/lib/build_cache.sh): with RASK_PREBUILT=1 the outputs of an earlier run's build of these
# very inputs are already in place, verified file by file, and nothing is compiled here. The gate that shares its build
# (RASK_BUILD_PACK) builds every suite of the family and packs what the build wrote, before a test writes anything.
# MinVer is off: the version it stamps comes from git, not from the files a build key holds, and no provider test reads it.
if [ "${RASK_PREBUILT:-}" = "1" ]; then
  echo "==> Build: none — an earlier run built these very inputs (scripts/lib/build_cache.sh, verified)"
else
  echo "==> Building the provider suite"
  dotnet build "$suite" -c Release -p:RunAnalyzers=false -p:MinVerSkip=true
  if wants sqlite-auth || [ -n "${RASK_BUILD_PACK:-}" ]; then
    for auth_suite in "${auth_suites[@]}"; do
      dotnet build "$auth_suite" -c Release -p:RunAnalyzers=false -p:MinVerSkip=true
    done
  fi
  if [ -n "${RASK_BUILD_PACK:-}" ]; then
    echo "==> Sharing the build (scripts/lib/build_cache.sh pack)"
    "$root/scripts/lib/build_cache.sh" pack "$RASK_BUILD_PACK"
  fi
fi

# Every image in place before the first test starts a container.
pull_failed=0
i=0
for image in $images; do
  if ! wait "${pull_pids[$i]}"; then
    echo "run-providers-local: could not pull $image:" >&2
    cat "$pull_logs/$(echo "$image" | tr '/:' '__')" >&2
    pull_failed=1
  fi
  i=$((i + 1))
done
rm -rf "$pull_logs"
[ "$pull_failed" = 0 ] || exit 1
[ -z "$images" ] || echo "==> Images pulled:$images"

logs="$(mktemp -d -t rask-providers.XXXXXX)"
trap 'rm -rf "$logs"' EXIT
pids=()
names=()
# `leg NAME FILTER VAR=VALUE…` starts one process of the suite in the background, its output in $logs/NAME.
leg() {
  local name="$1" filter="$2"
  shift 2
  # Each leg's own seconds, printed after it: the deal in provider-shards.txt is by measured time.
  ( began=$SECONDS; rc=0
    env "$@" dotnet test "$suite" -c Release --no-build --filter "$filter" --logger "console;verbosity=normal" || rc=$?
    echo "==> leg took $((SECONDS - began)) s"; exit "$rc" ) >"$logs/$name" 2>&1 &
  pids+=("$!")
  names+=("$name")
}
if wants sqlite-auth; then leg "SQLite and the shared suites" "$other_tests" RASK_PROVIDERS_SERVERS=postgres RASK_PROVIDERS_POSTGRES=newest; fi
if wants pg-newest; then leg "PostgreSQL (newest)" "$postgres_tests" RASK_PROVIDERS_SERVERS=postgres RASK_PROVIDERS_POSTGRES=newest; fi
if wants pg-floor; then leg "PostgreSQL (floor)" "$postgres_tests" RASK_PROVIDERS_SERVERS=postgres RASK_PROVIDERS_POSTGRES=floor; fi
if [ -z "$only" ]; then
  leg "SQL Server" "$sql_server_tests" RASK_PROVIDERS_SERVERS=sqlserver
else
  for k in 1 2 3; do
    if wants "sqlserver-$k"; then leg "SQL Server, shard $k of 3" "$(sql_server_shard "$k")" RASK_PROVIDERS_SERVERS=sqlserver; fi
  done
fi
# On the newest PostgreSQL and SQL Server in one process, and again on the PostgreSQL floor alone.
wants sqlite-auth || auth_suites=()
for auth_suite in ${auth_suites[@]+"${auth_suites[@]}"}; do
  base="$(basename "$auth_suite" .csproj)"
  env RASK_PROVIDERS_SERVERS=postgres,sqlserver RASK_PROVIDERS_POSTGRES=newest \
    dotnet test "$auth_suite" -c Release --no-build --logger "console;verbosity=normal" >"$logs/$base (SQL Server and PostgreSQL newest)" 2>&1 &
  pids+=("$!")
  names+=("$base (SQL Server and PostgreSQL newest)")
  env RASK_PROVIDERS_SERVERS=postgres RASK_PROVIDERS_POSTGRES=floor \
    dotnet test "$auth_suite" -c Release --no-build --logger "console;verbosity=normal" >"$logs/$base (PostgreSQL floor)" 2>&1 &
  pids+=("$!")
  names+=("$base (PostgreSQL floor)")
done

failed=()
for i in "${!pids[@]}"; do
  wait "${pids[$i]}" || failed+=("${names[$i]}")
  echo "==> Provider tests: ${names[$i]}"
  cat "$logs/${names[$i]}"
done
if [ "${#failed[@]}" -gt 0 ]; then
  printf 'run-providers-local: failed: %s\n' "${failed[@]}" >&2
  exit 1
fi

if [ -n "${CI:-}${GITHUB_ACTIONS:-}" ] || [ "${RASK_PROVIDERS_LOCAL:-}" = "1" ]; then
  echo "==> Provider gate passed (SQLite, the newest PostgreSQL and its floor, and SQL Server where this host runs it)."
else
  echo "==> SQLite legs passed. The SQL Server and PostgreSQL legs were SKIPPED: they run in CI on Testcontainers;"
  echo "    set RASK_PROVIDERS_LOCAL=1 to run them here (needs Docker)."
fi
