#!/usr/bin/env python3
"""The test-result cache: a suite whose exact inputs already passed green is not run again (owner, 2026-12-10).

A KEY names everything that can change a suite's result. A MARKER says a run passed that key: an entry in the
repository's GitHub Actions cache whose key is

    rask-pass-v1-<kind>-<hash>-r<run id>-<commit>

written by the job that ran the suite, only after it passed (.github/actions/mark-passed), and never for a red
one. Nothing is ever restored from the cache: the marker IS its key, found with one REST call
(`actions/caches?key=<prefix>`), which sees every branch's entries — `actions/cache/restore` sees only this
branch's and main's, and a train is a new branch every time.

Inputs of a key (contributing/ci.md, "The test-result cache"):

  files     every tracked (and untracked, unignored) file that can reach the project, by content: the answer
            scripts/lib/affected_projects.py gives, asked the other way round — a file reaches a project when a
            change to it would make that script name the project. That is the project's own directory, the
            directories of every project it references (analyzers and source generators included: they are
            ProjectReferences), every directory it links source from, every file it declares reading at
            runtime (<RaskTestReads/>), and every file that script refuses to narrow — the repo-root MSBuild
            imports, Directory.Packages.props, global.json, NuGet.config, .editorconfig, every gate script
            (this one too) and any file that belongs to no project. Lock files live in their project's
            directory. ALWAYS also: everything under .github/ (the workflows and the setup action).
  salt      the .NET SDK (its exact `dotnet --version`: the plan and the gates install different extras
            beside it, so nothing else read off the disk), the runner image (ImageOS,
            ImageVersion — not for a compile's kinds, `build` and `site` —, RUNNER_OS, RUNNER_ARCH), the key's kind and flavour (the build properties), and the
            value of every environment variable named with --env (a provider image tag, say).

A BUILD key (kind `build`: a compile's outputs, scripts/lib/unit_build.py) and an ANALYZER shard's (kind
`analyzers-K`: the compiler's own verdict, warnings as errors) and a published site's (kind `site`) hold only what the COMPILE reads (owner,
2026-12-18: sources, Directory.*, package pins, the SDK, the build flags, the generator hash): the same files less
.github/, .githooks/ and scripts/, which no MSBuild file imports — but with the scripts that invoke the build and set
its properties, named in RASK_BUILD_WITH (space-separated paths). A build whose graph reaches Rask.Site also reads
the newest commit of src/ and tests/Rask.Tutorial.Tests, where the guides are written (src/Rask.Site/GuideHistory.targets embeds the guides' log), which goes into its salt.

A test project whose code reads the repository (it names the repo root) but declares nothing it reads is
keyed on the whole tree: the graph cannot see what it reads. A `gate` key is always the whole tree.

    test_cache.py keys     <root> --kind K [--flavour F] [--env NAME ...]   projects on stdin -> "<project>\\t<key>"
                                                                            (a half, <project>#<half>, keyed apart)
    test_cache.py union    <root> --kind K [--flavour F] [--env NAME ...]   projects on stdin -> one key over all
    test_cache.py tree     <root> --kind K [--flavour F] [--env NAME ...]   one key over the whole tree
    test_cache.py lookup                                                    keys on stdin -> "<key>\\t<run>\\t<sha>" per hit
    test_cache.py restore  --out DIR                                        hits on stdin -> each one's coverage into DIR;
                                                                            prints the keys that came back
    test_cache.py marker   <key>                                            the cache key a pass of <key> is saved under
    test_cache.py policy                                                    "skip" or "record", a tab, and why
    test_cache.py salt     [--kind K] [--flavour F] [--env NAME ...]        what the salt holds, for the log

`lookup` trusts a marker only from a branch or a tag of this repository (its cache entry's `ref`): a pull
request's run, a fork's included, can write any cache key it likes, and its markers are never read. Any error
(no token, the API down, the rate limit) is a miss: the suite runs.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import affected_projects  # noqa: E402  (the one graph; see the docstring)

VERSION = "rask-pass-v1"
# Always part of every key, whatever the graph says: the workflows and the setup action decide how a suite runs.
ALWAYS = (".github/",)
# A test that names the repository root reads files no reference carries (affected_projects.py, RaskTestReads).
REPO_READER = re.compile(r"RepoRoot|RepositoryRoot|FindRepo|Rask\.slnx|\"\.git\"")
RUNNER_ENV = ("RUNNER_OS", "RUNNER_ARCH", "ImageOS", "ImageVersion")
COMPILED = ("build", "site")  # keys of what a compile made (a unit build's pack, a published site): see salt_lines
# What no compile reads: the workflows, the git hooks and the gate scripts (a build key names the scripts that build).
NOT_COMPILED = (".github/", ".githooks/", "scripts/")
# The one build input that is not a file: the guides' git log, which Rask.Site's build embeds.
GUIDE_HISTORY = "src/Rask.Site/GuideHistory.targets"


def git(root: Path, *args: str, stdin: str | None = None) -> str:
    return subprocess.run(["git", "-C", str(root), *args], input=stdin, capture_output=True, text=True,
                          check=True).stdout


def tree_files(root: Path) -> dict[str, str]:
    """Every file the tree holds, tracked or not (ignored ones left out), mapped to its content's blob id."""
    files: dict[str, str] = {}
    for line in git(root, "ls-files", "-s", "-z").split("\0"):
        if not line:
            continue
        meta, _, path = line.partition("\t")
        files[path] = meta.split()[1]
    # What differs from the index on disk, and what is not in it at all, by its content as it is now.
    dirty = [p for p in git(root, "diff", "--name-only", "-z").split("\0") if p]
    dirty += [p for p in git(root, "ls-files", "--others", "--exclude-standard", "-z").split("\0") if p]
    present = [p for p in dirty if (root / p).is_file()]
    for p in set(dirty) - set(present):
        files.pop(p, None)  # deleted on disk
    if present:
        ids = git(root, "hash-object", "--stdin-paths", stdin="\n".join(present) + "\n").split()
        files.update(zip(present, ids))
    return files


def run(cmd: list[str]) -> str:
    try:
        return subprocess.run(cmd, capture_output=True, text=True, check=False, timeout=120).stdout
    except (OSError, subprocess.TimeoutExpired):
        return ""


def sdk_lines() -> list[str]:
    """The SDK that builds and runs the tests: its exact version, which fixes the runtime it carries.

    Only that, and nothing else read off the disk. The plan computes the keys it looks up on a bare setup-dotnet, and
    every gate the keys it records on .github/actions/setup, which adds workloads and older runtimes per job: keyed
    on what was installed, the two never agreed and nothing was ever skipped (ci run 48531336703, a train over a
    commit a car had passed). What setup adds is pinned in files every key hashes (.github/, global.json); a
    workload moving under an unchanged SDK is what the daily full run, which never skips, is there to catch.
    """
    # RASK_DOTNET_VERSION: the version the plan resolved for the SDK setup-dotnet installs (gates.yml), so the plan
    # and the coverage job key without installing it — the same line either way.
    version = os.environ.get("RASK_DOTNET_VERSION") or run(["dotnet", "--version"]).strip()
    return [f"dotnet --version: {version}"]


def canonical(flavour: str) -> str:
    """A flavour that is JSON (a gate, as the plan and toJSON(matrix.gate) each print it) in one spelling."""
    try:
        return json.dumps(json.loads(flavour), sort_keys=True, separators=(",", ":"))
    except ValueError:
        return flavour


def salt_lines(kind: str, flavour: str, env: list[str]) -> list[str]:
    lines = [f"version: {VERSION}", f"kind: {kind}", f"flavour: {canonical(flavour)}"]
    # A BUILD is not keyed on the image's dated version: GitHub rolls a new one out over days, so one run's jobs land
    # on two (ci run 48540997924: the build on 20261207, three of four unit shards on 20261129, each rejecting the
    # pack after waiting seven minutes for it, then compiling their own). The compile is the SDK's, pinned above and
    # in global.json; the image's OS stays in the key. A test's pass keeps the whole image: it runs on the machine.
    # An analyzer shard's verdict is the compiler's too: keyed on the image's dated version, a rollout split two runs of
    # one tree and its shards analysed again (ci run 50318060237: analyzers 3/6 on another image than the run before).
    compiled = kind in COMPILED or kind.startswith("analyzers-")
    lines += [f"{name}={os.environ.get(name, '')}" for name in RUNNER_ENV if not (compiled and name == "ImageVersion")]
    lines += [f"env {name}={os.environ.get(name, '')}" for name in sorted(set(env))]
    override = os.environ.get("RASK_CACHE_SDK")  # the tests' stand-in for an installed SDK
    lines += [f"sdk: {override}"] if override is not None else sdk_lines()
    return lines


class Inputs:
    """Which files can reach which project, from the one graph."""

    def __init__(self, root: Path):
        self.root = root
        self.files = tree_files(root)
        self.graph = affected_projects.Graph(root)
        # project -> every project it depends on (itself included): the inverse of the graph's closure.
        self.upstream_of: dict[str, set[str]] = {}
        # file -> the projects it reaches directly, or None: it reaches everything.
        self.direct: dict[str, set[str] | None] = {}
        for path in self.files:
            if path.startswith(ALWAYS):
                self.direct[path] = None
                continue
            try:
                self.direct[path] = self.graph.direct(path)
            except affected_projects.Full:
                self.direct[path] = None

    def upstream(self, project: str) -> set[str]:
        if project not in self.upstream_of:
            parents: dict[str, set[str]] = {}
            for referenced, dependents in self.graph.dependents.items():
                for dependent in dependents:
                    parents.setdefault(dependent, set()).add(referenced)
            seen = {project}
            queue = [project]
            while queue:
                for parent in parents.get(queue.pop(), ()):
                    if parent not in seen:
                        seen.add(parent)
                        queue.append(parent)
            self.upstream_of[project] = seen
        return self.upstream_of[project]

    def reads_repo_undeclared(self, project: str) -> bool:
        directory = self.root / Path(project).parent
        text = (self.root / project).read_text(encoding="utf-8", errors="replace")
        if "RaskTestReads" in text:
            return False
        for source in directory.rglob("*.cs"):
            parts = source.relative_to(directory).parts
            if "bin" in parts or "obj" in parts:
                continue
            if REPO_READER.search(source.read_text(encoding="utf-8", errors="replace")):
                return True
        return False

    def of(self, projects: list[str]) -> dict[str, str]:
        """The files (path -> blob) whose change can reach any of these projects."""
        if any(p not in self.graph.projects for p in projects):
            return dict(self.files)  # a project the graph does not know: every file
        if any(self.reads_repo_undeclared(p) for p in projects):
            return dict(self.files)
        wanted: set[str] = set()
        for p in projects:
            wanted |= self.upstream(p)
        return {path: blob for path, blob in self.files.items()
                if self.direct[path] is None or self.direct[path] & wanted}

    def compiled(self, projects: list[str], build_with: list[str]) -> dict[str, str]:
        """What a compile of these projects reads: no workflow, hook or gate script but the ones that build them.

        A test project's runtime reads (RaskTestReads, a repo-reading test) are not a compile's: only the projects'
        own graph counts, so a project the graph does not know is still keyed on every file but those.
        """
        if any(p not in self.graph.projects for p in projects):
            files = dict(self.files)
        else:
            wanted: set[str] = set()
            for p in projects:
                wanted |= self.upstream(p)
            files = {path: blob for path, blob in self.files.items()
                     if self.direct[path] is None or self.direct[path] & wanted}
        named = set(build_with)
        missing = sorted(p for p in named if p not in self.files)
        if missing:
            raise SystemExit(f"test_cache: RASK_BUILD_WITH names {', '.join(missing)}, which the tree does not hold")
        kept = {path: blob for path, blob in files.items() if not path.startswith(NOT_COMPILED) or path in named}
        kept.update({path: self.files[path] for path in named})  # a named file is an input wherever it lives
        return kept


def digest(files: dict[str, str], salt: list[str], projects: list[str]) -> str:
    h = hashlib.sha256()
    for line in salt:
        h.update(f"salt\0{line}\n".encode())
    for p in sorted(projects):
        h.update(f"project\0{p}\n".encode())
    for path in sorted(files):
        h.update(f"file\0{path}\0{files[path]}\n".encode())
    return h.hexdigest()[:40]


def key_name(kind: str, value: str) -> str:
    return f"{VERSION}-{kind}-{value}"


def gh_json(url: str) -> object | None:
    try:
        out = subprocess.run(["gh", "api", url], capture_output=True, text=True, check=True, timeout=60).stdout
        return json.loads(out)
    except (OSError, subprocess.CalledProcessError, subprocess.TimeoutExpired, ValueError):
        return None


MARKER = re.compile(r"^(?P<key>rask-pass-v1-.+)-r(?P<run>\d+)-(?P<sha>[0-9a-f]{40})$")


def lookup(keys: list[str]) -> list[tuple[str, str, str]]:
    repo = os.environ.get("GITHUB_REPOSITORY", "")
    if not repo:
        return []
    # One REST call per key, side by side: one after another, a unit shard's two dozen suites were the plan's
    # critical path (each `gh api` is a process and a round trip). The answers are read in the keys' order.
    from concurrent.futures import ThreadPoolExecutor
    with ThreadPoolExecutor(max_workers=4) as pool:
        answers = list(pool.map(lambda k: gh_json(f"repos/{repo}/actions/caches?key={k}-r&per_page=100"), keys))
    hits = []
    for key, answer in zip(keys, answers):
        if not isinstance(answer, dict):
            continue
        found = None
        for entry in sorted(answer.get("actions_caches") or [], key=lambda e: e.get("created_at", ""), reverse=True):
            m = MARKER.match(entry.get("key", ""))
            ref = entry.get("ref", "")
            if m and m.group("key") == key and ref.startswith(("refs/heads/", "refs/tags/")):
                found = (key, m.group("run"), m.group("sha"))
                break
        if found:
            hits.append(found)
    return hits


def gh_bytes(url: str) -> bytes | None:
    try:
        return subprocess.run(["gh", "api", url], capture_output=True, check=True, timeout=300).stdout
    except (OSError, subprocess.CalledProcessError, subprocess.TimeoutExpired):
        return None


def restore(hits: list[tuple[str, str, str]], out: Path) -> list[str]:
    """Each skipped suite's coverage, <key>.json out of the `testcov-*` artifacts of the run that passed it.

    A unit shard uploads one per run (gates.yml), holding a file per suite it passed. Artifacts are read across
    branches by run id, as the cache cannot be.
    """
    repo = os.environ.get("GITHUB_REPOSITORY", "")
    if not repo:
        return []
    import io
    import zipfile

    out.mkdir(parents=True, exist_ok=True)
    got = []
    wanted_by_run: dict[str, set[str]] = {}
    for key, run_id, _ in hits:
        if (out / f"{key}.json").is_file():
            got.append(key)
        else:
            wanted_by_run.setdefault(run_id, set()).add(key)
    for run_id, wanted in wanted_by_run.items():
        listing = gh_json(f"repos/{repo}/actions/runs/{run_id}/artifacts?per_page=100")
        if not isinstance(listing, dict):
            continue
        for artifact in listing.get("artifacts") or []:
            if not wanted or not str(artifact.get("name", "")).startswith("testcov-") or artifact.get("expired"):
                continue
            blob = gh_bytes(f"repos/{repo}/actions/artifacts/{artifact['id']}/zip")
            if not blob:
                continue
            try:
                with zipfile.ZipFile(io.BytesIO(blob)) as archive:
                    for name in archive.namelist():
                        key = Path(name).stem
                        if key in wanted and name.endswith(".json"):
                            data = archive.read(name)
                            json.loads(data)  # a file that does not parse is no coverage
                            (out / f"{key}.json").write_bytes(data)
                            wanted.discard(key)
                            got.append(key)
            except (zipfile.BadZipFile, ValueError, KeyError):
                continue
    return got


def policy() -> tuple[str, str]:
    """May this run skip a suite whose inputs passed before? Every run records the suites it passes."""
    workflow = os.environ.get("WORKFLOW", "")
    event = os.environ.get("EVENT", "")
    ref = os.environ.get("REF", "")
    if workflow == "full":
        return "record", "the daily full run (full.yml) never skips: it is what catches a wrong cache key"
    if os.environ.get("NO_CACHE", "").lower() in ("true", "1", "yes"):
        return "record", "asked not to (no_cache)"
    message = os.environ.get("COMMIT_MESSAGE")
    if message is None:
        message = run(["git", "log", "-1", "--format=%B"])
    if "[no-cache]" in message:
        return "record", "the commit says [no-cache]"
    if event == "pull_request" or event == "pull_request_target":
        return "record", "a pull request runs everything"
    if ref == "refs/heads/main":
        return "skip", "main"
    if ref.startswith("refs/heads/ci/train-"):
        return "skip", "a train"
    if ref.startswith("refs/heads/ci/release/"):
        return "skip", "a release rehearsal"
    if ref.startswith("refs/tags/v"):
        return "skip", "a release"
    if ref.startswith("refs/heads/ci/") and os.environ.get("LANE", "") == "full" and os.environ.get("SCOPE", "") == "full":
        return "skip", "a full run of a ci/ branch (owner, 2026-12-18): what passed with identical inputs is not run again"
    if ref.startswith("refs/heads/ci/"):
        return "record", "a car runs everything it is asked to (and records what passed for the train)"
    return "record", f"{ref or 'this ref'} is not main, a train or a release"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.partition("\n")[0])
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("keys", "union", "tree"):
        p = sub.add_parser(name)
        p.add_argument("root")
    p = sub.add_parser("salt")
    for p in (sub.choices["keys"], sub.choices["union"], sub.choices["tree"], sub.choices["salt"]):
        p.add_argument("--kind", default="test")
        p.add_argument("--flavour", default="")
        p.add_argument("--env", action="append", default=[])
    sub.add_parser("lookup")
    p = sub.add_parser("restore")
    p.add_argument("--out", required=True)
    p = sub.add_parser("marker")
    p.add_argument("key")
    sub.add_parser("policy")
    args = parser.parse_args()

    if args.command == "policy":
        verdict, why = policy()
        print(f"{verdict}\t{why}")
        return 0
    if args.command == "lookup":
        for key, run_id, sha in lookup([line.strip() for line in sys.stdin if line.strip()]):
            print(f"{key}\t{run_id}\t{sha}")
        return 0
    if args.command == "restore":
        hits = [tuple(line.rstrip("\n").split("\t")[:3]) for line in sys.stdin if line.count("\t") >= 2]
        for key in restore(hits, Path(args.out)):
            print(key)
        return 0
    if args.command == "marker":
        run_id = os.environ.get("GITHUB_RUN_ID", "0")
        sha = os.environ.get("GITHUB_SHA") or git(Path.cwd(), "rev-parse", "HEAD").strip()
        print(f"{args.key}-r{run_id}-{sha}")
        return 0

    salt = salt_lines(args.kind, args.flavour, args.env)
    if args.command == "salt":
        print("\n".join(salt))
        return 0

    root = Path(args.root).resolve()
    if args.command == "tree":
        print(key_name(args.kind, digest(tree_files(root), salt, [])))
        return 0

    projects = [line.strip() for line in sys.stdin if line.strip()]
    try:
        inputs = Inputs(root)
    except affected_projects.Full:
        inputs = None  # no graph: every key is the whole tree
    if args.command == "union" and (args.kind in COMPILED or args.kind.startswith("analyzers-")):
        build_with = os.environ.get("RASK_BUILD_WITH", "").split()
        if inputs:
            files = inputs.compiled(projects, build_with)
        else:
            files = {p: b for p, b in tree_files(root).items() if not p.startswith(NOT_COMPILED) or p in build_with}
        if GUIDE_HISTORY in files:
            docs_head = git(root, "log", "-1", "--no-merges", "--format=%H", "--", "src", "tests/Rask.Tutorial.Tests").strip()
            salt = salt + [f"guides' log: {docs_head}"]
        print(key_name(args.kind, digest(files, salt, projects)))
        return 0
    if args.command == "union":
        files = inputs.of(projects) if inputs else tree_files(root)
        print(key_name(args.kind, digest(files, salt, projects)))
        return 0
    for project in projects:
        # A half of a suite run in two (scripts/lib/unit_split.py: `<project>.csproj#<half>`) reads what the project
        # reads, and is a key of its own: the half is in the digest's project line.
        files = inputs.of([project.split("#", 1)[0]]) if inputs else tree_files(root)
        print(f"{project}\t{key_name(args.kind, digest(files, salt, [project]))}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
