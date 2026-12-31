#!/usr/bin/env python3
"""Move the Roslyn pin of the editor tests to the newest stable release of Microsoft.CodeAnalysis.CSharp.Features.

    tests/Rask.Generators.Editor.Tests/Rask.Generators.Editor.Tests.csproj   the Features package's VersionOverride

The packages of Roslyn's completion service name each other's exact version, so the whole set moves with that one number.
The test asks the completion service of the day what an editor offers (EntryCompletionTests).

Usage:  scripts/upstream/roslyn.py
Exit:   0 when it could tell (the diff is the report) · 1 the repo changed shape
"""
import sys

from upstream import ShapeChanged, capture, fetch_json, follow, numbers, stable, substitute

PROJECT = "tests/Rask.Generators.Editor.Tests/Rask.Generators.Editor.Tests.csproj"
INDEX = "https://api.nuget.org/v3-flatcontainer/microsoft.codeanalysis.csharp.features/index.json"
PIN = r'(Microsoft\.CodeAnalysis\.CSharp\.Features" VersionOverride=")([\d.]+)(")'


def step():
    stated = capture(PROJECT, r'Microsoft\.CodeAnalysis\.CSharp\.Features" VersionOverride="([\d.]+)"')
    versions = [v for v in fetch_json(INDEX).get("versions", []) if stable(v)]
    if not versions:
        raise ShapeChanged(f"{INDEX}: no stable version")
    latest = max(versions, key=numbers)
    if numbers(latest) <= numbers(stated):
        return None
    substitute(PROJECT, PIN, rf"\g<1>{latest}\g<3>")
    return f"{stated} -> {latest}"


if __name__ == "__main__":
    sys.exit(follow("roslyn-features", step))
