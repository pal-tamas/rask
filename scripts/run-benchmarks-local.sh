#!/usr/bin/env bash
# Local benchmark gates — did this change move the wire bytes, or start retaining sessions?
#
# Wire-bytes-per-update for a fixed set of scenarios is noise-free (no timing: every render emits the
# same payload shape with one small value differing), so the numbers are compared byte-for-byte against
# the committed baselines and a regression fails the run. TWO baselines are gated, and both matter:
#
#   tests/Rask.Benchmarks/Baselines/payload-bytes.csv                  (standalone codec)
#   tests/Rask.Benchmarks.VsBlazor/Baselines/vs-blazor-payload-bytes.csv  (head-to-head)
#
# CI runs this on every push (the `benchmarks` gate in .github/workflows/gates.yml); no hook does.
# Everything here is a count of bytes, so a shared runner gives the answer a quiet machine would. Run
# it by hand only to reproduce a red job.
#
# Usage:  scripts/run-benchmarks-local.sh
# Skip:   RASK_SKIP_BENCHMARKS=1
set -euo pipefail

if [ "${RASK_SKIP_BENCHMARKS:-}" = "1" ]; then
  echo "run-benchmarks-local: RASK_SKIP_BENCHMARKS=1 — skipping."
  exit 0
fi

root="$(git rev-parse --show-toplevel)"
# shellcheck source=lib/dotnet-env.sh
. "$root/scripts/lib/dotnet-env.sh"
cd "$root"

standalone="tests/Rask.Benchmarks/Rask.Benchmarks.csproj"
vsblazor="tests/Rask.Benchmarks.VsBlazor/Rask.Benchmarks.VsBlazor.csproj"

# The built binaries, invoked directly instead of through `dotnet run --no-build --project`. Six of
# those ran in this gate, and each one re-evaluates the project — restore check, target graph, output
# resolution — to work out a path this script already knows. The apps do not care where they are
# started from: every baseline and every artifact they read is resolved from AppContext.BaseDirectory,
# never from the working directory, so losing `dotnet run`'s cwd changes nothing they can observe.
#
# Asserted rather than assumed, below, because a wrong path here would turn into "command not found"
# and, on the `|| status=1` lines, read exactly like a benchmark regression.
standalone_bin="tests/Rask.Benchmarks/bin/Release/net11.0/Rask.Benchmarks"
vsblazor_bin="tests/Rask.Benchmarks.VsBlazor/bin/Release/net11.0/Rask.Benchmarks.VsBlazor"

# BUILD FIRST, and never --no-build on its own. `--check` reads the baseline from
# AppContext.BaseDirectory — the copy under bin/ — not from the source tree. Editing the CSV and
# re-running with --no-build compares against the STALE copy and reports the old failure, which reads
# exactly like the fix not working. Verified the confusing way, while refreshing these baselines.
#
# THE BUILD CACHE (scripts/lib/build_cache.sh, family `bench`): with RASK_PREBUILT=1 an earlier run's build of these very
# inputs is in place, verified file by file against this checkout, baselines under bin/ included; the gate that built
# shares what it wrote (RASK_BUILD_PACK) before anything below runs.
echo "==> Building the benchmark projects (Release)"
if [ "${RASK_PREBUILT:-}" = "1" ]; then
  echo "    (none — an earlier run built these very inputs: scripts/lib/build_cache.sh, verified)"
else
  dotnet build "$standalone" -c Release -p:RunAnalyzers=false -p:MinVerSkip=true
  dotnet build "$vsblazor" -c Release -p:RunAnalyzers=false -p:MinVerSkip=true
  # The client bundles the bundle-size gate below measures, rebuilt in Release (why the stamp goes: at that gate), so
  # the shared build holds them too.
  rm -rf src/Rask.Wasm/Browser/rask.wasm.js src/Rask.Wasm/Browser/rask-hooks.js src/Rask.Wasm/Browser/rask-hooks
  rm -f src/Rask.Wasm/obj/Release/net11.0-browser/rask-bundles/rask.wasm.stamp
  dotnet build src/Rask.Server/Rask.Server.csproj -c Release -p:RunAnalyzers=false -p:MinVerSkip=true >/dev/null
  dotnet build src/Rask.Wasm/Rask.Wasm.csproj -c Release -p:RunAnalyzers=false -p:MinVerSkip=true >/dev/null
  if [ -n "${RASK_BUILD_PACK:-}" ]; then
    echo "==> Sharing the build (scripts/lib/build_cache.sh pack)"
    "$root/scripts/lib/build_cache.sh" pack "$RASK_BUILD_PACK" || echo "    (not shared: a later run builds these again)"
  fi
fi

for bin in "$standalone_bin" "$vsblazor_bin"; do
  if [ ! -x "$bin" ]; then
    echo "run-benchmarks-local: built, but '$bin' is not there." >&2
    echo "            The gate invokes the benchmark binaries directly. If the TFM or the assembly" >&2
    echo "            name moved, fix the path at the top of this script — do not fall back to" >&2
    echo "            'dotnet run', which would hide the drift behind a slower green run." >&2
    exit 1
  fi
done

# Both gates run even when the first one fails, and that is the whole point of the `||` bookkeeping
# rather than plain `set -e`. The CI job they came from ran them as two steps, so a fail-fast on the
# first left the second UNRUN — which is how the vs-Blazor baseline stayed broken while the standalone
# one was being fixed, and how the fix looked complete when it was half of one (#921).
status=0

echo
echo "==> Payload-bytes gate (standalone codec)"
"$standalone_bin" payload-bytes --check || status=1

echo
echo "==> Payload-bytes gate (vs Blazor)"
"$vsblazor_bin" payload-bytes --check || status=1

# The client runtimes every visitor downloads. Measured in RELEASE, because the Debug bundles are
# unminified and a comment would move the number — and built here rather than assumed present, since
# rask.wasm.js is written into a SOURCE directory that a Debug build overwrites with an unminified
# file three times the size. Measuring that would report a spectacular regression that does not exist.
echo
echo "==> Client bundle-size gate (rask.js, rask.wasm.js, rask-hooks.js, the component scripts)"

# DELETE the WASM bundle before rebuilding it, and not out of caution. Browser/rask.wasm.js is a
# SOURCE-directory output shared by both configurations, while the target's up-to-date stamp lives
# under obj/<config>/. So: build Release (stamp fresh, minified file written) -> anything builds Debug
# (file overwritten, unminified, three times the size) -> build Release again and MSBuild skips it,
# because its own stamp still looks current. The file measured is then the Debug one.
#
# That is not hypothetical: this gate's first run after a browser E2E gate reported rask.wasm.js at
# 160,881 bytes against an 86,174 baseline — a 74 KB regression that did not exist, because the E2E
# gate had built Debug in between.
#
# It is the STAMP that has to go, not the bundle. _RaskBundleClientJs declares its Outputs as
# obj/<config>/rask-bundles/rask.wasm.stamp — the .js is not listed — so deleting the bundle is
# invisible to MSBuild and the target still skips. Deleting the bundle as well is belt and braces: it
# turns a silently-skipped rebuild into a missing file the report refuses by name.
#
# The rebuild itself is in the build step above, before the build is shared: with RASK_PREBUILT=1 (the build cache) the
# three bundles are the ones an earlier run's Release build of these very inputs wrote, restored and verified file by
# file, and nothing in the job built Debug over them. Rebuilding them here recompiled Rask.Server, Rask.Wasm and
# everything under them (the restored outputs are older than this checkout's sources), 214 s of every warm run.
"$standalone_bin" client-bundle-size --check || status=1

# The live-session capacity reports, smoke-sized. They answer "how many sessions fit in a box", they
# are documented in https://rask.sh/docs/guides/scaling/ as the way to size a host — and until
# now NOTHING ran them. The nightly job that did was deleted when GitHub was cut back to publishing,
# and the two of them then died on startup for four days, unnoticed, because a host service AddRask
# had started to require was missing from the benchmark harness (#922).
#
# What that outage hid is the reason these are here rather than left as hand-run tools: every page
# served was retaining its whole live session — ~1.1 MB a time, for the life of the process. The
# session-churn smoke ASSERTS that residue, so the number a host actually pays is gated and not just
# printed. About four seconds for all three; the full reports stay hand-run. (session-load is the one
# with a real cost — left as a sweep its smoke was ~13s of every push, three pages of warmup-plus-
# measure for an answer nothing reads, so --smoke runs ONE page and skips the JIT throwaway.)
#
# Run SEPARATELY, each with its own `|| status=1`. Ganged into one `run:` block, the first one to
# abort left the rest UNRUN — which is precisely how session-churn's identical failure stayed
# invisible while session-footprint's was being looked at (#922), and how the vs-Blazor baseline
# stayed broken through the fix for the standalone one (#921).
echo
echo "==> Live-session capacity: session-footprint (smoke)"
"$standalone_bin" session-footprint --smoke || status=1

echo
echo "==> Live-session capacity: session-churn (smoke, asserts nothing survives teardown)"
"$standalone_bin" session-churn --smoke || status=1

echo
echo "==> Live-session capacity: session-load (smoke, real Kestrel + real sockets)"
"$standalone_bin" session-load --smoke \
  >/dev/null || status=1

# What a live update allocates, in bytes — the other thing a render-path change can make worse without
# moving a single byte on the wire. Deterministic like the byte gates, so it is gated the same way; the
# times BenchmarkDotNet reports are not, and are in no gate.
#
# Tiered compilation and tiered PGO are OFF for this one process, and that is what makes the count
# exact. With PGO on, the JIT re-compiles the hot methods from what it sampled while the measured window
# is already running, so the window straddles the tier-up and the same binary read 2,397 to 2,428 B from
# one run to the next (and 2,456 to 2,514 B on a busier day). PGO off alone reads 2,504 B — nearly
# always: on a loaded machine the background re-compile can still land inside the window, and 2 runs of
# 24 started together read 2,505 (24,624 bytes over, across 20,000 updates). With tiering off there is
# no second compile to land anywhere: 50,080,000 bytes for 20,000 updates, 2,504 B, 91 runs of 91.
# The variables are set HERE, on the measured process, so CI and a hand run of this script agree; run
# the binary yourself without them and expect the wandering number.
echo
echo "==> Allocation gate (a live update of the 20-row page, tiered compilation and PGO off)"
DOTNET_TieredCompilation=0 DOTNET_TieredPGO=0 "$standalone_bin" allocation-profile --check || status=1
# The same update in a started app, an app a process: with no language named, and with two.
DOTNET_TieredCompilation=0 DOTNET_TieredPGO=0 "$standalone_bin" allocation-profile --check host || status=1
DOTNET_TieredCompilation=0 DOTNET_TieredPGO=0 "$standalone_bin" allocation-profile --check languages || status=1

if [ "$status" -ne 0 ]; then
  cat >&2 <<'EOF'

  A benchmark gate failed. Read the section above that went red — they fail for different reasons.

  THE ALLOCATION GATE. A live update allocates more than Baselines/allocation-budget.csv allows.
  `-- allocation-profile 20` names the types responsible, as shares of those bytes; fix the code. Raise
  the budget only for a feature that has to cost something, in the same commit, saying what. The budget
  is the exact count with tiering off:
  `DOTNET_TieredCompilation=0 DOTNET_TieredPGO=0 <binary> allocation-profile --check`.

  A CAPACITY SMOKE. session-churn reports the bytes a disposed session leaves behind: anything above
  the budget means a session is outliving its own teardown, and the full report (`-- session-churn`)
  prints the per-batch curve. session-footprint and session-load only have to RUN; if one threw, the
  harness has lost a host service the framework now needs — fix the framework, not the harness, since
  whatever a bare container is missing an unusual host is missing too.

  A PAYLOAD-BYTES GATE. Two things it can mean, and they want opposite fixes:

  A RENDER OR DIFF CHANGE made the wire heavier. That is the regression this gate exists to catch —
  fix the code, do not touch the baseline.

  A SCENARIO'S OWN MARKUP changed, so the numbers legitimately moved. The gated diff bytes are NOT
  immune to that: AppendRowToList100's diff is an InsertSubtree whose value IS the new row's HTML, so
  editing a benchmark component lands in a gated number. Refresh the baseline in the same commit, and
  say why:

    dotnet build tests/Rask.Benchmarks/Rask.Benchmarks.csproj -c Release -p:RunAnalyzers=false -p:MinVerSkip=true
    dotnet run -c Release --project tests/Rask.Benchmarks --no-build -- payload-bytes \
      > tests/Rask.Benchmarks/Baselines/payload-bytes.csv

  Telling them apart: the vs-Blazor report also records BlazorBatchBytes. If Blazor's numbers moved by
  the same amount, the bytes came from markup both frameworks render, not from anything Rask encodes.
EOF
  exit 1
fi

echo
echo "==> Benchmark gates passed (both payload-bytes baselines, the allocation budget + the capacity smokes)."
