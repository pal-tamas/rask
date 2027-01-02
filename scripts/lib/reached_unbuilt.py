#!/usr/bin/env python3
"""Of the projects a change reaches, those no other job of a car compiles.

    reached_unbuilt.py <root> <project built elsewhere>...  < reached projects, one per line

A car compiles the test projects its unit shards run, with everything they reference, and the projects it touched. A
project the change reaches that is neither (a browser fixture, an E2E suite, a benchmark) was compiled by nobody: a car
that took a public name away left tests/Rask.Wasm.Fixture.Wasm broken under a green run. scripts/run-unit-local.sh
compiles what this prints (RASK_UNIT_PART=reached).
"""

from __future__ import annotations

import sys
from pathlib import Path

import affected_projects


def unbuilt(graph: affected_projects.Graph, reached: list[str], built: list[str]) -> list[str]:
    """The reached projects outside the built ones and what those reference."""
    references: dict[str, set[str]] = {}
    for project, dependents in graph.dependents.items():
        for dependent in dependents:
            references.setdefault(dependent, set()).add(project)
    compiled = set(built)
    queue = list(compiled)
    while queue:
        for project in references.get(queue.pop(), ()):
            if project not in compiled:
                compiled.add(project)
                queue.append(project)
    return sorted(set(reached) - compiled)


def main() -> None:
    graph = affected_projects.Graph(Path(sys.argv[1]).resolve())
    reached = [line.strip() for line in sys.stdin if line.strip()]
    for project in unbuilt(graph, reached, sys.argv[2:]):
        print(project)


if __name__ == "__main__":
    main()
