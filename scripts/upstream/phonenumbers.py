#!/usr/bin/env python3
"""Follows Google's libphonenumber for Rask.Core's phone numbers: the metadata of every region, nothing of its code.

Out of resources/PhoneNumberMetadata.xml at the latest release tag of google/libphonenumber (Apache License 2.0) come:

    src/Rask.Core/Phones/PhoneMetadata.g.cs           one line per region (and per non-geographic calling code, "001"):
                                                      its calling code, international and national prefixes, the
                                                      national prefix's parsing rule and transform, the leading digits
                                                      that pick it out of a shared calling code (+1, +7), the pattern,
                                                      possible lengths and example number of every number type, and
                                                      its national and international formats. PhoneMetadata.cs reads
                                                      it; the layout is written there.
    src/Rask.Core/build/phonenumbers/LICENSE.txt      that release's licence, with the attribution

No geocoding, carrier or time-zone data, no short numbers, no as-you-type: the generated file is a UTF-8 literal the
trimmer drops with the engine when an app has no phone.

Usage:  scripts/upstream/phonenumbers.py            # regenerate from the latest release
        scripts/upstream/phonenumbers.py --check    # exit 1 when the committed files are not that release's

scripts/upstream/follow.sh runs it every day. Growth of the generated file past the owner's budget (maxGrowthBytes on
this follower in followers.json, measured brotli-compressed) stops the follow for the owner; growth within it is
noted in CHANGELOG.md.
"""
import json
import re
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ElementTree
import zlib

from upstream import ROOT, ShapeChanged, fetch, fetch_json, follow, stable

REPOSITORY = "google/libphonenumber"
GENERATOR = "scripts/upstream/phonenumbers.py"
NAME = "phonenumbers"
METADATA = ROOT / "src/Rask.Core/Phones/PhoneMetadata.g.cs"
LICENCE = ROOT / "src/Rask.Core/build/phonenumbers/LICENSE.txt"
REGISTRY = ROOT / "scripts/upstream/followers.json"
CHANGELOG = ROOT / "CHANGELOG.md"
# The number types, in the order each line carries them (PhoneNumberType's order).
TYPES = ("fixedLine", "mobile", "tollFree", "premiumRate", "sharedCost", "personalNumber", "voip", "pager", "uan",
         "voicemail")
SEPARATOR = ";"


def squeeze(text):
    """A pattern as libphonenumber reads it: the XML's indentation and line breaks are not part of it."""
    return re.sub(r"\s", "", text or "")


def lengths(text):
    """'[4-8],10' as '4,5,6,7,8,10'."""
    out = []
    for part in (text or "").split(","):
        part = part.strip()
        if not part:
            continue
        span = re.fullmatch(r"\[(\d+)-(\d+)\]", part)
        if span:
            out.extend(range(int(span.group(1)), int(span.group(2)) + 1))
        elif part.isdigit():
            out.append(int(part))
        else:
            raise ShapeChanged(f"a possible length reads {part!r}")
    return sorted(set(out))


def joined(values):
    return ",".join(str(v) for v in values)


def field(text):
    if SEPARATOR in text or "\n" in text or '"""' in text:
        raise ShapeChanged(f"{text!r} holds a character the generated lines are cut on")
    return text


def national_format(fmt, rule):
    """The format with the national prefix rule put around its first group, as libphonenumber formats NATIONAL."""
    if not rule:
        return fmt
    first = re.search(r"\$\d", fmt)
    if first is None:
        return fmt
    return fmt[:first.start()] + rule.replace("$FG", first.group(0)) + fmt[first.end():]


def region_line(territory):
    region = territory.get("id")
    code = territory.get("countryCode")
    if not region or not code or not code.isdigit():
        raise ShapeChanged(f"a territory has id {region!r} and calling code {code!r}")
    national_prefix = territory.get("nationalPrefix", "")
    for_parsing = squeeze(territory.get("nationalPrefixForParsing")) or national_prefix
    head = [region, code, squeeze(territory.get("internationalPrefix")), national_prefix, for_parsing,
            territory.get("nationalPrefixTransformRule", ""), squeeze(territory.get("leadingDigits")),
            "1" if territory.get("mainCountryForCode") == "true" else ""]

    general = territory.find("generalDesc")
    if general is None:
        raise ShapeChanged(f"{region} has no generalDesc")
    all_lengths = set()
    types = []
    for name in TYPES:
        desc = territory.find(name)
        if desc is None:
            types += ["", "", ""]
            continue
        possible = desc.find("possibleLengths")
        own = lengths(possible.get("national")) if possible is not None else []
        all_lengths.update(own)
        types += [squeeze(desc.findtext("nationalNumberPattern")), joined(own), squeeze(desc.findtext("exampleNumber"))]
    # libphonenumber's general lengths are the union of every type's but noInternationalDialling's.
    head += [squeeze(general.findtext("nationalNumberPattern")), joined(sorted(all_lengths))]

    formats = []
    listed = territory.find("availableFormats")
    numbers = list(listed.iter("numberFormat")) if listed is not None else []
    has_international = any(n.find("intlFormat") is not None for n in numbers)
    default_rule = territory.get("nationalPrefixFormattingRule", "")
    for number in numbers:
        fmt = number.findtext("format")
        if not fmt:
            raise ShapeChanged(f"{region} has a numberFormat with no format")
        rule = number.get("nationalPrefixFormattingRule", default_rule)
        rule = rule.replace("$NP", national_prefix, 1)
        leading = [squeeze(l.text) for l in number.findall("leadingDigits")]
        international = number.findtext("intlFormat") if has_international else None
        international = fmt if international is None else ("" if international == "NA" else international)
        # The most detailed leading digits are the last: those are the ones a number is formatted by.
        formats += [squeeze(number.get("pattern")), leading[-1] if leading else "", national_format(fmt, rule),
                    international]
    return SEPARATOR.join(field(f) for f in head + types + formats)


def source(tag, commit, lines):
    body = "\n".join(lines)
    return f"""// <auto-generated>
// Generated by {GENERATOR} from {REPOSITORY} {tag} (commit {commit}),
// resources/PhoneNumberMetadata.xml; Apache License 2.0: build/phonenumbers/LICENSE.txt.
// Do not edit: change the script and run it.
// </auto-generated>

#nullable enable

namespace Rask.Core.Phones;

internal static partial class PhoneMetadata
{{
    /// <summary>The libphonenumber release the metadata comes from.</summary>
    internal const string Release = "{tag}";

    /// <summary>The commit that release is.</summary>
    internal const string Commit = "{commit}";

    // One region to a line, its fields cut on ';' (PhoneMetadata.cs names them). A UTF-8 literal: one byte a character
    // in the assembly, read only where a phone number is.
    private static ReadOnlySpan<byte> Lines => \"\"\"
{body}
\"\"\"u8;
}}
"""


def brotli_size(text):
    """The text's brotli size, as a browser downloads it; zlib's where no brotli command is installed (never smaller)."""
    data = text.encode("utf-8")
    tool = shutil.which("brotli")
    if tool:
        return len(subprocess.run([tool, "-c", "-q", "11"], input=data, capture_output=True, check=True).stdout), "brotli"
    return len(zlib.compress(data, 9)), "zlib"


def budget():
    followers = json.loads(REGISTRY.read_text(encoding="utf-8"))["followers"]
    for follower in followers:
        if follower.get("name") == NAME:
            value = follower.get("maxGrowthBytes", 0)
            if not isinstance(value, int) or value < 0:
                raise ShapeChanged(f"maxGrowthBytes of {NAME} is {value!r}, not a number of bytes")
            return value
    return 0


def note_growth(bullet):
    """A bullet at the end of [Unreleased]'s '### Changed', the section added when it has none (KitBundle's Changelog)."""
    lines = CHANGELOG.read_text(encoding="utf-8").rstrip("\n").split("\n")
    if "## [Unreleased]" not in lines:
        raise ShapeChanged("CHANGELOG.md has no '## [Unreleased]' section")
    unreleased = lines.index("## [Unreleased]")
    end = next((i for i in range(unreleased + 1, len(lines)) if lines[i].startswith("## ")), len(lines))
    changed = next((i for i in range(unreleased + 1, end) if lines[i] == "### Changed"), None)
    if changed is None:
        lines[end:end] = ["### Changed", bullet, ""]
    else:
        at = next((i for i in range(changed + 1, end) if lines[i].startswith("### ")), end)
        while at > changed + 1 and lines[at - 1] == "":
            at -= 1
        lines.insert(at, bullet)
    CHANGELOG.write_text("\n".join(lines) + "\n", encoding="utf-8")


def step(check):
    tag = fetch_json(f"https://api.github.com/repos/{REPOSITORY}/releases/latest")["tag_name"]
    if not stable(tag.removeprefix("v")):
        raise ShapeChanged(f"the latest release is tagged {tag!r}")
    commit = fetch_json(f"https://api.github.com/repos/{REPOSITORY}/commits/{tag}")["sha"]
    if not re.fullmatch(r"[0-9a-f]{40}", commit):
        raise ShapeChanged(f"{tag} names commit {commit!r}")
    raw = f"https://raw.githubusercontent.com/{REPOSITORY}/{tag}"
    xml = fetch(f"{raw}/resources/PhoneNumberMetadata.xml")
    licence = fetch(f"{raw}/LICENSE").decode("utf-8")
    if "Apache License" not in licence or "Version 2.0" not in licence:
        raise ShapeChanged(f"{REPOSITORY} {tag} is no longer under the Apache License 2.0")

    territories = ElementTree.fromstring(xml).find("territories")
    if territories is None:
        raise ShapeChanged("PhoneNumberMetadata.xml has no <territories>")
    lines = [region_line(t) for t in territories]
    regions = {line.split(SEPARATOR, 2)[0] for line in lines}
    if len(lines) < 240 or not {"HU", "US", "CA", "RU", "KZ", "AT", "001"} <= regions:
        raise ShapeChanged(f"only {len(lines)} territories in {tag}")
    hu = next(line for line in lines if line.startswith("HU;")).split(SEPARATOR)
    if hu[1:5] != ["36", "00", "06", "06"]:
        raise ShapeChanged(f"Hungary reads {hu[1:5]}: libphonenumber's shape moved")

    outputs = {
        METADATA: source(tag, commit, lines),
        LICENCE: (f"libphonenumber {tag} (commit {commit}) — https://github.com/{REPOSITORY}\n"
                  f"Copyright (C) The Libphonenumber Authors. Rask.Core's Phones/PhoneMetadata.g.cs is derived from its\n"
                  f"resources/PhoneNumberMetadata.xml, generated by {GENERATOR}.\n\n" + licence),
    }
    stale = [path for path, text in outputs.items() if not path.exists() or path.read_text(encoding="utf-8") != text]
    if check:
        if stale:
            raise ShapeChanged(f"{len(stale)} generated file(s) are stale — run: {GENERATOR}")
        return None
    if not stale:
        return None

    size, measure = brotli_size(outputs[METADATA])
    growth = None
    if METADATA.exists():
        was, _ = brotli_size(METADATA.read_text(encoding="utf-8"))
        growth = size - was
        allowed = budget()
        if growth > allowed:
            raise ShapeChanged(f"the metadata of {tag} grows by {growth} bytes ({measure}), past the owner's "
                               f"{allowed} (maxGrowthBytes in {REGISTRY.relative_to(ROOT)}): the owner decides")
    LICENCE.parent.mkdir(parents=True, exist_ok=True)
    for path, text in outputs.items():
        path.write_text(text, encoding="utf-8")
    if growth is not None and growth > 0:
        note_growth(f"- Phone metadata follows libphonenumber {tag}: {growth} bytes more ({measure}), {size} in all.")
    raw_size = len(outputs[METADATA].encode("utf-8"))
    return f"libphonenumber {tag} — {len(lines)} regions, {raw_size} bytes ({size} {measure})"


if __name__ == "__main__":
    sys.exit(follow(NAME, lambda: step("--check" in sys.argv[1:])))
