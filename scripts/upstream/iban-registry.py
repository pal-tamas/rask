#!/usr/bin/env python3
"""Write each country's IBAN form, from SWIFT's IBAN Registry, into src/Rask.Core/Values/Ibans/IbanCountries.g.cs.

The registry cannot be fetched unattended: SWIFT serves it only to a person in a browser who accepts its terms
(a script is answered 403). So the owner downloads the TXT by hand and commits it, unchanged, as the pinned input
scripts/upstream/iban/IBAN_Registry.txt, and this follower regenerates from that file alone — it never fetches.

    Pinned:   IBAN_Registry.txt, SHA-256 ad13d9595a991790ad1a5a1363d574a43357c710e3bce2170f95c9bef8932df0,
              downloaded 2026-12-10. The file states no release number; its newest "Last update date" is Sep-26.

The daily run is its reminder: once the pin is a year old it exits 1, and the follower's one issue asks for a new
download (it closes on the next green run, after the new file is committed with its hash and date here).

What it reads, per country column of the transposed, tab-separated, Windows-1252 file: the ISO prefix, the IBAN
structure and length (held against the BBAN structure and length), the bank and branch identifier positions, and
the electronic format example. It writes no contact details and nothing else of the registry.

Usage:  scripts/upstream/iban-registry.py           # regenerate; exit 1 when the pin is over a year old
        scripts/upstream/iban-registry.py --check   # exit 1 when the committed .g.cs is not what the pin makes
Exit:   0 when it could tell · 1 the file changed shape, its bytes are not the pin's, or the pin is stale
"""
import csv
import datetime
import io
import os
import re
import sys

from upstream import ROOT, ShapeChanged, sha256

REGISTRY = "scripts/upstream/iban/IBAN_Registry.txt"
OUTPUT = "src/Rask.Core/Values/Ibans/IbanCountries.g.cs"
PINNED_SHA256 = "ad13d9595a991790ad1a5a1363d574a43357c710e3bce2170f95c9bef8932df0"
PINNED_ON = datetime.date(2026, 12, 10)
STALE_AFTER_DAYS = 365
# What the generated table may weigh: it ships in every app's Rask.Core, the browser's included. About 8 KB today.
MAX_OUTPUT_BYTES = 20 * 1024

COUNTRY = "IBAN prefix country code (ISO 3166)"
ROWS = (COUNTRY, "BBAN structure", "BBAN length", "IBAN structure", "IBAN length",
        "Bank identifier position within the BBAN", "Branch identifier position within the BBAN",
        "IBAN electronic format example")


def expand(structure, where):
    """`4!n4!a12!c` as one letter a position: `nnnnaaaacccccccccccc`."""
    if not re.fullmatch(r"(\d+![nac])+", structure):
        raise ShapeChanged(f"{where}: '{structure}' is no SWIFT structure (n!n, n!a, n!c)")
    return "".join(kind * int(count) for count, kind in re.findall(r"(\d+)!([nac])", structure))


def span(position, length, where):
    """`5-8` as (4, 4): where the identifier starts in the BBAN, from 0, and how long it is; blank or N/A is none."""
    position = position.strip()
    if position in ("", "N/A"):
        return 0, 0
    match = re.fullmatch(r"(\d+)\s*-\s*(\d+)", position)
    if not match or not 1 <= int(match.group(1)) <= int(match.group(2)) <= length:
        raise ShapeChanged(f"{where}: '{position}' is no position within a BBAN of {length}")
    return int(match.group(1)) - 1, int(match.group(2)) - int(match.group(1)) + 1


def mod97(iban):
    moved = iban[4:] + iban[:4]
    return int("".join(str(int(c, 36)) for c in moved)) % 97


def fits(bban, pattern):
    return len(bban) == len(pattern) and all(
        (kind == "n" and c.isdigit()) or (kind == "a" and "A" <= c <= "Z") or (kind == "c" and c.isascii() and c.isalnum())
        for c, kind in zip(bban, pattern))


def countries(data):
    """Every country the registry names, as (code, BBAN pattern, bank span, branch span, example), by code."""
    text = data.decode("cp1252")
    rows = {}
    for row in csv.reader(io.StringIO(text, newline=""), delimiter="\t"):
        if row and row[0].strip() and row[0].strip() not in rows:
            rows[row[0].strip()] = row[1:]
    missing = [name for name in ROWS if name not in rows]
    if missing:
        raise ShapeChanged(f"{REGISTRY}: no row {', '.join(repr(m) for m in missing)}")

    found = []
    for i, code in enumerate(rows[COUNTRY]):
        code = code.strip()
        if not code:
            continue
        where = f"{REGISTRY}, {code}"
        if not re.fullmatch(r"[A-Z]{2}", code):
            raise ShapeChanged(f"{where}: '{code}' is no ISO 3166 code")
        cell = {name: (rows[name][i] if i < len(rows[name]) else "").strip() for name in ROWS}
        bban = expand(cell["BBAN structure"], where)
        iban = cell["IBAN structure"]
        if not iban.startswith(code + "2!n") or expand(iban[len(code) + 3:], where) != bban:
            raise ShapeChanged(f"{where}: the IBAN structure '{iban}' is not {code}2!n and the BBAN structure")
        if int(cell["BBAN length"]) != len(bban) or int(cell["IBAN length"]) != len(bban) + 4:
            raise ShapeChanged(f"{where}: lengths {cell['BBAN length']}/{cell['IBAN length']} do not match the structure")
        example = re.sub(r"\s+", "", cell["IBAN electronic format example"]).upper()
        if not example.startswith(code) or not fits(example[4:], bban) or mod97(example) != 1:
            raise ShapeChanged(f"{where}: the example '{example}' does not fit its own structure and check digits")
        found.append((code, bban, span(cell["Bank identifier position within the BBAN"], len(bban), where),
                      span(cell["Branch identifier position within the BBAN"], len(bban), where), example))

    if len(found) < 50 or len({c[0] for c in found}) != len(found):
        raise ShapeChanged(f"{REGISTRY}: {len(found)} countries, or one named twice")
    return sorted(found)


def generate(data):
    lines = [
        "// <auto-generated>",
        f"// Generated by scripts/upstream/iban-registry.py from the IBAN Registry, SWIFT ({REGISTRY}, sha256 {sha256(data)}).",
        "// Do not edit: commit a new download of the registry and run the script.",
        "// </auto-generated>",
        "",
        "#nullable enable",
        "",
        "namespace Rask.Values;",
        "",
        "internal static partial class IbanCountries",
        "{",
        "    // Each country's BBAN, one letter a position (n a digit, a a capital letter, c a digit or a letter), where its",
        "    // bank and branch identifiers are in it (from 0, and how long; 0 long is none), and the registry's example.",
        "    private static readonly IbanCountry[] All =",
        "    [",
    ]
    for code, bban, bank, branch, example in countries(data):
        lines.append(f'        new("{code}", "{bban}", {bank[0]}, {bank[1]}, {branch[0]}, {branch[1]}, "{example}"),')
    lines += ["    ];", "}", ""]
    written = "\n".join(lines)
    if len(written.encode("utf-8")) > MAX_OUTPUT_BYTES:
        raise ShapeChanged(f"{OUTPUT} would be {len(written.encode())} bytes, past the {MAX_OUTPUT_BYTES} the owner allows")
    return written


def main(argv):
    try:
        data = (ROOT / REGISTRY).read_bytes()
        if sha256(data) != PINNED_SHA256:
            raise ShapeChanged(
                f"{REGISTRY} hashes to {sha256(data)}, not the pinned {PINNED_SHA256}: a new download is committed "
                "with its hash and date in this script's PINNED_SHA256 and PINNED_ON, never edited by hand")
        written = generate(data)
    except ShapeChanged as error:
        print(f"iban-registry: {error}", file=sys.stderr)
        return 1

    output = ROOT / OUTPUT
    if "--check" in argv:
        if not output.is_file() or output.read_text(encoding="utf-8") != written:
            print(f"iban-registry: {OUTPUT} is not what {REGISTRY} makes; run scripts/upstream/iban-registry.py", file=sys.stderr)
            return 1
        print("iban-registry: up to date.")
        return 0

    if not output.is_file() or output.read_text(encoding="utf-8") != written:
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_text(written, encoding="utf-8")
        print(f"iban-registry: wrote {OUTPUT}.")

    today = datetime.date.fromisoformat(os.environ["RASK_IBAN_TODAY"]) if os.environ.get("RASK_IBAN_TODAY") else datetime.date.today()
    if (today - PINNED_ON).days > STALE_AFTER_DAYS:
        print(f"iban-registry: the pinned IBAN Registry was downloaded on {PINNED_ON}, over a year ago. SWIFT serves it "
              "only by hand: download the TXT from swift.com (IBAN Registry), commit it unchanged as "
              f"{REGISTRY}, set PINNED_SHA256 and PINNED_ON in this script, and run it.", file=sys.stderr)
        return 1

    print("iban-registry: the pinned registry, regenerated.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
