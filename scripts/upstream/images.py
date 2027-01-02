#!/usr/bin/env python3
"""Move every Docker image tag the repo names in code to the newest stable tag of the same shape.

    curlimages/curl   DeployCommand.CurlImage, the health probe, and the tests that assert it
    alpine            DbCommand.Backup's SqliteImage, and the deploy-host E2E's images
    postgres          the provider suite's Testcontainers servers and the bulk-insert benchmark's (NN.N-alpine)

A tag keeps its shape: 8.11.1 moves to the newest x.y.z, 3.21 to the newest x.y, 19.0-alpine to the newest
NN.N-alpine, so a pin never turns into a floating one or a prerelease. The newest major an image is named at
moves to a new major too; one named at an older major beside it is a supported floor (the provider suite's
PostgreSQL 18) and moves within its own major only. Tags come from Docker Hub.

A reference pinned by digest (mirror.gcr.io/library/postgres:19.0-alpine@sha256:...) moves its digest with its tag, and
takes a new one when its tag is rebuilt in place. The digest is the sha256 of the index mirror.gcr.io serves for the tag
(what a pull of it fetches), and is taken only once it equals the digest Docker Hub lists for that tag: a mirror that
has not caught up yet leaves the pin as it is, and the next run tries again.
The template Dockerfiles' FROM lines are Dependabot's (.github/dependabot.yml), not this.

Usage:  scripts/upstream/images.py
Exit:   0 when it could tell (the diff is the report) · 1 the repo changed shape
"""
import os
import re
import subprocess
import sys

from upstream import ROOT, ShapeChanged, fetch, fetch_json, follow, numbers, sha256

IMAGES = {
    "curlimages/curl": "curlimages/curl",
    "alpine": "library/alpine",
    "postgres": "library/postgres",
}
SCANNED = re.compile(r"^/(?!scripts/tests/).*(\.(cs|sh|ps1|ya?ml)|/Dockerfile)$")  # the gate scripts' tests name made-up tags
# .github is Dependabot's, and the workflow token may not push a change to a workflow anyway.
PRUNED = {".git", ".github", ".claude", ".agents", "bin", "obj", "node_modules", "artifacts", "TestResults"}


def files():
    if (ROOT / ".git").exists():
        listed = subprocess.run(["git", "-C", str(ROOT), "ls-files"], capture_output=True, text=True, check=True)
        return [p for p in listed.stdout.splitlines() if SCANNED.search("/" + p) and p.split("/")[0] not in PRUNED]
    found = []
    for folder, dirs, names in os.walk(ROOT):
        dirs[:] = [d for d in dirs if d not in PRUNED]
        found += [os.path.relpath(os.path.join(folder, n), ROOT) for n in names]
    return [p for p in found if SCANNED.search("/" + p)]


MIRROR = "mirror.gcr.io/"
INDEX = ", ".join([
    "application/vnd.oci.image.index.v1+json",
    "application/vnd.docker.distribution.manifest.list.v2+json",
])


def reference(image):
    official = "" if "/" in image else r"(?:(?:docker\.io|mirror\.gcr\.io)/)?(?:library/)?"
    return re.compile(r"(?<![\w./-])(" + official + re.escape(image) + r"):([0-9][\w.-]*?)(?:@(sha256:[0-9a-f]{64}))?(?![\w.-])")


def mirrored_digest(name, repository, tag, hub_digests):
    """The digest a pull of name:tag fetches from mirror.gcr.io, or None while the mirror still serves another than Hub's."""
    if not name.startswith(MIRROR):
        raise ShapeChanged(f"{name}:{tag} is pinned by digest but not pulled from {MIRROR}: say where the digest comes from")
    served = "sha256:" + sha256(fetch(f"https://{MIRROR}v2/{repository}/manifests/{tag}", INDEX))
    if served != hub_digests.get(tag):
        print(f"images: {MIRROR}{repository}:{tag} serves {served}, Docker Hub lists {hub_digests.get(tag)}: "
              "leaving it until the mirror catches up.", file=sys.stderr)
        return None
    return served


def newest_like(tag, tags, floor=False):
    shape = re.sub(r"\d+", r"\\d+", re.escape(tag))
    if floor:
        shape = re.escape(str(numbers(tag)[0])) + shape[len(r"\d+"):]
    shape = re.compile(shape + r"\Z")
    same = [t for t in tags if shape.match(t)]
    return max(same, key=numbers) if same else tag


def step():
    paths = files()
    texts = {p: (ROOT / p).read_text(encoding="utf-8") for p in paths}
    moved = []
    for image, repository in IMAGES.items():
        pattern = reference(image)
        found = [m for text in texts.values() for m in pattern.finditer(text)]
        if not found:
            continue
        hub = fetch_json(f"https://hub.docker.com/v2/repositories/{repository}/tags?page_size=100&ordering=last_updated")
        tags = [t["name"] for t in hub["results"]]
        hub_digests = {t["name"]: t.get("digest") for t in hub["results"]}
        stated = {m.group(2) for m in found}
        newest_major = max(numbers(old)[0] for old in stated)
        bumps = {
            old: new
            for old in stated
            if numbers(new := newest_like(old, tags, floor=numbers(old)[0] < newest_major)) > numbers(old)
        }
        # Each digest-pinned reference, as (name, tag, digest), to the reference it becomes.
        pinned = {}
        for m in found:
            name, old, digest = m.groups()
            if digest is None or (name, old, digest) in pinned:
                continue
            new = bumps.get(old, old)
            served = mirrored_digest(name, repository, new, hub_digests)
            pinned[(name, old, digest)] = f"{name}:{new}@{served}" if served else m.group(0)

        changes = set()

        def rewrite(m):
            name, old, digest = m.groups()
            after = pinned[(name, old, digest)] if digest is not None else f"{name}:{bumps.get(old, old)}"
            if after != m.group(0):
                changes.add((m.group(0).rsplit("/", 1)[-1], after.rsplit("/", 1)[-1]))
            return after

        for path, text in texts.items():
            changed = pattern.sub(rewrite, text)
            if changed != text:
                texts[path] = changed
                (ROOT / path).write_text(changed, encoding="utf-8")
        moved += [f"{before} -> {after}" for before, after in sorted(changes)]
    return ", ".join(moved)


if __name__ == "__main__":
    sys.exit(follow("images", step))
