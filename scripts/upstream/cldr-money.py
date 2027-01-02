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
                                            in, each from its first day (supplemental currencyData): Country.HU, …;
                                            and the user-assigned codes of cldr-money.supplement.json (XI, Northern
                                            Ireland in the EU VAT area), with the names that file gives them
    src/Rask.Core/Values/Culture.g.cs      every locale of those languages (en, en-GB, zh-Hant) and the locale each
                                            language means by default (defaultContent: en-US, hu-HU, pt-BR), as a
                                            member named by its tag with no dash: Culture.En, Culture.EnGB,
                                            Culture.ZhHant, Culture.PtBR; the Rask.Generators source generator embeds
                                            the files below of each language an app names in code (Culture.Hu)
    src/Rask.Core/build/cldr/<lang>.json   per language: each currency's name and sign (the narrow one where the
                                            language has one: "€" in Hungarian, whose own is "EUR") and each
                                            country's name, for its locales (a regional one only where it differs
                                            from its parent). Rask.Core.targets embeds the app's languages (Rask:Cultures)
                                            into the app, so a server and its browser half write the same.
    src/Rask.Core/build/cldr/LICENSE.txt   that release's licence
    src/Rask.Core/Globalization/HomeRegions.g.cs
                                            the zones of the app's home region (RaskCulture.HomeRegion, Clock.Zone):
                                            each country's IANA zones (supplemental windowsZones, named as IANA names
                                            them today through cldr-bcp47's timezone key), or the one CLDR calls its
                                            primary zone (primaryZones: DE → Europe/Berlin). A language's likely
                                            region (hu → HU, en → US) is CldrLikelySubtags.g.cs, the one likely-subtags
                                            table, which cldr-supplemental.py writes (cldr_common.likely_subtags)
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

import cldr_common
import npm
from cldr_common import COVERAGE, PARENTS, literal
from upstream import ROOT, ShapeChanged, fetch, follow

CORE, NUMBERS, NAMES, BCP47 = "cldr-core", "cldr-numbers-full", "cldr-localenames-full", "cldr-bcp47"
# ISO 4217's own list, from its maintenance agency: the minor unit of every current currency. CLDR's digits are how
# many places a currency is WRITTEN to (HUF 0), not ISO's minor unit (HUF 2), which money is reckoned and rounded in.
ISO_LIST = "https://www.six-group.com/dam/download/financial-information/data-center/iso-currrency/lists/list-one.xml"
GENERATOR = "scripts/upstream/cldr-money.py"
CURRENCIES = ROOT / "src/Rask.Core/Values/Currency.g.cs"
COUNTRIES = ROOT / "src/Rask.Core/Values/Country.g.cs"
CULTURES = ROOT / "src/Rask.Core/Values/Culture.g.cs"
DATA = ROOT / "src/Rask.Core/build/cldr"
LICENCE = DATA / "LICENSE.txt"
HOME_REGIONS = ROOT / "src/Rask.Core/Globalization/HomeRegions.g.cs"
HOME_ZONES = ROOT / "src/Rask.Wasm/build/Rask.Wasm.HomeZones.g.props"
# The countries Rask carries that CLDR does not name (XI), curated by a person: read on every follow, never written.
SUPPLEMENT = ROOT / "scripts/upstream/cldr-money.supplement.json"
LIKELY = "package/supplemental/likelySubtags.json"
WINDOWS_ZONES = "package/supplemental/windowsZones.json"
PRIMARY_ZONES = "package/supplemental/primaryZones.json"
TIME_ZONE_KEY = "package/bcp47/timezone.json"
CURRENCY_DATA = "package/supplemental/currencyData.json"
DEFAULT_CONTENT = "package/defaultContent.json"
NUMBERS_FILE = re.compile(r"package/main/([^/]+)/currencies\.json")
NAMES_FILE = re.compile(r"package/main/([^/]+)/territories\.json")
# Regions CLDR names that are no country: the EU, the eurozone, the UN, outlying Oceania, the unknown region and the
# pseudo-locales' two.
NOT_COUNTRIES = {"EU", "EZ", "UN", "QO", "ZZ", "XA", "XB"}


def table(entries, separator, width):
    """A C# string of the entries, `width` of them a line. The members below it are read out of this one text as they are asked for: an object made for each in
    the type's initializer cannot be trimmed, and every browser app downloaded them all."""
    lines = [separator.join(entries[i:i + width]) for i in range(0, len(entries), width)]
    return "\n        + ".join(literal(line + (separator if n + 1 < len(lines) else "")) for n, line in enumerate(lines))


def known(kind, name, text, separator, made, key):
    """The dictionary of a type's members, made from `text`."""
    return f"""    private static readonly global::System.Collections.Frozen.FrozenDictionary<string, {kind}> {name} =
        global::System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(
            global::System.Linq.Enumerable.Select({text}.Split('{separator}'), static written => {made}),
            static known => known.{key},
            global::System.StringComparer.OrdinalIgnoreCase);"""


def currencies_source(version, iso, codes, minor, places):
    rows = []
    for code in codes:
        rows.append(f"    /// <summary>{code}.</summary>\n"
                    f"    public static Currency {code} => Of(\"{code}\");\n")
    written = table([f"{code}{minor[code]}{places[code]}" for code in codes], " ", 16)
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
    // Each code, its minor unit and the places it is written to, a digit each: HUF20.
    private const string Written =
        {written};

{known("Currency", "ByCode", "Written", " ", "new Currency(written[..3], written[3] - '0', written[4] - '0')", "Code")}
}}
"""


def countries_source(version, codes, tenders, supplement):
    rows = []
    for code in codes:
        about = (f"{code}: {supplement[code]['names']['en'][0]}, a user-assigned code CLDR does not name "
                 f"(scripts/upstream/cldr-money.supplement.json)" if code in supplement else code)
        rows.append(f"    /// <summary>{about}.</summary>\n"
                    f"    public static Country {code} => Of(\"{code}\");\n")
    written = table([" ".join([code] + [f"{c}{day(f)}-{day(t)}" for c, f, t in tenders.get(code, [])]) for code in codes], ";", 1)
    return f"""// <auto-generated>
// Generated by {GENERATOR} from Unicode CLDR {version} ({CORE}, {NAMES}; Unicode License v3: build/cldr/LICENSE.txt)
// and scripts/upstream/cldr-money.supplement.json ({", ".join(sorted(supplement))}).
// Do not edit: change the script or the supplement and run it.
// </auto-generated>

#nullable enable

namespace Rask.Values;

public sealed partial record Country
{{
{chr(10).join(rows)}
    // Each code and the currencies it has paid in, the newest first, each with its first day and its last: HU HUF19460823-.
    private const string Written =
        {written};

{known("Country", "ByCode", "Written", ";", "new Country(written[..2], written[2..])", "Code")}
}}
"""


def culture_member(tag):
    """A tag's member name: the language capitalised, then each subtag as BCP 47 writes it (a script "Hant", a region
    "GB" or "419") with no dash, a variant capitalised ("tarask"): en-GB → EnGB, zh-Hant → ZhHant, be-tarask → BeTarask.
    Rask.Generators reads the language back off it (CultureMembers.LanguageOf), so the rule is that one's too."""
    parts = tag.split("-")
    return parts[0].capitalize() + "".join(p.capitalize() if p.islower() else p for p in parts[1:])


def culture_tags(languages, signs, coverage, regions, default_content):
    """Every locale a covered language's files hold, and the locale each covered language means by default (en-US)."""
    tags = set()
    for language in languages:
        tags.update(cldr_common.locales_of(language, signs, coverage, regions))
    tags.update(t for t in default_content if cldr_common.language_of(t) in languages)
    names = {}
    for tag in sorted(tags):
        name = culture_member(tag)
        if not re.fullmatch(r"[A-Z][A-Za-z0-9]*", name) or name in names:
            raise ShapeChanged(f"the culture {tag} would be named {name}, as {names.get(name)} is, or is no C# name")
        names[name] = tag
    for tag, name in (("en", "En"), ("en-GB", "EnGB"), ("pt-BR", "PtBR"), ("zh-Hant", "ZhHant"), ("hu", "Hu"), ("en-US", "EnUS")):
        if names.get(name) != tag:
            raise ShapeChanged(f"CLDR names no {tag} ({name}) among the cultures: its shape moved")
    return names


def cultures_source(version, names):
    rows = []
    for name, tag in sorted(names.items(), key=lambda n: n[1]):
        rows.append(f"    /// <summary>{tag}.</summary>\n"
                    f"    public static Culture {name} => Of({literal(tag)});\n")
    written = table(sorted(names.values()), " ", 16)
    return f"""// <auto-generated>
// Generated by {GENERATOR} from Unicode CLDR {version} ({CORE}, {NUMBERS}, {NAMES}; Unicode License v3: build/cldr/LICENSE.txt).
// Do not edit: change the script and run it.
// </auto-generated>

#nullable enable

namespace Rask.Values;

public sealed partial record Culture
{{
{chr(10).join(rows)}
    private const string Written =
        {written};

{known("Culture", "ByTag", "Written", " ", "new Culture(written)", "Tag")}
}}
"""


def read_supplement(cldr_names, tenders):
    """The supplement's countries, refused when CLDR names one itself (a person decides then): {code: entry}, with each
    one's currencies taken from the country it pays as (XI: GB's) into `tenders`."""
    countries = json.loads(SUPPLEMENT.read_text(encoding="utf-8"))["countries"]
    for code, entry in countries.items():
        if not re.fullmatch(r"[A-Z]{2}", code) or code in cldr_names:
            raise ShapeChanged(f"CLDR names {code} itself now, or it is no two-letter code: decide in {SUPPLEMENT.name}")
        if "en" not in entry["names"]:
            raise ShapeChanged(f"{SUPPLEMENT.name} names {code} in no English")
        tenders[code] = list(tenders.get(entry["currenciesOf"], []))
    return countries


def check_supplement_names(language, written, supplement):
    """Every locale that heads its own chain and names the United Kingdom names each supplement code too, or the
    supplement lists it as deliberately unnamed: a language CLDR starts covering is a person's call, not a code."""
    for locale, entry in written.items():
        if "parent" in entry or "GB" not in entry.get("countries", {}):
            continue
        for code, held in supplement.items():
            if code not in entry["countries"] and locale not in held.get("unnamed", []):
                raise ShapeChanged(f"{language}.json's {locale} names GB but {SUPPLEMENT.name} names no {code} in it")


def day(text):
    """1999-01-01 as the table writes it: 19990101; nothing where there is none."""
    return "".join(f"{int(part):0{wide}}" for part, wide in zip(text.split("-"), (4, 2, 2))) if text else ""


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


def home_data(likely_subtags, windows_zones, primary_zones, time_zone_key, coverage, countries):
    """Each covered language's likely country — read off the one likely-subtags table (cldr_common.likely_subtags, which
    cldr-supplemental writes as CldrLikelySubtags.g.cs) — and each country's zones (its primary one alone where CLDR
    names one)."""
    likely = {}
    for tag, full in cldr_common.likely_subtags(likely_subtags, coverage).items():
        region = cldr_common.region_of(full)
        if not tag.startswith("und") and region in countries:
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
    return likely, {r: sorted(z) for r, z in sorted(zones.items())}


def home_regions_source(version, zones):
    known = "\n".join(f"        [\"{region}\"] = [{', '.join(literal(z) for z in names)}]," for region, names in zones.items())
    return f"""// <auto-generated>
// Generated by {GENERATOR} from Unicode CLDR {version} ({CORE}, {BCP47}; Unicode License v3: build/cldr/LICENSE.txt).
// Do not edit: change the script and run it.
// </auto-generated>

#nullable enable

namespace Rask.Core.Globalization;

internal static partial class HomeRegions
{{
    /// <summary>The CLDR release the zones come from.</summary>
    internal const string CldrVersion = {literal(version)};

    // Each country's IANA zones — the one CLDR calls its primary zone, where it names one. A language's likely country
    // is CldrLikelySubtags' (cldr-supplemental.py), the one likely-subtags table Rask carries.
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
    no "TimeZone" (RaskCulture.HomeRegion, https://rask.sh/docs/guides/localization/).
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

    wanted_core = (CURRENCY_DATA, DEFAULT_CONTENT, PARENTS, COVERAGE, LIKELY, WINDOWS_ZONES, PRIMARY_ZONES, "package/LICENSE")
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
    parents, coverage = cldr_common.core_base(core_files, version)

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
    supplement = read_supplement(set(regions["en"]), tenders)
    countries = sorted(countries + list(supplement))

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
        for code, entry in supplement.items():
            if locale in entry["names"]:
                ts[code] = entry["names"][locale][0]
        return cs, ts

    languages = cldr_common.covered_languages(coverage, signs)
    outputs = {}
    for language in languages:
        locales = cldr_common.locales_of(language, signs, coverage, regions)
        written = cldr_common.locale_entries(
            language, locales, lambda l: dict(zip(("currencies", "countries"), own(l))), parents, ("currencies", "countries"))
        check_supplement_names(language, written, supplement)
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
    outputs[HOME_REGIONS] = home_regions_source(version, zones)
    outputs[HOME_ZONES] = home_zones_props(version, likely, zones)

    outputs[CURRENCIES] = currencies_source(version, iso, codes, minor, places)
    outputs[COUNTRIES] = countries_source(version, countries, tenders, supplement)
    cultures = culture_tags(languages, signs, coverage, regions, json.loads(core_files[DEFAULT_CONTENT])["defaultContent"])
    outputs[CULTURES] = cultures_source(version, cultures)
    outputs[LICENCE] = (f"Unicode CLDR {version} ({CORE}, {NUMBERS}, {NAMES}, {BCP47} on npm) — https://cldr.unicode.org\n"
                        f"Currency.g.cs, Country.g.cs, Culture.g.cs, HomeRegions.g.cs, Rask.Wasm.HomeZones.g.props and the per-language files here are derived from it. Generated by {GENERATOR}.\n\n"
                        + core_files["package/LICENSE"].decode("utf-8"))

    cldr_common.write_outputs(outputs, check, cldr_common.stale_files(DATA, r"[a-z]+\.json", outputs), GENERATOR)
    return (f"CLDR {version}, ISO 4217 {iso} — {len(codes)} currencies, {len(countries)} countries, {len(cultures)} cultures, {len(languages)} languages, "
            f"{len(likely)} likely regions, {len(zones)} countries' zones")


if __name__ == "__main__":
    sys.exit(follow("cldr-money", lambda: step("--check" in sys.argv[1:])))
