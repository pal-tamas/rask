---
name: rask-seo
description: Search-engine and AI-assistant discoverability for rask.sh and the Rask NuGet packages. Use AUTOMATICALLY on any change that touches src/Rask.Site, docs/**, README.md, NUGET.md, llms.txt, GuideCatalog, or a package's Description/PackageTags — and whenever asked to improve SEO, rank higher on Google, show up in ChatGPT/Claude/Perplexity answers, or audit how rask.sh appears. Keeps page and guide copy, JSON-LD, sitemap lastmod and llms.txt correct, verifies them in the published bundle, and reports the off-site actions only the owner can take.
---

# rask-seo — discoverability for rask.sh

Goal: when a .NET developer searches (or asks an assistant) for something Rask genuinely solves, the
answer is a rask.sh page. Rankings follow **content that matches the query + clean technical signals +
links from elsewhere**. The first two live in this repo and are enforced by tests; the third is the
owner's (see "Off-site" below). Hosting is not a lever — GitHub Pages behind Fastly is fast enough.

**Realistic targets are long-tail queries where Rask is the answer**, not head terms Microsoft and Meta
own ("blazor", "react"). Map every new page to one:

| Query a developer types | Page |
| --- | --- |
| blazor alternative / migrate from blazor | `migration-from-blazor` |
| serve a C# WebAssembly app from ASP.NET Core | `spa` |
| CQRS .NET source generator, mediator without reflection | `cqrs` |
| SQLite in production .NET, WAL, Litestream | `sqlite`, `08-production-sqlite` |
| EF Core SQLite full-text search, FTS5 in .NET, ranked search with highlights | `sqlite` (#full-text-search), `data` |
| background jobs / outbox / cache .NET without Redis | `jobs`, `outbox`, `cache` |
| file uploads ASP.NET Core to disk / S3 / Azure Blob, presigned URLs without the AWS SDK | `file-storage` |
| Tailwind CSS .NET without npm | `tailwind` |
| accessible C# UI components, keyboard menus / modal / sidebar layout for ASP.NET Core or WebAssembly | `ui-kit` |
| table columns jump when paging or sorting, fixed column widths with Tailwind `table-fixed`, truncate a table cell with an ellipsis, sortable paged data table in C# | `/ui/table/` (Behaviour: Columns that stay put) |
| chart component in C# without a JavaScript library, SVG line / bar / pie chart for ASP.NET Core or WebAssembly | `/ui/chart/` |
| settings page rows, account details or a list of people with an action per row, item list component in C# | `/ui/item/` |
| kanban board, timeline, carousel, accordion, avatar or country flag component in C# | `/ui/kanban/`, `/ui/timeline/`, `/ui/carousel/`, `/ui/accordion/`, `/ui/avatar/`, `/ui/flag/` |
| tabs component in C#, segmented control, pagination / pager for a list or table in ASP.NET Core, page number in the query string | `/ui/tabs/`, `/ui/pagination/` |
| navbar, sidebar navigation list, breadcrumbs, brand logo or profile menu button in C# | `/ui/navbar/`, `/ui/navlist/`, `/ui/breadcrumbs/`, `/ui/brand/`, `/ui/profile/` |
| select / dropdown list / combobox / searchable multi-select component in C#, server-side search with debounce for ASP.NET Core or WebAssembly | `/ui/select/` |
| form field with label and validation message, text input with icon / clear / copy / mask, textarea that grows, in C# | `/ui/field/`, `/ui/input/`, `/ui/textarea/` |
| checkbox group with select all, radio cards / segmented control, toggle switch, range slider, one-time code (OTP) input in C# | `/ui/checkbox/`, `/ui/radio/`, `/ui/switch/`, `/ui/slider/`, `/ui/otp-input/` |
| color picker component in C#, hex / rgb / hsl color input with swatches for ASP.NET Core or WebAssembly | `/ui/color-picker/` |
| date picker / date range picker / calendar / time picker component in C# for ASP.NET Core or WebAssembly, booking calendar with presets | `/ui/date-picker/`, `/ui/calendar/`, `/ui/time-picker/` |
| datetime picker / date and time picker / appointment or booking time slot picker / datetime range picker in C# for Blazor alternatives, ASP.NET Core or WebAssembly | `/ui/datetime-picker/` |
| autocomplete input, multi-select tags / pillbox, international phone number input with country flags, in C# | `/ui/autocomplete/`, `/ui/pillbox/`, `/ui/phone/` |
| app layout / dashboard shell with sidebar navigation, collapsible sidebar, top navigation header in C# for ASP.NET Core or WebAssembly | `/ui/sidebar/`, `/ui/header/` |
| file upload with drag and drop, rich text editor (Tiptap) bound to HTML, chat message composer / AI prompt box, toggle button, in C# | `/ui/file-upload/`, `/ui/editor/`, `/ui/composer/`, `/ui/toggle/` |
| inspect a running C# web app, component tree / render counts / interaction timing / errors / network devtools for .NET | `devtools` |
| Web Push from ASP.NET Core, VAPID | `webpush` |
| HTML to PDF in ASP.NET Core / C#, print a page or report to PDF with headless Chrome, Puppeteer alternative for .NET | `pdf` |
| PWA in C#, browser API (Geolocation, WebUSB, …) in C# | `pwa`, `apis/*` |
| full-stack .NET web framework, C# full-stack framework, one C# codebase for UI + data + auth + jobs + deploy | `/`, `getting-started` |
| multi-tenant .NET app, tenant isolation EF Core | `multi-tenancy` |
| DDD aggregates and value objects in C#, EF Core value object validation, strongly-typed ids, no service layer | `domain` |
| a DDD aggregate in C# end to end, aggregate example with value objects, rules, events and tests | `aggregate` |
| EF Core bulk insert, ExecuteUpdate / ExecuteDelete batch updates, data migration of existing rows | `data-writes` |
| show a database unique-constraint / duplicate-key error under the form field in C#, EF Core unique index validation message | `forms-validation` (#the-database-said-no) |
| show an error message when a form's save throws in C#, exception in a submit handler without try/catch, ValidationException to the form | `forms-validation` (#a-save-that-fails) |
| show a "cannot delete, still referenced" message from a click handler in C#, validation exception from an event handler as a toast instead of an error page | `composition-lists` (#a-handler-that-refuses) |
| unsaved changes warning / confirm before leaving a form in a C# web app | `forms` (#ask-before-leaving-unsaved-changes) |
| styled confirm dialog instead of `window.confirm` in C#, Livewire `wire:confirm` in .NET, type the name to confirm a delete | `/ui/confirm/`, `forms` (#asking-before-an-action) |
| unsaved changes warning dialog before leaving a form page in C#, styled "leave site?" prompt for ASP.NET Core or WebAssembly | `/ui/confirm-leave/`, `forms` (#ask-before-leaving-unsaved-changes) |
| number input reads as empty / "required" shown for an invalid number, input type=number validation message in C#, whole-number field rejects a decimal | `forms-validation` (#what-a-number-field-says-when-it-cannot-read-what-was-typed) |
| page title in a layout's breadcrumb / dynamic document title per route in a C# web app, no flash on first load | `routing` (#a-pages-title--pagetitle-and-routetitle) |
| full-text search EF Core, SQLite FTS5 / PostgreSQL tsvector / in the browser | `full-text-search` |
| .NET One Person Framework (the philosophy guide) | `one-person-framework` |
| live server pages when a proxy blocks WebSockets, SSE fallback | `render-modes` |
| real-time subscriptions in C# / tRPC-style subscriptions in .NET, push events to open pages, Redis backplane | `subscriptions` (#across-servers) |

## What is enforced (and where)

Fix the code, never the test. Each of these failed silently at least once before it was a test.

| Invariant | Where | Test |
| --- | --- | --- |
| Every page: `PageMeta.For(title, description, Routes.X())` — title ≤ 60 ending ` — Rask`, description 110–160, unique, trailing-slash canonical | `src/Rask.Site/Shared/PageMeta.cs` | `PageMetaTests` |
| Every page: ONE JSON-LD `@graph` (WebSite, author, WebPage/TechArticle, BreadcrumbList; SoftwareApplication on `/`) | `Shared/StructuredData.cs` | `PageMetaTests` |
| Every guide: `SearchTitle` (≤ 53 — 60 with the ` — Rask` suffix — and no "Rask") + `Description` — `required`, so a new guide does not compile without them | `Features/Guides/GuideCatalog.cs` | `GuideSearchCopyTests` |
| Guides are articles: `og:type=article`, `article:section`, `article:modified_time` from git, `rel=alternate type=text/markdown` | `GuidePage.cs`, `GuideHistory.cs` | `PageMetaTests`, `GuideHistoryTests` |
| Sitemap `<lastmod>` = the page's `article:modified_time`, never the build time | `src/Rask.Wasm/WasmPrerender.cs` | `WasmPrerenderTests` |
| `/llms.txt`, `/llms-full.txt`, `/docs/guides/{slug}.md` generated at publish, links rewritten to resolve on the site | `Features/Guides/LlmsText.cs`, `Program.cs` | `LlmsTextTests`, `SiteExampleTests` (E2E) |
| In-doc links route to guides (a `../guide.md` link included) and every anchor names a heading | `Shared/Markdown.cs` | `DocsLinkTests`, `GuidesTests` |
| Site identity (title, description, author, repo) stated once | `Shared/SiteIdentity.cs` | — |
| Every page: `og:image` = the 1200×630 card, `twitter:card=summary_large_image`; the committed PNG really is that size | `PageMeta.cs`, `wwwroot/img/og-card.png` | `PageMetaTests`, `SiteExampleTests` (E2E) |
| Every internal link carries the trailing-slash URL the host serves (`PageMeta.LinkTo`), never a bare path that 301s | `PageMeta.cs` and each link builder | `PageMetaTests.Every_internal_link_points_at_the_URL_the_host_serves` |

## Per change

- **New guide** (a `docs/**/*.md`): add its `GuideEntry` with `SearchTitle` and `Description` written
  from what the doc *actually* says, aimed at one query from the table (add a row if it is new). Give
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

```bash
# unit (fast)
dotnet test tests/Rask.Site.Tests --filter "FullyQualifiedName~PageMeta|FullyQualifiedName~GuideSearchCopy|FullyQualifiedName~LlmsText|FullyQualifiedName~GuideHistory|FullyQualifiedName~DocsLink|FullyQualifiedName~GuidesTests"
dotnet test tests/Rask.Wasm.Tests --filter FullyQualifiedName~WasmPrerender
# the published bundle — what GitHub Pages will serve
dotnet publish src/Rask.Site -c Release
W=src/Rask.Site/bin/Release/net11.0-browser/publish/wwwroot
grep -c '<lastmod>' $W/sitemap.xml; head -20 $W/llms.txt; head -5 $W/docs/guides/cqrs.md
grep -o 'application/ld[^"]*json' $W/docs/guides/cqrs/index.html   # the '+' is written as &#x2B;
bash scripts/run-e2e-local.sh   # SiteExampleTests fetches the same files over HTTP
```

After `pages.yml` deploys, check the live site the way a crawler does:

```bash
curl -s https://rask.sh/sitemap.xml | grep -o '<loc>[^<]*' | sed 's/<loc>//' \
  | while read u; do curl -s -o /dev/null -w '%{http_code} '"$u"'\n' -A Googlebot "$u"; done | grep -v '^200' || echo 'all 200'
curl -sI https://rask.sh/llms.txt | head -1
```

Then paste a guide URL into Google's Rich Results Test (breadcrumb + article must parse) and run
PageSpeed Insights (the anonymous API quota runs out quickly — use the web UI or a key). Watch Core Web
Vitals: the WebAssembly boot is the likeliest LCP cost, not the host.

## The social card

`assets/og-card.html` is the source of `src/Rask.Site/wwwroot/img/og-card.png`: the site's own mark, fonts
and palette. Change the identity line or the look there, then re-render at exactly 1200×630 and commit
both (`PageMetaTests` reads the PNG header and fails on any other size):

```bash
SHELL_BIN=$(find ~/Library/Caches/ms-playwright -name chrome-headless-shell -type f | sort | tail -1)
"$SHELL_BIN" --headless --disable-gpu --hide-scrollbars --allow-file-access-from-files \
  --force-device-scale-factor=1 --window-size=1200,630 --virtual-time-budget=3000 \
  --screenshot="$PWD/src/Rask.Site/wwwroot/img/og-card.png" "file://$PWD/assets/og-card.html"
```

Look at the PNG before committing it. Social caches hold the old card for days; after changing it, re-scrape
a URL in the platforms' debuggers (LinkedIn Post Inspector, the Facebook Sharing Debugger).

## Periodic audit (on request, or when a pillar ships)

Search each query in the table (WebSearch) and note where rask.sh lands; ask an assistant the same
question and see whether Rask is named. A query with no rask.sh result is a copy or content gap — fix
the page's `SearchTitle`/`Description`/H1/intro, or write the missing guide. Compare against what the
top results cover that the guide does not.

## Off-site — report these, never do them unasked (outward-facing)

- Google Search Console + Bing Webmaster Tools: verify rask.sh (DNS TXT at dns24.hu), submit
  `https://rask.sh/sitemap.xml`, watch Coverage and Enhancements (Breadcrumbs).
- Links from where .NET developers look: awesome-dotnet / awesome-blazor lists, the NuGet READMEs
  (`NUGET.md` → rask.sh pages), the GitHub repo homepage + topics, posts on r/dotnet, dev.to, Hacker
  News, .NET newsletters and talks. One real article linking a guide beats any on-page tweak.

## Don't

Fake `aggregateRating`/reviews in JSON-LD (a manual action); keyword-stuff titles; stamp the build time
as `lastmod`/`dateModified`; block the `.md` twins in robots.txt; give two pages the same title; change
the URL shape without `<RaskSiteTrailingSlash>` (canonicals and sitemap must agree).
