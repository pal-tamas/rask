#!/usr/bin/env bash
# gate-inputs: scripts/shadcn/(fetch|follow|generate)\.cs|scripts/shadcn/snapshot/
# scripts/shadcn/follow.cs against saved answers (RASK_UPSTREAM_FIXTURES), in a copy of the files it reads and writes. shadcn's answers are made of
# the committed snapshot, which names where each of its files came from: the same files under a newer number move nothing; a sentence shadcn wrote
# anew is in the comment, the page and llms.txt with nobody asked; a component no list knows stops it by name, with nothing generated; and a
# shadcn that does not answer is not one that has nothing new (75).
#
# Usage:  scripts/tests/upstream-shadcn.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$root"
. "$root/scripts/lib/dotnet-env.sh"
tmp="$(mktemp -d -t rask-shadcn-follow.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

[ -n "$(find "$HOME/.rask/typescript/esbuild" -name esbuild -type f 2>/dev/null | head -1)" ] \
  || dotnet build src/Rask.Core/Rask.Core.csproj -c Release --nologo -v q -p:RunAnalyzers=false

mkdir "$tmp/tree"
git ls-files -z --cached --others --exclude-standard scripts/shadcn scripts/docs/parts.cs src/Rask.Ui src/Rask.Site.Kit src/Rask.Core/Resources/rask-hooks/lib src/Rask.Core/Charts/Engine llms.txt ':!src/Rask.Ui/PublicAPI' \
  | while IFS= read -r -d '' f; do [ ! -f "$f" ] || printf '%s\0' "$f"; done | tar -c --null -T - -f - | tar -x -C "$tmp/tree" -f -
(cd "$tmp/tree" && git init -q && git add -A && git -c user.name=t -c user.email=t@t -c core.hooksPath=/dev/null commit -qm "as committed")

failures=0
check() {
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s (expected %s, got %s)\n' "$1" "$2" "$3" >&2; failures=$((failures + 1)); tail -5 "$tmp/log" >&2; fi
}
status() { if (cd "$tmp/tree" && RASK_UPSTREAM_FIXTURES="$tmp/saved" dotnet run scripts/shadcn/follow.cs) >"$tmp/log" 2>&1; then echo 0; else echo $?; fi; }
changed() { git -C "$tmp/tree" status --porcelain --untracked-files=all | awk '{ print $2 }' | sort; }
fresh() { git -C "$tmp/tree" checkout -q . && git -C "$tmp/tree" clean -fdq; }

# What shadcn, GitHub and npm answer at a newer commit: the snapshot's files, but for what the arguments change.
answers() {
  rm -rf "$tmp/saved" && mkdir "$tmp/saved"
  python3 - "$root/scripts/shadcn/snapshot" "$tmp/saved" "$@" <<'PY'
import base64, hashlib, io, json, re, sys, tarfile
from collections import defaultdict
from pathlib import Path

snapshot, saved = Path(sys.argv[1]), Path(sys.argv[2])
said = dict(a.split("=", 1) for a in sys.argv[3:])
manifest = json.loads((snapshot / "snapshot.json").read_text())
newer = "f" * 40


def answer(url, content):
    content = content if isinstance(content, bytes) else json.dumps(content).encode()
    (saved / re.sub(r"[^A-Za-z0-9.-]+", "_", url.split("://", 1)[-1])).write_bytes(content)


folders, packages = defaultdict(set), defaultdict(dict)
for file in manifest["files"]:
    content, url = (snapshot / file["path"]).read_bytes(), file["from"]
    if "registry.npmjs.org" in url:
        name, path = file["path"].split("/", 1)
        packages[name][path] = content
        continue
    url = url.replace(manifest["shadcn"], newer)
    if file["path"] == "shadcn/docs/separator.mdx" and "sentence" in said:
        content = re.sub(rb"(?m)^description: .*$", b"description: " + said["sentence"].encode(), content)
    answer(url, content)
    if newer in url:
        folder, _, name = url.split(newer + "/", 1)[1].rpartition("/")
        folders[folder].add(name)
if "component" in said:
    name, ui = said["component"], "apps/v4/registry/bases/base/ui"
    source = b'function Teleporter() {\n  return <div data-slot="teleporter" />\n}\n\nexport { Teleporter }\n'
    folders[ui].add(name + ".tsx")
    answer(f"https://raw.githubusercontent.com/shadcn-ui/ui/{newer}/{ui}/{name}.tsx", source)
    for style in ("nova", "vega"):
        answer(f"https://ui.shadcn.com/r/styles/base-{style}/{name}.json", {"files": [{"content": source.decode()}]})
for folder, names in folders.items():
    answer(f"https://api.github.com/repos/shadcn-ui/ui/contents/{folder}?ref={newer}", [{"type": "file", "name": n} for n in sorted(names)])
answer("https://api.github.com/repos/shadcn-ui/ui/commits/main", {"sha": newer, "commit": {"committer": {"date": said.get("date", "2026-01-01T00:00:00Z")}}})
answer(f"https://raw.githubusercontent.com/shadcn-ui/ui/{newer}/apps/v4/package.json", {"dependencies": {"recharts": manifest["recharts"]}})
drawings = packages["lucide-static"].pop("icons.txt").decode().splitlines()
packages["lucide-static"].update({f"icons/{n}.svg": f"<svg>\n  {d}\n</svg>\n".encode() for n, d in (line.split(" ", 1) for line in drawings)})
for name, files in packages.items():
    packed = io.BytesIO()
    with tarfile.open(fileobj=packed, mode="w:gz") as tar:
        for path, content in files.items():
            entry = tarfile.TarInfo("package/" + path)
            entry.size = len(content)
            tar.addfile(entry, io.BytesIO(content))
    tarball = f"https://registry.npmjs.org/{name}/-/{name}-99.0.0.tgz"
    answer(tarball, packed.getvalue())
    dist = {"version": "99.0.0", "dist": {"tarball": tarball, "integrity": "sha512-" + base64.b64encode(hashlib.sha512(packed.getvalue()).digest()).decode()}}
    answer(f"https://registry.npmjs.org/{name}/latest", dist)
    answer(f"https://registry.npmjs.org/{name}/99.0.0", dist)
PY
}

echo "==> upstream shadcn"

answers
check "the same files under a newer commit move nothing" 0 "$(status)"
check "  not one file" "" "$(changed)"

answers sentence="Separates what stands beside it, to the eye or to a screen reader."
check "a sentence shadcn wrote anew is taken by itself" 0 "$(status)"
check "  into the part's comment, the index and the snapshot, and nowhere else" \
  "llms.txt scripts/shadcn/snapshot/shadcn/docs/separator.mdx scripts/shadcn/snapshot/snapshot.json src/Rask.Ui/Generated/Separator.g.cs" "$(changed | tr '\n' ' ' | sed 's/ $//')"
check "  as the page's first words" 1 "$(grep -c 'summary>Separates what stands beside it' "$tmp/tree/src/Rask.Ui/Generated/Separator.g.cs")"

fresh
answers component=teleporter
check "a component no list knows stops it" 1 "$(status)"
check "  by its name" yes "$(grep -q 'STOP.*[Tt]eleporter' "$tmp/log" && echo yes || echo no)"
check "  with nothing generated" "" "$(changed | grep -v '^scripts/shadcn/snapshot/' || true)"

fresh
answers date="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
check "a commit shadcn's own site may not be built from yet waits" 75 "$(status)"
rm -rf "$tmp/saved" && mkdir "$tmp/saved"
check "a shadcn that does not answer is not one with nothing new" 75 "$(status)"
check "  and changes nothing" "" "$(changed)"

if [ "$failures" -gt 0 ]; then
  echo "upstream-shadcn: $failures check(s) FAILED." >&2
  exit 1
fi
echo "upstream-shadcn: all checks passed."
