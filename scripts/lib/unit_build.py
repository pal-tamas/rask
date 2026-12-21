#!/usr/bin/env python3
"""Build once per run: the compiled outputs of the unit shards' test projects, packed by one job and used by all.

gates.yml's `build` job compiles every test project the run's unit shards will test (run-unit-local.sh,
RASK_UNIT_PART=prebuild — a unit shard's own build, same properties) and packs what the build wrote; each unit
shard unpacks it and tests --no-build. A later run whose build inputs are the same takes the same pack from the
run that made it (a `build` marker of the test-result cache, scripts/lib/test_cache.py) instead of compiling again.

What a pack holds: every file under src/ and tests/ that git ignores and the build wrote (bin/, obj/, and the
bundles some builds write beside their sources, such as src/Rask.Wasm/Browser/rask.wasm.js), plus three of its
own under .rask-build/: the build KEY (test_cache.py union over the projects, kind `build`: every input file, the
SDK, the runner image, the properties), the PROJECTS, and a MANIFEST of every file's SHA-256.

Nothing is trusted that is not verified first: `restore` unpacks into a staging directory, and moves it into the
checkout only when the key is the one THIS checkout computes, the projects are the ones asked for, and every
file is in the manifest with its hash, and nothing else is. Any doubt, and nothing is moved: the shard builds
its own projects, as it did before there was a pack.

    unit_build.py key     <root> <flavour>                projects on stdin -> the build key
    unit_build.py pack    <root> <flavour> <out-file> <key>   projects on stdin -> the pack (the key computed
                                                                  BEFORE the build, on the checkout it built)
    unit_build.py restore <root> <flavour> <pack-file>    projects on stdin -> exit 0 restored, 1 not (and why)
    unit_build.py assets  <root> -                        projects on stdin -> exit 0 when each one's restore is already
                                                                  done: its obj/project.assets.json is there and every
                                                                  package it names is in the package folder it names
    unit_build.py nuget   <root> -                        the packages a restored build's assets name, for the NuGet
                                                                  cache of exactly those (gates.yml): `key=` and `paths<<`
                                                                  lines for $GITHUB_OUTPUT
"""

from __future__ import annotations

import hashlib
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
META = ".rask-build"


# Built beside every set of test projects (run-unit-local.sh: tests read the WASM runtime bundle only its build
# writes), so its inputs are the pack's inputs too.
ALWAYS_BUILT = "src/Rask.Wasm/Rask.Wasm.csproj"


def build_key(root: Path, flavour: str, projects: list[str]) -> str:
    projects = sorted(set(projects) | ({ALWAYS_BUILT} if (root / ALWAYS_BUILT).is_file() else set()))
    return subprocess.run(
        [sys.executable, str(HERE / "test_cache.py"), "union", str(root), "--kind", "build", "--flavour", flavour],
        input="\n".join(projects) + "\n", capture_output=True, text=True, check=True).stdout.strip()


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


# The pack is mostly the SAME assemblies again: every test project's bin/ holds its own copy of everything it references
# (Rask.Core.dll, the framework packages), and obj/ another. Files are packed sorted by name, so the copies of one
# assembly sit side by side, and zstd's long-distance matching (a 1 GiB window) stores each copy as a reference to the
# first. Measured on ci run 48510519709: 6.0 GB of build, 2.15 GB packed without it — minutes of download per shard.
LONG = "--long=30"


def compressor() -> list[str]:
    return ["zstd", "-T0", "-3", LONG, "-q"] if shutil.which("zstd") else ["gzip", "-1"]


def decompressor(pack: Path) -> list[str]:
    with pack.open("rb") as f:
        magic = f.read(4)
    return ["zstd", "-d", LONG, "-q", "-c"] if magic == b"\x28\xb5\x2f\xfd" else ["gzip", "-d", "-c"]


def built_files(root: Path) -> list[str]:
    out = subprocess.run(["git", "-C", str(root), "ls-files", "-z", "--others", "--ignored", "--exclude-standard",
                          "--", "src", "tests"], capture_output=True, text=True, check=True).stdout
    # What the build did not write, though git ignores it too (a site the gate downloaded before it built):
    # RASK_BUILD_PACK_EXCLUDE, space-separated path prefixes.
    exclude = tuple(os.environ.get("RASK_BUILD_PACK_EXCLUDE", "").split())
    files = [p for p in out.split("\0") if p and (root / p).is_file() and not (root / p).is_symlink()
             and not (exclude and p.startswith(exclude))]
    return sorted(files, key=lambda p: (Path(p).name, p))


def pack(root: Path, projects: list[str], out: Path, key: str) -> int:
    files = built_files(root)
    if not files:
        print("unit_build: the build wrote nothing under src/ or tests/ — no pack.", file=sys.stderr)
        return 1
    meta = root / META
    shutil.rmtree(meta, ignore_errors=True)
    meta.mkdir()
    (meta / "key").write_text(key + "\n", encoding="utf-8")
    (meta / "projects").write_text("\n".join(sorted(projects)) + "\n", encoding="utf-8")
    (meta / "manifest").write_text("".join(f"{sha256(root / p)}  {p}\n" for p in files), encoding="utf-8")
    listing = root / META / "files"
    listing.write_text("\0".join([f"{META}/key", f"{META}/projects", f"{META}/manifest", *files]) + "\0",
                       encoding="utf-8")
    out.parent.mkdir(parents=True, exist_ok=True)
    with out.open("wb") as sink:
        tar = subprocess.Popen(["tar", "-c", "-f", "-", "-C", str(root), "--null", "-T", str(listing)],
                               stdout=subprocess.PIPE)
        squeeze = subprocess.run(compressor(), stdin=tar.stdout, stdout=sink, check=False)
        tar.stdout.close()
        if tar.wait() != 0 or squeeze.returncode != 0:
            print("unit_build: packing failed.", file=sys.stderr)
            return 1
    size = sum((root / p).stat().st_size for p in files)
    print(f"unit_build: packed {len(files)} files ({size / 1e6:.0f} MB) of {len(projects)} test projects' build "
          f"into {out} ({out.stat().st_size / 1e6:.0f} MB); key {(meta / 'key').read_text().strip()}")
    shutil.rmtree(meta, ignore_errors=True)
    return 0


def doubt(why: str) -> int:
    print(f"unit_build: not using the pack — {why}. This shard builds its own projects.")
    return 1


def restore(root: Path, flavour: str, projects: list[str], pack_file: Path) -> int:
    if not pack_file.is_file():
        return doubt(f"there is no pack at {pack_file}")
    with tempfile.TemporaryDirectory(dir=os.environ.get("RUNNER_TEMP") or None) as tmp:
        stage = Path(tmp) / "stage"
        stage.mkdir()
        with pack_file.open("rb") as source:
            unpack = subprocess.Popen(decompressor(pack_file), stdin=source, stdout=subprocess.PIPE)
            tar = subprocess.run(["tar", "-x", "-f", "-", "-C", str(stage)], stdin=unpack.stdout, check=False)
            unpack.stdout.close()
            if unpack.wait() != 0 or tar.returncode != 0:
                return doubt("it does not unpack")
        meta = stage / META
        try:
            key = (meta / "key").read_text(encoding="utf-8").strip()
            packed = [p for p in (meta / "projects").read_text(encoding="utf-8").splitlines() if p]
            manifest = [line.split("  ", 1) for line in (meta / "manifest").read_text(encoding="utf-8").splitlines()]
        except OSError:
            return doubt("it has no key, project list or manifest")
        want = build_key(root, flavour, packed)
        if key != want:
            return doubt(f"it was built from other inputs ({key}, this checkout is {want})")
        missing = sorted(set(projects) - set(packed))
        if missing:
            return doubt(f"it does not hold {', '.join(missing)}")
        listed = {}
        for entry in manifest:
            if len(entry) != 2:
                return doubt("its manifest is malformed")
            listed[entry[1]] = entry[0]
        present = sorted(str(p.relative_to(stage)) for p in stage.rglob("*")
                         if (p.is_file() or p.is_symlink()) and not str(p.relative_to(stage)).startswith(META + "/"))
        if sorted(listed) != present:
            extra = sorted(set(present) - set(listed))[:3]
            lost = sorted(set(listed) - set(present))[:3]
            return doubt(f"its files are not its manifest's (extra {extra}, missing {lost})")
        for path, digest in listed.items():
            if (stage / path).is_symlink() or sha256(stage / path) != digest:
                return doubt(f"{path} is not the file the build wrote")
        for project in projects:
            stem = Path(project).stem
            # In any configuration: the devtools family builds Debug (run-devtools-e2e-local.sh), and checking Release
            # alone threw away every devtools pack as "no dll" (ci run 50472207884: 211 s of rebuilding).
            if not list((stage / Path(project).parent / "bin").glob(f"*/*/{stem}.dll")):
                return doubt(f"{project} has no {stem}.dll in it")
        # Verified: into the checkout, over nothing (a fresh checkout holds no ignored file).
        shutil.rmtree(meta)
        for path in listed:
            target = root / path
            target.parent.mkdir(parents=True, exist_ok=True)
            os.replace(stage / path, target)
    print(f"unit_build: restored {len(listed)} files of {len(packed)} test projects' build, verified (key {key}).")
    return 0


def assets(root: Path, projects: list[str]) -> int:
    """Whether a restore of these projects would change nothing: the pack holds each one's obj/ (its assets file, its
    nuget.g.props), so what a restore adds is the packages themselves — and those are the NuGet cache's. Any package the
    assets file names that its package folder lacks (a cache taken from older pins, say) and the restore runs."""
    import json
    for project in projects:
        path = root / Path(project).parent / "obj" / "project.assets.json"
        if not path.is_file():
            print(f"unit_build: {project} has no project.assets.json — restoring", file=sys.stderr)
            return 1
        data = json.loads(path.read_text(encoding="utf-8-sig"))
        folders = [Path(folder) for folder in data.get("packageFolders", {})]
        for name, library in data.get("libraries", {}).items():
            if library.get("type") != "package":
                continue
            if not any((folder / library["path"] / ".nupkg.metadata").is_file() for folder in folders):
                print(f"unit_build: {project} names {name}, which no package folder holds — restoring", file=sys.stderr)
                return 1
    return 0


def nuget(root: Path) -> int:
    """The NuGet packages every restored project's assets name, whole, as one cache key and its paths.

    A gate that tests a build it took from the build cache compiles and restores nothing; what it reads of the NuGet
    folder is these packages (their build files, the VSTest adapters, coverlet's collector). Its own cache of exactly
    them is a fraction of the shared 1 GB one (16-18 s of every gate's setup, 2026-12-21). The key is the sorted
    package list itself, so a pin that moves is a new key; a miss restores the shared cache and saves this one.
    """
    import json
    packages: set[str] = set()
    out = subprocess.run(["git", "-C", str(root), "ls-files", "-z", "--others", "--ignored", "--exclude-standard",
                          "--", "src", "tests"], capture_output=True, text=True, check=True).stdout
    for path in out.split("\0"):
        if not path.endswith("/obj/project.assets.json"):
            continue
        data = json.loads((root / path).read_text(encoding="utf-8-sig"))
        packages |= {lib["path"] for lib in data.get("libraries", {}).values() if lib.get("type") == "package"}
    if not packages:
        return 1
    listed = sorted(packages)
    digest = hashlib.sha256("\n".join(listed).encode()).hexdigest()[:40]
    print(f"key=nuget-slice-v1-{digest}")
    print("paths<<RASK_NUGET_PATHS")
    for package in listed:
        print(f"~/.nuget/packages/{package}")
    print("RASK_NUGET_PATHS")
    print(f"count={len(listed)}")
    return 0


def main() -> int:
    if sys.argv[1:2] == ["nuget"]:
        return nuget(Path(sys.argv[2]).resolve())
    command, root, flavour = sys.argv[1], Path(sys.argv[2]).resolve(), sys.argv[3]
    projects = sorted({line.strip() for line in sys.stdin if line.strip()})
    if command == "key":
        print(build_key(root, flavour, projects))
        return 0
    if command == "pack":
        return pack(root, projects, Path(sys.argv[4]).resolve(), sys.argv[5])
    if command == "restore":
        return restore(root, flavour, projects, Path(sys.argv[4]).resolve())
    if command == "assets":
        return assets(root, projects)
    print(f"unit_build: unknown command {command}", file=sys.stderr)
    return 2


if __name__ == "__main__":
    sys.exit(main())
