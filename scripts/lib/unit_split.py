#!/usr/bin/env python3
"""A unit test project run in two halves, on two unit shards (scripts/lib/unit-splits.txt).

A CPU-bound suite on a four-core runner takes as long as its tests' CPU time over four cores: Rask.Data.Tests alone
was 179 s of a unit shard (ci run 50684842489), and more xUnit threads made it slower (278 s at sixteen). Run in two
halves on two machines, it takes about half that. The second half is the classes unit-splits.txt names; the first is
every other class, so a new class runs without an edit there.

Each half is a test run of its own: its own result-cache key (`<project>.csproj#1` and `#2`, scripts/lib/test_cache.py),
its own coverage (coverage.py, branch by branch, so the halves union exactly), and its own count check, which is
xUnit's discovery count held as a SUM across the halves:

    check   the assembly's own listing (`<dll> -list full/json -preEnumerateTheories`: every test case, a theory's
            data rows each one, as the VSTest adapter discovers them) is split by the
            same rule the VSTest filter applies; the two halves' counts must add up to the listing's total, the
            total must equal the discovery count in this half's TRX, and this half's TRX must hold at least its
            half's count of results. A class unit-splits.txt names that the assembly no longer has fails the check:
            a stale list would quietly move its whole half into the other one.

    unit_split.py halves                                each split project's name and the shard of its second half
    unit_split.py filter  <project> <half>              the VSTest --filter of that half
    unit_split.py check   <project> <half> <results-dir> <dll, or a saved listing .json>

RASK_UNIT_SPLITS names another unit-splits.txt (the self-test's).
"""

from __future__ import annotations

import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from collections import defaultdict
from pathlib import Path

SPLITS = Path(os.environ.get("RASK_UNIT_SPLITS") or Path(__file__).resolve().parent / "unit-splits.txt")
NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
DISCOVERED = re.compile(r"Discovered:\s+(\S+)\s+\((\d+) test cases? to be run\)")


def read_splits() -> dict[str, tuple[str, list[str]]]:
    """project -> (the shard of its second half, the classes of its second half)."""
    out: dict[str, tuple[str, list[str]]] = {}
    for number, line in enumerate(SPLITS.read_text(encoding="utf-8").splitlines(), 1):
        words = line.split("#", 1)[0].split()
        if not words:
            continue
        if len(words) != 3:
            raise SystemExit(f"unit-splits.txt:{number}: say <project> <shard> <class>, not {line!r}")
        project, shard, cls = words
        if project in out and out[project][0] != shard:
            raise SystemExit(f"unit-splits.txt:{number}: {project}'s second half is on shard {out[project][0]}, not {shard}")
        out.setdefault(project, (shard, []))[1].append(cls)
    return out


def needle(cls: str) -> str:
    # VSTest's FullyQualifiedName of an xUnit test is <class>.<method>: the class and a dot pick exactly its tests.
    return cls + "."


def in_second(fqn: str, classes: list[str]) -> bool:
    return any(needle(c) in fqn for c in classes)


def vstest_filter(project: str, half: str) -> str:
    _, classes = read_splits()[project]
    if half == "2":
        return "|".join(f"FullyQualifiedName~{needle(c)}" for c in classes)
    return "&".join(f"FullyQualifiedName!~{needle(c)}" for c in classes)


def trx_counts(results: Path) -> tuple[int, int, dict[str, float]]:
    """(xUnit's discovery count, results, seconds per class) of the one TRX under results."""
    trx = sorted(results.rglob("*.trx"))
    if len(trx) != 1:
        raise SystemExit(f"unit split: {len(trx)} TRX file(s) under {results}, one expected")
    root = ET.parse(trx[0]).getroot()
    summary = root.find("t:ResultSummary", NS)
    stdout = summary.findtext("t:Output/t:StdOut", default="", namespaces=NS) if summary is not None else ""
    found = DISCOVERED.findall(stdout)
    counters = summary.find("t:Counters", NS) if summary is not None else None
    results_count = int(counters.get("total", "0")) if counters is not None else 0
    names = {d.get("id"): d.find("t:TestMethod", NS) for d in root.iterfind("t:TestDefinitions/t:UnitTest", NS)}
    seconds: dict[str, float] = defaultdict(float)
    for result in root.iterfind("t:Results/t:UnitTestResult", NS):
        method = names.get(result.get("testId"))
        cls = method.get("className", "?") if method is not None else "?"
        h, m, s = (result.get("duration") or "0:0:0").split(":")
        seconds[cls] += int(h) * 3600 + int(m) * 60 + float(s)
    return (sum(int(n) for _, n in found) if found else -1), results_count, seconds


def check(project: str, half: str, results: Path, dll: Path) -> int:
    _, classes = read_splits()[project]
    if dll.suffix == ".json":  # a listing saved earlier (scripts/tests/unit-split.test.sh)
        listed = json.loads(dll.read_text(encoding="utf-8"))
    else:
        listed = json.loads(subprocess.run(["dotnet", str(dll), "-list", "full/json", "-preEnumerateTheories"], check=True,
                                           capture_output=True, text=True).stdout)
    fqns = [f"{t['Class']}.{t['Method']}" for t in listed]
    second = sum(in_second(f, classes) for f in fqns)
    first = len(fqns) - second
    problems = []
    known = {t["Class"] for t in listed}
    stale = sorted(c for c in classes if c not in known)
    if stale:
        problems.append(f"unit-splits.txt names class(es) {project} does not have: {', '.join(stale)}")
    discovered, ran, seconds = trx_counts(results)
    if first + second != len(fqns):
        problems.append(f"the halves hold {first} + {second} test cases of {len(fqns)}")
    if discovered != len(fqns):
        problems.append(f"xUnit discovered {discovered} test case(s), its listing names {len(fqns)}")
    expected = second if half == "2" else first
    if ran < expected:
        problems.append(f"{ran} result(s) for the {expected} test case(s) of half {half} — {expected - ran} never ran")
    if ran > 0 and expected == 0:
        problems.append(f"half {half} ran {ran} result(s), but holds no test case")
    for problem in problems:
        print(f"test verdict: {project} half {half}: {problem}", file=sys.stderr)
    if problems:
        return 1
    print(f"==> {project} half {half}: {ran} result(s) for its {expected} test case(s); "
          f"halves {first} + {second} = {len(fqns)} = xUnit's discovery count.")
    # Every class's test-seconds, for dealing the halves again (slowest first; one line, in the job's log).
    ranked = sorted(seconds.items(), key=lambda kv: -kv[1])
    print(f"    its classes (test-seconds, summed: {sum(seconds.values()):.0f}): "
          + ", ".join(f"{c.rsplit('.', 1)[-1]} {s:.1f}" for c, s in ranked))
    return 0


def main() -> int:
    args = sys.argv[1:]
    if args == ["halves"]:
        for project, (shard, _) in read_splits().items():
            print(f"{project}\t{shard}")
        return 0
    if args[:1] == ["filter"] and len(args) == 3:
        print(vstest_filter(args[1], args[2]))
        return 0
    if args[:1] == ["check"] and len(args) == 5:
        return check(args[1], args[2], Path(args[3]), Path(args[4]))
    print(__doc__, file=sys.stderr)
    return 2


if __name__ == "__main__":
    sys.exit(main())
