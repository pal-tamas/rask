#!/usr/bin/env python3
"""Follows Unicode CLDR for Rask.Values' Currency and Country, and the names and signs they are written with.

Out of CLDR's JSON packages on npm (the latest release of cldr-core, and cldr-numbers-full and cldr-localenames-full
of the same version, each read in memory and checked against the registry's integrity; Unicode License v3) come:

    src/Rask.Core/Values/Currency.g.cs     every ISO 4217 code CLDR knows, the current and the historical (HRK, BYR),
                                            with its minor unit — ISO 4217's own list (SIX, list one: HUF 2, JPY 0),
                                            CLDR's digits for a code that list no longer carries — and the places it
                                            is written to: CLDR's cash digits where it names some (CZK 0), else its
                                            digits (HUF 0, EUR 2): Currency.HUF, Currency.EUR, …
    src/Rask.Core/Values/Country.g.cs      every ISO 3166-1 alpha-2 region CLDR names, and the currencies it has paid
                                            in, each from its first day (supplemental currencyData): Country.HU, …
    src/Rask.Core/build/cldr/<lang>.json   per language: each currency's name and sign (the narrow one where the
                                            language has one: "€" in Hungarian, whose own is "EUR") and each
                                            country's name, for its locales (a regional one only where it differs
                                            from its parent). Rask.Core.targets embeds the app's languages (Rask:Cultures)
                                            into the app, so a server and its browser half write the same.
    src/Rask.Core/build/cldr/LICENSE.txt   that release's licence
    src/Rask.Core/Globalization/HomeRegions.g.cs
                                            the app's home region and its zone (RaskCulture.HomeRegion, Clock.Zone): each
                                            covered language's likely region (supplemental likelySubtags: hu → HU,
                                            en → US), and each country's IANA zones (supplemental windowsZones, named
                                            as IANA names them today through cldr-bcp47's timezone key), or the one
                                            CLDR calls its primary zone (primaryZones: DE → Europe/Berlin)
    src/Rask.Wasm/build/Rask.Wasm.HomeZones.g.props
                                            the same, for a browser app's build: the languages whose likely region has
                                            several zones, and those regions' zones, so a missing "TimeZone" is a
                                            build error there

Only languages CLDR covers at the modern or moderate level are written; any other formats with the codes.

Usage:  scripts/upstream/cldr-money.py            # regenerate from the latest release
        scripts/upstream/cldr-money.py --check    # exit 1 when the committed files are not that release's

scripts/upstream/follow.sh runs it every day.
"""
import json
import re
import sys
import xml.etree.ElementTree as ElementTree

import npm
from upstream import ROOT, ShapeChanged, fetch, follow

CORE, NUMBERS, NAMES, BCP47 = "cldr-core", "cldr-numbers-full", "cldr-localenames-full", "cldr-bcp47"
# ISO 4217's own list, from its maintenance agency: the minor unit of every current currency. CLDR's digits are how
# many places a currency is WRITTEN to (HUF 0), not ISO's minor unit (HUF 2), which money is reckoned and rounded in.
ISO_LIST = "https://www.six-group.com/dam/download/financial-information/data-center/iso-currrency/lists/list-one.xml"
GENERATOR = "scripts/upstream/cldr-money.py"
CURRENCIES = ROOT / "src/Rask.Core/Values/Currency.g.cs"
COUNTRIES = ROOT / "src/Rask.Core/Values/Country.g.cs"
DATA = ROOT / "src/Rask.Core/build/cldr"
LICENCE = DATA / "LICENSE.txt"
HOME_REGIONS = ROOT / "src/Rask.Core/Globalization/HomeRegions.g.cs"
HOME_ZONES = ROOT / "src/Rask.Wasm/build/Rask.Wasm.HomeZones.g.props"
LIKELY = "package/supplemental/likelySubtags.json"
WINDOWS_ZONES = "package/supplemental/windowsZones.json"
PRIMARY_ZONES = "package/supplemental/primaryZones.json"
TIME_ZONE_KEY = "package/bcp47/timezone.json"
CURRENCY_DATA = "package/supplemental/currencyData.json"
PARENTS = "package/supplemental/parentLocales.json"
COVERAGE = "package/coverageLevels.json"
NUMBERS_FILE = re.compile(r"package/main/([^/]+)/currencies\.json")
NAMES_FILE = re.compile(r"package/main/([^/]+)/territories\.json")
# Regions CLDR names that are no country: the EU, the eurozone, the UN, outlying Oceania, the unknown region and the
# pseudo-locales' two.
NOT_COUNTRIES = {"EU", "EZ", "UN", "QO", "ZZ", "XA", "XB"}
COVERED = {"modern", "moderate"}


def literal(value):
    return json.dumps(value, ensure_ascii=False)


def currencies_source(version, iso, codes, minor, places):
    rows = []
    for code in codes:
        rows.append(f"    /// <summary>{code}.</summary>\n"
                    f"    public static Currency {code} {{ get; }} = new(\"{code}\", {minor[code]}, {places[code]});\n")
    known = "\n".join(f"        [\"{code}\"] = {code}," for code in codes)
    return f"""// <auto-generated>
// Generated by {GENERATOR} from Unicode CLDR {version} ({CORE}, {NUMBERS}; Unicode License v3: build/cldr/LICENSE.txt)
// and ISO 4217 list one published {iso}.
// Do not edit: change the script and run it.
// </auto-generated>

#nullable enable

namespace Rask.Values;

public sealed partial record Currency
{{
    /// <summary>The CLDR release the currencies come from.</summary>
    internal const string CldrVersion = {literal(version)};

{chr(10).join(rows)}
    private static readonly global::System.Collections.Frozen.FrozenDictionary<string, Currency> ByCode =
        global::System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new global::System.Collections.Generic.Dictionary<string, Currency>(global::System.StringComparer.OrdinalIgnoreCase)
    {{
{known}
    }}, global::System.StringComparer.OrdinalIgnoreCase);
}}
"""


def countries_source(version, codes, tenders):
    rows = []
    for code in codes:
        paid = ", ".join(f"(Currency.{c}, {day(f)}, {day(t)})" for c, f, t in tenders.get(code, []))
        rows.append(f"    /// <summary>{code}.</summary>\n"
                    f"    public static Country {code} {{ get; }} = new(\"{code}\", [{paid}]);\n")
    known = "\n".join(f"        [\"{code}\"] = {code}," for code in codes)
    return f"""// <auto-generated>
// Generated by {GENERATOR} from Unicode CLDR {version} ({CORE}, {NAMES}; Unicode License v3: build/cldr/LICENSE.txt).
// Do not edit: change the script and run it.
// </auto-generated>

#nullable enable

namespace Rask.Values;

public sealed partial record Country
{{
{chr(10).join(rows)}
    private static readonly global::System.Collections.Frozen.FrozenDictionary<string, Country> ByCode =
        global::System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new global::System.Collections.Generic.Dictionary<string, Country>(global::System.StringComparer.OrdinalIgnoreCase)
    {{
{known}
    }}, global::System.StringComparer.OrdinalIgnoreCase);
}}
"""


def day(text):
    if text is None:
        return "null"
    y, m, d = (int(p) for p in text.split("-"))
    return f"new global::System.DateOnly({y}, {m}, {d})"


def data_file(document):
    """The document as JSON with one currency or country to a line, so a release's diff reads as what it changed."""
    def block(entries):
        return "{" + ",".join(f"\n    {literal(k)}: {json.dumps(v, ensure_ascii=False, separators=(',', ':'))}" for k, v in entries.items()) + "}"

    locales = []
    for locale, entry in document["locales"].items():
        parts = [f'"parent": {literal(entry["parent"])}'] if "parent" in entry else []
        for key in ("currencies", "countries"):
            if key in entry:
                parts.append(f'"{key}": {block(entry[key])}')
        locales.append(f"\n  {literal(locale)}: {{" + ",\n   ".join(parts) + "}")
    return ("{" + f'\n "_": {literal(document["_"])},\n "release": {literal(document["release"])},\n "locales": {{'
            + ",".join(locales) + "}\n}\n")


def language_of(locale):
    return locale.split("-")[0]


def region_of(tag):
    last = tag.split("-")[-1]
    return last if re.fullmatch(r"[A-Z]{2}", last) else None


def home_data(likely_subtags, windows_zones, primary_zones, time_zone_key, coverage, countries):
    """Each covered language's likely country, and each country's zones (its primary one alone where CLDR names one)."""
    languages = {l.split("-")[0] for l in coverage} - {"root", "und"}
    likely = {}
    for tag, full in likely_subtags.items():
        parts = tag.split("-")
        if parts[0] not in languages or len(parts) > 2 or (len(parts) == 2 and not re.fullmatch(r"[A-Z][a-z]{3}", parts[1])):
            continue
        region = region_of(full)
        if region in countries:
            likely[tag] = region

    iana = {}
    for key, entry in time_zone_key.items():
        if isinstance(entry, dict) and "_alias" in entry and not entry.get("_deprecated"):
            names = entry["_alias"].split()
            for name in names:
                iana[name] = entry.get("_iana", names[0])
    zones = {}
    for entry in windows_zones:
        mapped = entry["mapZone"]
        if mapped["_territory"] in countries:
            zones.setdefault(mapped["_territory"], set()).update(iana.get(z, z) for z in mapped["_type"].split())
    for region, zone in primary_zones.items():
        if region in zones:
            zones[region] = {iana.get(zone, zone)}
    return dict(sorted(likely.items())), {r: sorted(z) for r, z in sorted(zones.items())}


def home_regions_source(version, likely, zones):
    languages = "\n".join(f"        [\"{tag}\"] = \"{region}\"," for tag, region in likely.items())
    known = "\n".join(f"        [\"{region}\"] = [{', '.join(literal(z) for z in names)}]," for region, names in zones.items())
    return f"""// <auto-generated>
// Generated by {GENERATOR} from Unicode CLDR {version} ({CORE}, {BCP47}; Unicode License v3: build/cldr/LICENSE.txt).
// Do not edit: change the script and run it.
// </auto-generated>

#nullable enable

namespace Rask.Core.Globalization;

internal static partial class HomeRegions
{{
    /// <summary>The CLDR release the regions and zones come from.</summary>
    internal const string CldrVersion = {literal(version)};

    // Each language CLDR covers (and its script forms), to the country it is most likely written in: likelySubtags.
    private static readonly global::System.Collections.Frozen.FrozenDictionary<string, string> LikelyRegions =
        global::System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new global::System.Collections.Generic.Dictionary<string, string>(global::System.StringComparer.OrdinalIgnoreCase)
    {{
{languages}
    }}, global::System.StringComparer.OrdinalIgnoreCase);

    // Each country's IANA zones — the one CLDR calls its primary zone, where it names one.
    private static readonly global::System.Collections.Frozen.FrozenDictionary<string, string[]> ZonesOf =
        global::System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new global::System.Collections.Generic.Dictionary<string, string[]>(global::System.StringComparer.OrdinalIgnoreCase)
    {{
{known}
    }}, global::System.StringComparer.OrdinalIgnoreCase);
}}
"""


def home_zones_props(version, likely, zones):
    many = {r: z for r, z in zones.items() if len(z) > 1}
    languages = ";".join(f"{tag}={region}" for tag, region in likely.items() if region in many)
    regions = ";".join(f"{region}={' '.join(names)}" for region, names in many.items())
    return f"""<Project>
  <!--
    Generated by {GENERATOR} from Unicode CLDR {version} ({CORE}, {BCP47}; Unicode License v3). Do not edit.
    The countries with several time zones, and the languages whose likely country is one of them: Rask.Wasm.targets
    reads them to refuse a browser app whose first Rask:Cultures entry lands in such a country and whose settings name
    no "TimeZone" (RaskCulture.HomeRegion, docs/localization.md#the-app-home-region).
  -->
  <PropertyGroup>
    <_RaskManyZoneLanguages>;{languages};</_RaskManyZoneLanguages>
    <_RaskManyZoneRegions>;{regions};</_RaskManyZoneRegions>
  </PropertyGroup>
</Project>
"""


def step(check):
    core = npm.release(CORE)
    version = core["version"]
    numbers, names, bcp47 = npm.release(NUMBERS, version), npm.release(NAMES, version), npm.release(BCP47, version)

    wanted_core = (CURRENCY_DATA, PARENTS, COVERAGE, LIKELY, WINDOWS_ZONES, PRIMARY_ZONES, "package/LICENSE")
    core_files = npm.files(npm.tarball(core), lambda p: p in wanted_core)
    bcp47_files = npm.files(npm.tarball(bcp47), lambda p: p == TIME_ZONE_KEY)
    number_files = npm.files(npm.tarball(numbers), lambda p: NUMBERS_FILE.fullmatch(p) is not None)
    name_files = npm.files(npm.tarball(names), lambda p: NAMES_FILE.fullmatch(p) is not None)
    for wanted in wanted_core:
        if wanted not in core_files:
            raise ShapeChanged(f"no {wanted} in {CORE} {version}")
    if TIME_ZONE_KEY not in bcp47_files:
        raise ShapeChanged(f"no {TIME_ZONE_KEY} in {BCP47} {version}")

    currency_data = json.loads(core_files[CURRENCY_DATA])["supplemental"]["currencyData"]
    parents = json.loads(core_files[PARENTS])["supplemental"]["parentLocales"]["parentLocale"]
    coverage = json.loads(core_files[COVERAGE])["effectiveCoverageLevels"]

    def read(files, pattern, path):
        out = {}
        for name, data in files.items():
            match = pattern.fullmatch(name)
            if match:
                locale = match.group(1)
                out[locale] = path(json.loads(data.decode("utf-8"))["main"][locale])
        return out

    signs = read(number_files, NUMBERS_FILE, lambda m: m["numbers"]["currencies"])
    regions = read(name_files, NAMES_FILE, lambda m: m["localeDisplayNames"]["territories"])
    if "en" not in signs or "en" not in regions or len(signs) < 300:
        raise ShapeChanged(f"only {len(signs)} locales in {NUMBERS} {version}")

    codes = sorted(c for c in signs["en"] if re.fullmatch(r"[A-Z]{3}", c))
    fractions = {}
    for code, f in currency_data["fractions"].items():
        if code != "DEFAULT":
            fractions[code] = (int(f["_digits"]), int(f["_cashDigits"]) if "_cashDigits" in f else None)
    if currency_data["fractions"]["DEFAULT"]["_digits"] != "2":
        raise ShapeChanged("CLDR's default minor unit is no longer 2")

    countries = sorted(c for c in regions["en"] if re.fullmatch(r"[A-Z]{2}", c) and c not in NOT_COUNTRIES)
    tenders = {}
    for region, held in currency_data["region"].items():
        if region not in countries:
            continue
        for entry in held:
            for code, span in entry.items():
                if span.get("_tender") == "false" or code not in codes:
                    continue
                tenders.setdefault(region, []).append((code, span.get("_from"), span.get("_to")))
        # The newest first: CurrencyOn takes the first one in force on the day.
        tenders.get(region, []).sort(key=lambda t: t[1] or "", reverse=True)

    listed = ElementTree.fromstring(fetch(ISO_LIST))
    iso = listed.get("Pblshd")
    iso_minor = {}
    for entry in listed.iter("CcyNtry"):
        code, units = entry.findtext("Ccy"), entry.findtext("CcyMnrUnts")
        if code and units and units.isdigit():
            iso_minor[code] = int(units)
    if not iso or len(iso_minor) < 150:
        raise ShapeChanged(f"ISO 4217 list one names {len(iso_minor)} minor units")
    minor = {c: iso_minor.get(c, fractions.get(c, (2, None))[0]) for c in codes}
    places = {c: (lambda d: d[1] if d[1] is not None else d[0])(fractions.get(c, (2, None))) for c in codes}
    for code, expected in (("HUF", (2, 0)), ("JPY", (0, 0)), ("EUR", (2, 2)), ("CZK", (2, 0)), ("BHD", (3, 3))):
        if (minor.get(code), places.get(code)) != expected:
            raise ShapeChanged(f"{code} is reckoned to {minor.get(code)} and written to {places.get(code)} places, not {expected}")
    if [t[0] for t in tenders.get("HR", [])][:2] != ["EUR", "HRK"]:
        raise ShapeChanged(f"Croatia pays in {tenders.get('HR')}: CLDR's shape moved")

    # Per locale: each currency's name and sign, each country's name.
    def own(locale):
        cs = {}
        for code, c in signs.get(locale, {}).items():
            if code in codes:
                cs[code] = [c.get("displayName", code), c.get("symbol-alt-narrow", c.get("symbol", code))]
        ts = {code: name for code, name in regions.get(locale, {}).items() if code in countries}
        return cs, ts

    def parent(locale):
        if locale in parents:
            return parents[locale]
        return locale[:locale.rfind("-")] if "-" in locale else "root"

    languages = sorted({language_of(l) for l, level in coverage.items() if level in COVERED and "-" not in l})
    outputs = {}
    for language in languages:
        locales = sorted(l for l in signs if language_of(l) == language and (l == language or coverage.get(l) in COVERED or l in regions))
        if language not in locales:
            continue
        written = {}
        for locale in locales:
            cs, ts = own(locale)
            up = parent(locale)
            if locale != language and up in locales:
                pc, pt = own(up)
                cs = {k: v for k, v in cs.items() if pc.get(k) != v}
                ts = {k: v for k, v in ts.items() if pt.get(k) != v}
                entry = {"parent": up}
            else:
                entry = {}
            if locale != language and not cs and not ts and "parent" in entry:
                written[locale] = entry
                continue
            entry["currencies"] = dict(sorted(cs.items()))
            entry["countries"] = dict(sorted(ts.items()))
            written[locale] = entry
        document = {
            "_": f"Generated by {GENERATOR} from Unicode CLDR {version} ({NUMBERS}, {NAMES}; Unicode License v3: LICENSE.txt). Do not edit.",
            "release": version,
            "locales": written,
        }
        outputs[DATA / f"{language}.json"] = data_file(document)

    hu = json.loads(outputs[DATA / "hu.json"])["locales"]["hu"]
    if hu["currencies"].get("EUR", [None, None])[1] != "€" or hu["currencies"]["HUF"][1] != "Ft" or hu["countries"].get("AT") != "Ausztria":
        raise ShapeChanged(f"Hungarian writes EUR {hu['currencies'].get('EUR')}, HUF {hu['currencies'].get('HUF')}: CLDR's shape moved")

    likely, zones = home_data(
        json.loads(core_files[LIKELY])["supplemental"]["likelySubtags"],
        json.loads(core_files[WINDOWS_ZONES])["supplemental"]["windowsZones"]["mapTimezones"],
        json.loads(core_files[PRIMARY_ZONES])["supplemental"]["primaryZones"],
        json.loads(bcp47_files[TIME_ZONE_KEY])["keyword"]["u"]["tz"],
        coverage, set(countries))
    for tag, region in (("hu", "HU"), ("de", "DE"), ("en", "US"), ("zh-Hant", "TW")):
        if likely.get(tag) != region:
            raise ShapeChanged(f"{tag} is most likely written in {likely.get(tag)}, not {region}: CLDR's shape moved")
    for region, expected in (("HU", ["Europe/Budapest"]), ("DE", ["Europe/Berlin"]), ("IN", ["Asia/Kolkata"])):
        if zones.get(region) != expected:
            raise ShapeChanged(f"{region} keeps the zones {zones.get(region)}, not {expected}: CLDR's shape moved")
    if len(zones.get("US", [])) < 2 or "America/New_York" not in zones["US"]:
        raise ShapeChanged(f"the United States keep the zones {zones.get('US')}: CLDR's shape moved")
    outputs[HOME_REGIONS] = home_regions_source(version, likely, zones)
    outputs[HOME_ZONES] = home_zones_props(version, likely, zones)

    outputs[CURRENCIES] = currencies_source(version, iso, codes, minor, places)
    outputs[COUNTRIES] = countries_source(version, countries, tenders)
    outputs[LICENCE] = (f"Unicode CLDR {version} ({CORE}, {NUMBERS}, {NAMES}, {BCP47} on npm) — https://cldr.unicode.org\n"
                        f"Currency.g.cs, Country.g.cs, HomeRegions.g.cs, Rask.Wasm.HomeZones.g.props and the per-language files here are derived from it. Generated by {GENERATOR}.\n\n"
                        + core_files["package/LICENSE"].decode("utf-8"))

    stale_languages = [p for p in DATA.glob("*.json") if p not in outputs] if DATA.exists() else []
    if check:
        stale = sum(1 for path, text in outputs.items() if not path.exists() or path.read_text(encoding="utf-8") != text)
        if stale or stale_languages:
            raise ShapeChanged(f"{stale + len(stale_languages)} generated file(s) are stale — run: {GENERATOR}")
    else:
        DATA.mkdir(parents=True, exist_ok=True)
        for path in stale_languages:
            path.unlink()
        for path, text in outputs.items():
            path.write_text(text, encoding="utf-8")
    return (f"CLDR {version}, ISO 4217 {iso} — {len(codes)} currencies, {len(countries)} countries, {len(languages)} languages, "
            f"{len(likely)} likely regions, {len(zones)} countries' zones")


if __name__ == "__main__":
    sys.exit(follow("cldr-money", lambda: step("--check" in sys.argv[1:])))
