#!/usr/bin/env python3
"""Saved answers for the CLDR data followers' self-test (scripts/tests/upstream-followers.test.sh): npm's latest
cldr-core and the five locale packages at VERSION, each a tarball that hashes to the integrity its manifest names, and
the Latin-ASCII transform at that release's tag. Small, but shaped as CLDR's are, with Hungarian and English whole
enough for the followers' own shape checks and 300 more locales (a release with fewer is a shape that moved).

Usage:  scripts/tests/cldr-fixtures.py SAVED_DIR VERSION
"""
import base64
import gzip
import hashlib
import io
import json
import sys
import tarfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "upstream"))
from upstream import fixture_name  # noqa: E402

saved, version = Path(sys.argv[1]), sys.argv[2]
FILLER = [f"x{i}" for i in range(1, 301)]


def counts(prefix, one, other=None):
    return {f"{prefix}-count-one": one, f"{prefix}-count-other": other or one}


def tarball(name, files):
    buffer = io.BytesIO()
    with tarfile.open(fileobj=buffer, mode="w") as archive:
        for path, content in files.items():
            data = content if isinstance(content, bytes) else json.dumps(content, ensure_ascii=False).encode("utf-8")
            info = tarfile.TarInfo("package/" + path)
            info.size = len(data)
            archive.addfile(info, io.BytesIO(data))
    data = gzip.compress(buffer.getvalue(), mtime=0)
    url = f"https://registry.npmjs.org/{name}/-/{name}-{version}.tgz"
    (saved / fixture_name(url)).write_bytes(data)
    manifest = {"name": name, "version": version,
                "dist": {"tarball": url, "integrity": "sha512-" + base64.b64encode(hashlib.sha512(data).digest()).decode()}}
    (saved / fixture_name(f"https://registry.npmjs.org/{name}/{version}")).write_text(json.dumps(manifest))
    (saved / fixture_name(f"https://registry.npmjs.org/{name}/latest")).write_text(json.dumps(manifest))


def main_package(name, pick):
    files = {}
    for locale in ["en", "hu", "de"] + FILLER:
        for file, body in pick(locale).items():
            files[f"main/{locale}/{file}.json"] = {"main": {locale: body}}
    tarball(name, files)


def hu(locale):
    return locale == "hu"


def lists(locale):
    return {"listPatterns": {"listPatterns": {"listPattern-type-standard": {"start": "{0}, {1}", "middle": "{0}, {1}", "end": "{0} és {1}" if hu(locale) else "{0}, and {1}", "2": "{0} és {1}" if hu(locale) else "{0} and {1}"}}},
            "delimiters": {"delimiters": {"quotationStart": "„" if hu(locale) else "“", "quotationEnd": "”", "alternateQuotationStart": "»" if hu(locale) else "‘", "alternateQuotationEnd": "«" if hu(locale) else "’"}}}


def dates(locale):
    day = {"displayName": "nap" if hu(locale) else "day", "relative-type--1": "tegnap" if hu(locale) else "yesterday", "relative-type-0": "ma" if hu(locale) else "today",
           "relativeTime-type-future": counts("relativeTimePattern", "{0} nap múlva"), "relativeTime-type-past": counts("relativeTimePattern", "{0} napja")}
    return {"dateFields": {"dates": {"fields": {"day": day}}},
            "ca-gregorian": {"dates": {"calendars": {"gregorian": {"dateTimeFormats": {"intervalFormats": {"intervalFormatFallback": "{0} – {1}", "yMd": {"y": "y. MM. dd.–y. MM. dd.", "d": "y. MM. dd.–dd."}}}}}}}}


def numbers(locale):
    formats = {"short": {"decimalFormat": {**counts("1000", "0 E"), **counts("1000000", "0 M")}}, "long": {"decimalFormat": counts("1000", "0 ezer")}}
    return {"numbers": {"numbers": {"decimalFormats-numberSystem-latn": formats}}}


def units(locale):
    return {"units": {"units": {"long": {"per": {"compoundUnitPattern": "{0}/{1}"}, "length-kilometer": {"displayName": "kilométer", **counts("unitPattern", "{0} kilométer"), "perUnitPattern": "{0}/kilométer"}}}}}


def names(locale):
    return {"languages": {"localeDisplayNames": {"languages": {"de": "német" if hu(locale) else "German", "hu": "magyar" if hu(locale) else "Hungarian"}}}}


main_package("cldr-misc-full", lists)
main_package("cldr-dates-full", dates)
main_package("cldr-numbers-full", numbers)
main_package("cldr-units-full", units)
main_package("cldr-localenames-full", names)

supplemental = {
    "weekData": {"minDays": {"001": "1", "HU": "4"}, "firstDay": {"001": "mon", "US": "sun"}, "weekendStart": {"001": "sat"}, "weekendEnd": {"001": "sun"}},
    "territoryContainment": {"001": {"_contains": ["150", "EU"]}, "EU": {"_contains": ["HU", "DE"]}, "150": {"_contains": ["HU"]}},
    "likelySubtags": {"und": "en-Latn-US", "hu": "hu-Latn-HU", "en": "en-Latn-US", "und-HU": "hu-Latn-HU", "und-Latn": "en-Latn-US"},
    "measurementData": {"measurementSystem": {"001": "metric", "US": "US"}, "measurementSystem-category-temperature": {"BS": "US"}, "paperSize": {"001": "A4", "US": "US-Letter"}},
    "unitPreferenceData": {"length": {"road": {"001": [{"unit": "kilometer", "geq": 0.9}, {"unit": "meter"}], "US": [{"unit": "mile", "geq": 0.5}, {"unit": "foot"}]}}},
    "currencyData": {"fractions": {"DEFAULT": {"_rounding": "0", "_digits": "2"}, "HUF": {"_rounding": "0", "_digits": "0", "_cashRounding": "5"}}},
}
core = {f"supplemental/{name}.json": {"supplemental": {name: body}} for name, body in supplemental.items()}
core["supplemental/parentLocales.json"] = {"supplemental": {"parentLocales": {"parentLocale": {}}}}
core["coverageLevels.json"] = {"effectiveCoverageLevels": {"en": "modern", "hu": "modern", "de": "modern", "und": "basic"}}
core["LICENSE"] = b"Unicode License v3 (fixture)\n"
tarball("cldr-core", core)

major = version.split(".")[0]
rules = "\n".join(f"{chr(0x100 + i)} → A ; # filler" for i in range(600)) + "\nÆ → AE ;\nß → ss ;\nø → o ;\n"
(saved / fixture_name(f"https://raw.githubusercontent.com/unicode-org/cldr/release-{major}/common/transforms/Latin-ASCII.xml")).write_text(
    f"<supplementalData><transforms><transform><tRule><![CDATA[\n:: NFD() ;\n{rules}]]></tRule></transform></transforms></supplementalData>\n")
