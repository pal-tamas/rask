---
name: rask-seo
description: Search-engine and AI-assistant discoverability for rask.sh and the Rask NuGet packages. Use AUTOMATICALLY on any change that touches src/Rask.Site, docs/**, README.md, NUGET.md, llms.txt, GuideCatalog, or a package's Description/PackageTags — and whenever asked to improve SEO, rank higher on Google, show up in ChatGPT/Claude/Perplexity answers, or audit how rask.sh appears. Keeps page and guide copy, JSON-LD, sitemap lastmod and llms.txt correct, verifies them through CI and on the live site, and reports the off-site actions only the owner can take.
---

# rask-seo — discoverability for rask.sh

Goal: when a .NET developer searches (or asks an assistant) for something Rask genuinely solves, the
answer is a rask.sh page. Rankings follow **content that matches the query + clean technical signals +
links from elsewhere**. The first two live in this repo and are enforced by tests; the third is the
owner's (see "Off-site" below). Hosting is not a lever — GitHub Pages behind Fastly is fast enough.

**Realistic targets are long-tail queries where Rask is the answer**, not head terms Microsoft and Meta
own ("blazor", "react"). Map every new page to one query in the table in `reference.md` (add a row if it is new).

## Per change

- **New guide** (a `docs/**/*.md`): add its `GuideEntry` with `SearchTitle` and `Description` written
  from what the doc *actually* says, aimed at one query from the table in `reference.md` (add a row if it is new). Give
  the doc a descriptive `# H1`, link it from at least one related guide, and — for a pillar — from a
  home-page card. It reaches the sitemap, `llms.txt` and `llms-full.txt` by itself.
- **New routable page**: `HeadAssets => PageMeta.For(...)` with a generated `Routes.X()`, never a
  literal. **New link to a page**: `NavLink.Href(PageMeta.LinkTo(Routes.X()))`, so it names the URL the
  host serves rather than one that redirects. A demo target nobody should find gets `Meta.Name("robots").Content("noindex")` instead.
- **Renamed or removed slug/route**: a crawler holds the old URL. Keep it answering (repeat `[Route]`
  — the first is canonical) unless the page is truly gone.
- **Package metadata**: the first sentence of `<Description>` says what it is in searchable words
  (".NET", "C#", "ASP.NET Core", the problem); `<PackageTags>` carries the domain terms.
  `PackageProjectUrl` is `https://rask.sh/` (Directory.Build.props) — do not point it back at GitHub.
- **Copy rules**: sentence case; ".NET"/"C#"/"ASP.NET Core"/"WebAssembly" only where true; the first
  sentence stands alone; no superlatives, no invented features; **never Ruby, Rails or DHH**. Check
  lengths with the tests, not by eye.

## Verify
Nothing is built or published locally. Push to `ci/<topic>`: the unit gates run `PageMetaTests`,
`GuideSearchCopyTests`, `LlmsTextTests`, `GuideHistoryTests`, `DocsLinkTests`, `GuidesTests` and
`WasmPrerenderTests`, and the browser E2E gates run `SiteExampleTests`, which fetches the published
`sitemap.xml`, `llms.txt` and the `.md` twins over HTTP. Read a red job with `gh run view <id> --log-failed`.

After `pages.yml` deploys, check the live site the way a crawler does:

```bash
curl -s https://rask.sh/sitemap.xml | grep -o '<loc>[^<]*' | sed 's/<loc>//' \
  | while read u; do curl -s -o /dev/null -w '%{http_code} '"$u"'\n' -A Googlebot "$u"; done | grep -v '^200' || echo 'all 200'
curl -sI https://rask.sh/llms.txt | head -1
```

Then paste a guide URL into Google's Rich Results Test (breadcrumb + article must parse) and run
PageSpeed Insights. Watch Core Web Vitals: the WebAssembly boot is the likeliest LCP cost, not the host.

## Don't

Fake `aggregateRating`/reviews in JSON-LD (a manual action); keyword-stuff titles; stamp the build time
as `lastmod`/`dateModified`; block the `.md` twins in robots.txt; give two pages the same title; change
the URL shape without `<RaskSiteTrailingSlash>` (canonicals and sitemap must agree).

## More in `reference.md`
The query → page table, what is enforced and where, the social card, the periodic audit and the
off-site actions only the owner takes.
