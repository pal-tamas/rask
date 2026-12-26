#!/usr/bin/env bash
# gate-inputs: scripts/upstream/.*\.py$|src/Rask\.Cli/Commands/(DeployCommand|DbCommand\.Backup)\.cs$|src/Rask\.SQLite\.Litestream/build/|src/Rask\.Pdf/build/Rask\.Pdf\.ChromePin\.props$|src/Rask\.Templates/[^/]+/Dockerfile$|Rask\.Core\.targets$|TypeScriptToolPins\.cs$|Rask\.Tailwind\.props$|TailwindPins\.cs$|docs/tailwind\.md$|GitHubActionsWorkflow\.cs$|src/Rask\.Ui/(UiDatetimePickerJoins\.g\.cs|Resources/cldr\.LICENSE\.txt)$|src/Rask\.Core/Values/(Currency|Country|Culture)\.g\.cs$|src/Rask\.Core/Globalization/(Cldr[A-Za-z]*|HomeRegions)\.g\.cs$|Rask\.Wasm\.HomeZones\.g\.props$|src/Rask\.Core/build/cldr/|cldr-plurals\.json$|ProviderServer\.cs$|PostgresBulkInsertReport\.cs$
# The Python followers under scripts/upstream/, each run in a copy of the files it rewrites against saved
# upstream answers (RASK_UPSTREAM_FIXTURES): a newer stable release moves every copy of the pin, with digests
# computed from what was downloaded; a prerelease, an older release or a mismatched checksum moves nothing.
# The npm followers (cldr, cldr-plurals, through npm.py) read a release's tarball only once it hashes to the
# integrity the registry names.
#
# These edits land with nobody reading them. A copy one misses is a gate failure at best, and a digest that
# was never checked is a build that executes whatever the network handed it.
#
# Usage:  scripts/tests/upstream-followers.test.sh   (run by scripts/run-unit-local.sh)
set -euo pipefail

root="$(git rev-parse --show-toplevel)"
tmp="$(mktemp -d -t rask-followers.XXXXXX)"
trap 'rm -rf "$tmp"' EXIT

files=(scripts/upstream/upstream.py scripts/upstream/npm.py scripts/upstream/images.py scripts/upstream/litestream.py
       scripts/upstream/tools.py scripts/upstream/chrome.py scripts/upstream/actions.py
       scripts/upstream/cldr.py scripts/upstream/cldr-plurals.py scripts/upstream/cldr-money.py
       scripts/upstream/cldr_common.py scripts/upstream/cldr-money.supplement.json scripts/upstream/cldr-text.py scripts/upstream/cldr-supplemental.py scripts/upstream/followers.json
       src/Rask.Core/build/cldr/hu.text.json src/Rask.Core/Globalization/CldrWeek.g.cs
       src/Rask.Core/Values/Currency.g.cs src/Rask.Core/Values/Country.g.cs src/Rask.Core/Values/Culture.g.cs src/Rask.Core/build/cldr/hu.json src/Rask.Core/build/cldr/LICENSE.txt
       src/Rask.Core/Globalization/HomeRegions.g.cs src/Rask.Wasm/build/Rask.Wasm.HomeZones.g.props
       src/Rask.Ui/UiDatetimePickerJoins.g.cs src/Rask.Ui/Resources/cldr.LICENSE.txt tests/Rask.Generators.Tests/cldr-plurals.json
       src/Rask.Cli/Commands/DeployCommand.cs src/Rask.Cli/Commands/DbCommand.Backup.cs tests/Rask.Cli.Tests/DeployCommandTests.cs
       tests/Rask.Cli.E2E.Tests/DeployHostE2ETests.cs tests/Rask.Providers.E2E.Tests/ProviderServer.cs tests/Rask.Benchmarks/PostgresBulkInsertReport.cs
       src/Rask.Templates/wasm/Dockerfile
       src/Rask.SQLite.Litestream/build/Rask.SQLite.Litestream.props src/Rask.SQLite.Litestream/build/Rask.SQLite.Litestream.targets
       src/Rask.Templates/server/Dockerfile
       src/Rask.Core/build/Rask.Core.targets src/Rask.TypeScript.Tasks/TypeScriptToolPins.cs
       src/Rask.Tailwind/build/Rask.Tailwind.props src/Rask.Tailwind.Tasks/TailwindPins.cs docs/tailwind.md
       src/Rask.Cli/Scaffolding/GitHubActionsWorkflow.cs
       src/Rask.Pdf/build/Rask.Pdf.ChromePin.props)
fresh() {
  rm -rf "$tmp/tree" "$tmp/saved"
  mkdir -p "$tmp/saved"
  for f in "${files[@]}"; do mkdir -p "$tmp/tree/$(dirname "$f")"; cp "$root/$f" "$tmp/tree/$f"; done
}
# `answer URL TEXT` saves what upstream says at URL, under the name the followers' fetch looks for.
answer() { printf '%s' "$2" > "$tmp/saved/$(cd "$root/scripts/upstream" && python3 -c 'import sys, upstream; print(upstream.fixture_name(sys.argv[1]))' "$1")"; }
run() { RASK_UPSTREAM_FIXTURES="$tmp/saved" python3 "$tmp/tree/scripts/upstream/$1" >"$tmp/out" 2>&1; }
sha256() { printf '%s' "$1" | shasum -a 256 | cut -d' ' -f1; }
sha512() { printf 'sha512-%s' "$(printf '%s' "$1" | openssl dgst -sha512 -binary | base64 | tr -d '\n')"; }

failures=0
check() {
  if [ "$2" = "$3" ]; then printf '  ok   %s\n' "$1"; else printf '  FAIL %s (expected %s, got %s)\n' "$1" "$2" "$3" >&2; failures=$((failures + 1)); fi
}
count() { (grep -rF --exclude='*.py' -- "$1" "$tmp/tree" || true) | wc -l | tr -d ' '; }
unchanged() { for f in "$@"; do cmp -s "$tmp/tree/$f" "$root/$f" || echo "$f"; done; }
# `hub REPOSITORY TAG...` lists the tags on Docker Hub, each with the digest of the index mirror.gcr.io serves for it
# (`index REPOSITORY TAG`); `mirror REPOSITORY TAG BODY` makes the mirror serve another index than that.
index() { printf 'index of %s:%s' "$1" "$2"; }
mirror() { answer "https://mirror.gcr.io/v2/$1/manifests/$2" "$3"; }
hub() {
  local listed="" tag
  for tag in "${@:2}"; do
    listed="$listed{\"name\":\"$tag\",\"digest\":\"sha256:$(sha256 "$(index "$1" "$tag")")\"},"
    mirror "$1" "$tag" "$(index "$1" "$tag")"
  done
  answer "https://hub.docker.com/v2/repositories/$1/tags?page_size=100&ordering=last_updated" "{\"results\":[${listed%,}]}"
}
release() { answer "https://api.github.com/repos/$1/releases/latest" "{\"tag_name\":\"$2\"}"; }

echo "==> upstream images"
curl_was="$(sed -n 's/.*CurlImage = "curlimages\/curl:\([0-9.]*\)".*/\1/p' "$root/src/Rask.Cli/Commands/DeployCommand.cs")"
alpine_was="$(sed -n 's/.*SqliteImage = "alpine:\([0-9.]*\)".*/\1/p' "$root/src/Rask.Cli/Commands/DbCommand.Backup.cs")"
fresh
hub curlimages/curl latest 99.1.0 99.0.3 99.2.0-rc1 7.0.0
hub library/alpine latest edge 99.30.1 99.30 99.31-rc 20990101
hub library/postgres 99-alpine 99.2-alpine 99.3 100beta1-alpine 100.0rc1-alpine 18-alpine 18.9-alpine 18.10-alpine latest
# However many images the E2E names — a new test adds one — every one of them moves.
e2e_alpines="$(grep -cF "alpine:$alpine_was" "$tmp/tree/tests/Rask.Cli.E2E.Tests/DeployHostE2ETests.cs" || true)"
run images.py
check "curl moves to the newest x.y.z, prerelease skipped" 1 "$(count 'CurlImage = "curlimages/curl:99.1.0"')"
check "...and the tests that assert it move with it"   0 "$(count "curlimages/curl:$curl_was")"
check "alpine keeps its x.y shape"                     1 "$(count 'SqliteImage = "alpine:99.30"')"
check "...and no older alpine is left"                 0 "$(count "alpine:$alpine_was\"")"
check "...in the E2E's images too, qualified or not"   "$e2e_alpines" "$(grep -cF 'alpine:99.30' "$tmp/tree/tests/Rask.Cli.E2E.Tests/DeployHostE2ETests.cs")"
check "...of which the E2E names some"                yes "$([ "$e2e_alpines" -gt 0 ] && echo yes || echo no)"
check "postgres takes the new major, still x.y-alpine" 2 "$(count 'postgres:99.2-alpine')"
check "...and its floor the newest of its own major"   1 "$(count 'postgres:18.10-alpine')"
check "...and no older postgres is left"              0 "$(grep -rhoE 'postgres:[0-9][^\"@]*' "$tmp/tree" --exclude='*.py' | grep -cvE 'postgres:(99\.2|18\.10)-alpine$' || true)"
check "an image the follower does not own is left"     "" "$(unchanged src/Rask.Templates/wasm/Dockerfile)"
pg_digest() { sha256 "$(index library/postgres "$1")"; }
check "a digest pin pulls from mirror.gcr.io, its digest moving with its tag" 2 \
  "$(count "\"mirror.gcr.io/library/postgres:99.2-alpine@sha256:$(pg_digest 99.2-alpine)\"")"
check "...the floor's too"                             1 "$(count "postgres:18.10-alpine@sha256:$(pg_digest 18.10-alpine)\"")"
check "...and the benchmark's"                         1 \
  "$(grep -cF "postgres:99.2-alpine@sha256:$(pg_digest 99.2-alpine)" "$tmp/tree/tests/Rask.Benchmarks/PostgresBulkInsertReport.cs")"
check "...and no other digest is left"                 0 "$(grep -rhoE 'postgres:[^\"]*@sha256:[0-9a-f]{64}' "$tmp/tree" --exclude='*.py' | grep -cvE "@sha256:($(pg_digest 99.2-alpine)|$(pg_digest 18.10-alpine))$" || true)"

# A tag rebuilt in place: the same tag, a new index, so a new digest.
pg_newest_was="$(sed -n 's/.*PostgresNewest = "[^"]*:\([0-9.]*-alpine\)@.*/\1/p' "$root/tests/Rask.Providers.E2E.Tests/ProviderServer.cs")"
pg_floor_was="$(sed -n 's/.*PostgresFloor = "[^"]*:\([0-9.]*-alpine\)@.*/\1/p' "$root/tests/Rask.Providers.E2E.Tests/ProviderServer.cs")"
fresh
hub curlimages/curl 1.0.0
hub library/alpine 1.0
hub library/postgres "$pg_newest_was" "$pg_floor_was"
run images.py
check "a tag rebuilt in place takes its new digest"    2 "$(count "postgres:$pg_newest_was@sha256:$(pg_digest "$pg_newest_was")\"")"
check "...the tag staying"                             0 "$(grep -rhoE 'postgres:[0-9][^@\"]*' "$tmp/tree" --exclude='*.py' | grep -cvE "postgres:($pg_newest_was|$pg_floor_was)$" || true)"

# A mirror that has not caught up with Hub yet: nothing moves, not even the tag.
fresh
hub curlimages/curl 1.0.0
hub library/alpine 1.0
hub library/postgres 99.2-alpine "$pg_floor_was"
mirror library/postgres 99.2-alpine "an index the mirror cached before"
mirror library/postgres "$pg_floor_was" "an older index"
run images.py
check "a mirror behind Docker Hub moves nothing"       "" "$(unchanged tests/Rask.Providers.E2E.Tests/ProviderServer.cs tests/Rask.Benchmarks/PostgresBulkInsertReport.cs)"

# The postgres pins here carry the digests the saved mirror serves, so only an older tag is there to move to.
fresh
for f in tests/Rask.Providers.E2E.Tests/ProviderServer.cs tests/Rask.Benchmarks/PostgresBulkInsertReport.cs; do
  perl -pi -e 's/postgres:([0-9][\w.-]*?)\@sha256:[0-9a-f]{64}/"postgres:$1\@sha256:" . `printf "index of library\/postgres:%s" "$1" | shasum -a 256 | cut -c1-64`/ge' "$tmp/tree/$f"
done
rm -rf "$tmp/before" && cp -R "$tmp/tree" "$tmp/before"
hub curlimages/curl 1.0.0
hub library/alpine 1.0
hub library/postgres 1.0-alpine 18.0-alpine "$pg_newest_was" "$pg_floor_was"
run images.py
check "an older tag moves nothing" "" "$(diff -r -x __pycache__ "$tmp/before" "$tmp/tree" || true)"
check "...the follower having read every answer" "images: already the newest." "$(tail -1 "$tmp/out")"

echo "==> upstream litestream"
platforms="$(sed -n "s/.*_RaskLsOs)-\$(_RaskLsArch)' == '\([a-z0-9_-]*\)'.*/\1/p" "$root/src/Rask.SQLite.Litestream/build/Rask.SQLite.Litestream.targets")"
litestream_release() {
  release benbjohnson/litestream v99.0.1
  sums=""
  for p in $platforms; do
    ext=.tar.gz; case "$p" in windows-*) ext=.zip ;; esac
    answer "https://github.com/benbjohnson/litestream/releases/download/v99.0.1/litestream-99.0.1-$p$ext" "binary $p"
    sums="$sums$(sha256 "${1:-binary} $p")  litestream-99.0.1-$p$ext"$'\n'
  done
  answer "https://github.com/benbjohnson/litestream/releases/download/v99.0.1/checksums.txt" "$sums"
}
fresh
litestream_release
run litestream.py
check "the props name the new release"                1 "$(count '>99.0.1</RaskLitestreamVersion>')"
check "every platform row is for it"                  "$(echo "$platforms" | wc -l | tr -d ' ')" "$(count "== '99.0.1' and")"
check "...with the digest of what was downloaded"     1 "$(count "'linux-x86_64'\">$(sha256 'binary linux-x86_64')<")"
check "the template images copy the same release"     1 "$(count 'litestream/litestream:99.0.1')"

fresh
litestream_release tampered
check "a digest that disagrees with checksums.txt..." refused "$(run litestream.py || echo refused)"
check "...moves nothing"                               "" "$(unchanged "${files[@]}")"

echo "==> upstream chrome"
# `chrome_releases "v:days-ago" ...` answers Chromium's Stable releases (dated against RASK_UPSTREAM_NOW) and
# Chrome for Testing's known-good list, with a headless shell for every platform of each.
now=2099-06-15T00:00:00Z
chrome_releases() {
  local releases="" versions=""
  for spec in "$@"; do
    v="${spec%%:*}"; days="${spec##*:}"
    ms=$(( (4085164800 - days * 86400) * 1000 ))   # 2099-06-15T00:00:00Z minus that many days
    releases="$releases{\"version\":\"$v\",\"time\":$ms},"
    downloads=""
    for p in linux64 linux-arm64 mac-arm64 mac-x64 win64; do
      url="https://storage.googleapis.com/chrome-for-testing-public/$v/$p/chrome-headless-shell-$p.zip"
      downloads="$downloads{\"platform\":\"$p\",\"url\":\"$url\"},"
      answer "$url" "shell $v $p"
    done
    versions="$versions{\"version\":\"$v\",\"downloads\":{\"chrome-headless-shell\":[${downloads%,}]}},"
  done
  answer "https://chromiumdash.appspot.com/fetch_releases?channel=Stable&platform=Linux&num=30" "[${releases%,}]"
  answer "https://googlechromelabs.github.io/chrome-for-testing/known-good-versions-with-downloads.json" \
    "{\"versions\":[${versions%,}]}"
}
chrome() { RASK_UPSTREAM_NOW="$now" run chrome.py; }

fresh
chrome_releases 999.0.1.2:2 998.0.5.6:8 997.0.0.1:30
chrome
check "the shell moves to the newest Stable a week old" 1 "$(count '<RaskPdfChromeVersion>998.0.5.6<')"
check "...not to yesterday's"                          0 "$(count '999.0.1.2')"
check "...each platform holding its download's digest" 1 "$(count "<RaskPdfChromeSha256_linux_arm64>$(sha256 'shell 998.0.5.6 linux-arm64')<")"
check "...all five of them"                            5 "$(grep -c "$(printf '%s\\|' $(for p in linux64 linux-arm64 mac-arm64 mac-x64 win64; do sha256 "shell 998.0.5.6 $p"; done) | sed 's/\\|$//')" "$tmp/tree/src/Rask.Pdf/build/Rask.Pdf.ChromePin.props")"

fresh
chrome_releases 999.0.1.2:6
chrome
check "a Stable under a week old moves nothing"        "" "$(unchanged "${files[@]}")"

fresh
chrome_releases 1.0.0.0:30
chrome
check "an older Stable moves nothing"                  "" "$(unchanged "${files[@]}")"

echo "==> upstream tools"
fresh
answer "https://registry.npmjs.org/esbuild" '{"dist-tags":{"latest":"99.0.0"},"versions":{}}'
answer "https://registry.npmjs.org/typescript" '{"dist-tags":{"latest":"98.1.0","next":"99.0.0-dev.1"},"versions":{}}'
pins="$tmp/tree/src/Rask.TypeScript.Tasks/TypeScriptToolPins.cs"
while read -r package; do
  case "$package" in @esbuild/*) v=99.0.0 ;; *) v=98.1.0 ;; esac
  answer "https://registry.npmjs.org/${package//\//%2f}/$v" "{\"dist\":{\"integrity\":\"$(sha512 "tgz $package")\"}}"
  answer "https://registry.npmjs.org/$package/-/${package##*/}-$v.tgz" "tgz $package"
done < <(sed -n 's/.*\["\(.*\)@[^@]*"\] = .*/\1/p' "$pins")
release tailwindlabs/tailwindcss v99.0.0
sums=""
for asset in $(sed -n 's/.*\["\(tailwindcss-[^"]*\)"\].*/\1/p' "$tmp/tree/src/Rask.Tailwind.Tasks/TailwindPins.cs"); do
  answer "https://github.com/tailwindlabs/tailwindcss/releases/download/v99.0.0/$asset" "cli $asset"
  sums="$sums$(sha256 "cli $asset")  ./$asset"$'\n'
done
answer "https://github.com/tailwindlabs/tailwindcss/releases/download/v99.0.0/sha256sums.txt" "$sums"
run tools.py
check "esbuild is npm's latest"                        1 "$(count '>99.0.0</RaskEsbuildVersion>')"
check "...with a row per platform package"             9 "$(count '@99.0.0"] = ')"
check "...holding the downloaded tarball's sha512"     1 "$(count "[\"@esbuild/linux-x64@99.0.0\"] = \"$(sha512 'tgz @esbuild/linux-x64')\"")"
check "tsgo is typescript's latest, prerelease skipped" 1 "$(count '>98.1.0</RaskTsgoVersion>')"
check "...from the stable native packages"             6 "$(count '["@typescript/typescript-')"
check "Tailwind's pin, table and docs move together"   3 "$(( $(count '>99.0.0</RaskTailwindVersion>') + $(count 'Version = "99.0.0"') + $(count '| `99.0.0` |') ))"
check "every Tailwind asset holds its own digest"      1 "$(count "[\"tailwindcss-linux-x64\"] = \"$(sha256 'cli tailwindcss-linux-x64')\"")"

fresh
answer "https://registry.npmjs.org/esbuild" '{"dist-tags":{"latest":"0.0.1"},"versions":{}}'
answer "https://registry.npmjs.org/typescript" '{"dist-tags":{"latest":"99.0.0-rc"},"versions":{}}'
release tailwindlabs/tailwindcss v1.0.0
run tools.py
check "an older or prerelease compiler moves nothing"  "" "$(unchanged "${files[@]}")"

echo "==> upstream actions"
fresh
release actions/checkout v99.1.0
release actions/setup-dotnet v1.0.0
# Every action the workflow uses needs an answer: one the fake registry does not know moves nothing at all.
release actions/cache v1.0.0
run actions.py
check "a newer major moves the scaffolded workflow"    1 "$(count 'actions/checkout@v99')"
workflow=src/Rask.Cli/Scaffolding/GitHubActionsWorkflow.cs
check "an older one leaves it" "$(grep -o 'setup-dotnet@v[0-9]*' "$root/$workflow")" "$(grep -o 'setup-dotnet@v[0-9]*' "$tmp/tree/$workflow")"
check "...the cache too" "$(grep -o 'cache@v[0-9]*' "$root/$workflow")" "$(grep -o 'cache@v[0-9]*' "$tmp/tree/$workflow")"

echo "==> upstream cldr"
# `cldr_release VERSION [INTEGRITY]` packs a cldr-core holding 152 languages' plurals as npm's latest, naming
# INTEGRITY if given (else the tarball's own).
cldr_release() {
  rm -rf "$tmp/package"
  mkdir -p "$tmp/package/supplemental"
  local langs="" i tgz="$tmp/cldr-core-$1.tgz" url="https://registry.npmjs.org/cldr-core/-/cldr-core-$1.tgz"
  for i in $(seq 1 150); do langs="$langs\"x$i\":{\"pluralRule-count-other\":\" @integer 0~15\"},"; done
  printf '{"supplemental":{"plurals-type-cardinal":{%s"en":{"pluralRule-count-one":"i = 1 and v = 0 @integer 1","pluralRule-count-other":" @integer 0, 2~16"},"ar":{"pluralRule-count-zero":"n = 0 @integer 0"}}}}' \
    "$langs" > "$tmp/package/supplemental/plurals.json"
  (cd "$tmp" && COPYFILE_DISABLE=1 tar --format=ustar -czf "$tgz" package)
  cp "$tgz" "$tmp/saved/$(cd "$root/scripts/upstream" && python3 -c 'import sys, upstream; print(upstream.fixture_name(sys.argv[1]))' "$url")"
  answer "https://registry.npmjs.org/cldr-core/latest" \
    "{\"name\":\"cldr-core\",\"version\":\"$1\",\"dist\":{\"tarball\":\"$url\",\"integrity\":\"${2:-$(sha512_of "$tgz")}\"}}"
}
sha512_of() { printf 'sha512-%s' "$(openssl dgst -sha512 -binary < "$1" | base64 | tr -d '\n')"; }
plurals() { RASK_UPSTREAM_FIXTURES="$tmp/saved" python3 "$tmp/tree/scripts/upstream/cldr-plurals.py" "$@" >"$tmp/out" 2>&1; }
snapshot=tests/Rask.Generators.Tests/cldr-plurals.json

fresh
cldr_release 99.0.0
plurals
check "a new release is written"                       1 "$(grep -cF '"release": "99.0.0"' "$tmp/tree/$snapshot")"
check "...naming the integrity it was checked against" 1 "$(grep -cF "$(sha512_of "$tmp/cldr-core-99.0.0.tgz")" "$tmp/tree/$snapshot")"
check "...each rule without its samples"               1 "$(grep -cF '"one": "i = 1 and v = 0"' "$tmp/tree/$snapshot")"
check "--check passes on what it wrote"                passed "$(plurals --check && echo passed)"

fresh
cldr_release 99.0.0
check "--check fails on another release's snapshot"    stale "$(plurals --check || echo stale)"

fresh
cldr_release 99.0.0 "sha512-$(printf 'not it' | openssl dgst -sha512 -binary | base64)"
check "a tarball the registry does not name is refused" refused "$(plurals || echo refused)"
check "...and moves nothing"                           "" "$(unchanged "$snapshot")"

fresh
# 75, not 0: "nothing moved" closes the follower's issue and drops the branch an earlier run left (#1263).
exited() { "$@" && echo 0 || echo $?; }
check "a registry that does not answer says so: 75, not nothing moved" 75 "$(exited plurals)"
check "...and moves nothing"                           "" "$(unchanged "$snapshot")"
check "...while --check has nothing to compare, and passes" 0 "$(exited plurals --check)"
check "...for the date-time joins too"                 75 "$(exited run cldr.py)"
check "...which stay as they were"                     "" "$(unchanged src/Rask.Ui/UiDatetimePickerJoins.g.cs src/Rask.Ui/Resources/cldr.LICENSE.txt)"
check "...for the currencies and countries too"        75 "$(exited run cldr-money.py)"
check "...which stay as they were"                     "" "$(unchanged src/Rask.Core/Values/Currency.g.cs src/Rask.Core/Values/Country.g.cs src/Rask.Core/Values/Culture.g.cs src/Rask.Core/build/cldr/hu.json src/Rask.Core/build/cldr/LICENSE.txt src/Rask.Core/Globalization/HomeRegions.g.cs src/Rask.Wasm/build/Rask.Wasm.HomeZones.g.props)"

echo "==> upstream cldr text and supplemental"
# scripts/tests/cldr-fixtures.py saves a small CLDR release (English, Hungarian, German and 300 locales that are none of
# them) as npm and GitHub answer for it; `cldr_run SCRIPT [ARG]` runs a follower of the copy against it.
cldr_fixtures() { rm -rf "$tmp/saved"; mkdir -p "$tmp/saved"; python3 "$root/scripts/tests/cldr-fixtures.py" "$tmp/saved" "$1"; }
cldr_run() { RASK_UPSTREAM_FIXTURES="$tmp/saved" python3 "$tmp/tree/scripts/upstream/$1" "${@:2}" >"$tmp/out" 2>&1; }
cldr_data="$tmp/tree/src/Rask.Core/build/cldr"

fresh
cldr_fixtures 99.0.0
cldr_run cldr-text.py
check "a new release's text is written, a file a language"  3 "$(ls "$cldr_data"/*.text.json | wc -l | tr -d ' ')"
check "...naming the release"                               1 "$(grep -cF '"release": "99.0.0"' "$cldr_data/hu.text.json")"
check "...with the lists, in the language's words"          1 "$(grep -cF '"standard": ["{0}, {1}","{0}, {1}","{0} és {1}","{0} és {1}"]' "$cldr_data/hu.text.json")"
check "...and the quotation marks"                          1 "$(grep -cF '"start": "„"' "$cldr_data/hu.text.json")"
check "--check passes on what it wrote"                     passed "$(cldr_run cldr-text.py --check && echo passed)"
cldr_fixtures 100.0.0
check "--check fails on another release's files"            stale "$(cldr_run cldr-text.py --check || echo stale)"

fresh
cldr_fixtures 99.0.0
printf '{}\n' > "$cldr_data/hu.text.json"
jq '(.followers[] | select(.name == "cldr-text") | .maxGrowthBytes) = 1' "$tmp/tree/scripts/upstream/followers.json" > "$tmp/followers.json"
cp "$tmp/followers.json" "$tmp/tree/scripts/upstream/followers.json"
check "a release past the growth budget is refused"         refused "$(cldr_run cldr-text.py || echo refused)"
check "...and moves nothing"                                "{}" "$(tr -d '\n' < "$cldr_data/hu.text.json")"

fresh
cldr_fixtures 99.0.0
cldr_run cldr-supplemental.py
globalization="$tmp/tree/src/Rask.Core/Globalization"
check "a new release's supplemental data is written"        6 "$(ls "$globalization"/Cldr*.g.cs | wc -l | tr -d ' ')"
check "...the week's first day in the United States"        1 "$(grep -cF '["US"] = (global::System.DayOfWeek.Sunday' "$globalization/CldrWeek.g.cs")"
check "...the EU's members"                                 1 "$(grep -cF '["EU"] = ["DE", "HU"]' "$globalization/CldrTerritories.g.cs")"
check "...the forint's cash rounding"                       1 "$(grep -cF '["HUF"] = (0, 0, 0, 5)' "$globalization/CldrCurrencyFractions.g.cs")"
check "...and Latin-ASCII's rules"                          1 "$(grep -cF '\u00C6\u0002AE' "$globalization/CldrTransliteration.g.cs")"
check "--check passes on what it wrote"                     passed "$(cldr_run cldr-supplemental.py --check && echo passed)"
cldr_fixtures 100.0.0
check "--check fails on another release's files"            stale "$(cldr_run cldr-supplemental.py --check || echo stale)"

echo "==> upstream cldr followers: refusals"
check "the shared logic and the rule reader hold"           passed "$(python3 -I "$root/scripts/tests/cldr_common_test.py" >"$tmp/out" 2>&1 && echo passed || { cat "$tmp/out" >&2; echo failed; })"

fresh
cldr_fixtures 99.0.0
cldr_tgz="$tmp/saved/registry.npmjs.org_cldr-units-full_-_cldr-units-full-99.0.0.tgz"
printf 'not the tarball the registry names' > "$cldr_tgz"
check "text: a tarball the registry does not name is refused"   refused "$(cldr_run cldr-text.py || echo refused)"
check "...and nothing is written"                           absent "$([ -e "$cldr_data/en.text.json" ] && echo written || echo absent)"

fresh
cldr_fixtures 99.0.0
rm "$tmp/saved/registry.npmjs.org_cldr-misc-full_-_cldr-misc-full-99.0.0.tgz"
check "text: a package that does not answer says so: 75, not nothing moved" 75 "$(exited cldr_run cldr-text.py)"
check "...and moves nothing"                                 "" "$(unchanged src/Rask.Core/build/cldr/hu.text.json)"

fresh
rm -rf "$tmp/saved"; mkdir -p "$tmp/saved"
check "text: a registry that does not answer says so: 75, not nothing moved" 75 "$(exited cldr_run cldr-text.py)"
check "supplemental: so does it where the registry does not answer" 75 "$(exited cldr_run cldr-supplemental.py)"
check "...while --check has nothing to compare, and passes" 0 "$(exited cldr_run cldr-supplemental.py --check)"
check "...and moves nothing"                                 "" "$(unchanged src/Rask.Core/Globalization/CldrWeek.g.cs)"

fresh
cldr_fixtures 99.0.0
printf '<supplementalData><transforms><transform><tRule><![CDATA[\nÆ → AE ;\n]]></tRule></transform></transforms></supplementalData>' \
  > "$tmp/saved/raw.githubusercontent.com_unicode-org_cldr_release-99_common_transforms_Latin-ASCII.xml"
check "supplemental: a transform with too few rules is refused" refused "$(cldr_run cldr-supplemental.py || echo refused)"
check "...and nothing is written"                            "" "$(unchanged src/Rask.Core/Globalization/CldrWeek.g.cs)"

fresh
cldr_fixtures 99.0.0
rm "$tmp/saved/raw.githubusercontent.com_unicode-org_cldr_release-99_common_transforms_Latin-ASCII.xml"
check "supplemental: a transform that is not there (a tag that moved) is no failure: 75, not nothing moved" 75 "$(exited cldr_run cldr-supplemental.py)"

fresh
cldr_fixtures 99.0.0
jq '(.followers[] | select(.name == "cldr-supplemental") | .maxGrowthBytes) = 1' "$tmp/tree/scripts/upstream/followers.json" > "$tmp/followers.json"
cp "$tmp/followers.json" "$tmp/tree/scripts/upstream/followers.json"
printf 'x' > "$tmp/tree/src/Rask.Core/Globalization/CldrWeek.g.cs"
check "supplemental: a release past the growth budget is refused" refused "$(cldr_run cldr-supplemental.py || echo refused)"
check "...and moves nothing"                                 x "$(cat "$tmp/tree/src/Rask.Core/Globalization/CldrWeek.g.cs")"

[ "$failures" -eq 0 ] || { echo "upstream followers: $failures failed" >&2; exit 1; }
echo "upstream followers: ok"
