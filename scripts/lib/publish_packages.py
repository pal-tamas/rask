#!/usr/bin/env python3
"""Push a packed set of .nupkg files so that a feed never lists a package ahead of its dependencies.

    publish_packages.py plan   <dir> [--projects src]
    publish_packages.py push   <dir> --source <feed> [--api-key-env NAME | --trusted-publisher USER]
                                     [--gate-index nuget.org] [--waves N]
                                     [--projects src] [--log push.log] [--commit <sha>]
    publish_packages.py verify <dir> [--index nuget.org] [--wait 1800]
    publish_packages.py fetch  <dir> --projects src --version V --commit SHA [--index nuget.org]

Why it exists (2026-10-12): `dotnet nuget push "./artifacts/*.nupkg"` pushes in file-name order and
stops at the first failure. A network stall left Rask.Server listed at a version Rask itself had not
reached, and every consumer floating `0.*-*` failed restore with NU1102 until the next nightly.

What `push` does about it:
  order   leaf-most first, read from the packed nuspecs -- there is no list here to go stale.
  gate    with --gate-index, a package is not pushed until the feed SERVES everything it depends on.
          Accepted is not served: nuget.org validates for minutes, in no particular order.
  retry   one package per push command, retried with backoff; a duplicate is success, so a re-run
          resumes where the last one stopped.
  waves   by default every level is a wave of its own. --waves N folds the levels into N waves, and the
          gate waits only BETWEEN waves: --waves 1 pushes the whole set at once (bounded by --jobs), and
          nothing waits for the feed until `verify`. That trades the order back for time -- for as long as
          validation takes, or until a re-run finishes a failed push, a package can be served ahead of a
          dependency (the 2026-10-12 window). nightly.yml takes it until 1.0 (restore at 1.0: drop
          --waves 1, contributing/ci.md "Loosened until 1.0"); release.yml never does.
  commit  a version is one commit's. Before anything is pushed, every package the feed already serves at
          the version must have been packed from THIS commit (its nuspec's <repository commit>); the gate
          and `verify` ask the same of every package they wait for.

Why the commit (2026-10-26): two nightlies, of 1ecef2685 and of the merge cc68a07dd on top of it, packed
the same 0.23.1-alpha.0.526. The second's pushes were "duplicates" of the first's, which counted as
success, and `verify` saw every id listed -- so nuget.org served one version from two commits and the run
was green. scripts/lib/nightly_version.py now keeps the versions apart; this keeps a repeat from passing.

Trusted publishing (2026-11-02): with --trusted-publisher, no long-lived key is stored anywhere. The job's
GitHub OIDC token is exchanged at nuget.org for a temporary key, which lives one hour, and one OIDC token buys
one key. The gate makes a publish 35-75 minutes long, so the key is asked for again before a level whenever the
one in hand is older than --key-life seconds.

Exit status: 0 done, 1 a push or a wait failed, 2 the packed set itself is wrong,
             3 the feed holds the version from another commit.
"""

from __future__ import annotations

import argparse
import gzip
import json
import os
import re
import shlex
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.request
import xml.etree.ElementTree as ET
import zipfile
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass, field
from pathlib import Path

# The flat container, not the search or registration index. It is what restore reads to resolve a
# version (a floating `0.*-*` included) and to download, so "listed here" is exactly "NU1102 is over".
# Search lags it by many minutes, and registration by a few (scripts/verify-release-restore.sh).
INDEXES = {"nuget.org": "https://api.nuget.org/v3-flatcontainer/{id}/index.json"}
# What `dotnet tool install` reads, and the last to hear of a push: 2027-01-01 a nightly's CLI was served and not found two seconds later.
REGISTRATIONS = {"nuget.org": "https://api.nuget.org/v3/registration5-gz-semver2/{id}/index.json"}

REFUSED = {400, 401, 403, 413}   # a second try gets the same answer


class SetError(Exception):
    """The packed set cannot be published as it is."""


class MixedVersion(Exception):
    """The feed serves this version, or part of it, packed from another commit."""


@dataclass
class Package:
    id: str
    version: str
    path: Path
    commit: str
    depends_on: set[str] = field(default_factory=set)   # lower-cased ids, inside the set only
    level: int = 0

    @property
    def key(self) -> str:
        return self.id.lower()


# ------------------------------------------------------------------ the set and its order

def read_nuspec(path: Path) -> tuple[str, str, str, list[tuple[str, str]]]:
    """(id, version, commit, [(dependency id, version range)]) of one .nupkg."""
    with zipfile.ZipFile(path) as archive:
        name = next((n for n in archive.namelist() if "/" not in n and n.lower().endswith(".nuspec")), None)
        if name is None:
            raise SetError(f"{path.name} holds no .nuspec")
        root = ET.fromstring(archive.read(name))
    for node in root.iter():
        node.tag = node.tag.rpartition("}")[2]   # the nuspec namespace changes with the schema version
    meta = root.find("metadata")
    repository = meta.find("repository")
    dependencies = [(d.get("id", ""), d.get("version", "")) for d in meta.iter("dependency")]
    return (meta.findtext("id", "").strip(), meta.findtext("version", "").strip(),
            (repository.get("commit", "") if repository is not None else ""), dependencies)


def load_set(directory: Path) -> list[Package]:
    """Every package in the directory, ordered: level 0 depends on nothing in the set."""
    files = sorted(directory.glob("*.nupkg"))
    if not files:
        raise SetError(f"no .nupkg in {directory}")

    packages: dict[str, Package] = {}
    declared: dict[str, list[tuple[str, str]]] = {}
    for path in files:
        pid, version, commit, dependencies = read_nuspec(path)
        if pid.lower() in packages:
            raise SetError(f"{pid} is packed twice: {packages[pid.lower()].path.name} and {path.name}")
        packages[pid.lower()] = Package(pid, version, path, commit)
        declared[pid.lower()] = dependencies

    # One pack is one version from one commit. Two means the directory holds a leftover.
    for what, values in (("version", {p.version for p in packages.values()}),
                         ("commit", {p.commit for p in packages.values() if p.commit})):
        if len(values) > 1:
            raise SetError(f"the set carries more than one {what}: {', '.join(sorted(values))}")

    version = next(iter(packages.values())).version
    for key, dependencies in declared.items():
        for dep_id, dep_range in dependencies:
            if dep_id.lower() in packages:
                if dep_id.lower() != key:
                    packages[key].depends_on.add(dep_id.lower())
            elif version in re.split(r"[\[\]\(\),\s]+", dep_range):
                # A dependency at the set's own version is one of ours. Not packed, it is the hole
                # that left `rask new` unable to restore on 0.20.0 (#1044).
                raise SetError(f"{packages[key].id} depends on {dep_id} {version}, which was not packed")

    assign_levels(packages)
    return sorted(packages.values(), key=lambda p: (p.level, p.key))


def declared_ids(projects: Path) -> set[str]:
    """The packages the tree says it ships: every project not marked <IsPackable>false</IsPackable>."""
    ids = set()
    for project in projects.glob("*/*.csproj"):
        text = project.read_text(encoding="utf-8")
        if re.search(r"<IsPackable>\s*false\s*</IsPackable>", text, re.I):
            continue
        named = re.search(r"<PackageId>\s*([^<$]+?)\s*</PackageId>", text)
        ids.add(named.group(1) if named else project.stem)
    return ids


def check_against_projects(packages: list[Package], projects: Path | None) -> None:
    """The pack has no list to go stale; this asks that it packed what the tree declares, no more, no less."""
    if projects is None:
        return
    declared, packed = declared_ids(projects), {p.id for p in packages}
    if declared != packed:
        raise SetError(f"the packed set is not the one {projects} declares -- "
                       f"declared and not packed: {', '.join(sorted(declared - packed)) or 'none'}; "
                       f"packed and not declared: {', '.join(sorted(packed - declared)) or 'none'}")


def assign_levels(packages: dict[str, Package]) -> None:
    """level = the longest chain of dependencies beneath a package."""
    state: dict[str, int] = {}   # 1 while being walked, 2 when done

    def walk(key: str, trail: list[str]) -> int:
        if state.get(key) == 2:
            return packages[key].level
        if state.get(key) == 1:
            cycle = trail[trail.index(key):] + [key]
            raise SetError("the packages depend on each other in a circle: " + " -> ".join(packages[k].id for k in cycle))
        state[key] = 1
        package = packages[key]
        package.level = 1 + max((walk(dep, trail + [key]) for dep in sorted(package.depends_on)), default=-1)
        state[key] = 2
        return package.level

    for key in sorted(packages):
        walk(key, [])


def levels_of(packages: list[Package]) -> list[list[Package]]:
    levels: list[list[Package]] = [[] for _ in range(packages[-1].level + 1)]
    for package in packages:
        levels[package.level].append(package)
    return levels


def waves_of(packages: list[Package], waves: int) -> list[list[Package]]:
    """The levels folded into at most `waves` consecutive pushes, deepest dependencies first; 0 is a wave per level."""
    levels = levels_of(packages)
    if waves <= 0 or waves >= len(levels):
        return levels
    size = -(-len(levels) // waves)   # ceiling: the first waves take the extra level
    return [[p for level in levels[start:start + size] for p in level] for start in range(0, len(levels), size)]


# ------------------------------------------------------------------ one push, retried

def classify(exit_code: int, output: str) -> str:
    """ok | refused | throttled | transient -- from what `dotnet nuget push` printed.

    Read from the status WORDS, never a bare number: the file name carries the version, and
    0.23.1-alpha.0.403 is not a Forbidden.
    """
    low = output.lower()
    status = re.search(r"status code does not indicate success: (\d{3})", low)
    code = int(status.group(1)) if status else 0
    if exit_code == 0 or code == 409:
        return "ok"   # a duplicate is the package being there, which is what was asked for
    if code == 429 or "too many requests" in low or "toomanyrequests" in low:
        return "throttled"
    if code in REFUSED or re.search(r"^\s*(forbidden|unauthorized|badrequest)\b", low, re.M):
        return "refused"
    return "transient"   # a timeout, a 5xx, a dropped connection, or anything unrecognised


def wait_before_retry(kind: str, attempt: int, output: str, args: argparse.Namespace) -> float:
    """Seconds to wait after failed attempt number `attempt` (1-based): doubling, capped."""
    wait = args.backoff * 2 ** (attempt - 1)
    if kind == "throttled":
        # The CLI does not print the Retry-After header; when it is there, it wins over the guess.
        asked = re.search(r"retry-after\D{0,3}(\d+)", output, re.I)
        wait = float(asked.group(1)) if asked else max(wait, args.throttle_wait)
    return min(wait, args.max_wait)


def push_one(path: Path, args: argparse.Namespace, key: str, out_lock: threading.Lock) -> bool:
    command = shlex.split(os.environ.get("PUSH_CMD", "dotnet nuget push")) + [
        # The .snupkg beside a package rides along: the CLI pushes it after its package, and a
        # retry that finds the package already there still sends the symbols.
        str(path), "--source", args.source, "--skip-duplicate", "--timeout", str(args.timeout),
    ]
    if key:
        command += ["--api-key", key]

    for attempt in range(1, args.attempts + 1):
        try:
            # The CLI's own --timeout is per request; this is the backstop for one that never returns.
            done = subprocess.run(command, capture_output=True, text=True, timeout=args.timeout + 120)
            exit_code, output = done.returncode, done.stdout + done.stderr
        except subprocess.TimeoutExpired as hung:
            exit_code, output = 1, f"{hung.stdout or ''}{hung.stderr or ''}\nno answer after {args.timeout + 120} s"
        if key:
            output = output.replace(key, "***")

        kind = classify(exit_code, output)
        last = kind in ("ok", "refused") or attempt == args.attempts
        wait = 0.0 if last else wait_before_retry(kind, attempt, output, args)
        with out_lock:
            print(output.rstrip())
            if kind == "ok":
                if args.log:
                    # Only the attempt that counted: scripts/lib/push_verdict.sh reads the FIRST
                    # section it finds for a file.
                    with open(args.log, "a", encoding="utf-8") as log:
                        log.write(output.rstrip() + "\n")
            elif last:
                print(f"!!  {path.name}: {kind}, attempt {attempt} of {args.attempts} -- giving up", flush=True)
            else:
                print(f"    {path.name}: {kind}, attempt {attempt} of {args.attempts} -- retrying in {wait:g} s", flush=True)
        if kind == "ok":
            return True
        if last:
            return False
        time.sleep(wait)
    return False


def push_all(files: list[Path], args: argparse.Namespace, key: str) -> list[str]:
    """Push files that do not depend on each other, a few at a time; the names that failed."""
    out_lock = threading.Lock()
    with ThreadPoolExecutor(max_workers=args.jobs) as pool:
        results = list(pool.map(lambda path: push_one(path, args, key, out_lock), files))
    return [path.name for path, ok in zip(files, results) if not ok]


# ------------------------------------------------------------------ is it served yet, and from which commit

def fetch(url: str) -> bytes:
    request = urllib.request.Request(url, headers={"Cache-Control": "no-cache"})
    with urllib.request.urlopen(request, timeout=20) as response:
        body = response.read()
    return gzip.decompress(body) if body[:2] == b"\x1f\x8b" else body   # the registration index is stored compressed


def registered(package_id: str, version: str, index: str) -> bool:
    """Whether the feed's registration index lists this version, which is what `dotnet tool install` asks."""
    try:
        for page in reversed(json.loads(fetch(index.format(id=package_id.lower()))).get("items", [])):
            leaves = page["items"] if "items" in page else json.loads(fetch(page["@id"])).get("items", [])
            if any(leaf["catalogEntry"]["version"].lower() == version.lower() for leaf in leaves):
                return True
    except (urllib.error.URLError, OSError, ValueError, KeyError):
        pass   # asked again
    return False


def served_commit(package: Package, index: str) -> str | None:
    """The commit the feed's copy of this version was packed from; None while the feed does not serve it.

    "" is a served nuspec that names no commit -- which proves nothing, so it is never taken for ours.
    """
    listing = INDEXES.get(index, index)
    version = package.version.lower().partition("+")[0]
    try:
        versions = json.loads(fetch(listing.format(id=package.key))).get("versions", [])
        if version not in (v.lower() for v in versions):
            return None
        # The flat container's layout: {id}/index.json lists, {id}/{version}/{id}.nuspec describes.
        nuspec = fetch(listing.rpartition("index.json")[0].format(id=package.key) + f"{version}/{package.key}.nuspec")
        root = ET.fromstring(nuspec)
    except (urllib.error.URLError, OSError, ValueError, ET.ParseError):
        return None   # 404 is a package id the feed has never served; anything else is asked again
    repository = next((n for n in root.iter() if n.tag.rpartition("}")[2] == "repository"), None)
    return repository.get("commit", "") if repository is not None else ""


def refuse_mixed(packages: list[Package], commits: list[str | None], expected: str, when: str) -> None:
    """Raise, naming every package the feed serves from a commit other than `expected`."""
    foreign = [(p, c) for p, c in zip(packages, commits) if c is not None and c != expected]
    if foreign:
        raise MixedVersion(f"{when}: the feed serves {packages[0].version} from another commit than `{expected}` -- "
                           + ", ".join(f"`{p.id}` from `{c or 'no commit'}`" for p, c in foreign)
                           + ". A version is one commit's; this one cannot be completed from this commit")


def served_commits(packages: list[Package], index: str) -> list[str | None]:
    with ThreadPoolExecutor(max_workers=8) as pool:   # a GET or two each, independent
        return list(pool.map(lambda p: served_commit(p, index), packages))


def wait_until_served(packages: list[Package], index: str, wait: float, poll: float, why: str,
                      expected: str) -> list[Package]:
    """Poll until every package is served or `wait` seconds pass; the ones still missing.

    One served from a commit other than `expected` ends the wait at once: no amount of waiting fixes it.
    """
    missing = list(packages)
    deadline = time.monotonic() + wait
    while True:
        commits = served_commits(missing, index)
        refuse_mixed(missing, commits, expected, why)
        missing = [p for p, c in zip(missing, commits) if c is None]
        if not missing or time.monotonic() >= deadline:
            return missing
        print(f"    {why}: waiting for {len(missing)} -- {', '.join(p.id for p in missing[:6])}"
              f"{' ...' if len(missing) > 6 else ''}", flush=True)
        time.sleep(min(poll, max(0.0, deadline - time.monotonic())))


# ------------------------------------------------------------------ commands

NUGET_TOKEN_ENDPOINT = "https://www.nuget.org/api/v2/token"


class Keys:
    """The key a push sends: a fixed one from the environment, or nuget.org's temporary trusted-publishing key."""

    def __init__(self, args: argparse.Namespace):
        self.user = args.trusted_publisher
        self.life = args.key_life
        self.key = ""
        self.taken = 0.0
        if args.api_key_env:
            self.key = os.environ.get(args.api_key_env, "")
            if not self.key:
                raise SetError(f"${args.api_key_env} is empty")

    def current(self) -> str:
        if self.user and (not self.key or time.monotonic() - self.taken > self.life):
            self.key = self.exchange()
            self.taken = time.monotonic()
            if os.environ.get("GITHUB_ACTIONS") == "true":
                # The runner hides it from every later line of the log, not only from what this script prints.
                print(f"::add-mask::{self.key}", flush=True)
        return self.key

    def exchange(self) -> str:
        # A stand-in for tests, as PUSH_CMD is for the push: a command that prints a key.
        stand_in = os.environ.get("TRUSTED_KEY_CMD")
        if stand_in:
            return subprocess.run(shlex.split(stand_in), capture_output=True, text=True, check=True).stdout.strip()
        request_url = os.environ.get("ACTIONS_ID_TOKEN_REQUEST_URL")
        request_token = os.environ.get("ACTIONS_ID_TOKEN_REQUEST_TOKEN")
        if not request_url or not request_token:
            raise SetError("--trusted-publisher needs the job's OIDC token: give the job `permissions: id-token: write`")
        try:
            oidc = json.loads(fetch_with(f"{request_url}&audience=https://www.nuget.org",
                                         {"Authorization": f"Bearer {request_token}"}))["value"]
            answer = json.loads(fetch_with(NUGET_TOKEN_ENDPOINT, {
                "Authorization": f"Bearer {oidc}", "Content-Type": "application/json", "User-Agent": "rask-publish",
            }, json.dumps({"username": self.user, "tokenType": "ApiKey"}).encode()))
        except (urllib.error.URLError, KeyError, ValueError) as problem:
            raise SetError(f"nuget.org gave no temporary key for {self.user} ({problem}); "
                           "check the trusted publishing policy names this repository and workflow file") from problem
        key = answer.get("apiKey", "")
        if not key:
            raise SetError(f"nuget.org's token answer for {self.user} carried no apiKey")
        return key


def fetch_with(url: str, headers: dict[str, str], body: bytes | None = None) -> bytes:
    request = urllib.request.Request(url, data=body, headers=headers, method="POST" if body is not None else "GET")
    with urllib.request.urlopen(request, timeout=60) as response:
        return response.read()


def summary(text: str) -> None:
    print(text, flush=True)
    target = os.environ.get("GITHUB_STEP_SUMMARY")
    if target:
        with open(target, "a", encoding="utf-8") as out:
            out.write(text + "\n\n")


def output(name: str, value: str) -> None:
    target = os.environ.get("GITHUB_OUTPUT")
    if target:
        with open(target, "a", encoding="utf-8") as out:
            out.write(f"{name}={value}\n")


def describe(packages: list[Package]) -> str:
    return f"**{packages[0].version}**, packed from commit `{packages[0].commit or 'unknown'}` ({len(packages)} packages)"


def cmd_plan(args: argparse.Namespace) -> int:
    packages = load_set(args.directory)
    check_against_projects(packages, args.projects)
    for package in packages:
        print(f"{package.level}\t{package.id}\t{package.version}")
    return 0


def commit_of(packages: list[Package]) -> str:
    """The commit the set was packed from -- required wherever the feed's copy is compared with it."""
    if not packages[0].commit:
        raise SetError("the set names no repository commit, so it cannot be told apart from another commit's")
    return packages[0].commit


def cmd_push(args: argparse.Namespace) -> int:
    packages = load_set(args.directory)
    check_against_projects(packages, args.projects)
    # Every package names the commit it was packed from: one that names none (an empty commit, or no <repository>
    # at all) proves nothing about which build it is, so it is never pushed -- a nightly's nuspec commit IS the
    # main sha it claims, and the only proof of it.
    unnamed = sorted(p.id for p in packages if not p.commit)
    if unnamed:
        raise SetError("no repository commit in the nuspec of " + ", ".join(unnamed)
                       + ": a package that names no commit is never published")
    if args.commit and packages[0].commit != args.commit:
        raise SetError(f"packed from {packages[0].commit}, but asked to publish {args.commit}")
    if args.gate_index:
        # Before the first push: a version already served from another commit is refused whole, and loudly.
        # Served from this one, it is a re-run finishing what an earlier attempt started.
        expected = commit_of(packages)
        refuse_mixed(packages, served_commits(packages, args.gate_index), expected, "before pushing")
    keys = Keys(args)

    output = os.environ.get("GITHUB_OUTPUT")
    if output:
        with open(output, "a", encoding="utf-8") as out:
            out.write(f"version={packages[0].version}\ncommit={packages[0].commit}\n")
    summary(f"Publishing {describe(packages)} to `{args.source}`.")

    served: set[str] = set()
    pushed: set[str] = set()
    waves = waves_of(packages, args.waves)
    unit = "level" if len(waves) == len(levels_of(packages)) else "wave"
    # Wave after wave, never two at once: the order IS the guarantee. By default a wave is one level.
    for number, wave in enumerate(waves):
        # What this wave depends on that an EARLIER wave pushed; a dependency inside the wave cannot be waited for.
        needed = [p for p in packages if p.key in pushed and p.key not in served
                  and any(p.key in q.depends_on for q in wave)]
        if args.gate_index and needed:
            missing = wait_until_served(needed, args.gate_index, args.wait, args.poll, f"{unit} {number}", expected)
            if missing:
                summary(f"**Stopped before {unit} {number}**: after {args.wait:g} s the feed still does not serve "
                        + ", ".join(f"`{p.id}`" for p in missing)
                        + ". Nothing that depends on them was pushed. Re-run this job to finish the version.")
                return 1
            served.update(p.key for p in needed)

        print(f"==> {unit} {number}: {', '.join(p.id for p in wave)}", flush=True)
        failed = push_all([p.path for p in wave], args, keys.current())
        if failed:
            summary(f"**Push failed at {unit} {number}**: " + ", ".join(f"`{name}`" for name in failed)
                    + (". Nothing that depends on them was pushed." if len(waves) > 1 else ".")
                    + " Re-run this job to finish the version.")
            return 1
        pushed.update(p.key for p in wave)

    order = "dependencies first" if unit == "level" else f"in {len(waves)} wave{'s' if len(waves) > 1 else ''}"
    summary(f"Pushed {describe(packages)}, {order}.")
    return 0


def cmd_verify(args: argparse.Namespace) -> int:
    packages = load_set(args.directory)
    missing = wait_until_served(packages, args.index, args.wait, args.poll, "verify", commit_of(packages))
    if missing:
        late = (f"{describe(packages)} -- after {args.wait:g} s `{args.index}` still does not serve "
                + ", ".join(f"`{p.id}`" for p in missing) + ".")
        if not args.late_ok:
            summary(f"**Incomplete**: {late}")
            return 1
        # Pushed and accepted: the feed validates it in its own time, which is no failure of this version.
        summary(f"**Not served yet**: {late}")
        print(f"::warning::{packages[0].version} is pushed; {args.index} does not serve {len(missing)} of its "
              f"{len(packages)} packages yet.", flush=True)
        output("served", "false")
        return 0
    summary(f"Complete: `{args.index}` serves {describe(packages)}, every package from that commit.")
    output("served", "true")
    return 0


def cmd_registered(args: argparse.Namespace) -> int:
    """Wait until `dotnet tool install <id> --version <version>` finds it. A feed that is late is a warning: the version is pushed and served."""
    deadline = time.monotonic() + args.wait
    while not registered(args.id, args.version, REGISTRATIONS.get(args.index, args.index)):
        if time.monotonic() >= deadline:
            print(f"::warning::{args.index} does not list {args.id} {args.version} for installing after {args.wait:g} s.", flush=True)
            output("listed", "false")
            return 0
        print(f"    waiting for {args.index} to list {args.id} {args.version}", flush=True)
        time.sleep(min(args.poll, max(0.0, deadline - time.monotonic())))
    output("listed", "true")
    return 0


def cmd_fetch(args: argparse.Namespace) -> int:
    """The whole set at one version, downloaded from the feed, when the feed serves every package of it from THIS commit.

    A nightly whose commit was packed and pushed already (a re-run, a second trigger for the same commit, a push that
    succeeded under a rolling release that did not) is not packed or pushed again: nightly.yml takes these instead.
    Exit 0 with the set in <dir>; 1 when any package is missing or from another commit — then it is packed as before.
    """
    ids = sorted(declared_ids(args.projects))
    if not ids:
        raise SetError(f"{args.projects} declares no package")
    wanted = [Package(pid, args.version, Path(), args.commit) for pid in ids]
    commits = served_commits(wanted, args.index)
    absent = [p.id for p, c in zip(wanted, commits) if c != args.commit]
    if absent:
        print(f"fetch: the feed does not serve all of {args.version} from {args.commit} "
              f"({len(absent)} missing or another commit's, e.g. {', '.join(absent[:4])}) -- pack it.")
        return 1
    args.directory.mkdir(parents=True, exist_ok=True)
    listing = INDEXES.get(args.index, args.index)
    version = args.version.lower().partition("+")[0]
    for package in wanted:
        url = listing.rpartition("index.json")[0].format(id=package.key) + f"{version}/{package.key}.{version}.nupkg"
        try:
            (args.directory / f"{package.key}.{version}.nupkg").write_bytes(fetch(url))
        except (urllib.error.URLError, OSError) as problem:
            print(f"fetch: {package.id} {version} did not download ({problem}) -- pack it.")
            return 1
    packages = load_set(args.directory)
    check_against_projects(packages, args.projects)
    if {p.commit for p in packages} != {args.commit} or {p.version for p in packages} != {args.version}:
        print(f"fetch: the downloaded set is not {args.version} from {args.commit} -- pack it.")
        return 1
    summary(f"Already published: {describe(packages)} -- taken from `{args.index}`, not packed or pushed again.")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.partition("\n")[0])
    commands = parser.add_subparsers(dest="command", required=True)

    plan = commands.add_parser("plan", help="print level, id and version in push order")
    plan.set_defaults(run=cmd_plan)

    push = commands.add_parser("push", help="push the set, dependencies first")
    push.add_argument("--source", required=True)
    key = push.add_mutually_exclusive_group()
    key.add_argument("--api-key-env", help="the environment variable holding the key (never the key)")
    key.add_argument("--trusted-publisher", metavar="USER",
                     help="nuget.org profile name: a temporary key from the job's OIDC token, renewed per level")
    push.add_argument("--key-life", type=float, default=2400,
                      help="seconds a temporary key is used before a new one is asked for (it lives 3600)")
    push.add_argument("--gate-index", help="nuget.org, or a URL with {id}: wait here for dependencies")
    push.add_argument("--log", help="append each package's accepted push output here")
    push.add_argument("--commit", help="the commit the set must have been packed from")
    push.add_argument("--timeout", type=int, default=900, help="seconds, per push request")
    push.add_argument("--attempts", type=int, default=5)
    push.add_argument("--backoff", type=float, default=15, help="seconds before the second attempt; doubles")
    push.add_argument("--throttle-wait", type=float, default=60, help="floor after a 429 with no Retry-After")
    push.add_argument("--max-wait", type=float, default=600, help="ceiling on any one retry wait")
    push.add_argument("--jobs", type=int, default=4, help="pushes at once inside one wave")
    push.add_argument("--waves", type=int, default=0,
                      help="fold the levels into N pushes, the gate waiting only between them; 1 pushes the "
                           "whole set at once; 0 (the default) is a wave per level")
    push.set_defaults(run=cmd_push)

    verify = commands.add_parser("verify", help="wait until the feed serves every package of the set")
    verify.add_argument("--index", default="nuget.org", help="nuget.org, or a URL with {id}")
    verify.add_argument("--late-ok", action="store_true",
                        help="a feed that does not serve all of it in time is a warning and served=false, not a failure")
    verify.set_defaults(run=cmd_verify)

    fetch_ = commands.add_parser("fetch", help="download the set when the feed already serves all of it from this commit")
    fetch_.add_argument("--index", default="nuget.org", help="nuget.org, or a URL with {id}")
    fetch_.add_argument("--projects", type=Path, required=True)
    fetch_.add_argument("--version", required=True)
    fetch_.add_argument("--commit", required=True)
    fetch_.set_defaults(run=cmd_fetch)

    registered_ = commands.add_parser("registered", help="wait until the feed lists one package's version for `dotnet tool install`")
    registered_.add_argument("id")
    registered_.add_argument("version")
    registered_.add_argument("--index", default="nuget.org", help="nuget.org, or a URL with {id}")
    registered_.set_defaults(run=cmd_registered)

    for command in (plan, push, verify, fetch_):
        command.add_argument("directory", type=Path)
    for command in (plan, push):
        command.add_argument("--projects", type=Path, help="src: the set must be the packable projects under it")
    for command in (push, verify, registered_):
        command.add_argument("--wait", type=float, default=1800, help="seconds to wait for the feed")
        command.add_argument("--poll", type=float, default=15)

    args = parser.parse_args()
    try:
        return args.run(args)
    except SetError as problem:
        summary(f"**Not published**: {problem}.")
        return 2
    except MixedVersion as problem:
        summary(f"**MIXED VERSION**: {problem}.")
        return 3


if __name__ == "__main__":
    sys.exit(main())
