#!/usr/bin/env python3
"""Follows Unicode CLDR for the words a language writes around values: lists, relative times, compact numbers, date
intervals, unit names, language names and quotation marks.

Out of CLDR's JSON packages on npm (the latest release of cldr-core, and cldr-misc-full, cldr-dates-full,
cldr-numbers-full, cldr-units-full and cldr-localenames-full of the same version, each read in memory and checked
against the registry's integrity; Unicode License v3) come, for the languages cldr-money covers:

    src/Rask.Core/build/cldr/<lang>.text.json   per locale (a regional one only where it differs from its parent),
                                                 the sections below. Rask.Core.targets embeds the app's languages
                                                 (Rask:Cultures) into the app as Rask.Cldr.<lang>.text.json, where
                                                 CldrData reads them.

Sections (a value is a string, a list, or a plural map; a plural map is {"one": …, "other": …} with a count left out
where it reads as "other", or just the text where every count reads the same):

    lists      "standard" | "or" | "unit", then "-short" | "-narrow"   -> [start, middle, end, two] ("{0}, {1}")
    relative   second|minute|hour|day|week|month|quarter|year, then
               "-short" | "-narrow"  -> {"n": name, "-1"/"0"/"1"/…: "yesterday", "f": future, "p": past (plural maps)}
    compact    "short" | "long"      -> {"3": plural map of "0 E", "4": "00 E", …} (the exponent of the number)
    intervals  "fallback", "ranges", then a skeleton ("yMd") -> {greatest difference ("y"/"M"/"d"/"a"/"h"/"H"/"m"): pattern}
    units      "long" | "short" | "narrow" -> {"_per": "{0}/{1}", "length-kilometer": [name, plural map, per pattern]}
    languages  language code -> name
    quotes     start, end, altStart, altEnd

Every width is written whole (CLDR's files are resolved), so a reader takes the first locale up the parent chain that
has the key: no width falls back to another.

Not here: weekday names in relative times, grammatical cases of units, numbering systems other than latn, MessageFormat.

Usage:  scripts/upstream/cldr-text.py            # regenerate from the latest release
        scripts/upstream/cldr-text.py --check    # exit 1 when the committed files are not that release's

scripts/upstream/follow.sh runs it every day.
"""
import json
import re
import sys

import cldr_common
import npm
from cldr_common import CORE, LICENCE_FILE, PARENTS, COVERAGE, literal, plural_map
from upstream import ROOT, ShapeChanged, follow

MISC, DATES, NUMBERS, UNITS, NAMES = "cldr-misc-full", "cldr-dates-full", "cldr-numbers-full", "cldr-units-full", "cldr-localenames-full"
GENERATOR = "scripts/upstream/cldr-text.py"
DATA = ROOT / "src/Rask.Core/build/cldr"
SECTIONS = ("lists", "relative", "compact", "intervals", "units", "languages", "quotes")
WIDTHS = ("", "-short", "-narrow")
FIELDS = ("second", "minute", "hour", "day", "week", "month", "quarter", "year")
LIST_TYPES = ("standard", "or", "unit")
# The skeletons an interval is asked for: dates, then times. CLDR carries over a hundred; these are the ones a
# date range or a time range is written from.
SKELETONS = ("d", "M", "MMM", "y", "yM", "yMd", "yMMM", "yMMMd", "yMMMM", "yMEd", "yMMMEd", "Md", "MMMd", "MEd", "MMMEd",
             "H", "Hm", "h", "hm", "Hmv", "hmv")
# CLDR's unit ids a value is written with: what a form, a report or a chart carries.
UNIT_IDS = (
    "length-kilometer", "length-meter", "length-centimeter", "length-millimeter", "length-mile", "length-foot",
    "length-inch", "length-yard", "length-nautical-mile",
    "area-square-kilometer", "area-hectare", "area-square-meter", "area-acre", "area-square-foot",
    "mass-kilogram", "mass-gram", "mass-milligram", "mass-tonne", "mass-pound", "mass-ounce",
    "volume-liter", "volume-milliliter", "volume-centiliter", "volume-deciliter", "volume-hectoliter",
    "volume-cubic-meter", "volume-gallon", "volume-gallon-imperial", "volume-fluid-ounce",
    "speed-kilometer-per-hour", "speed-meter-per-second", "speed-mile-per-hour",
    "duration-millisecond", "duration-second", "duration-minute", "duration-hour", "duration-day",
    "duration-week", "duration-month", "duration-year",
    "temperature-celsius", "temperature-fahrenheit",
    "consumption-liter-per-100-kilometer", "consumption-liter-per-kilometer", "consumption-mile-per-gallon",
    "consumption-mile-per-gallon-imperial",
    "energy-kilowatt-hour", "energy-joule", "energy-kilojoule", "energy-calorie", "energy-kilocalorie",
    "power-watt", "power-kilowatt", "power-horsepower",
    "pressure-bar", "pressure-hectopascal", "pressure-pascal",
    "digital-bit", "digital-byte", "digital-kilobyte", "digital-megabyte", "digital-gigabyte", "digital-terabyte",
    "electric-volt", "electric-ampere", "frequency-hertz", "concentr-percent", "concentr-permille", "angle-degree",
)
LOCALE_FILE = re.compile(r"package/main/([^/]+)/([A-Za-z-]+)\.json")


def counts(entry, prefix):
    """A plural map out of CLDR's `<prefix>-count-one`-style keys."""
    held = {k[len(prefix) + len("-count-"):]: v for k, v in entry.items() if k.startswith(prefix + "-count-")}
    return plural_map(held) if held else None


def lists_of(source):
    out = {}
    for kind in LIST_TYPES:
        for width in WIDTHS:
            held = source.get(f"listPattern-type-{kind}{width}")
            if held:
                out[kind + width] = [held["start"], held["middle"], held["end"], held["2"]]
    return out


def relative_of(fields):
    out = {}
    for field in FIELDS:
        for width in WIDTHS:
            held = fields.get(field + width)
            if not held:
                continue
            entry = {"n": held["displayName"]} if "displayName" in held else {}
            for key, value in held.items():
                if key.startswith("relative-type-"):
                    entry[key[len("relative-type-"):]] = value
            for key, short in (("relativeTime-type-future", "f"), ("relativeTime-type-past", "p")):
                if key in held:
                    entry[short] = counts(held[key], "relativeTimePattern")
            out[field + width] = entry
    return out


def compact_of(formats):
    out = {}
    for length in ("short", "long"):
        held = formats.get(length, {}).get("decimalFormat", {})
        by_exponent = {}
        for key, pattern in held.items():
            match = re.fullmatch(r"(\d+)-count-(\w+)", key)
            if match:
                by_exponent.setdefault(len(match.group(1)) - 1, {})[match.group(2)] = pattern
        if by_exponent:
            out[length] = {str(e): plural_map(by_exponent[e]) for e in sorted(by_exponent)}
    return out


def intervals_of(formats):
    out = {}
    if "intervalFormatFallback" in formats:
        out["fallback"] = formats["intervalFormatFallback"]
    if "intervalFormatRanges" in formats:
        out["ranges"] = formats["intervalFormatRanges"]
    for skeleton in SKELETONS:
        if skeleton in formats:
            out[skeleton] = formats[skeleton]
    return out


def units_of(units):
    out = {}
    for width in ("long", "short", "narrow"):
        held = units.get(width)
        if not held:
            continue
        entry = {}
        if "per" in held and "compoundUnitPattern" in held["per"]:
            entry["_per"] = held["per"]["compoundUnitPattern"]
        for unit in UNIT_IDS:
            u = held.get(unit)
            if u is None:
                continue
            row = [u.get("displayName", ""), counts(u, "unitPattern")]
            if "perUnitPattern" in u:
                row.append(u["perUnitPattern"])
            entry[unit] = row
        out[width] = entry
    return out


def data_file(document):
    """The document as JSON with one key of a section to a line, so a release's diff reads as what it changed."""
    def block(entries):
        return "{" + ",".join(f"\n    {literal(k)}: {json.dumps(v, ensure_ascii=False, separators=(',', ':'))}" for k, v in entries.items()) + "}"

    locales = []
    for locale, entry in document["locales"].items():
        parts = [f'"parent": {literal(entry["parent"])}'] if "parent" in entry else []
        for key in SECTIONS:
            if key in entry:
                parts.append(f'"{key}": {block(entry[key])}')
        locales.append(f"\n  {literal(locale)}: {{" + ",\n   ".join(parts) + "}")
    return ("{" + f'\n "_": {literal(document["_"])},\n "release": {literal(document["release"])},\n "locales": {{'
            + ",".join(locales) + "}\n}\n")


def step(check):
    core = npm.release(CORE)
    version = core["version"]
    releases = {name: npm.release(name, version) for name in (MISC, DATES, NUMBERS, UNITS, NAMES)}

    core_files = npm.files(npm.tarball(core), lambda p: p in (PARENTS, COVERAGE, LICENCE_FILE))
    parents, coverage = cldr_common.core_base(core_files, version)

    wanted = {
        MISC: {"listPatterns", "delimiters"},
        DATES: {"dateFields", "ca-gregorian"},
        NUMBERS: {"numbers"},
        UNITS: {"units"},
        NAMES: {"languages"},
    }
    held = {}  # file -> {locale: parsed}
    for package, files in wanted.items():
        found = npm.files(npm.tarball(releases[package]),
                          lambda p, files=files: (m := LOCALE_FILE.fullmatch(p)) is not None and m.group(2) in files)
        for path, data in found.items():
            locale, name = LOCALE_FILE.fullmatch(path).groups()
            held.setdefault(name, {})[locale] = json.loads(data.decode("utf-8"))["main"][locale]
    for name in ("listPatterns", "delimiters", "dateFields", "ca-gregorian", "numbers", "units", "languages"):
        if "en" not in held.get(name, {}) or len(held[name]) < 300:
            raise ShapeChanged(f"only {len(held.get(name, {}))} locales of {name} in CLDR {version}")

    available, named = held["numbers"], held["languages"]
    languages = cldr_common.covered_languages(coverage, available)
    keep = set(languages)

    def own(locale):
        lp = held["listPatterns"].get(locale, {}).get("listPatterns", {})
        fields = held["dateFields"].get(locale, {}).get("dates", {}).get("fields", {})
        n = held["numbers"].get(locale, {}).get("numbers", {})
        gregorian = held["ca-gregorian"].get(locale, {}).get("dates", {}).get("calendars", {}).get("gregorian", {})
        marks = held["delimiters"].get(locale, {}).get("delimiters", {})
        names = held["languages"].get(locale, {}).get("localeDisplayNames", {}).get("languages", {})
        return {
            "lists": lists_of(lp),
            "relative": relative_of(fields),
            "compact": compact_of(n.get("decimalFormats-numberSystem-latn", {})),
            "intervals": intervals_of(gregorian.get("dateTimeFormats", {}).get("intervalFormats", {})),
            "units": units_of(held["units"].get(locale, {}).get("units", {})),
            "languages": {k: v for k, v in sorted(names.items()) if k in keep},
            "quotes": {"start": marks.get("quotationStart"), "end": marks.get("quotationEnd"),
                       "altStart": marks.get("alternateQuotationStart"), "altEnd": marks.get("alternateQuotationEnd")}
            if marks else {},
        }

    outputs = {}
    for language in languages:
        locales = cldr_common.locales_of(language, available, coverage, named)
        written = cldr_common.locale_entries(language, locales, own, parents, SECTIONS)
        document = {
            "_": f"Generated by {GENERATOR} from Unicode CLDR {version} ({MISC}, {DATES}, {NUMBERS}, {UNITS}, {NAMES}; Unicode License v3: LICENSE.txt). Do not edit.",
            "release": version,
            "locales": written,
        }
        outputs[DATA / f"{language}.text.json"] = data_file(document)

    hu = json.loads(outputs[DATA / "hu.text.json"])["locales"]["hu"]
    if (hu["lists"]["standard"][2] != "{0} és {1}" or hu["quotes"]["start"] != "„" or hu["languages"].get("de") != "német"
            or hu["relative"]["day"]["-1"] != "tegnap" or hu["compact"]["short"]["6"] != "0\u00a0M"
            or hu["units"]["long"]["length-kilometer"][0] != "kilométer"):
        raise ShapeChanged("Hungarian's lists, quotes, names, relative days, compact numbers or units are not what they were: CLDR's shape moved")

    cldr_common.write_outputs(
        outputs, check, cldr_common.stale_files(DATA, r"[a-z]+\.text\.json", outputs), GENERATOR,
        cldr_common.budget_of("cldr-text"))
    return f"CLDR {version} — {len(languages)} languages"


if __name__ == "__main__":
    sys.exit(follow("cldr-text", lambda: step("--check" in sys.argv[1:])))
