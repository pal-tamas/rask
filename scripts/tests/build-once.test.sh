#!/usr/bin/env bash
# gate-inputs: \.github/workflows/gates\.yml|Directory\.Build\.targets|scripts/lib/(plan_cache|unit_build|format-scope|analyzer-shards)
# A car's one build job and its fewer, bigger jobs (owner, 2026-12-10): changed-only analysis (run-unit-local.sh,
# RASK_ANALYZE=changed; Directory.Build.targets, RaskAnalyzeOnly), unit shard 0 tested by unit 2 on the fast lane,
# several unit shards in one job (unit-2+3+4), and the plan that joins them — over a copy of this tree with a fake
# `dotnet` that builds nothing and records what it was asked.
#
# Usage:  scripts/tests/build-once.test.sh   (run by scripts/run-unit-local.sh)
set -uo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
for name in "${!RASK_@}"; do unset "$name"; done
unset GH_TOKEN GITHUB_TOKEN GITHUB_OUTPUT
export GITHUB_STEP_SUMMARY=/dev/null
tmp="$(mktemp -d -t rask-build-once.XXXXXX)"
trap 'wait; rm -rf "$tmp" 2>/dev/null || { sleep 1; rm -rf "$tmp"; }' EXIT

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
fails() {
  checked=$((checked + 1))
  local name="$1"; shift
  if "$@" >/dev/null 2>&1; then printf '  FAIL %s (it succeeded)\n' "$name" >&2; failures=$((failures + 1)); else printf '  ok   %s\n' "$name"; fi
}
# No auto maintenance in the fixture: its first commit writes ~10,000 loose objects, and git then starts a detached
# `git maintenance run --auto` (repack, pack-refs, prune) that rewrites refs/ under the next commit or reset — "fatal:
# could not parse HEAD", one local run in ten, and an rm -rf of the fixture racing the repack.
g() { git -C "$1" -c user.name=t -c user.email=t@t -c commit.gpgsign=false -c core.hooksPath=/dev/null \
  -c maintenance.auto=false -c gc.auto=0 "${@:2}"; }

repo="$tmp/repo"
mkdir -p "$repo" "$tmp/bin"
( cd "$root" && git ls-files -z --cached --others --exclude-standard | tar -c -f - --null -T - 2>/dev/null ) | tar -x -f - -C "$repo"
g "$repo" init -q && g "$repo" add -A && g "$repo" commit -qm tree
base="$(g "$repo" rev-parse HEAD)"
# The fake dotnet: every call's arguments, one line each; the analysis list RaskAnalyzeOnly names, copied out.
cat >"$tmp/bin/dotnet" <<'FAKE'
#!/usr/bin/env bash
echo "$*" >>"$FAKE_CALLS"
for a in "$@"; do case "$a" in
  -p:RaskAnalyzeOnly=*) cp "${a#-p:RaskAnalyzeOnly=}" "$FAKE_CALLS.analyzed" ;;
  *.proj) [ "$1" != build ] || cat "$a" >>"$FAKE_CALLS.built" ;;
esac; done
case "$1" in --version) echo 11.0.100 ;; esac
exit 0
FAKE
chmod +x "$tmp/bin/dotnet"
export FAKE_CALLS="$tmp/calls"
car() {  # env... -> the car's build job over base..HEAD; prints its log
  : >"$FAKE_CALLS"; rm -f "$FAKE_CALLS.analyzed" "$FAKE_CALLS.built"
  ( cd "$repo" && env PATH="$tmp/bin:$PATH" RASK_UNIT_PART=prebuild RASK_ANALYZE=changed RASK_FORMAT_SCOPE=range \
      RASK_SCOPE_RANGE="$base..HEAD" RASK_GATE_REUSE=0 "$@" scripts/run-unit-local.sh --lane-slots 2 2>&1 )
}

echo "==> changed-only analysis: the analyzers on the projects the change touched, nothing else"
printf '\n// a change\n' >>"$repo/src/Rask.Jobs/$(cd "$repo/src/Rask.Jobs" && git ls-files '*.cs' | head -1)"
g "$repo" commit -qam "touch Rask.Jobs"
out="$(car RASK_PREBUILD_PROJECTS=tests/Rask.Jobs.Tests/Rask.Jobs.Tests.csproj)"
check "it analyses exactly the touched project" "Rask.Jobs" "$(cat "$FAKE_CALLS.analyzed" 2>/dev/null)"
holds "...and says so" grep -q 'analyzers on for the 1 project(s) the change touched only' <<<"$out"
holds "it builds the touched project" grep -q 'src/Rask.Jobs/Rask.Jobs.csproj' "$FAKE_CALLS.built"
holds "...beside the tests it was handed, in one build" grep -q 'tests/Rask.Jobs.Tests/Rask.Jobs.Tests.csproj' "$FAKE_CALLS.built"
holds "it formats the .cs file the change touched" grep -q '^format ' "$FAKE_CALLS"
holds "it runs no test" grep -q 'Tests: not in the prebuild part' <<<"$out"

echo '// another' >>"$repo/src/Rask.Jobs/$(cd "$repo/src/Rask.Jobs" && git ls-files '*.cs' | head -1)"
printf 'x' >>"$repo/README.md"
g "$repo" commit -qam "docs too"
car RASK_PREBUILD_PROJECTS= >/dev/null
check "a file in no project adds no project to analyse" "Rask.Jobs" "$(cat "$FAKE_CALLS.analyzed" 2>/dev/null)"

printf '\n' >>"$repo/.editorconfig"
g "$repo" commit -qam "rules"
out="$(car RASK_PREBUILD_PROJECTS=tests/Rask.Jobs.Tests/Rask.Jobs.Tests.csproj)"; status=$?
fails "a change to the rules is refused: every project needs its analyzers then" test "$status" = 0
holds "...and the refusal says the shards are the way" grep -q 'keeps the analyzer shards' <<<"$out"
fails "no change range at all is refused" sh -c "cd '$repo' && env PATH='$tmp/bin:$PATH' RASK_UNIT_PART=prebuild RASK_ANALYZE=changed RASK_PREBUILD_PROJECTS=x scripts/run-unit-local.sh --lane-slots 1"

echo "==> what a car reaches and nothing else of it compiles"
g "$repo" reset -q --hard "$base"
printf '\n// a change\n' >>"$repo/src/Rask.Core/$(cd "$repo/src/Rask.Core" && git ls-files '*.cs' | head -1)"
g "$repo" commit -qam "touch Rask.Core"
reached() {  # env... -> the reached part's log over base..HEAD
  : >"$FAKE_CALLS"; rm -f "$FAKE_CALLS.built"
  ( cd "$repo" && env PATH="$tmp/bin:$PATH" RASK_UNIT_PART=reached RASK_TEST_SCOPE=affected RASK_SCOPE_RANGE="$base..HEAD" \
      RASK_GATE_REUSE=0 "$@" scripts/run-unit-local.sh --lane-slots 2 2>&1 )
}
out="$(reached)"
holds "the WebAssembly fixture is compiled" grep -q 'tests/Rask.Wasm.Fixture.Wasm/Rask.Wasm.Fixture.Wasm.csproj' "$FAKE_CALLS.built"
holds "...with the analyzers off" grep -q -- '-p:RunAnalyzers=false' "$FAKE_CALLS"
fails "the project the change touched is the build job's" grep -q '"[^"]*/src/Rask.Core/Rask.Core.csproj"' "$FAKE_CALLS.built"
fails "a unit test project is its shard's" grep -q 'tests/Rask.Core.Tests/Rask.Core.Tests.csproj' "$FAKE_CALLS.built"
holds "it runs no test" grep -q 'reaches compiles (RASK_UNIT_PART=reached): no tests here' <<<"$out"
# Every solution project the change reaches is in a unit shard's build, the build job's or this one: none is left out.
missed="$(cd "$repo" && python3 - "$base" <<'PY'
import re, subprocess, sys
sys.path.insert(0, "scripts/lib")
from pathlib import Path
import affected_projects, reached_unbuilt
graph = affected_projects.Graph(Path(".").resolve())
changed = subprocess.run(["git", "diff", "--name-only", sys.argv[1] + "..HEAD"], capture_output=True, text=True, check=True).stdout.split()
solution = set(re.findall(r'Path="([^"]*\.csproj)"', Path("Rask.slnx").read_text()))
reached = sorted(graph.reach(changed) & solution)
units = [p for p in reached if re.search(r"\.Tests/[^/]+\.csproj$", p) and ".E2E.Tests/" not in p]
here = subprocess.run(["env", "RASK_UNIT_PLAN=1", "RASK_UNIT_PART=reached", "RASK_TEST_SCOPE=affected", f"RASK_SCOPE_RANGE={sys.argv[1]}..HEAD",
    "scripts/run-unit-local.sh", "--lane-slots", "1"], capture_output=True, text=True).stdout.split("no other job of this run compiles:")[1]
built = units + ["src/Rask.Core/Rask.Core.csproj"] + re.findall(r"\S+\.csproj", here)
print(" ".join(reached_unbuilt.unbuilt(graph, reached, built)) or f"none of {len(reached) > 10}")
PY
)"
check "every project the change reaches is compiled by some job" "none of True" "$missed"
g "$repo" reset -q --hard "$base"
printf '\n// a change\n' >>"$repo/tests/Rask.Core.Tests/$(cd "$repo/tests/Rask.Core.Tests" && git ls-files '*.cs' | head -1)"
g "$repo" commit -qam "touch a test"
out="$(reached RASK_UNIT_PLAN=1)"
fails "a change its unit shard compiles alone starts no such job" grep -qx 'plan: this part has work' <<<"$out"

echo "==> the build job hands on its pack before its formatter"
g "$repo" reset -q --hard "$base"
printf '\n// a change\n' >>"$repo/src/Rask.Jobs/$(cd "$repo/src/Rask.Jobs" && git ls-files '*.cs' | head -1)"
g "$repo" commit -qam "touch Rask.Jobs again"
out="$(car RASK_PREBUILD_PROJECTS=tests/Rask.Jobs.Tests/Rask.Jobs.Tests.csproj RASK_NO_FORMAT=1)"
holds "the build step builds" test -s "$FAKE_CALLS.built"
fails "...and formats nothing" grep -q '^format ' "$FAKE_CALLS"
holds "...saying the formatter comes later" grep -q 'in a later step of this job' <<<"$out"
out="$(car RASK_PREBUILD_PROJECTS=tests/Rask.Jobs.Tests/Rask.Jobs.Tests.csproj RASK_FORMAT_ONLY=1)"
fails "the formatter step builds nothing again" test -s "$FAKE_CALLS.built"
holds "...and formats the changed file" grep -q '^format .*src/Rask.Jobs/' "$FAKE_CALLS"

echo "==> a unit shard waits for the pack, not for the build job"
mkdir -p "$tmp/gh"
cat >"$tmp/bin/gh" <<'FAKE'
#!/usr/bin/env bash
url="$2"; jq_expr=""
for ((i = 1; i <= $#; i++)); do [ "${!i}" = --jq ] && { j=$((i + 1)); jq_expr="${!j}"; }; done
case "$url" in
  *"/artifacts"*) body="$(cat "$FAKE_GH/artifacts.json" 2>/dev/null || echo '{"artifacts":[]}')" ;;
  *"/jobs"*) body="$(cat "$FAKE_GH/jobs.json" 2>/dev/null || echo '{"jobs":[]}')" ;;
  *) body='{}' ;;
esac
if [ -n "$jq_expr" ]; then jq -r "$jq_expr" <<<"$body"; else echo "$body"; fi
FAKE
chmod +x "$tmp/bin/gh"
export FAKE_GH="$tmp/gh"
await() {  # -> "<status> <PREBUILT_RUN>"
  : >"$tmp/genv"
  ( env PATH="$tmp/bin:$PATH" GITHUB_REPOSITORY=o/r GITHUB_RUN_ID=500 GITHUB_ENV="$tmp/genv" RASK_AWAIT_POLL=0 RASK_AWAIT_MAX="${1:-30}" \
      "$root/scripts/lib/await_build.sh" >/dev/null 2>&1 )
  echo "$? $(sed -n 's/^PREBUILT_RUN=//p' "$tmp/genv")"
}
job() { echo "{\"jobs\":[{\"name\":\"gates / build + changed analyzers\",\"status\":\"$1\",\"conclusion\":${2:-null}}]}" >"$FAKE_GH/jobs.json"; }
echo '{"artifacts":[{"name":"unit-build","expired":false},{"name":"unit-build-from-500-a1","expired":false}]}' >"$FAKE_GH/artifacts.json"
job in_progress
check "the pack is ready: the shard takes this run's" "0 500" "$(await)"
echo '{"artifacts":[{"name":"unit-build-from-400-a1","expired":false},{"name":"unit-build-from-500-a2","expired":false}]}' >"$FAKE_GH/artifacts.json"
check "...the newest attempt's marker first" "0 500" "$(await)"
echo '{"artifacts":[{"name":"unit-build-from-400-a1","expired":false}]}' >"$FAKE_GH/artifacts.json"
check "a pack an earlier run built for the same inputs is taken from that run" "0 400" "$(await)"
echo '{"artifacts":[]}' >"$FAKE_GH/artifacts.json"
job completed '"failure"'
check "the build job failed: the shard stops (its log is the build's)" "1 " "$(await)"
job completed '"cancelled"'
check "the build job ended with no pack: the shard builds its own" "0 " "$(await)"
job in_progress
check "no pack before the deadline: the shard builds its own" "0 " "$(await 0)"

echo "==> half of a project's analyzers in a shard of its own"
g "$repo" reset -q --hard "$base"
shard() {  # K [env...] -> the analyzer shard K's whole-run build; its log
  local k="$1"; shift
  : >"$FAKE_CALLS"; rm -f "$FAKE_CALLS.built"
  ( cd "$repo" && env PATH="$tmp/bin:$PATH" RASK_UNIT_PART="analyzers-$k" RASK_GATE_REUSE=0 "$@" \
      scripts/run-unit-local.sh --lane-slots 2 2>&1 )
}
# With the test-result cache on, as in CI: the shard's key reads the deal as a pipe (ci run 48552792667 ended there).
out="$(shard 6 RASK_CACHE=record RASK_CACHE_DIR="$tmp/cache6")"; status=$?
check "shard 6 passes with the test-result cache on" "0" "$status"
[ "$status" = 0 ] || printf '%s\n' "$out" | tail -15 >&2
holds "shard 6 builds Rask.Site, the project it analyses half of" grep -q 'src/Rask.Site/Rask.Site.csproj' "$FAKE_CALLS.built"
holds "...with its own shard number, which Directory.Build.targets reads the half by" grep -q -- '-p:RaskAnalyzerShard=6' "$FAKE_CALLS"
fails "...and formats none of its files (shard 4, its home, does)" grep -q '^format .*src/Rask.Site/' "$FAKE_CALLS"
out="$(shard 4)"
holds "shard 4 builds it too" grep -q 'src/Rask.Site/Rask.Site.csproj' "$FAKE_CALLS.built"
targets="$root/Directory.Build.targets"
holds "the half shard keeps the packages its line names" grep -q "_RaskAnalyzerKeep Condition=" "$targets"
holds "...the home shard drops them" grep -q "'\^(\$(_RaskAnalyzerDrop))'" "$targets"
holds "...and only analyzer-only packages are ever taken out (never a source generator)" \
  grep -q "IsMatch('%(Filename)', '\$(_RaskAnalyzerOnlyPackages)')" "$targets"
holds "a shard named only by a half line is a known shard" grep -q 'RaskAnalyzerShard)(\[ \\t\]+\[A-Za-z\]' "$targets"

echo "==> unit shards on the fast lane"
plan() { ( cd "$repo" && env RASK_UNIT_PLAN=1 "$@" scripts/run-unit-local.sh --lane-slots 1 2>&1 | sed -n 's/^plan: test //p' ); }
: >"$tmp/no-splits.txt"
check "the train: unit shard 0's Rask.Data.Tests is no unit shard's" "" \
  "$(plan RASK_UNIT_PART=unit-2 RASK_UNIT_SPLITS="$tmp/no-splits.txt" | grep -x 'tests/Rask.Data.Tests/Rask.Data.Tests.csproj')"
second="$(awk '!/^#/ && NF >= 3 { print $2; exit }' "$repo/scripts/lib/unit-splits.txt")"
check "...but the shard of its second half builds it (scripts/lib/unit-splits.txt)" "tests/Rask.Data.Tests/Rask.Data.Tests.csproj" \
  "$(plan RASK_UNIT_PART="unit-$second" | grep -x 'tests/Rask.Data.Tests/Rask.Data.Tests.csproj')"
check "...and with both halves on one job it is one run of the whole" "tests/Rask.Data.Tests/Rask.Data.Tests.csproj" \
  "$(cd "$repo" && RASK_UNIT_PLAN=1 RASK_UNIT_PART="unit-$second" RASK_UNIT_ZERO_HOME="$second" scripts/run-unit-local.sh --lane-slots 1 2>&1 \
     | sed -n 's/^ *\(tests\/Rask\.Data\.Tests\/Rask\.Data\.Tests\.csproj\S*\)$/\1/p')"
check "a car whose build job analyses: unit shard 2 tests it (no analyzer shard runs there)" "tests/Rask.Data.Tests/Rask.Data.Tests.csproj" \
  "$(plan RASK_UNIT_PART=unit-2 RASK_UNIT_ZERO_HOME=2 | grep -x 'tests/Rask.Data.Tests/Rask.Data.Tests.csproj')"
joined="$(plan RASK_UNIT_PART=unit-2+3+4 | sort)"
apart="$( { plan RASK_UNIT_PART=unit-2; plan RASK_UNIT_PART=unit-3; plan RASK_UNIT_PART=unit-4; } | sort)"
check "unit-2+3+4 tests exactly what unit 2, 3 and 4 test apart" "$apart" "$joined"
for bad in unit-2+9 unit-2+ unit-2++3 unit-2+x; do
  fails "RASK_UNIT_PART=$bad is refused" sh -c "cd '$repo' && RASK_UNIT_PLAN=1 RASK_UNIT_PART=$bad scripts/run-unit-local.sh --lane-slots 1"
done

echo "==> the plan joins a car's light unit shards into one job"
gates='[{"name":"unit 1/4","part":"unit-1"},{"name":"unit 2/4","part":"unit-2"},{"name":"unit 3/4","part":"unit-3"},{"name":"unit 4/4","part":"unit-4","browser":true},{"name":"gate scripts","part":"checks"}]'
planned() {  # LANE MODE -> the unit_gates the plan writes, over base..HEAD
  rm -f "$tmp/out"
  ( cd "$repo" && env GATES="$gates" SITE_GATES='[]' MODE="$2" RANGE="$base..HEAD" COVERAGE=false CACHE=record LANE="$1" \
      ANALYZE=changed RASK_GATE_REUSE=0 GITHUB_OUTPUT="$tmp/out" scripts/lib/plan_cache.sh >"$tmp/plan.log" 2>&1 )
  sed -n 's/^unit_gates=//p' "$tmp/out" | jq -c '[.[] | .name + "=" + .part]'
}
g "$repo" reset -q --hard "$base"
# Two test projects of their own, in shards 3 and 4: two light suites.
for t in Rask.Auth.Tests Rask.Core.Tests; do
  printf '\n// a change\n' >>"$repo/tests/$t/$(cd "$repo/tests/$t" && git ls-files '*.cs' | head -1)"
done
g "$repo" commit -qam "touch two suites"
reached="$(planned fast scoped | jq -r '.[]')"
holds "a car reaching a few suites: the light shards run as one job" grep -qE '^unit [2-4](\+[2-4])+/4=unit-' <<<"$reached"
check "...and never two jobs for them" "1" "$(grep -c '^unit [2-4]' <<<"$reached")"
check "...which restores the browser cache if any shard in it does, not only the first (here unit 4/4)" "true" \
  "$(sed -n 's/^unit_gates=//p' "$tmp/out" | jq -r '[.[] | select(.part != "unit-1")][0].browser')"
[ "$(grep -c '^unit [2-4]' <<<"$reached")" = 1 ] || { echo "    the plan said:"; sed 's/^/      /' "$tmp/plan.log" | head -40; } >&2
check "a whole run keeps every shard apart" '["unit 1/4=unit-1","unit 2/4=unit-2","unit 3/4=unit-3","unit 4/4=unit-4"]' "$(planned fast full)"
check "the train keeps every shard apart" "0" "$(planned full scoped | jq -r '.[]' | grep -c '+' || true)"
built() { planned "$@" >/dev/null; sed -n 's/^build=//p' "$tmp/out"; }
check "a car has no one build: each unit shard builds its own, none waits (ci run 48540997924: 6.6 minutes)" "" "$(built fast scoped)"
holds "...and says so" grep -q 'each unit shard builds its own projects' "$tmp/plan.log"
check "nor has the train (train 20 waited 3.5 minutes for what unit 1 built in 140 s)" "" "$(built full scoped)"
holds "RASK_UNIT_BUILD_ONCE=1 brings the one build back" test -n "$(RASK_UNIT_BUILD_ONCE=1 built full scoped)"
printf '\n// a change\n' >>"$repo/src/Rask.Core/$(cd "$repo/src/Rask.Core" && git ls-files '*.cs' | head -1)"
g "$repo" commit -qam "touch Rask.Core"
check "a car reaching most of the tree keeps them apart (one job of 24 suites took 13.7 minutes)" "0" \
  "$(planned fast scoped | jq -r '.[]' | grep -c '+' || true)"

echo "==> the wiring"
holds "Directory.Build.targets turns the analyzers off for every project RaskAnalyzeOnly does not name" \
  grep -q "<RunAnalyzers Condition=\" '\$(_RaskAnalyzeOnlyMine)' != 'True' \">false</RunAnalyzers>" "$root/Directory.Build.targets"
holds "the plan drops the analyzer shards on a car, unless the rules changed" \
  grep -q 'startswith("analyzers-") | not' "$root/.github/workflows/gates.yml"
holds "...and keeps them when they did" grep -q 'the fast lane keeps the analyzer shards' "$root/.github/workflows/gates.yml"
holds "the build job analyses on a car" grep -q "RASK_ANALYZE: \${{ needs.plan.outputs.analyze }}" "$root/.github/workflows/gates.yml"
holds "...and runs for the analysis alone when no unit test is reached" \
  grep -q "if: needs.plan.outputs.build != '' || needs.plan.outputs.analyze == 'changed'" "$root/.github/workflows/gates.yml"
holds "a car runs the gate script tests its change reaches in the gate scripts job (analyzer shard 1 did)" \
  grep -q 'gates: gate scripts too' "$root/.github/workflows/gates.yml"
holds "the unit shards start with the plan, beside the build" grep -q "needs: plan   # not \`build\`" "$root/.github/workflows/gates.yml"
holds "...and wait for its pack" grep -q 'run: scripts/lib/await_build.sh' "$root/.github/workflows/gates.yml"
holds "...only when there is one build (not on a car)" \
  grep -q "PREBUILT_WAIT: \${{ needs.plan.outputs.build != '' && '1' || '' }}" "$root/.github/workflows/gates.yml"
holds "the build job hands on the pack before its formatter" \
  sh -c "awk '/name: Hand on the pack/ { h = NR } /name: changed files. formatter/ { f = NR } END { exit !(h && f && h < f) }' '$root/.github/workflows/gates.yml'"
holds "unit shard 5 tests unit shard 0's projects, never an analyzer shard" \
  grep -q "RASK_UNIT_ZERO_HOME: '5'" "$root/.github/workflows/gates.yml"
holds "...and the analyzer shards run no gate script tests" \
  grep -q "RASK_NO_CHECKS: \${{ startsWith(matrix.gate.part || '', 'analyzers-') && '1' || '' }}" "$root/.github/workflows/gates.yml"

echo
[ "$failures" = 0 ] && { echo "build-once: all $checked passed."; exit 0; }
echo "build-once: $failures of $checked failed." >&2
exit 1
