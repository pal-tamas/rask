#!/usr/bin/env python3
"""Per-project analyzer seconds out of a detailed MSBuild log, for dealing scripts/lib/analyzer-shards.txt.

An analyzer shard (scripts/run-unit-local.sh, RASK_UNIT_PART=analyzers-K) builds with -p:ReportAnalyzer=true
and a binary log, replays that log at detailed verbosity and pipes it here. The compiler prints
"Total analyzer execution time: N seconds." once per compilation (one per target framework), under the
project instance prefix ("12:3>") MSBuild gives every line of a parallel build; the line that starts an
instance names its project. Prints the projects slowest first, and their total.

Usage: analyzer_report.py <replayed detailed log>
"""

import re
import sys
from collections import defaultdict
from pathlib import Path

PREFIX = re.compile(r"^\s*(\d+(?::\d+)?)>")
# `1>Project "a.csproj" on node 1 (default targets).` and
# `1:15>Project "a.csproj" (1:15) is building "b.csproj" (1:16) on node 2 (Build target(s)).`
STARTS = re.compile(r'Project "([^"]+)" (?:\((?:\d+(?::\d+)?)\) is building "([^"]+)" \((\d+(?::\d+)?)\) )?on node')
TOTAL = re.compile(r"Total analyzer execution time: ([0-9.,]+) seconds")
# The source generators run in every build, analyzers on or off, so their seconds are a project's compile cost in
# the unit shards too: Rask.Data.Tests took 9.5 minutes to compile with the analyzers off (ci run 46632121276).
GENERATORS = re.compile(r"Total generator execution time: ([0-9.,]+) seconds")
# Under each total, -p:ReportAnalyzer=true prints a table: an assembly's row ("  12.3  41  Roslynator.CSharp.Analyzers,
# Version=…"), then its analyzers' rows ("     8.1  27     Roslynator.CSharp.Analysis.X (RCS1234)"). Summed over the
# build, they say WHICH analyzer a slow project pays for — what a re-deal cannot fix, a rule's cost can.
ROW = re.compile(r"^\s*(?:\d+(?::\d+)?>)?\s*(<?[0-9.,]+)\s+(<?[0-9]+)\s+(\S.*?)\s*$")


def main() -> int:
    projects: dict[str, str] = {}
    seconds: defaultdict[str, float] = defaultdict(float)
    generators: defaultdict[str, float] = defaultdict(float)
    assemblies: defaultdict[str, float] = defaultdict(float)
    analyzers: defaultdict[str, float] = defaultdict(float)
    table = ""  # the instance whose analyzer table is being read
    current = ""
    with Path(sys.argv[1]).open(encoding="utf-8", errors="replace") as log:
        for line in log:
            prefix = PREFIX.match(line)
            if prefix:
                current = prefix.group(1)
                start = STARTS.search(line)
                if start:
                    if start.group(2):
                        projects[start.group(3)] = start.group(2)
                    else:
                        projects.setdefault(current, start.group(1))
            if table and current == table:
                row = ROW.match(line)
                if row and not row.group(1).startswith("<"):
                    secs = float(row.group(1).replace(",", "."))
                    what = row.group(3)
                    if ", Version=" in what:
                        assemblies[what.split(",", 1)[0]] += secs
                    else:
                        analyzers[what] += secs
            generated = GENERATORS.search(line)
            if generated and current and float(generated.group(1).replace(",", ".")) > 0:
                generators[Path(projects.get(current, current)).stem] += float(generated.group(1).replace(",", "."))
            total = TOTAL.search(line)
            # A reference compiled with the analyzers off still reports a zero total: not this shard's.
            if total and current and float(total.group(1).replace(",", ".")) > 0:
                name = Path(projects.get(current, current)).stem
                seconds[name] += float(total.group(1).replace(",", "."))
                table = current
            elif total:
                table = ""

    if not seconds:
        print("    (no analyzer ran in this build)")
        return 0
    for name, secs in sorted(seconds.items(), key=lambda item: -item[1]):
        print(f"    {secs:8.1f}s  {name}")
    print(f"    {sum(seconds.values()):8.1f}s  in all, {len(seconds)} project(s)")
    if assemblies:
        print("    by analyzer package, summed over those projects:")
        for name, secs in sorted(assemblies.items(), key=lambda item: -item[1])[:8]:
            print(f"    {secs:8.1f}s  {name}")
        print("    the slowest analyzers:")
        for name, secs in sorted(analyzers.items(), key=lambda item: -item[1])[:15]:
            print(f"    {secs:8.1f}s  {name}")
    if generators:
        print("    source generator seconds (they run in every build, analyzers on or off):")
        for name, secs in sorted(generators.items(), key=lambda item: -item[1])[:12]:
            print(f"    {secs:8.1f}s  {name}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
