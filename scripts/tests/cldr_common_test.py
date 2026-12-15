#!/usr/bin/env python3
"""The logic the CLDR followers share (scripts/upstream/cldr_common.py) and Latin-ASCII's rule reader, on small inputs:
the parent cut, plural maps, the languages written, the likely subtags kept, the growth budget, and what a rule reader refuses.
Run by scripts/tests/upstream-followers.test.sh."""
import importlib.util
import sys
import tempfile
from pathlib import Path

upstream = Path(__file__).resolve().parents[1] / "upstream"
sys.path.insert(0, str(upstream))
import cldr_common as c  # noqa: E402
from upstream import ShapeChanged  # noqa: E402

spec = importlib.util.spec_from_file_location("supplemental", upstream / "cldr-supplemental.py")
supplemental = importlib.util.module_from_spec(spec)
spec.loader.exec_module(supplemental)


def raises(function, kind=ShapeChanged):
    try:
        function()
    except kind:
        return True
    return False


# parents: an override beats the dropped last part; root is the end
assert c.parent_of("en-AU", {}) == "en"
assert c.parent_of("en-AU-x", {}) == "en-AU"
assert c.parent_of("en", {}) == "root"
assert c.parent_of("pt-PT", {"pt-PT": "pt-MZ"}) == "pt-MZ"

# plural maps: the same text for every count is one string; a count that reads as other is left out
assert c.plural_map({"one": "a", "other": "a"}) == "a"
assert c.plural_map({"one": "a", "other": "b"}) == {"one": "a", "other": "b"}
assert c.plural_map({"one": "b", "few": "c", "other": "b"}) == {"few": "c", "other": "b"}
assert c.plural_map({"one": "a"}) == {"one": "a"}  # no "other": nothing to collapse to

# cut: leaves whole, dictionaries key by key, equal things gone, empty dictionaries are leaves
assert c.cut({"a": 1, "b": 2}, {"a": 1, "b": 3}) == {"b": 2}
assert c.cut({"a": {"x": 1, "y": 2}}, {"a": {"x": 1, "y": 9}}) == {"a": {"y": 2}}
assert c.cut({"a": {"x": 1}}, {"a": {"x": 1}}) == {}
assert c.cut({"p": {"one": "a", "other": "b"}}, {"p": {"one": "a", "other": "c"}}) == {"p": {"one": "a", "other": "b"}}, "a plural map is one thing"
assert c.cut({"p": {}}, {"p": {"one": "a"}}) == {"p": {}}
assert c.cut({"a": [1, 2]}, {"a": [1, 2]}) == {}
assert c.cut({"a": {"x": 1}}, {}) == {"a": {"x": 1}}, "nothing at the parent: all of it"
assert c.cut({"a": {"x": 1}}, {"a": "text"}) == {"a": {"x": 1}}, "a text at the parent where a dictionary is"

# locale entries: the language whole; a regional locale cut to its parent; one that differs in nothing is its parent
own = {"hu": {"s": {"a": 1, "b": 2}}, "hu-X": {"s": {"a": 1, "b": 5}}, "hu-Y": {"s": {"a": 1, "b": 2}}, "hu-Z": {"s": {}}}
entries = c.locale_entries("hu", ["hu", "hu-X", "hu-Y", "hu-Z"], lambda l: own[l], {}, ("s",))
assert entries["hu"] == {"s": {"a": 1, "b": 2}}
assert entries["hu-X"] == {"parent": "hu", "s": {"b": 5}}
assert entries["hu-Y"] == {"parent": "hu"}
assert entries["hu-Z"] == {"parent": "hu"}
lonely = c.locale_entries("hu", ["hu", "hu-X"], lambda l: own[l], {"hu-X": "root"}, ("s",))
assert lonely["hu-X"] == {"s": {"a": 1, "b": 5}}, "a parent outside the file is no parent"

# languages: covered at the modern or moderate level, and the release has data for them
coverage = {"hu": "modern", "af": "moderate", "ak": "basic", "xx": "modern", "hu-HU": "modern", "en": "modern"}
assert c.covered_languages(coverage, {"hu", "af", "ak", "hu-HU", "en"}) == ["af", "en", "hu"]
assert c.locales_of("hu", {"hu", "hu-HU", "hu-ZZ", "en"}, coverage, set()) == ["hu", "hu-HU"]
assert c.locales_of("hu", {"hu", "hu-ZZ"}, coverage, {"hu-ZZ"}) == ["hu", "hu-ZZ"]
assert c.locales_of("hu", {"hu-HU"}, coverage, set()) == [], "a language without its own locale is not written"

# the growth budget
with tempfile.TemporaryDirectory() as directory:
    here = Path(directory)
    path = here / "a.json"
    big = "x" * 4000 + "".join(chr(33 + i % 90) * (i % 7 + 1) for i in range(3000))
    c.write_outputs({path: "{}"}, False, [], "g", budget=0)  # the first run: no committed file, no growth
    assert path.read_text() == "{}"
    assert raises(lambda: c.write_outputs({path: big}, False, [], "g", budget=10)), "growth past the budget is refused"
    assert path.read_text() == "{}", "...and nothing is written"
    c.write_outputs({path: big}, False, [], "g", budget=len(big))
    assert path.read_text() == big
    c.write_outputs({path: "{}"}, False, [], "g", budget=0)  # shrinking is never growth
    assert path.read_text() == "{}"
    old = here / "old.json"
    old.write_text("x")
    assert raises(lambda: c.write_outputs({path: "{}"}, True, [old], "g")), "--check: a file nobody writes any more is stale"
    assert raises(lambda: c.write_outputs({path: "other"}, True, [], "g")), "--check: a different text is stale"
    c.write_outputs({path: "{}"}, True, [], "g")
    c.write_outputs({path: "{}"}, False, [old], "g")
    assert not old.exists(), "a stale file is removed"
    assert c.stale_files(here, r"[a-z]+\.json", {path}) == [], "the stale ones are the ones that match and are not written"
    (here / "hu.text.json").write_text("x")
    assert c.stale_files(here, r"[a-z]+\.json", {path}) == [], "a text file is not a money file"
    assert c.stale_files(here, r"[a-z]+\.text\.json", {path}) == [here / "hu.text.json"]

# likely subtags: the one table CldrData and the home region read — every covered language at any level and its script
# forms, every region and script under und; nothing else, and a release that moves hu is refused
data = {"und": "en-Latn-US", "hu": "hu-Latn-HU", "und-HU": "hu-Latn-HU", "und-Latn": "en-Latn-US", "agq": "agq-Latn-CM",
        "az-Arab": "az-Arab-IR", "az-IR": "az-Arab-IR", "zzz": "zzz-Latn-ZZ", "hu-Latn-x": "hu-Latn-HU", "und-419": "es-Latn-419"}
kept = c.likely_subtags(data, {"hu": "modern", "agq": "core", "az": "basic", "und": "basic", "root": "core"})
assert list(kept) == ["agq", "az-Arab", "hu", "und", "und-HU", "und-Latn"], kept
assert raises(lambda: c.likely_subtags({"hu": "hu-Latn-RO", "und-HU": "hu-Latn-HU"}, {"hu": "modern"}))
assert raises(lambda: c.likely_subtags({"hu": "hu-Latn-HU"}, {"hu": "modern"})), "no und-HU is a shape that moved"
assert c.region_of("hu-Latn-HU") == "HU" and c.region_of("eo-Latn-001") is None and c.region_of("hu") is None

# Latin-ASCII's rules: one character to ASCII; escapes and quotes read; contexts, sets and non-ASCII answers refused
d = supplemental.decode
assert d("Æ") == "Æ" and d("AE") == "AE" and d("\\u00A0") == " " and d("' '") == " " and d("\\'") == "'" and d("''") == ""
assert d("a { b") is None and d("[a-z]") is None and d("$x") is None and d("a | b") is None and d("'open") is None
xml = "<![CDATA[\n:: NFD() ;\n# a comment\nÆ → AE ; # x\n\\u00DF → ss ;\nđ ↔ d ;\n→ → 'x' ;\nab → c ;\nÞ → TH ;\nć → ć ;\na { b → c ;\n]]>"
table = supplemental.transliteration(xml)
assert table == {"Æ": "AE", "ß": "ss", "đ": "d", "Þ": "TH"}, table
assert raises(lambda: supplemental.transliteration("no rules here"))
assert raises(lambda: supplemental.transliteration_source("1.0.0", {"Æ": "AE"})), "too few rules is a shape that moved"
assert supplemental.release_tag("49.0.0") == "release-49" and supplemental.release_tag("49.1.0") == "release-49-1"
assert supplemental.csharp('a"\\é\U0001d400') == '"a\\"\\\\\\u00E9\\uD835\\uDC00"'
print("cldr_common: ok")
