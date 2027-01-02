# Releases and dependencies

## Versions

- A version comes from the git tag, through MinVer (`vX.Y.Z`).
- **Stable** (`cut-release`): promote `CHANGELOG.md` `[Unreleased]`, tag, push. `release.yml` runs every gate, then packs and
  publishes. A commit that already passed them runs only what it has not passed (`scripts/lib/verified_by.sh`).
- **Nightly**: `nightly.yml` publishes `X.Y.(Z+1)-alpha.0.N` of `main`, to GitHub Packages first (served in seconds), then to
  nuget.org (5 to 25 minutes). `N` is `git rev-list --count <tag>..<commit>` (`scripts/lib/nightly_version.py`), never
  MinVer's own height, which two commits can share. An hourly schedule is the backstop (`nightly_pick.sh`).
- After a release, `scripts/unlist-old-versions.sh` unlists every older version of what it pushed, within a budget of
  about 240 calls (nuget.org limits them); it never fails the release. Nothing newer is touched, and a prerelease never
  retires a stable. The listing is read from the registration index: flat container also names unlisted versions.
- A package Rask stops shipping is unlisted by hand: `gh workflow run unlist-retired.yml -f packages="Rask.X Rask.Y"`.

## How a version reaches nuget.org

`nightly.yml` and `release.yml` hand `./artifacts` to `scripts/lib/publish_packages.py`; nothing else pushes a package.

```bash
python3 scripts/lib/publish_packages.py plan   ./artifacts --projects src   # level, id, version: pushes nothing
python3 scripts/lib/publish_packages.py push   ./artifacts --source … --trusted-publisher pal-tamas --gate-index nuget.org
python3 scripts/lib/publish_packages.py verify ./artifacts                  # waits until every package is served, from this commit
```

- The set is checked first: one version, one commit, every dependency of ours packed, exactly the packable projects of `src/`.
- Dependencies first, read from the nuspecs. A level is pushed only when nuget.org *serves* the one below (accepted is not
  served). `--waves 1` pushes all at once, as the nightly does until 1.0 ([CI](ci.md#loosened-until-10)).
- Five attempts a package; a 400/401/403/413 fails at once; a duplicate is success.
- The key is nuget.org's temporary one, traded for the job's OIDC token (trusted publishing), renewed after `--key-life`.
- A package served at this version from another commit stops the run: **MIXED VERSION**, exit 3.
- **A failed publish is finished with *Re-run failed jobs***: same commit, same version, duplicates skipped. The rolling
  `nightly` release moves only once `verify` found it served; one nuget.org is slow to serve is moved by the next run, a warning till then.

**Which commit is version X?**

```bash
curl -s https://api.nuget.org/v3-flatcontainer/rask/<version>/rask.nuspec | grep -o 'commit="[^"]*"'
gh release view nightly --json name                          # the newest nightly: "Nightly <version> (<sha>)"
git merge-base --is-ancestor <commit> <that commit> && echo "it holds the commit"
```

## Dependencies

The rule is the latest release: .NET and every tool a build fetches. Nothing needs Node or npm.

- **Dependabot**, weekly: NuGet, GitHub Actions, the templates' base images. Its ignore list holds what must not move alone:
  the two `Microsoft.CodeAnalysis.CSharp*` packages stay at the build SDK's Roslyn (a newer one is CS9057).
  `dependabot-merge.yml` merges a pull request once `ci` passed it. A red one waits for a person: check the branch out, fix
  it, drop the `Signed-off-by:` line (`git commit --amend --reset-author`), push it yourself.
- **Followers**, daily (`upstream.yml`, `scripts/upstream/`): everything Dependabot cannot read. One list,
  `scripts/upstream/followers.json`; `upstream-registry.test.sh` fails a generated file on neither of its lists.
  - Every follower **looks** every day, whatever is on its way: an hourly run takes whoever no run has looked for in 20 hours. What moved
    waits on `upstream/<follower>/<run>`, with a mark on `upstream-waits/<follower>` that says since when.
  - Everything that waits is **one chain** of commits on `main` (`scripts/upstream/chain.cs`), gated once by the whole push set and landed when
    green at the first try: exactly the commits the gates saw. When the gates refuse it, each of them is asked alone under the gates that
    refused, and where none is red alone, the chain as far as each: the refused one gets its issue, the others are chained again at once.
    Red gates that are red on `main` too are nobody's, and all of them wait.
  - The chain goes **first between 01:00 and 05:00 UTC**: a car of ours waits for it, or is put on top of it. At any other hour it goes when no
    `ci/**` branch is on its way, or once something in it has waited for a day (`scripts/upstream/watch.cs`, `may`).
  - What cannot land opens that source's one issue, which names the red gate, what it said and what to do. The other
    sources go on. An upstream that does not answer (exit 75) writes nothing. One that ships data into
    the assemblies may grow by its `maxGrowthBytes`.
  - No look for 36 hours, something that has waited 72 to land, or a switched-off workflow is an issue of its own. `nightly.yml` asks every
    hour and `main`'s `ci` after every landing, each for the other too, so that one of them switched off is said by the other.
- **By hand**: the runner image (`runs-on`), Roslyn, and `dotnet list Rask.slnx package --vulnerable --include-transitive`,
  which no workflow runs.
- A new pin comes with its follower or its Dependabot entry (`upstream-follower`, `check-dependency-updates`).

| Follower | Pins | Upstream |
| --- | --- | --- |
| `images.py` | `CurlImage`, the backup's `alpine`, the E2E's images, the suite's and the benchmark's `postgres:NN.N-alpine` — each to the newest tag of the same shape, the PostgreSQL floor within its major | Docker Hub |
| `litestream.py` | `RaskLitestreamVersion`, its seven SHA-256s (downloaded and checked against `checksums.txt`), the templates' `litestream/litestream` image | GitHub releases |
| `tools.py` | `RaskEsbuildVersion`, `RaskTsgoVersion` (TypeScript 7's native compiler), `RaskTailwindVersion`, with every digest in `TypeScriptToolPins.cs` / `TailwindPins.cs` recomputed from the download | the npm registry's tarball URLs, GitHub releases |
| `chrome.py` | `RaskPdfChromeVersion` and its per-platform SHA-256s (`Rask.Pdf.ChromePin.props`) — the newest Stable a week old | Chrome for Testing |
| `actions.py` | the action majors in the deploy workflow `rask deploy` scaffolds | GitHub releases |

A version stated twice is held together by a test:

| Test | Holds together |
| --- | --- |
| `PackagePinFamilyTests` | the Spectre and SQLitePCLRaw pairs, the one-version platform stack, and that every SQLite project can still reach the patched SQLitePCLRaw |
| `EfToolProbeTests` | the `dotnet-ef` floor the CLI checks for vs. the EF Core version in `Directory.Packages.props` |
| `ResolveTypeScriptToolTaskTests` | reads `RaskTsgoVersion`/`RaskEsbuildVersion` out of `Rask.Core.targets` instead of restating them |

## Restoring a nightly from GitHub Packages

It is there seconds after the push; nuget.org lists the same version after its own check. GitHub Packages asks for a token even for a
public package: a classic personal access token with the scope `read:packages`, kept in the environment.

```xml
<!-- nuget.config, beside your solution -->
<configuration>
  <packageSources>
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="rask-nightly" value="https://nuget.pkg.github.com/pal-tamas/index.json" />
  </packageSources>
  <packageSourceCredentials>
    <rask-nightly>
      <add key="Username" value="%RASK_NIGHTLY_USER%" />
      <add key="ClearTextPassword" value="%RASK_NIGHTLY_TOKEN%" />
    </rask-nightly>
  </packageSourceCredentials>
  <!-- Rask from the nightly feed, everything else from nuget.org. -->
  <packageSourceMapping>
    <packageSource key="rask-nightly">
      <package pattern="Rask" />
      <package pattern="Rask.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
```

In CI both variables come from secrets: the `GITHUB_TOKEN` of another owner's repository cannot read these packages.
`gh release view nightly --repo pal-tamas/rask` names the newest nightly and its commit.
