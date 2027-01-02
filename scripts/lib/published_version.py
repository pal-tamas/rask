#!/usr/bin/env python3
"""The version rask.sh shows for a commit: the newest one somebody can really install of it, else the newest published before it.

    published_version.py [<repository>] [--commit HEAD] [--index <file or URL>]

ONE place decides a commit's version: scripts/lib/nightly_version.py (the height every commit of main counts alone). The nightly packs under it, the
release and the pages read it from there, and this asks the feed which of the versions of that line are published: the commit's own, or, when the
nightly has not pushed it yet, the newest below it. It never answers a number nobody can install, and none is written by hand anywhere.

Offline, or a feed that does not answer, it answers the commit's own version: a site is published from a commit the nightly has already packed or
will pack within the hour, and that is the number the nightly gives it.
"""

from __future__ import annotations

import argparse
import json
import re
import sys
import urllib.request

from nightly_version import VersionError, nightly_version

DEFAULT_INDEX = "https://api.nuget.org/v3-flatcontainer/rask/index.json"
HEIGHT = re.compile(r"^(?P<line>\d+\.\d+\.\d+-[0-9A-Za-z.-]*?)\.(?P<height>\d+)$")


def published(index: str) -> list[str]:
    """The versions the feed serves, from a URL or a file."""
    if index.startswith(("http://", "https://")):
        with urllib.request.urlopen(index, timeout=30) as answer:  # noqa: S310 -- a fixed public feed
            return json.load(answer)["versions"]
    with open(index, encoding="utf-8") as file:
        return json.load(file)["versions"]


def shown(own: str, versions: list[str]) -> str:
    """Its own when published; otherwise the highest of the same line below it; otherwise its own (nothing to compare)."""
    if own in versions:
        return own
    at = HEIGHT.match(own)
    if at is None:
        return own
    same = [v for v in versions if (m := HEIGHT.match(v)) and m["line"] == at["line"] and int(m["height"]) < int(at["height"])]
    return max(same, key=lambda v: int(HEIGHT.match(v)["height"])) if same else own


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.partition("\n")[0])
    parser.add_argument("repository", nargs="?", default=".")
    parser.add_argument("--commit", default="HEAD")
    parser.add_argument("--index", default=DEFAULT_INDEX)
    args = parser.parse_args()
    try:
        own = nightly_version(args.repository, args.commit)
    except VersionError as problem:
        print(f"no version: {problem}", file=sys.stderr)
        return 2
    try:
        print(shown(own, published(args.index)))
    except (OSError, ValueError, KeyError):
        print(own)
    return 0


if __name__ == "__main__":
    sys.exit(main())
