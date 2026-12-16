"""What the CLDR followers share (cldr-money, cldr-text, cldr-supplemental): which languages are written, how a
regional locale hangs on its parent and is cut down to what differs from it, and how a run's files are written,
checked against, and held to the owner's growth budget.

Data is Unicode CLDR's JSON packages on npm (Unicode License v3), read in memory through npm.py.
"""
import gzip
import json
import re

from upstream import ROOT, ShapeChanged

CORE = "cldr-core"
PARENTS = "package/supplemental/parentLocales.json"
COVERAGE = "package/coverageLevels.json"
COVERED = {"modern", "moderate"}
LICENCE_FILE = "package/LICENSE"
CORE_BASE = (PARENTS, COVERAGE, LICENCE_FILE)
PLURALS = {"zero", "one", "two", "few", "many", "other"}


def literal(value):
    return json.dumps(value, ensure_ascii=False)


def language_of(locale):
    return locale.split("-")[0]


def core_base(files, version):
    """The parent locales and coverage levels of a cldr-core release's files, as (parents, coverage)."""
    for wanted in CORE_BASE:
        if wanted not in files:
            raise ShapeChanged(f"no {wanted} in {CORE} {version}")
    parents = json.loads(files[PARENTS])["supplemental"]["parentLocales"]["parentLocale"]
    coverage = json.loads(files[COVERAGE])["effectiveCoverageLevels"]
    return parents, coverage


def likely_subtags(data, coverage):
    """The likely subtags Rask carries, the one table both CldrData and the app's home region read
    (CldrLikelySubtags.g.cs, written by cldr-supplemental): every language CLDR's coverage names, at any level, and its
    script forms ("hu", "zh-Hant"), every region ("und-HU") and every script ("und-Latn") — not the 7,600 languages of
    ISO 639-3. cldr-money reads the same entries for a browser app's home zones (Rask.Wasm.HomeZones.g.props)."""
    languages = {language_of(l) for l in coverage} - {"root", "und"}
    keep = {}
    for key, tag in data.items():
        parts = key.split("-")
        own = parts[0] in languages and (len(parts) == 1 or (len(parts) == 2 and re.fullmatch(r"[A-Z][a-z]{3}", parts[1])))
        if own or re.fullmatch(r"und|und-[A-Z]{2}|und-[A-Z][a-z]{3}", key):
            keep[key] = tag
    for key, tag in (("hu", "hu-Latn-HU"), ("und-HU", "hu-Latn-HU")):
        if keep.get(key) != tag:
            raise ShapeChanged(f"CLDR's likely subtags no longer say {key} is {tag} (they say {keep.get(key)})")
    return dict(sorted(keep.items()))


def region_of(tag):
    """The region of a full tag ("hu-Latn-HU" -> "HU"), or None where its last subtag is none (an area, "001")."""
    last = tag.split("-")[-1]
    return last if re.fullmatch(r"[A-Z]{2}", last) else None


def parent_of(locale, parents):
    if locale in parents:
        return parents[locale]
    return locale[:locale.rfind("-")] if "-" in locale else "root"


def covered_languages(coverage, available):
    """The languages written: CLDR covers them at the modern or moderate level, and the release has data for them."""
    return sorted({language_of(l) for l, level in coverage.items() if level in COVERED and "-" not in l and l in available})


def locales_of(language, available, coverage, named):
    """A language's locales: itself, and the regional ones CLDR covers or at least names."""
    locales = sorted(l for l in available if language_of(l) == language and (l == language or coverage.get(l) in COVERED or l in named))
    return locales if language in locales else []


def leaf(value):
    """Whether a value is one thing to the diff and the reader: anything but a dictionary, and a plural map."""
    return not isinstance(value, dict) or not value or set(value) <= PLURALS


def cut(mine, theirs):
    """`mine` without what `theirs` has the same: dictionaries are cut key by key, anything else whole."""
    out = {}
    for key, value in mine.items():
        other = theirs.get(key) if isinstance(theirs, dict) else None
        if leaf(value) or not isinstance(other, dict):
            if other != value:
                out[key] = value
        else:
            inner = cut(value, other)
            if inner:
                out[key] = inner
    return out


def plural_map(values):
    """A plural map as CLDR counts give it ({"one": a, "other": b}): one text where every count reads the same."""
    if set(values.values()) == {values.get("other")} and "other" in values:
        return values["other"]
    return {k: v for k, v in values.items() if k == "other" or v != values.get("other")}


def locale_entries(language, locales, own, parents, sections):
    """{locale: entry} for a language: each locale's `sections` (own(locale) gives {section: dict}), cut to what
    differs from its parent's, with the parent named; a regional locale that differs in nothing is just its parent."""
    written = {}
    for locale in locales:
        mine = own(locale)
        up = parent_of(locale, parents)
        if locale != language and up in locales:
            theirs = own(up)
            mine = {s: cut(mine[s], theirs[s]) for s in sections}
            entry = {"parent": up}
        else:
            entry = {}
        if locale != language and "parent" in entry and not any(mine[s] for s in sections):
            written[locale] = entry
            continue
        for s in sections:
            entry[s] = dict(sorted(mine[s].items()))
        written[locale] = entry
    return written


def stale_files(directory, pattern, outputs):
    """The committed files in `directory` whose names match `pattern` that this run no longer writes."""
    if not directory.exists():
        return []
    return [p for p in directory.iterdir() if re.fullmatch(pattern, p.name) and p not in outputs]


def packed(texts):
    """What a set of files weighs on the wire: gzip -9 of each, summed (stdlib has no brotli; brotli is the smaller)."""
    return sum(len(gzip.compress(t.encode("utf-8"), 9, mtime=0)) for t in texts)


def write_outputs(outputs, check, stale, generator, budget=None):
    """Write each {path: text}; with `check`, raise ShapeChanged when any committed file differs instead. `stale`
    paths are removed. `budget` (bytes, the owner's maxGrowthBytes in followers.json): a run whose files weigh more
    than that over what is committed, packed, writes nothing and raises — a person decides. No committed file yet
    means the first run, which is no growth."""
    if check:
        wrong = sum(1 for path, text in outputs.items() if not path.exists() or path.read_text(encoding="utf-8") != text)
        if wrong or stale:
            raise ShapeChanged(f"{wrong + len(stale)} generated file(s) are stale — run: {generator}")
        return
    if budget is not None:
        before = [p.read_text(encoding="utf-8") for p in outputs if p.exists()]
        if before:
            grew = packed(outputs.values()) - packed(before)
            if grew > budget:
                raise ShapeChanged(f"{generator}: the release grows its files by {grew} bytes packed, past the {budget} the owner "
                                   f"lets them grow unattended (maxGrowthBytes, scripts/upstream/followers.json)")
    for path in stale:
        path.unlink()
    for path, text in outputs.items():
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")


def budget_of(name):
    """maxGrowthBytes of the follower `name` in the registry, or None where it names none."""
    registry = json.loads((ROOT / "scripts/upstream/followers.json").read_text(encoding="utf-8"))
    for follower in registry["followers"]:
        if follower["name"] == name:
            return follower.get("maxGrowthBytes")
    return None
