#!/usr/bin/env python3
"""Line and branch coverage of the shipped packages, out of the unit shards' own test runs, and its ratchet.

No test runs twice for this. Each "unit K/N" job runs its test projects with coverlet's VSTest collector on
(RASK_COVERAGE=1, scripts/lib/dotnet-test.sh), which writes one Cobertura file per test project beside its TRX.
This script turns those into one figure per PACKAGE (an assembly built from src/<name>/), and the figure only
ever goes up: scripts/coverage-baseline.json is the committed floor, and CI fails when a package falls under it.

    coverage.py shard   <results-dir> <out.json> [--part NAME] [--project NAME]
        Fold every Cobertura file under <results-dir> (one per test project) into one shard file: per package,
        per source line, whether any test project hit it and its best branch count; and per test project, the
        packages it reached. Prints that shard's table (and appends it to $GITHUB_STEP_SUMMARY). With --project,
        that test project's files alone, quietly: the file the test-result cache keeps beside a pass, so a run
        that skips the suite still counts its figures (scripts/lib/test_cache.py restore).

    coverage.py merge   <shard-dir> <out.json> [--baseline FILE] [--check]
        Union every shard file under <shard-dir> into the run's figure per package, print the table (and append it
        to $GITHUB_STEP_SUMMARY). With --check, fail when a package is under its floor in the baseline by more
        than the tolerance — but only a package whose every contributing test project (as the baseline records
        them) ran in this run: a scoped run that reached two of a package's twelve test projects measures a
        twelfth of what the floor was set against. Whatever changes a package reaches every test project that
        references it, so a change that can lower a package's figure is a change that measures all of it; a
        change to one test project alone is measured on the daily full run. The floor's list is as old as its
        last raise, so a package is also held only when every measuring test project that references it ran
        (the project graph, scripts/lib/affected_projects.py): a commit that adds code only another test
        project covers leaves the list short, and a later scoped run that ran the listed projects alone
        measured less than the floor (Rask.Testing.Data under the tiptap follow, 2026-12-09).

    coverage.py settings [--branches] <results-dir> <dotnet test arguments...>
        The runsettings a coverage run passes with --settings: tests/coverage.runsettings, merged with the test
        project's own <RunSettingsFilePath> when it has one (the hot-reload suites set an environment variable
        there), since --settings replaces that file rather than adding to it. Prints the path. --branches adds
        coverlet's json format beside Cobertura (a half of a split suite, above).

    coverage.py raise   <merged.json> [--baseline FILE] [--allow-drop PACKAGE ...]
        Raise the committed floor to a run's figure (the coverage-merged artifact of a whole run: `gh run
        download <id> -n coverage-merged`). A package's floor never goes down here unless it is named with
        --allow-drop, which is for a package whose code was deleted or moved, said in the commit.

Union semantics: a line is covered when any test project hit it; a line's branches are the most any one test
project covered of them (Cobertura gives a count, not which ones, so two projects covering different halves of a
switch read as half — the figure can only understate). The halves of a test project run in two
(scripts/lib/unit_split.py) are one project's run: they write coverlet's coverage.json too (settings --branches), which
names each branch, and a line's branches covered by such halves are the union of the ones they name — exact, so a
suite split in two measures what it measured whole.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import sys
import xml.etree.ElementTree as ET
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import affected_projects  # noqa: E402  (the one project graph)

ROOT = Path(__file__).resolve().parents[2]
BASELINE = ROOT / "scripts" / "coverage-baseline.json"
# How far a package may move under its floor before the ratchet calls it a drop: timing-dependent paths (a retry, a
# timeout branch) are hit on one run and not the next, and that is no lost test. 0.3 points, or SLACK lines (branches)
# of the package when that is more: in a small package one branch is a whole point (Rask.Outbox's claim race, 0.42).
TOLERANCE = 0.3
SLACK = int(os.environ.get("RASK_COVERAGE_SLACK", "3"))  # the test sets it to 0, its packages being four lines long
COND = re.compile(r"\((\d+)/(\d+)\)")


def shipped_packages() -> set[str]:
    """The assemblies built from src/: what the figures are about. The site is an app, not a package."""
    names = set()
    for csproj in (ROOT / "src").glob("*/*.csproj"):
        if csproj.stem == csproj.parent.name and not csproj.stem.startswith("Rask.Site"):
            names.add(csproj.stem)
    return names


def norm_path(path: str, sources: list[str] | None = None) -> str:
    """A source path relative to the repository, whichever checkout or source root the PDB recorded it under.

    coverlet writes a class's file relative to one of the report's <source> roots when it names several (one per
    drive or common prefix it found), so the same file can read "WireJson.cs" in one report and
    "src/Rask.Wire/WireJson.cs" in another; the root it is under is the one where the file exists (the shard folds its
    reports on the machine that ran them).
    """
    path = path.replace("\\", "/")
    if sources and not path.startswith("/"):
        for root in sources:
            candidate = os.path.join(root, path)
            if os.path.exists(candidate):
                path = candidate.replace("\\", "/")
                break
    for marker in ("/src/", "/tests/"):
        at = path.find(marker)
        if at >= 0:
            return path[at + 1:]
    return path.lstrip("/")


def read_cobertura(path: Path, wanted: set[str]) -> dict[str, dict[str, dict[int, list[int]]]]:
    """package -> file -> line -> [hit, branches covered, branches]."""
    out: dict[str, dict[str, dict[int, list[int]]]] = {}
    package = None
    filename = None
    in_class_lines = False
    depth_method = 0
    sources: list[str] = []
    for event, elem in ET.iterparse(path, events=("start", "end")):
        tag = elem.tag
        if event == "end" and tag == "source" and elem.text:
            sources.append(elem.text.strip())
            continue
        if event == "start":
            if tag == "package":
                name = elem.get("name", "")
                package = out.setdefault(name, {}) if name in wanted else None
            elif tag == "class" and package is not None:
                filename = norm_path(elem.get("filename", ""), sources)
                # What a generator or an MSBuild task wrote is its own tests' subject, not the package's; the
                # runsettings' ExcludeByFile misses a source generator's virtual paths, so they are left out here too.
                if "/obj/" in filename or filename.endswith(".g.cs"):
                    filename = None
            elif tag == "method":
                depth_method += 1
            elif tag == "lines" and depth_method == 0:
                in_class_lines = True
            continue
        if tag == "line" and in_class_lines and package is not None and filename is not None:
            number = int(elem.get("number", "0"))
            hit = 1 if int(elem.get("hits", "0")) > 0 else 0
            bc = bt = 0
            if elem.get("branch") == "True":
                m = COND.search(elem.get("condition-coverage", ""))
                if m:
                    bc, bt = int(m.group(1)), int(m.group(2))
            lines = package.setdefault(filename, {})
            old = lines.get(number)
            if old is None:
                lines[number] = [hit, bc, bt]
            else:
                old[0] = max(old[0], hit)
                if bt > old[2] or (bt == old[2] and bc > old[1]):
                    old[1], old[2] = bc, bt
        elif tag == "lines":
            in_class_lines = False
        elif tag == "method":
            depth_method -= 1
        elif tag == "class":
            filename = None
        elif tag == "package":
            package = None
            elem.clear()
    return out


def read_branches(path: Path, wanted: set[str]) -> dict[str, dict[str, dict[int, tuple[int, set[str]]]]]:
    """package -> file -> line -> (branches, the ones covered), out of coverlet's coverage.json."""
    out: dict = {}
    data = json.loads(path.read_text(encoding="utf-8"))
    for module, files in data.items():
        package = module[:-4] if module.endswith(".dll") else module
        if package not in wanted:
            continue
        for filename, classes in files.items():
            rel = norm_path(filename)
            if "/obj/" in rel or rel.endswith(".g.cs"):
                continue
            lines = out.setdefault(package, {}).setdefault(rel, {})
            for cls, methods in classes.items():
                for method, body in methods.items():
                    for b in body.get("Branches", []):
                        ident = hashlib.sha256(f"{cls}|{method}|{b['Offset']}|{b['EndOffset']}|{b['Path']}|{b['Ordinal']}"
                                               .encode()).hexdigest()[:12]
                        total, hits = lines.setdefault(int(b["Line"]), (0, set()))
                        if b.get("Hits", 0) > 0:
                            hits.add(ident)
                        lines[int(b["Line"])] = (total + 1, hits)
    return out


def attach_branches(cobertura: dict, branches: dict) -> None:
    """Each line's covered branches by name, where coverage.json counts the line's branches as Cobertura does."""
    for pkg, files in cobertura.items():
        for f, lines in files.items():
            named = branches.get(pkg, {}).get(f, {})
            for n, value in lines.items():
                total, hits = named.get(n, (None, set()))
                if value[2] and total == value[2] and len(hits) >= value[1]:
                    value[3:] = [sorted(hits)]


def read_report(cob: Path, wanted: set[str]) -> dict:
    """A test project's Cobertura file, with its branches named when coverage.json lies beside it."""
    packages = read_cobertura(cob, wanted)
    beside = cob.with_name("coverage.json")
    if beside.is_file():
        attach_branches(packages, read_branches(beside, wanted))
    return packages


def fold(into: dict, packages: dict) -> None:
    """Union one package -> file -> line map into another (the semantics in the module docstring)."""
    for pkg, files in packages.items():
        dst_files = into.setdefault(pkg, {})
        for f, lines in files.items():
            dst = dst_files.setdefault(f, {})
            for n, value in lines.items():
                n = int(n)
                hit, bc, bt = value[:3]
                ids = value[3] if len(value) > 3 else None
                old = dst.get(n)
                if old is None:
                    dst[n] = [hit, bc, bt] + ([sorted(ids)] if ids is not None else [])
                    continue
                old[0] = max(old[0], hit)
                if bt > old[2] or (bt == old[2] and bc > old[1]):
                    old[1], old[2] = bc, bt
                if ids is not None:
                    # The named branches of the same line, as the same compile counts them: their union.
                    if len(old) > 3:
                        old[3] = sorted(set(old[3]) | set(ids))
                    else:
                        old.append(sorted(ids))


def covered(value: list) -> int:
    """A line's covered branches: the best count any test project had, or the union the halves of one named."""
    bc, bt = value[1], value[2]
    if len(value) > 3:
        bc = max(bc, len(value[3]))
    return min(bc, bt)


def figures(packages: dict) -> dict[str, dict[str, float | int]]:
    out = {}
    for pkg, files in sorted(packages.items()):
        lc = lv = bc = bv = 0
        for lines in files.values():
            for value in lines.values():
                lv += 1
                lc += value[0]
                bc += covered(value)
                bv += value[2]
        out[pkg] = {
            "lines": lv,
            "line": round(100.0 * lc / lv, 2) if lv else 0.0,
            "branches": bv,
            "branch": round(100.0 * bc / bv, 2) if bv else 100.0,
        }
    return out


def table(title: str, figs: dict, baseline: dict | None = None, checked: set[str] | None = None) -> str:
    rows = [f"### {title}", "", "| package | line % | branch % | lines | floor (line / branch) |", "|---|---:|---:|---:|---|"]
    for pkg, f in sorted(figs.items(), key=lambda kv: kv[1]["line"]):
        floor = ""
        if baseline and pkg in baseline:
            b = baseline[pkg]
            floor = f"{b['line']:.2f} / {b['branch']:.2f}" + ("" if checked is None or pkg in checked else " (not all its tests ran)")
        rows.append(f"| {pkg} | {f['line']:.2f} | {f['branch']:.2f} | {f['lines']} | {floor} |")
    return "\n".join(rows) + "\n"


def summary(text: str) -> None:
    print(text)
    target = os.environ.get("GITHUB_STEP_SUMMARY")
    if target:
        with open(target, "a", encoding="utf-8") as fh:
            fh.write(text + "\n")


def encode(packages: dict) -> dict:
    return {p: {f: [[n, *v] for n, v in sorted(lines.items())] for f, lines in files.items()} for p, files in packages.items()}


def decode(packages: dict) -> dict:
    return {p: {f: {row[0]: row[1:] for row in rows} for f, rows in files.items()} for p, files in packages.items()}


def cmd_shard(args: argparse.Namespace) -> int:
    wanted = shipped_packages()
    results = Path(args.results)
    union: dict = {}
    projects: dict[str, list[str]] = {}
    # <results>/<test project>/<run guid>/coverage.cobertura.xml (RaskTestResults, tests/Directory.Build.props)
    cobs = [cob for cob in sorted(results.rglob("coverage.cobertura.xml"))
            if not args.project or cob.relative_to(results).parts[0] == args.project]
    # Read side by side, folded in the files' order: a unit shard's seven were 10 s one after another on the run's
    # last gate (ci run 50499863327).
    if len(cobs) > 1:
        with ProcessPoolExecutor(max_workers=min(len(cobs), os.cpu_count() or 1)) as pool:
            read = list(pool.map(read_report, cobs, [wanted] * len(cobs)))
    else:
        read = [read_report(cob, wanted) for cob in cobs]
    for cob, one in zip(cobs, read):
        project = cob.relative_to(results).parts[0]
        reached = sorted(p for p, files in one.items() if any(v[0] for lines in files.values() for v in lines.values()))
        projects[project] = sorted(set(projects.get(project, [])) | set(reached))
        fold(union, one)
    out = {"part": args.part, "projects": projects, "packages": encode(union)}
    Path(args.out).parent.mkdir(parents=True, exist_ok=True)
    Path(args.out).write_text(json.dumps(out, separators=(",", ":")), encoding="utf-8")
    if not projects:
        print(f"coverage: no Cobertura file under {results} — nothing measured.")
        return 0
    if args.project:
        return 0
    summary(table(f"Coverage measured by {args.part or 'this run'} ({len(projects)} test project(s); the run's merged figure is the coverage job's)", figures(union)))
    return 0


def referencing_tests(packages: set[str], measuring: set[str]) -> dict[str, set[str]]:
    """Per package, the measuring test projects that reference it, directly or through another project."""
    try:
        graph = affected_projects.Graph(ROOT)
    except affected_projects.Full:
        return {}
    out: dict[str, set[str]] = {}
    for pkg in packages:
        reached = graph.closure({f"src/{pkg}/{pkg}.csproj"})
        out[pkg] = {Path(p).stem for p in reached if p.startswith("tests/")} & measuring
    return out


def load_baseline(path: Path) -> dict:
    if not path.exists():
        return {}
    return json.loads(path.read_text(encoding="utf-8")).get("packages", {})


def cmd_merge(args: argparse.Namespace) -> int:
    union: dict = {}
    projects: dict[str, list[str]] = {}
    for shard in sorted(Path(args.shards).rglob("*.json")):
        data = json.loads(shard.read_text(encoding="utf-8"))
        fold(union, decode(data.get("packages", {})))
        for proj, pkgs in data.get("projects", {}).items():
            projects[proj] = sorted(set(projects.get(proj, [])) | set(pkgs))
    figs = figures(union)
    contributors: dict[str, list[str]] = {}
    for proj, pkgs in projects.items():
        for p in pkgs:
            contributors.setdefault(p, []).append(proj)
    merged = {"projects": sorted(projects), "packages": {p: {**f, "tests": sorted(contributors.get(p, []))} for p, f in figs.items()}}
    Path(args.out).parent.mkdir(parents=True, exist_ok=True)
    Path(args.out).write_text(json.dumps(merged, indent=1, sort_keys=True) + "\n", encoding="utf-8")

    baseline = load_baseline(Path(args.baseline))
    ran = set(projects)
    measuring = ran | {t for b in baseline.values() for t in b.get("tests", [])}
    referencing = referencing_tests(set(baseline), measuring)
    checked = {p for p, b in baseline.items()
               if b.get("tests") and set(b["tests"]) <= ran and referencing.get(p, set()) <= ran}
    if not projects:
        summary("### Coverage\n\nNo unit shard ran a test project in this run — nothing measured, nothing checked.\n")
        return 0
    summary(table(f"Coverage of the shipped packages ({len(projects)} test projects ran)", figs, baseline, checked))

    if not args.check:
        return 0
    drops = []
    for pkg in sorted(checked):
        b = baseline[pkg]
        f = figs.get(pkg, {"line": 0.0, "branch": 0.0})
        for kind, count in (("line", "lines"), ("branch", "branches")):
            allowed = max(TOLERANCE, 100.0 * SLACK / f[count]) if f.get(count) else TOLERANCE
            if f[kind] < b[kind] - allowed:
                drops.append(f"{pkg}: {kind} coverage {f[kind]:.2f}% is under its floor {b[kind]:.2f}% (tolerance {allowed:.2f})")
    skipped = sorted(set(baseline) - checked)
    if skipped:
        print(f"coverage: {len(skipped)} package(s) not checked — not every test project behind their floor ran in this run: {', '.join(skipped)}")
    if drops:
        summary("**Coverage ratchet: FAILED**\n\n" + "\n".join(f"- {d}" for d in drops) + "\n\nA test that proved a behaviour went away, or new code came without its tests. Restore the test, test the new code, or — when the code itself was deleted — lower that one floor with `scripts/lib/coverage.py raise <merged.json> --allow-drop <package>` and say why in the commit.\n")
        return 1
    print(f"coverage: ratchet held for {len(checked)} package(s).")
    return 0


def cmd_raise(args: argparse.Namespace) -> int:
    merged = json.loads(Path(args.merged).read_text(encoding="utf-8"))["packages"]
    path = Path(args.baseline)
    baseline = load_baseline(path)
    allow = set(args.allow_drop or [])
    changed = []
    for pkg, f in sorted(merged.items()):
        old = baseline.get(pkg)
        new = {"line": f["line"], "branch": f["branch"], "tests": f["tests"]}
        if old is not None and pkg not in allow:
            new["line"] = max(old["line"], f["line"])
            new["branch"] = max(old["branch"], f["branch"])
        if old != new:
            changed.append(f"{pkg}: {old and old['line']} -> {new['line']} line, {old and old['branch']} -> {new['branch']} branch")
        baseline[pkg] = new
    doc = {
        "about": "The coverage floor per shipped package (scripts/lib/coverage.py). Raised by `coverage.py raise`, never lowered by hand.",
        "packages": dict(sorted(baseline.items())),
    }
    path.write_text(json.dumps(doc, indent=1) + "\n", encoding="utf-8")
    print("\n".join(changed) if changed else "coverage: nothing to raise.")
    return 0


def cmd_settings(args: argparse.Namespace) -> int:
    common = ROOT / "tests" / "coverage.runsettings"
    if args.branches:
        tree = ET.parse(common)
        fmt = tree.getroot().find(".//DataCollector/Configuration/Format")
        fmt.text = "cobertura,json"
        common = Path(args.results) / "coverage-branches.runsettings"
        common.parent.mkdir(parents=True, exist_ok=True)
        tree.write(common, encoding="utf-8", xml_declaration=True)
    own = None
    for arg in args.rest:
        if arg.endswith(".csproj") and Path(arg).is_file():
            m = re.search(r"<RunSettingsFilePath>([^<]+)</RunSettingsFilePath>", Path(arg).read_text(encoding="utf-8"))
            if m:
                own = Path(m.group(1).replace("$(MSBuildProjectDirectory)", str(Path(arg).resolve().parent)))
    if own is None or not own.is_file():
        print(common)
        return 0
    merged = ET.parse(own).getroot()
    for child in ET.parse(common).getroot():
        if merged.find(child.tag) is None:
            merged.append(child)
    out = Path(args.results) / "coverage.runsettings"
    out.parent.mkdir(parents=True, exist_ok=True)
    ET.ElementTree(merged).write(out, encoding="utf-8", xml_declaration=True)
    print(out)
    return 0


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    s = sub.add_parser("shard")
    s.add_argument("results")
    s.add_argument("out")
    s.add_argument("--part", default="")
    s.add_argument("--project", default="")
    s.set_defaults(fn=cmd_shard)
    m = sub.add_parser("merge")
    m.add_argument("shards")
    m.add_argument("out")
    m.add_argument("--baseline", default=str(BASELINE))
    m.add_argument("--check", action="store_true")
    m.set_defaults(fn=cmd_merge)
    st = sub.add_parser("settings")
    st.add_argument("--branches", action="store_true")
    st.add_argument("results")
    st.add_argument("rest", nargs=argparse.REMAINDER)
    st.set_defaults(fn=cmd_settings)
    r = sub.add_parser("raise")
    r.add_argument("merged")
    r.add_argument("--baseline", default=str(BASELINE))
    r.add_argument("--allow-drop", nargs="*")
    r.set_defaults(fn=cmd_raise)
    args = ap.parse_args()
    return args.fn(args)


if __name__ == "__main__":
    sys.exit(main())
