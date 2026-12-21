#!/usr/bin/env bash
# gate-inputs: \.github/|scripts/lib/(test_cache|test-cache|plan_cache|unit_build|verified_by|mark_passed_action|publish_packages|affected_projects)
# The test-result cache (scripts/lib/test_cache.py, test-cache.sh, plan_cache.sh), the run's one unit build
# (unit_build.py), a release on a verified commit (verified_by.sh) and a nightly that never publishes twice
# (publish_packages.py fetch) — against throwaway repositories, a fake `gh` that answers from saved API replies,
# and a fake `dotnet` that builds nothing and "tests" by writing a TRX file.
#
# Lopsided like every skipping decision: a wrong skip puts a red test on main without anyone seeing it; a wrong
# run costs runner minutes. So most of what is asserted here is that a key CHANGES, and that nothing is skipped
# or marked where it must not be.
#
# Usage:  scripts/tests/test-cache.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
lib="$root/scripts/lib"
# Nothing of the gate this runs inside leaks into the runs below: its scope, its part, its cache, its summary.
for name in "${!RASK_@}"; do unset "$name"; done
unset GH_TOKEN GITHUB_TOKEN
export GITHUB_STEP_SUMMARY=/dev/null GITHUB_RUN_ID=1 GITHUB_SHA=5555555555555555555555555555555555555555
unset GITHUB_OUTPUT
tmp="$(mktemp -d -t rask-test-cache.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

failures=0
checked=0
check() {
  checked=$((checked + 1))
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s (expected "%s", got "%s")\n' "$1" "$2" "$3" >&2; failures=$((failures + 1)); fi
}
differs() {
  checked=$((checked + 1))
  if [ -n "$2" ] && [ -n "$3" ] && [ "$2" != "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s (both "%s")\n' "$1" "$2" >&2; failures=$((failures + 1)); fi
}
holds() {  # <name> <command...>: the command succeeds
  checked=$((checked + 1))
  local name="$1"; shift
  if "$@" >/dev/null 2>&1; then printf '  ok   %s\n' "$name"; else printf '  FAIL %s\n' "$name" >&2; failures=$((failures + 1)); fi
}
fails() {  # <name> <command...>: the command fails
  checked=$((checked + 1))
  local name="$1"; shift
  if "$@" >/dev/null 2>&1; then printf '  FAIL %s (it succeeded)\n' "$name" >&2; failures=$((failures + 1)); else printf '  ok   %s\n' "$name"; fi
}
# No auto maintenance in the fixture: its first commit writes ~10,000 loose objects, and git then starts a detached
# `git maintenance run --auto` (repack, pack-refs, prune) that rewrites refs/ under the next commit or reset — "fatal:
# could not parse HEAD", one local run in ten, and an rm -rf of the fixture racing the repack.
g() { git -C "$1" -c user.name=t -c user.email=t@t -c commit.gpgsign=false -c core.hooksPath=/dev/null \
  -c maintenance.auto=false -c gc.auto=0 "${@:2}"; }

# The fake `gh api <url> [--jq expr]`: the reply saved under the URL (per_page dropped), or {} when none was.
mkdir -p "$tmp/bin"
cat >"$tmp/bin/gh" <<'FAKE'
#!/usr/bin/env bash
[ "$1" = api ] || exit 1
shift; url=""; expr=""
while [ $# -gt 0 ]; do
  case "$1" in --jq) expr="$2"; shift ;; --paginate) ;; *) url="$1" ;; esac
  shift
done
file="$FAKE/$(printf '%s' "$url" | sed 's/[?&]per_page=[0-9]*//' | tr -c 'A-Za-z0-9\n' '_')"
[ -f "$file" ] || { [ -n "$expr" ] && jq -r "$expr" <<<'{}'; [ -n "$expr" ] || echo '{}'; exit 0; }
if [ -n "$expr" ]; then jq -r "$expr" "$file"; else cat "$file"; fi
FAKE
chmod +x "$tmp/bin/gh"
export FAKE="$tmp/fake" GITHUB_REPOSITORY=o/r
mkdir -p "$FAKE"
reply() { printf '%s' "$2" >"$FAKE/$(printf '%s' "$1" | sed 's/[?&]per_page=[0-9]*//' | tr -c 'A-Za-z0-9\n' '_')"; }
reply_file() { cp "$2" "$FAKE/$(printf '%s' "$1" | sed 's/[?&]per_page=[0-9]*//' | tr -c 'A-Za-z0-9\n' '_')"; }
ghp() { PATH="$tmp/bin:$PATH" "$@"; }

# ---------------------------------------------------------------------------------------------------
echo "==> keys: one per test project, over every input that can change its result"
# tests/A.Tests -> src/Lib -> src/Base (an analyzer/generator is a ProjectReference too); src/Other stands apart;
# A.Tests declares reading docs/a.md; docs/b.md nobody declares.
fx="$tmp/fixture"
mkdir -p "$fx/src/Base" "$fx/src/Lib" "$fx/src/Other" "$fx/src/Gen" "$fx/tests/A.Tests" "$fx/tests/O.Tests" \
  "$fx/docs" "$fx/.github/workflows" "$fx/scripts/lib"
cat >"$fx/src/Base/Base.csproj" <<'X'
<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="..\Gen\Gen.csproj" OutputItemType="Analyzer" /></ItemGroup></Project>
X
echo '<Project Sdk="Microsoft.NET.Sdk"/>' >"$fx/src/Gen/Gen.csproj"
echo 'class G {}' >"$fx/src/Gen/G.cs"
echo 'class B {}' >"$fx/src/Base/B.cs"
cat >"$fx/src/Lib/Lib.csproj" <<'X'
<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="..\Base\Base.csproj" /></ItemGroup></Project>
X
echo 'class L {}' >"$fx/src/Lib/L.cs"
echo '<Project Sdk="Microsoft.NET.Sdk"/>' >"$fx/src/Other/Other.csproj"
echo 'class O {}' >"$fx/src/Other/O.cs"
cat >"$fx/tests/A.Tests/A.Tests.csproj" <<'X'
<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="..\..\src\Lib\Lib.csproj" /><RaskTestReads Include="..\..\docs\a.md" /></ItemGroup></Project>
X
echo 'class AT {}' >"$fx/tests/A.Tests/AT.cs"
echo '{"data": 1}' >"$fx/tests/A.Tests/data.json"
cat >"$fx/tests/O.Tests/O.Tests.csproj" <<'X'
<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="..\..\src\Other\Other.csproj" /></ItemGroup></Project>
X
echo 'class OT {}' >"$fx/tests/O.Tests/OT.cs"
echo '<Project/>' >"$fx/Directory.Build.props"
echo '<Project/>' >"$fx/Directory.Packages.props"
echo '{"sdk":{"version":"11.0.100"}}' >"$fx/global.json"
echo 'a' >"$fx/docs/a.md"
echo 'b' >"$fx/docs/b.md"
echo 'on: push' >"$fx/.github/workflows/ci.yml"
echo '# the cache script' >"$fx/scripts/lib/test_cache.py"
g "$fx" init -q && g "$fx" add -A && g "$fx" commit -qm base

A=tests/A.Tests/A.Tests.csproj
O=tests/O.Tests/O.Tests.csproj
export RASK_CACHE_SDK="11.0.100" ImageOS=ubuntu26 ImageVersion=20261201.1 RUNNER_OS=Linux RUNNER_ARCH=X64
key() {  # <project> [extra args] -> its key on the fixture as it is now
  local p="$1"; shift
  printf '%s\n' "$p" | python3 "$lib/test_cache.py" keys "$fx" --kind test "$@" | cut -f2
}
base_a="$(key $A)"
base_o="$(key $O)"
check "a key is stable: the same tree, the same key" "$base_a" "$(key $A)"
check "...whatever order the projects come in" "$base_a" "$(printf '%s\n' $O $A | python3 "$lib/test_cache.py" keys "$fx" --kind test | awk -F'\t' -v p=$A '$1 == p { print $2 }')"
differs "two projects, two keys" "$base_a" "$base_o"
differs "a half of a project run in two is a key of its own (scripts/lib/unit_split.py)" "$base_a" "$(key "$A#2")"
differs "...apart from the other half" "$(key "$A#1")" "$(key "$A#2")"

edit() {  # <file> <content>: change a file, print A's and O's keys, put it back
  local before
  before="$(cat "$fx/$1" 2>/dev/null || true)"
  printf '%s\n' "$2" >"$fx/$1"
  printf '%s %s\n' "$(key $A)" "$(key $O)"
  if [ -n "$before" ]; then printf '%s\n' "$before" >"$fx/$1"; else rm -f "$fx/$1"; fi
}
read -r a o <<<"$(edit tests/A.Tests/AT.cs 'class AT { int x; }')"
differs "the test project's own source changes its key" "$base_a" "$a"
check "...and not another project's" "$base_o" "$o"
read -r a o <<<"$(edit tests/A.Tests/data.json '{"data": 2}')"
differs "its test data changes its key" "$base_a" "$a"
read -r a o <<<"$(edit src/Lib/L.cs 'class L { int y; }')"
differs "a referenced project's source changes it" "$base_a" "$a"
check "...not an unrelated project's" "$base_o" "$o"
read -r a o <<<"$(edit src/Base/B.cs 'class B { int z; }')"
differs "a TRANSITIVE reference's source changes it" "$base_a" "$a"
read -r a o <<<"$(edit src/Gen/G.cs 'class G { int w; }')"
differs "an analyzer/generator it loads changes it" "$base_a" "$a"
read -r a o <<<"$(edit src/Other/O.cs 'class O { int v; }')"
check "a project it does not reach leaves it" "$base_a" "$a"
differs "...and changes the one that does" "$base_o" "$o"
read -r a o <<<"$(edit Directory.Build.props '<Project><PropertyGroup><X>1</X></PropertyGroup></Project>')"
differs "Directory.Build.props changes every key (A)" "$base_a" "$a"
differs "...(O)" "$base_o" "$o"
read -r a o <<<"$(edit Directory.Packages.props '<Project><ItemGroup><PackageVersion Include="X" Version="2" /></ItemGroup></Project>')"
differs "Directory.Packages.props changes every key" "$base_o" "$o"
read -r a o <<<"$(edit global.json '{"sdk":{"version":"11.0.200"}}')"
differs "global.json changes every key" "$base_o" "$o"
read -r a o <<<"$(edit tests/A.Tests/packages.lock.json '{"version": 1}')"
differs "a lock file changes its project's key (untracked files count too)" "$base_a" "$a"
read -r a o <<<"$(edit .github/workflows/ci.yml 'on: [push, workflow_dispatch]')"
differs "the workflow file changes every key" "$base_o" "$o"
read -r a o <<<"$(edit scripts/lib/test_cache.py '# the cache script, changed')"
differs "the cache script itself changes every key" "$base_o" "$o"
read -r a o <<<"$(edit docs/a.md 'a, changed')"
differs "a file the test project declares reading changes its key" "$base_a" "$a"
check "...and no other project's" "$base_o" "$o"
read -r a o <<<"$(edit docs/b.md 'b, changed')"
differs "a file nobody declares (the graph cannot narrow it) changes every key" "$base_o" "$o"
differs "the SDK version actually installed changes it" "$base_a" "$(RASK_CACHE_SDK=11.0.101 key $A)"
differs "the runner image changes it" "$base_a" "$(ImageVersion=20261208.2 key $A)"
# One run's jobs can land on two dated images while GitHub rolls one out (ci run 48540997924): a build key must not
# tell them apart, or every shard on the other image throws the run's pack away and compiles its own.
bkey() { printf '%s\n' "$A" | python3 "$lib/test_cache.py" keys "$fx" --kind build "$@" | cut -f2; }
check "a BUILD key is the same on the next dated image" "$(bkey)" "$(ImageVersion=20261208.2 bkey)"
differs "...but not on another OS image" "$(bkey)" "$(ImageOS=ubuntu24 bkey)"
differs "...nor under another SDK" "$(bkey)" "$(RASK_CACHE_SDK=11.0.101 bkey)"
skey() { printf '%s\n' "$A" | python3 "$lib/test_cache.py" keys "$fx" --kind site "$@" | cut -f2; }
check "a published SITE's key likewise" "$(skey)" "$(ImageVersion=20261208.2 skey)"
differs "...and it is not a build's" "$(bkey)" "$(skey)"
differs "the runner OS image name changes it" "$base_a" "$(ImageOS=ubuntu24 key $A)"
differs "a provider image named with --env changes it" \
  "$(POSTGRES_IMAGE=postgres:17 key $A --env POSTGRES_IMAGE)" "$(POSTGRES_IMAGE=postgres:18 key $A --env POSTGRES_IMAGE)"
differs "the flavour (coverage on or off) changes it" "$(key $A --flavour coverage=1)" "$(key $A --flavour coverage=0)"
rm -f "$fx/src/Base/B.cs"
differs "a deleted source file changes it" "$base_a" "$(key $A)"
g "$fx" checkout -q -- src/Base/B.cs
check "...and putting it back restores the key" "$base_a" "$(key $A)"
# A test that reads the repository root but declares nothing it reads: the graph cannot see what it reads.
echo 'class R { string p = FindRepoRoot(); }' >"$fx/tests/O.Tests/R.cs"
o_reader="$(key $O)"
echo 'b, changed again' >"$fx/docs/b.md"; echo 'x' >"$fx/README.md"
differs "a repo-reading test that declares nothing is keyed on the whole tree" "$o_reader" "$(key $O)"
g "$fx" checkout -q -- docs/b.md; rm -f "$fx/README.md" "$fx/tests/O.Tests/R.cs"
tree1="$(python3 "$lib/test_cache.py" tree "$fx" --kind gate --flavour '{"name":"benchmarks","run":"x"}')"
check "a gate's key reads its JSON the same however it is spelled" "$tree1" \
  "$(python3 "$lib/test_cache.py" tree "$fx" --kind gate --flavour '{ "run": "x", "name": "benchmarks" }')"
echo 'c' >"$fx/docs/c.md"
differs "a gate's key is the whole tree: any file changes it" "$tree1" \
  "$(python3 "$lib/test_cache.py" tree "$fx" --kind gate --flavour '{"name":"benchmarks","run":"x"}')"
rm -f "$fx/docs/c.md"

# ---------------------------------------------------------------------------------------------------
echo "==> policy: who may skip"
pol() { env -i PATH="$PATH" WORKFLOW="$1" EVENT="$2" REF="$3" NO_CACHE="${4:-}" COMMIT_MESSAGE="${5:-fix: a thing}" \
  python3 "$lib/test_cache.py" policy | cut -f1; }
check "a train skips"                          skip   "$(pol ci push refs/heads/ci/train-42)"
check "main skips (owner, 2026-12-10)"         skip   "$(pol ci push refs/heads/main)"
check "a release rehearsal skips"              skip   "$(pol ci push refs/heads/ci/release/1.2)"
check "a release tag skips"                    skip   "$(pol release push refs/tags/v1.2.0)"
check "a car records only: it runs everything" record "$(pol ci push refs/heads/ci/topic)"
check "a pull request records only"            record "$(pol ci pull_request refs/pull/7/merge)"
check "the daily full run never skips"         record "$(pol full schedule refs/heads/main)"
check "...not even by hand"                    record "$(pol full workflow_dispatch refs/heads/main)"
check "no_cache never skips"                   record "$(pol ci workflow_dispatch refs/heads/ci/train-42 true)"
check "a [no-cache] commit never skips"        record "$(pol ci push refs/heads/main '' $'fix: a thing\n\n[no-cache]')"
check "a dispatch on a train may skip"         skip   "$(pol ci workflow_dispatch refs/heads/ci/train-42 false)"
check "a full run of a ci/ branch skips (owner, 2026-12-18)" skip \
  "$(env -i PATH="$PATH" WORKFLOW=ci EVENT=workflow_dispatch REF=refs/heads/ci/topic LANE=full SCOPE=full COMMIT_MESSAGE=x python3 "$lib/test_cache.py" policy | cut -f1)"
check "...not a car's scoped fast lane"        record \
  "$(env -i PATH="$PATH" WORKFLOW=ci EVENT=push REF=refs/heads/ci/topic LANE=fast SCOPE=affected COMMIT_MESSAGE=x python3 "$lib/test_cache.py" policy | cut -f1)"
check "...nor a full run asked not to"         record \
  "$(env -i PATH="$PATH" WORKFLOW=ci EVENT=workflow_dispatch REF=refs/heads/ci/topic LANE=full SCOPE=full NO_CACHE=true COMMIT_MESSAGE=x python3 "$lib/test_cache.py" policy | cut -f1)"

# ---------------------------------------------------------------------------------------------------
echo "==> lookup: a marker counts only from a branch or tag of this repository"
k="rask-pass-v1-test-0123456789abcdef0123456789abcdef01234567"
sha1="1111111111111111111111111111111111111111"
look() { printf '%s\n' "$k" | ghp python3 "$lib/test_cache.py" lookup; }
check "no marker, no hit" "" "$(look)"
reply "repos/o/r/actions/caches?key=$k-r&per_page=100" \
  "{\"actions_caches\":[{\"key\":\"$k-r77-$sha1\",\"ref\":\"refs/pull/3/merge\",\"created_at\":\"2026-12-10T01:00:00Z\"}]}"
check "a pull request's marker (a fork can write any key) is ignored" "" "$(look)"
reply "repos/o/r/actions/caches?key=$k-r&per_page=100" \
  "{\"actions_caches\":[{\"key\":\"${k}0-r77-$sha1\",\"ref\":\"refs/heads/ci/x\",\"created_at\":\"2026-12-10T01:00:00Z\"}]}"
check "a longer key that only starts with this one is not this one" "" "$(look)"
reply "repos/o/r/actions/caches?key=$k-r&per_page=100" \
  "{\"actions_caches\":[{\"key\":\"$k-r77-$sha1\",\"ref\":\"refs/heads/ci/topic\",\"created_at\":\"2026-12-10T01:00:00Z\"},{\"key\":\"$k-r78-$sha1\",\"ref\":\"refs/heads/main\",\"created_at\":\"2026-12-10T02:00:00Z\"}]}"
check "a branch's marker is a hit, the newest one named" "$k	78	$sha1" "$(look)"
check "...and with no GitHub to ask, nothing is" "" "$(printf '%s\n' "$k" | env -u GITHUB_REPOSITORY python3 "$lib/test_cache.py" lookup)"

# ---------------------------------------------------------------------------------------------------
echo "==> a unit shard: skips what passed, marks only what passes"
# The real scripts over a copy of this tree, with a fake dotnet: `build` writes nothing, `test` writes the TRX file the
# verdict reads, and fails for a project named in FAKE_RED.
repo="$tmp/repo"
mkdir -p "$repo"
( cd "$root" && git ls-files -z --cached --others --exclude-standard | tar -c -f - --null -T - 2>/dev/null ) | tar -x -f - -C "$repo"
g "$repo" init -q && g "$repo" add -A && g "$repo" commit -qm tree
cat >"$tmp/bin/dotnet" <<'FAKE'
#!/usr/bin/env bash
case "$1" in
  --version) echo 11.0.100 ;;
  --list-sdks) echo "11.0.100 [/fake/sdk]" ;;
  --list-runtimes) echo "Microsoft.NETCore.App 11.0.0 [/fake/shared/Microsoft.NETCore.App]" ;;
  test)
    project="$2"; results=""
    for a in "$@"; do case "$a" in -p:RaskTestResults=*) results="${a#-p:RaskTestResults=}" ;; esac; done
    name="$(basename "$project" .csproj)"
    echo "$name" >>"$FAKE_TESTED"
    mkdir -p "$results"
    outcome=Completed; status=0
    if [ -n "${FAKE_RED:-}" ] && [ "$name" = "$FAKE_RED" ]; then outcome=Failed; status=1; echo "  Failed $name.Test [1 s]"; fi
    printf '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><ResultSummary outcome="%s"><Counters total="1" passed="1"/><Output><StdOut>Discovered: %s (1 test case to be run)</StdOut></Output></ResultSummary></TestRun>\n' "$outcome" "$name" >"$results/results.trx"
    exit "$status" ;;
  *) exit 0 ;;
esac
FAKE
chmod +x "$tmp/bin/dotnet"
export FAKE_TESTED="$tmp/tested"
# Unit shard 2 as unit-shards.txt deals it, no half of a split suite beside it: these are the cache's checks, and
# scripts/tests/unit-split.test.sh and build-once.test.sh hold the halves.
: >"$tmp/no-splits.txt"
export RASK_UNIT_SPLITS="$tmp/no-splits.txt"
. "$repo/scripts/lib/format-scope.sh"
shard2="$(rask_format_deal "$repo/scripts/lib/unit-shards.txt" "$repo/Rask.slnx" \
  | awk -F'\t' '$1 == 2 && $3 ~ /\.Tests\/[^\/]+\.csproj$/ && $3 !~ /\.E2E\.Tests\// { print $3 }')"
first="$(head -1 <<<"$shard2")"
second="$(sed -n 2p <<<"$shard2")"
first_name="$(basename "$first" .csproj)"
second_name="$(basename "$second" .csproj)"
shard() {  # env... -> run unit shard 2 with the fake dotnet; prints its log
  : >"$FAKE_TESTED"
  rm -rf "$tmp/cache"
  ( cd "$repo" && env PATH="$tmp/bin:$PATH" RASK_UNIT_PART=unit-2 RASK_CACHE_DIR="$tmp/cache" RASK_GATE_REUSE=0 \
      RASK_TEST_FAIL_FAST=0 "$@" scripts/run-unit-local.sh --lane-slots 2 2>&1 )
}
shard_keys="$(cd "$repo" && printf '%s\n' "$shard2" | PATH="$tmp/bin:$PATH" python3 scripts/lib/test_cache.py keys . --kind test --flavour coverage=0)"
first_key="$(awk -F'\t' -v p="$first" '$1 == p { print $2 }' <<<"$shard_keys")"

out="$(shard RASK_CACHE=record)"
check "a car (record) runs every project of the shard" "$(grep -c . <<<"$shard2")" "$(grep -c . "$FAKE_TESTED")"
check "...and marks every one that passed" "$(grep -c . <<<"$shard2")" "$(grep -c . "$tmp/cache/markers.txt" 2>/dev/null || echo 0)"
holds "...each marker naming its key, this run and this commit" grep -qE "^$first_key-r[0-9]+-[0-9a-f]{40}$" "$tmp/cache/markers.txt"

out="$(shard RASK_CACHE=record FAKE_RED="$second_name")"
check "a project that FAILED leaves no marker" "" "$(grep -c "$(awk -F'\t' -v p="$second" '$1 == p { print $2 }' <<<"$shard_keys")" "$tmp/cache/markers.txt" 2>/dev/null | grep -v '^0$')"
holds "...while the ones that passed beside it still have theirs" grep -q "$first_key" "$tmp/cache/markers.txt"

printf '%s\t%s\t%s\n' "$first_key" 4242 "$sha1" >"$tmp/plan-hits.tsv"
out="$(shard RASK_CACHE=skip RASK_CACHE_HITS="$tmp/plan-hits.tsv")"
fails "on a train, a project whose key passed is not tested" grep -qx "$first_name" "$FAKE_TESTED"
holds "...and the log says why" grep -q "$first_name skipped: identical inputs passed in run 4242 ($sha1)" <<<"$out"
check "...while every other project is" "$(($(grep -c . <<<"$shard2") - 1))" "$(grep -c . "$FAKE_TESTED")"
fails "...and a skipped project is not marked again" grep -q "$first_key" "$tmp/cache/markers.txt"
out="$(shard RASK_CACHE=record RASK_CACHE_HITS="$tmp/plan-hits.tsv")"
holds "a car runs it all the same" grep -qx "$first_name" "$FAKE_TESTED"
out="$(shard RASK_CACHE_HITS="$tmp/plan-hits.tsv")"
holds "a hand run (no RASK_CACHE) skips nothing" grep -qx "$first_name" "$FAKE_TESTED"
fails "...and marks nothing" test -s "$tmp/cache/markers.txt"

# ---------------------------------------------------------------------------------------------------
echo "==> the plan: what the cache takes off a train, a release, main — and never off the full run"
gates_json='[{"set":"push","when":"code","name":"unit 2/4","run":"x","part":"unit-2"},{"set":"push","when":"bench","name":"benchmarks","run":"scripts/run-benchmarks-local.sh"}]'
# With the one build on (RASK_UNIT_BUILD_ONCE=1, off by default: build-once.test.sh), so `build` names what it would compile.
plan() {  # CACHE -> the plan's outputs
  rm -rf "$tmp/runner" && mkdir -p "$tmp/runner"
  : >"$tmp/runner/output"
  ( cd "$repo" && env PATH="$tmp/bin:$PATH" RUNNER_TEMP="$tmp/runner" GITHUB_OUTPUT="$tmp/runner/output" CACHE="$1" RASK_UNIT_BUILD_ONCE=1 \
      GATES="$gates_json" SITE_GATES='[]' MODE=full RANGE="" COVERAGE=true scripts/lib/plan_cache.sh 2>&1 )
}
out_of() { sed -n "s/^$1=//p" "$tmp/runner/output"; }
rm -rf "$FAKE" && mkdir -p "$FAKE"
bench_key="$(cd "$repo" && PATH="$tmp/bin:$PATH" python3 scripts/lib/test_cache.py tree . --kind gate --flavour "$(jq -c '.[1]' <<<"$gates_json")")"
unit_keys="$(cd "$repo" && printf '%s\n' "$shard2" | PATH="$tmp/bin:$PATH" python3 scripts/lib/test_cache.py keys . --kind test --flavour coverage=1)"
marker() {  # <key> <run> <ref>
  reply "repos/o/r/actions/caches?key=$1-r&per_page=100" \
    "{\"actions_caches\":[{\"key\":\"$1-r$2-$sha1\",\"ref\":\"$3\",\"created_at\":\"2026-12-10T01:00:00Z\"}]}"
}
# Every unit-2 suite and the benchmarks passed in run 900 on a car; run 900 kept each suite's coverage.
mkdir -p "$tmp/cov"
while IFS=$'\t' read -r p kk; do
  marker "$kk" 900 refs/heads/ci/topic
  printf '{"part":"unit-2","projects":{"%s":["Rask.Core"]},"packages":{}}' "$(basename "$(dirname "$p")")" >"$tmp/cov/$kk.json"
done <<<"$unit_keys"
marker "$bench_key" 900 refs/heads/ci/topic
( cd "$tmp/cov" && zip -q "$tmp/testcov.zip" ./*.json )
reply "repos/o/r/actions/runs/900/artifacts?per_page=100" '{"artifacts":[{"id":31,"name":"testcov-unit-2","expired":false}]}'
reply_file "repos/o/r/actions/artifacts/31/zip" "$tmp/testcov.zip"

out="$(plan skip)"
check "a train whose every unit-2 suite passed starts no unit-2 job" "[]" "$(out_of unit_gates)"
check "...nor the benchmarks, whose whole tree passed" "[]" "$(out_of gates)"
holds "...and says so: skipped, identical inputs, the run, the commit" grep -q "benchmarks skipped: identical inputs passed in run 900 ($sha1)" <<<"$out"
check "...with every skipped suite's coverage restored for the coverage gate" "true" "$(out_of cached_coverage)"
check "...one file per suite" "$(grep -c . <<<"$shard2")" "$(find "$repo/artifacts/coverage-cached" -name '*.json' | wc -l | tr -d ' ')"
check "...and nothing for the one build to compile" "" "$(out_of build)"
rm -rf "$repo/artifacts/coverage-cached"

out="$(plan record)"
check "a car (record) starts unit-2 all the same" "unit-2" "$(out_of unit_gates | jq -r '.[0].part')"
check "...and the benchmarks" "benchmarks" "$(out_of gates | jq -r '.[0].name')"
check "...and the coverage job merges, with no gate scripts job to carry it" "true" "$(out_of coverage_job)"

# The coverage merge rides on the gate scripts job when the run has one and no analyzer shard (plan_cache.sh).
saved_gates="$gates_json"
gates_json='[{"set":"push","when":"code","name":"unit 2/4","run":"x","part":"unit-2"},{"set":"push","when":"scripts","name":"gate scripts","run":"x","part":"checks"}]'
out="$(plan record)"
check "beside the gate scripts job, no coverage job" "false" "$(out_of coverage_job)"
check "...the gate scripts job merges once the unit shards end" '["unit 2/4"]' "$(out_of gates | jq -c '.[] | select(.part == "checks") | .coverage_after')"
gates_json='[{"set":"push","when":"code","name":"unit 2/4","run":"x","part":"unit-2"},{"set":"push","when":"scripts","name":"gate scripts","run":"x","part":"checks"},{"set":"push","when":"code","name":"analyzers 1/6","run":"x","part":"analyzers-1"}]'
out="$(plan record)"
check "beside an analyzer shard, the coverage job as before" "true" "$(out_of coverage_job)"
check "...and the gate scripts job merges nothing" "null" "$(out_of gates | jq -c '.[] | select(.part == "checks") | .coverage_after')"
gates_json="$saved_gates"
check "...and builds unit-2's projects once" "$(grep -c . <<<"$shard2")" "$(out_of build | wc -w | tr -d ' ')"

# The coverage of one suite cannot be had: that suite is run, and its shard with it.
rm -f "$FAKE/$(printf '%s' "repos/o/r/actions/artifacts/31/zip" | tr -c 'A-Za-z0-9\n' '_')"
( cd "$tmp/cov" && rm -f "$tmp/testcov.zip" && zip -q "$tmp/testcov.zip" $(ls | tail -n +2) )
reply_file "repos/o/r/actions/artifacts/31/zip" "$tmp/testcov.zip"
out="$(plan skip)"
check "a skipped suite whose coverage did not come back is run (its shard starts)" "unit-2" "$(out_of unit_gates | jq -r '.[0].part // empty')"
check "...and builds exactly that one suite" "1" "$(out_of build | wc -w | tr -d ' ')"
check "...the hits it hands the shard name every other suite" "$(($(grep -c . <<<"$shard2") - 1))" "$(out_of hits >/dev/null; sed -n '/^hits<</,/^RASK_CACHE_HITS_END$/p' "$tmp/runner/output" | grep -c "	900	")"
rm -rf "$repo/artifacts/coverage-cached"

( cd "$tmp/cov" && rm -f "$tmp/testcov.zip" && zip -q "$tmp/testcov.zip" ./*.json )
reply_file "repos/o/r/actions/artifacts/31/zip" "$tmp/testcov.zip"

# main, a different tree: a suite whose inputs the change reaches runs; the others are skipped. A source file of the
# suite's own, not its .csproj: a suite that reads every project file (Rask.Cli.Tests, RaskTestReads) is reached by that.
echo "// a change" >>"$repo/$(cd "$repo" && git ls-files "$(dirname "$first")/*.cs" | head -1)"
g "$repo" commit -qam "touch one test project"
out="$(plan skip)"
check "main with a different tree runs the suite whose inputs changed" "1" "$(out_of build | wc -w | tr -d ' ')"
check "...that one" "$first" "$(out_of build)"
check "...and the benchmarks, a whole-tree gate" "benchmarks" "$(out_of gates | jq -r '.[0].name // empty')"
g "$repo" reset -q --hard HEAD~1
rm -rf "$repo/artifacts/coverage-cached"

# The daily full run and a [no-cache] commit: everything, markers or not.
(cd "$repo" && WORKFLOW=full EVENT=schedule REF=refs/heads/main python3 scripts/lib/test_cache.py policy | cut -f1) >"$tmp/policy"
out="$(plan "$(cat "$tmp/policy")")"
check "the daily full run starts unit-2 although every suite passed" "unit-2" "$(out_of unit_gates | jq -r '.[0].part // empty')"
check "...and the benchmarks" "benchmarks" "$(out_of gates | jq -r '.[0].name // empty')"
check "...and skips no coverage" "true" "$(out_of coverage)"
rm -rf "$repo/artifacts/coverage-cached"

# Markers written by a pull request (a fork's) count for nothing.
while IFS=$'\t' read -r p kk; do marker "$kk" 901 refs/pull/9/merge; done <<<"$unit_keys"
marker "$bench_key" 901 refs/pull/9/merge
out="$(plan skip)"
check "a pull request's markers skip nothing" "unit-2" "$(out_of unit_gates | jq -r '.[0].part // empty')"
check "...not even a whole-tree gate" "benchmarks" "$(out_of gates | jq -r '.[0].name // empty')"
rm -rf "$repo/artifacts/coverage-cached"

# The coverage gate: skipped only on a tree that passed it.
cov_key="$(cd "$repo" && PATH="$tmp/bin:$PATH" python3 scripts/lib/test_cache.py tree . --kind coverage --flavour 'merge --check')"
marker "$cov_key" 902 refs/heads/ci/train-1
out="$(plan skip)"
check "coverage is skipped on a tree that passed it" "false" "$(out_of coverage)"
echo "// a change" >>"$repo/$first"
out="$(plan skip)"
check "...and runs on any other tree" "true" "$(out_of coverage)"
g "$repo" checkout -q -- "$first"
rm -rf "$repo/artifacts/coverage-cached"

# ---------------------------------------------------------------------------------------------------
echo "==> build once: one pack per run, used only when it is this checkout's own build"
ub="$tmp/ub"
cp -R "$fx" "$ub"
g "$ub" checkout -q -- .
printf 'bin/\nobj/\n' >"$ub/.gitignore"
g "$ub" add -A && g "$ub" commit -qm ignore
mkdir -p "$ub/tests/A.Tests/bin/Release/net11.0" "$ub/tests/A.Tests/obj" "$ub/src/Lib/bin/Release/net11.0"
echo "dll" >"$ub/tests/A.Tests/bin/Release/net11.0/A.Tests.dll"
echo "assets" >"$ub/tests/A.Tests/obj/project.assets.json"
echo "lib" >"$ub/src/Lib/bin/Release/net11.0/Lib.dll"
bkey="$(printf '%s\n' $A | python3 "$lib/unit_build.py" key "$ub" coverage=1)"
holds "the build job packs what the build wrote" sh -c "printf '%s\n' $A | python3 '$lib/unit_build.py' pack '$ub' coverage=1 '$tmp/pack/unit-build.tar.zst' '$bkey'"
check "...and its key does not move for what the build wrote (ignored files)" "$bkey" "$(printf '%s\n' $A | python3 "$lib/unit_build.py" key "$ub" coverage=1)"
shard_ub="$tmp/ub-shard"
rm -rf "$shard_ub" && cp -R "$ub" "$shard_ub" && g "$shard_ub" clean -qfdX
holds "a shard on the same checkout takes it" sh -c "printf '%s\n' $A | python3 '$lib/unit_build.py' restore '$shard_ub' coverage=1 '$tmp/pack/unit-build.tar.zst'"
check "...and has the compiled outputs, byte for byte" "dll" "$(cat "$shard_ub/tests/A.Tests/bin/Release/net11.0/A.Tests.dll")"
g "$shard_ub" clean -qfdX
echo 'class L { int changed; }' >"$shard_ub/src/Lib/L.cs"
fails "a pack built from other inputs is refused" sh -c "printf '%s\n' $A | python3 '$lib/unit_build.py' restore '$shard_ub' coverage=1 '$tmp/pack/unit-build.tar.zst'"
check "...and nothing of it lands in the checkout" "" "$(ls "$shard_ub/tests/A.Tests/bin" 2>/dev/null)"
g "$shard_ub" checkout -q -- .
fails "a pack without a project the shard needs is refused" sh -c "printf '%s\n' $A $O | python3 '$lib/unit_build.py' restore '$shard_ub' coverage=1 '$tmp/pack/unit-build.tar.zst'"
fails "a pack built with other properties is refused" sh -c "printf '%s\n' $A | python3 '$lib/unit_build.py' restore '$shard_ub' coverage=0 '$tmp/pack/unit-build.tar.zst'"
fails "a pack under another SDK is refused" sh -c "printf '%s\n' $A | RASK_CACHE_SDK=11.0.101 python3 '$lib/unit_build.py' restore '$shard_ub' coverage=1 '$tmp/pack/unit-build.tar.zst'"
# A pack whose files are not its manifest's: unpacked, one output changed, packed again with the same manifest.
mkdir -p "$tmp/tamper" && ( cd "$tmp/tamper" && zstd -d --long=30 -q -c "$tmp/pack/unit-build.tar.zst" | tar -x -f - )
echo "not the dll the build wrote" >"$tmp/tamper/tests/A.Tests/bin/Release/net11.0/A.Tests.dll"
( cd "$tmp/tamper" && tar -c -f - .rask-build tests src | zstd -q -o "$tmp/pack/tampered.tar.zst" )
fails "a pack whose file is not the one the build wrote is refused" sh -c "printf '%s\n' $A | python3 '$lib/unit_build.py' restore '$shard_ub' coverage=1 '$tmp/pack/tampered.tar.zst'"
echo "extra" >"$tmp/tamper/tests/A.Tests/bin/Release/net11.0/extra.dll"
cp "$ub/tests/A.Tests/bin/Release/net11.0/A.Tests.dll" "$tmp/tamper/tests/A.Tests/bin/Release/net11.0/A.Tests.dll"
( cd "$tmp/tamper" && tar -c -f - .rask-build tests src | zstd -q -o "$tmp/pack/extra.tar.zst" )
fails "a pack with a file its manifest does not list is refused" sh -c "printf '%s\n' $A | python3 '$lib/unit_build.py' restore '$shard_ub' coverage=1 '$tmp/pack/extra.tar.zst'"
fails "no pack at all: the shard builds" sh -c "printf '%s\n' $A | python3 '$lib/unit_build.py' restore '$shard_ub' coverage=1 '$tmp/pack/none.tar.zst'"
# A Debug build (the devtools family's) is a build too: its pack is taken, not refused for want of a Release dll.
ubd="$tmp/ub-debug"
rm -rf "$ubd" && cp -R "$ub" "$ubd" && g "$ubd" clean -qfdX
mkdir -p "$ubd/tests/A.Tests/bin/Debug/net11.0" "$ubd/tests/A.Tests/obj"
echo "debug dll" >"$ubd/tests/A.Tests/bin/Debug/net11.0/A.Tests.dll"
echo "assets" >"$ubd/tests/A.Tests/obj/project.assets.json"
dkey="$(printf '%s\n' $A | python3 "$lib/unit_build.py" key "$ubd" debug)"
holds "a Debug build packs" sh -c "printf '%s\n' $A | python3 '$lib/unit_build.py' pack '$ubd' debug '$tmp/pack/debug.tar.zst' '$dkey'"
g "$ubd" clean -qfdX
holds "...and a gate on the same checkout takes it" sh -c "printf '%s\n' $A | python3 '$lib/unit_build.py' restore '$ubd' debug '$tmp/pack/debug.tar.zst'"
check "...with its Debug outputs" "debug dll" "$(cat "$ubd/tests/A.Tests/bin/Debug/net11.0/A.Tests.dll" 2>/dev/null)"
# A build key is a COMPILE's inputs (owner, 2026-12-18): no workflow, hook or gate script but the scripts that build.
mkdir -p "$ub/.github/workflows" "$ub/scripts/lib" "$ub/.githooks"
echo "on: push" >"$ub/.github/workflows/ci.yml"
echo "echo build" >"$ub/scripts/run-build.sh"
echo "echo other" >"$ub/scripts/lib/other.sh"
echo "exit 0" >"$ub/.githooks/pre-commit"
g "$ub" add -A && g "$ub" commit -qm "ci files"
ckey() { printf '%s\n' $A | RASK_BUILD_WITH="scripts/run-build.sh" python3 "$lib/unit_build.py" key "$ub" coverage=1; }
ck0="$(ckey)"
echo "on: [push, pull_request]" >"$ub/.github/workflows/ci.yml"
check "a change to a workflow does not move a build key" "$ck0" "$(ckey)"
echo "echo changed" >"$ub/scripts/lib/other.sh"
check "...nor one to a gate script that does not build" "$ck0" "$(ckey)"
echo "exit 1" >"$ub/.githooks/pre-commit"
check "...nor one to a git hook" "$ck0" "$(ckey)"
echo "echo build -p:Other=true" >"$ub/scripts/run-build.sh"
ck1="$(ckey)"
[ "$ck1" != "$ck0" ] && check "the script that builds (RASK_BUILD_WITH) moves it" "moved" "moved" \
  || check "the script that builds (RASK_BUILD_WITH) moves it" "moved" "same"
echo 'class L { int changedForKey; }' >"$ub/src/Lib/L.cs"
[ "$(ckey)" != "$ck1" ] && check "...and so does a source the projects compile" "moved" "moved" \
  || check "...and so does a source the projects compile" "moved" "same"
fails "a build script the tree does not hold is refused, not ignored" sh -c "printf '%s\n' $A | RASK_BUILD_WITH=scripts/none.sh python3 '$lib/unit_build.py' key '$ub' coverage=1"
g "$ub" checkout -q -- . && g "$ub" reset -q --hard HEAD~1
# Across runs: the pack of a run whose build inputs are the same is the same pack.
cp -R "$ub" "$tmp/ub-later" && g "$tmp/ub-later" clean -qfdX
holds "a later run on identical inputs takes an earlier run's pack" sh -c "printf '%s\n' $A | python3 '$lib/unit_build.py' restore '$tmp/ub-later' coverage=1 '$tmp/pack/unit-build.tar.zst'"
# What git ignores but the build did not write (a site the gate downloaded first) is never packed.
holds "a pack leaves out RASK_BUILD_PACK_EXCLUDE" sh -c "printf '%s\n' $A | RASK_BUILD_PACK_EXCLUDE='src/Lib/bin/ other/' python3 '$lib/unit_build.py' pack '$ub' coverage=1 '$tmp/pack/excluded.tar.zst' '$bkey'"
check "...so it holds none of those files" "0" "$(zstd -d --long=30 -q -c "$tmp/pack/excluded.tar.zst" | tar -t -f - | grep -c '^src/Lib/bin/' || true)"
rm -rf "$tmp/ub-excl" && cp -R "$ub" "$tmp/ub-excl" && g "$tmp/ub-excl" clean -qfdX
holds "...and a shard still takes it, verified" sh -c "printf '%s\n' $A | python3 '$lib/unit_build.py' restore '$tmp/ub-excl' coverage=1 '$tmp/pack/excluded.tar.zst'"
# The shard compiles nothing with a verified pack: the fake dotnet records every build it is asked for.
out="$(cd "$repo" && printf '%s\n' "$shard2" > "$tmp/prebuilt-list" && : >"$FAKE_TESTED" && \
  for p in $shard2; do d="$repo/$(dirname "$p")/bin/Release/net11.0"; mkdir -p "$d"; : >"$d/$(basename "$p" .csproj).dll"; done && \
  env PATH="$tmp/bin:$PATH" RASK_UNIT_PART=unit-2 RASK_GATE_REUSE=0 RASK_PREBUILT=1 RASK_PREBUILT_PROJECTS="$shard2" \
    scripts/run-unit-local.sh --lane-slots 2 2>&1)"
holds "a unit shard with a verified pack compiles nothing" grep -q "Build: none — the run's build job compiled these" <<<"$out"
fails "...no dotnet build at all" grep -q '==> Build (Release' <<<"$out"
out="$(cd "$repo" && env PATH="$tmp/bin:$PATH" RASK_UNIT_PART=unit-2 RASK_GATE_REUSE=0 RASK_PREBUILT=1 RASK_PREBUILT_PROJECTS="$first" \
    scripts/run-unit-local.sh --lane-slots 2 2>&1)"
holds "a pack that lacks one of the shard's projects: the shard builds them itself" grep -q '==> Build (Release; affected projects only' <<<"$out"
( cd "$repo" && git clean -qfdX -- tests >/dev/null 2>&1 || true )

# ---------------------------------------------------------------------------------------------------
echo "==> a release on a verified commit runs no test"
vsha="2222222222222222222222222222222222222222"
rm -rf "$FAKE" && mkdir -p "$FAKE"
verified() { rm -f "$tmp/vout"; GITHUB_OUTPUT="$tmp/vout" ghp "$lib/verified_by.sh" "$vsha" >/dev/null; sed -n "s/^$1=//p" "$tmp/vout"; }
check "a commit no run passed: every gate runs" "" "$(verified push_run)$(verified all_run)"
reply "repos/o/r/actions/workflows/ci.yml/runs?head_sha=$vsha&status=success&per_page=50" \
  '{"workflow_runs":[{"id":5,"head_branch":"ci/topic","event":"push","conclusion":"success","display_title":"feat: x"}]}'
check "a car's run (the fast lane) proves nothing" "" "$(verified push_run)"
reply "repos/o/r/actions/workflows/ci.yml/runs?head_sha=$vsha&status=success&per_page=50" \
  '{"workflow_runs":[{"id":6,"head_branch":"ci/train-9","event":"push","conclusion":"success","display_title":"chore: train"}]}'
check "a train's green run proves the push set" "6" "$(verified push_run)"
check "...not the release-only gates, which it never ran" "" "$(verified all_run)"
reply "repos/o/r/actions/workflows/ci.yml/runs?head_sha=$vsha&status=success&per_page=50" \
  '{"workflow_runs":[{"id":7,"head_branch":"ci/release/1.2","event":"push","conclusion":"success","display_title":"chore: release"}]}'
check "a release rehearsal of the commit proves every gate" "7" "$(verified all_run)"
reply "repos/o/r/actions/workflows/ci.yml/runs?head_sha=$vsha&status=success&per_page=50" \
  "{\"workflow_runs\":[{\"id\":8,\"head_branch\":\"main\",\"event\":\"workflow_dispatch\",\"conclusion\":\"success\",\"display_title\":\"main verdict $vsha\"}]}"
check "main's verdict dispatch proves the push set" "8" "$(verified push_run)"
holds "release.yml runs no gate at all when every one passed" \
  grep -q "if: needs.verified.outputs.all_run == ''" "$root/.github/workflows/release.yml"
holds "...only the release-only ones when the push set did" \
  grep -q "set: \${{ needs.verified.outputs.push_run != '' && 'release' || 'all' }}" "$root/.github/workflows/release.yml"
holds "...and compiles once, for the version, saying why" grep -q 'no test runs against this build' "$root/.github/workflows/release.yml"

# ---------------------------------------------------------------------------------------------------
echo "==> a nightly never packs or pushes a commit twice"
feed="$tmp/feed"
proj="$tmp/projects"
mkdir -p "$proj/Rask.A" "$proj/Rask.B"
echo '<Project/>' >"$proj/Rask.A/Rask.A.csproj"
echo '<Project/>' >"$proj/Rask.B/Rask.B.csproj"
nsha="3333333333333333333333333333333333333333"
serve() {  # <id> <version> <commit> [depends id]
  local id="$1" v="$2" c="$3" lower
  lower="$(tr 'A-Z' 'a-z' <<<"$id")"
  mkdir -p "$feed/$lower/$v" "$tmp/nuspec/$lower"
  local deps=""
  [ -z "${4:-}" ] || deps="<dependencies><dependency id=\"$4\" version=\"[$v]\" /></dependencies>"
  printf '<?xml version="1.0"?><package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><id>%s</id><version>%s</version><repository type="git" commit="%s" />%s</metadata></package>' \
    "$id" "$v" "$c" "$deps" >"$feed/$lower/$v/$lower.nuspec"
  cp "$feed/$lower/$v/$lower.nuspec" "$tmp/nuspec/$lower/$lower.nuspec"
  ( cd "$tmp/nuspec/$lower" && rm -f "$feed/$lower/$v/$lower.$v.nupkg" && zip -q "$feed/$lower/$v/$lower.$v.nupkg" "$lower.nuspec" )
  printf '{"versions":["%s"]}' "$v" >"$feed/$lower/index.json"
}
fetch() { rm -rf "$tmp/nupkgs"; python3 "$lib/publish_packages.py" fetch "$tmp/nupkgs" --projects "$proj" --version 0.30.0-alpha.0.7 \
  --commit "$nsha" --index "file://$feed/{id}/index.json"; }
serve Rask.A 0.30.0-alpha.0.7 "$nsha"
fails "one package of the set not served yet: it is packed and pushed" fetch
serve Rask.B 0.30.0-alpha.0.7 "$nsha" Rask.A
holds "every package served, from this very commit: nothing is packed or pushed again" fetch
check "...the set is taken from the feed for the rolling release" "2" "$(ls "$tmp/nupkgs" | grep -c '\.nupkg$')"
serve Rask.B 0.30.0-alpha.0.7 "4444444444444444444444444444444444444444" Rask.A
fails "a package of the version served from another commit: packed (and the push refuses it, loudly)" fetch
holds "nightly.yml packs only when the feed does not already serve the commit" \
  grep -q "if: steps.already.outputs.done != 'true'" "$root/.github/workflows/nightly.yml"
holds "...and pushes only then" \
  grep -q "if: needs.prepare.outputs.go == 'true' && needs.prepare.outputs.already != 'true'" "$root/.github/workflows/nightly.yml"

# ---------------------------------------------------------------------------------------------------
echo "==> the wiring"
holds "mark-passed is what scripts/lib/mark_passed_action.py writes" python3 "$lib/mark_passed_action.py" --check
most="$(rask_format_deal "$root/scripts/lib/unit-shards.txt" "$root/Rask.slnx" \
  | awk -F'\t' '$3 ~ /\.Tests\/[^\/]+\.csproj$/ && $3 !~ /\.E2E\.Tests\// { n[$1]++ } END { m = 0; for (k in n) if (n[k] > m) m = n[k]; print m }')"
steps="$(grep -c 'uses: actions/cache/save@' "$root/.github/actions/mark-passed/action.yml")"
checked=$((checked + 1))
if [ "$steps" -gt "$most" ]; then printf '  ok   %s\n' "mark-passed saves more markers ($steps) than the largest unit shard has suites ($most)"
else printf '  FAIL %s\n' "mark-passed saves $steps markers, the largest unit shard has $most suites: raise STEPS" >&2; failures=$((failures + 1)); fi
holds "a pass's coverage is uploaded before its marker is saved" \
  awk '/name: The passed suites. coverage/ { c = NR } /name: Mark what passed/ { m = NR } END { exit !(c && m && c < m) }' "$root/.github/workflows/gates.yml"
holds "a whole gate is marked only on success" grep -q "name: Record the pass" "$root/.github/workflows/gates.yml"
holds "the daily full run asks the gates as \`full\` (the policy that never skips)" grep -q '^name: full$' "$root/.github/workflows/full.yml"
holds "main says when a train verified the commit" grep -q 'what="train run $run"' "$root/.github/workflows/gates.yml"

echo
if [ "$failures" -gt 0 ]; then
  echo "test-cache: $failures of $checked checks FAILED." >&2
  exit 1
fi
echo "test-cache: all $checked passed."
