# run-rask — reference

The detail behind `SKILL.md`. Read the section you need.

## Both widths, every surface (`survey.cs`)

`driver.cs` shoots three pages at 1280 only. That is half the site, and it is the half that never
breaks: the showcase is read on a phone, and **nothing in this repo checked a phone width** until
these were added — which is how a hero that overflowed 390px by 142px, guide cards that collapsed to
16px, and an install command clipped mid-URL all shipped green.

```bash
cd .agents/skills/run-rask
dotnet run survey.cs http://127.0.0.1:PORT before      # ./screenshots/before/
```

It walks the landing page, `/docs`, and three sidebar routes at **1280x900 and 390x844**, writing
full-page shots per width and printing two checks per shot:

- `page-overflow` — the document wider than the viewport. Anything but `ok` is a defect: it scrolls
  the whole page sideways and shrinks every element to match.
- `clipped=[...]` — containers whose content exceeds their box while `overflow-x` is `visible`, i.e.
  text that is lost rather than scrollable.

**Read the numbers, not the screenshot.** A clipped box and a scrolling one are pixel-identical when
the scrollbar is an overlay — the install command looked the same before and after it became
reachable.

## One route, in detail (`navprobe.cs`)

When `survey.cs` reports an overflow, this names the element responsible at 390px:

```bash
dotnet run navprobe.cs http://127.0.0.1:PORT Forms    # or "-" to stay on /docs
```

It reaches the route the way a reader does (drawer, filter, click — deep links 404 under
`WasmAppHost`) and lists only elements that **genuinely widen the document**: wider than the viewport
*and* with no scrolling ancestor. A `<pre>` inside `overflow-x: auto` is not a defect and is filtered
out; the same `<pre>` in a plain `<div>` is what you are looking for.

The usual culprit is an automatic minimum size. A grid or flex item's `min-width` defaults to `auto`
— its **min-content** width — so one `white-space: pre` block sets the whole track, and
`overflow-x-auto` on that block does not help: it makes the block scroll, it does not shrink a track
asking to be 510px wide. The fix is `min-w-0` on the item, repeated at **every** level of the chain.

## Theme + hydration probes (`themeprobe.cs`, `hydrateprobe.cs`)

Two questions arithmetic cannot answer, because both are about what a browser does with the shipped
sheets.

```bash
dotnet run themeprobe.cs   http://127.0.0.1:PORT       # dark mode: OS default, a stored choice, AA
dotnet run hydrateprobe.cs http://127.0.0.1:PORT /     # prerender -> hydrate: what flickers
```

`themeprobe.cs` loads the page under `prefers-color-scheme` light AND dark and prints whether Flux's `dark`
class is on `<html>`, the computed `color-scheme`, the ground, and the measured contrast of the body's ink and
of the accent as text against it. Then it stores `dark` under a light OS and `light` under a dark one and
measures again — the reader's choice has to beat the OS.

`hydrateprobe.cs` needs the **published** bundle, not `dotnet run`: `dotnet publish` prerenders each
route to real HTML, so the handover it measures does not exist in the dev host.

```bash
dotnet publish src/Rask.Site -c Release -m:1
cd src/Rask.Site/bin/Release/net11.0-browser/publish/wwwroot && python3 -m http.server 5090
```

It samples the document every 50ms from before the first byte of page script and prints only the frames
that CHANGED — markup length, children, height, background, text colour, font — plus every `<html>`
attribute mutation, whether `<head>` and `<body>` are still the SAME ELEMENTS afterwards, and whether
the first stylesheet `<link>` is still the same connected node.

**Both of those identity checks are the point.** A MutationObserver reports a removal for an atomic
`moveBefore()` too, and a moved `<link>` keeps its sheet applied — so "every head child was removed" is
not evidence of anything on its own. Node identity is. It is how issue #1049 was pinned to `<body>`
being *replaced* rather than morphed, while `<head>` reconciled correctly.

### Every frame, not a 50ms sample (`frameprobe.cs`, `paintprobe.cs`)

A flicker a reader reports is usually ONE frame, and `hydrateprobe.cs`'s 50ms timer can step over it.
Reach for these two when it reports a clean handover and the reader still sees something:

```bash
dotnet run frameprobe.cs https://rask.sh /docs 1 [webkit]     # per-rAF style + every head/body/attr mutation
dotnet run paintprobe.cs https://rask.sh /docs 1280 900 dark - 6   # real painted PNGs, deduped by hash
```

`frameprobe.cs` samples in `requestAnimationFrame` (after style recalc, before paint) and logs every
attribute change after 400ms with its old and new value. `paintprobe.cs` (Chromium only) records the
compositor's own frames via CDP screencast into `screenshots/paint/<route>-<width>-<scheme>-<theme>-x<cpu>/`
and keeps one PNG per DIFFERENT picture. Args after the path: width, height, `light|dark`, a stored theme or
`-`, CPU throttle. Diff consecutive PNGs, and open the diff's bounding box: that is where the reader looked.

What they found that the 50ms probe did not: `<meta name="theme-color">` switching colour and back within
25ms (browser **chrome**, visible in Safari and Chrome on Android and in no page screenshot), a `path:` badge
going `/docs` to `/docs/`, and `<body class>` arriving only at hydration. For WebKit, `frameprobe.cs …
webkit` also records a video under `screenshots/video/`. Decode it with Playwright's bundled
`~/Library/Caches/ms-playwright/ffmpeg-*/ffmpeg-mac`, since there is no system ffmpeg. A missing WebKit
revision installs through `Microsoft.Playwright.Program.Main(["install", "webkit"])` from a one-line
file-based app, because `scripts/playwright.sh` needs the E2E project built.

### One element, not the page (`subtreeprobe.cs`, `fitprobe.cs`)

```bash
dotnet run subtreeprobe.cs -- http://127.0.0.1:5090 / "pre" webkit 1500   # last arg: delay fonts by ms
dotnet run fitprobe.cs     -- http://127.0.0.1:5090 webkit ['<css to try>'] # does Counter.cs fit its window?
```

`subtreeprobe.cs` answers "did hydration touch THIS element": every mutation under the selector, whether it
is the same node with the same outerHTML afterwards, and its geometry (client/scroll width, font, face
status) in every rAF where it changed. The optional font delay emulates a cold visit, where a
`font-display: swap` face lands after first paint — a loopback server delivers it in 5ms and hides the swap.

`fitprobe.cs` measures the hero's Counter.cs `<pre>` overflow at eleven widths, with the web font and with the
font requests ABORTED (the fallback a cold load paints first). The third arg injects CSS, so a layout can be
tried before the source is edited. Pass `--` before the args: `dotnet run` reads an arg starting with `@` as a
response file.

What they found (the "Counter.cs flickers and shows its scrollbar late in Safari" report, after every
hydration probe above was clean): hydration never touched the `<pre>`. At an even column split its code was
14px wider than its window (29px in the fallback), so it was a live scroller at every desktop width, and
Safari reveals an overlay scrollbar when a scroller's content size changes — the font swap. **Headless
browsers draw no overlay scrollbar**, so no screenshot shows this; measure the overflow instead. Real Safari
can only be driven after enabling Settings → Developer → "Allow remote automation" (`safaridriver`).

### Refresh part-way down (`reloadprobe.cs`, `growprobe.cs`)

```bash
dotnet run reloadprobe.cs -- http://127.0.0.1:5090 /docs/guides/one-person-framework/ 2400 webkit
dotnet run growprobe.cs   -- http://127.0.0.1:5090 /docs/guides/one-person-framework/ chromium 390
```

`reloadprobe.cs` scrolls to a depth, reloads, and logs `scrollY` and document height in every rAF plus every
programmatic scroll with its stack — so "the page jumps on refresh" splits cleanly into *the runtime scrolled*
(a call is listed) or *the content moved under a restored position* (height changes, no call). `growprobe.cs`
then names the content: it snapshots every element's box on the prerendered document and again after takeover,
and prints the DEEPEST ones that changed and anything present on one side only. A clean page prints only the
shell's two boot `<script>`s. Expected, not defects: text a page can only know in a browser. WebKit also reports the theme menu's options inside a closed
`<details>` moving by 1px, which never paints.

What they found: on refresh the guides grew 4423px → 4711px, because the prerender companion was never handed
the app's scoped `.css`, so no page carried `data-r-*` or the `rsk-css` link until WASM booted. Check a fix in
the published bytes: `grep -o 'data-r-[0-9a-f]*' …/index.html | sort | uniq -c`.

**Quote the shell's args as separate words.** Under zsh an unquoted `$cfg` is NOT split, so a loop over
`"/ 1280 900 dark -"` requests the literal path `/ 1280 900 dark -`, gets the 404 boot shell, and shows a
spinner-then-page "flicker" that is entirely the probe's fault. Put matrices in a bash script file.

**A probe that waits for an `<h1>` proves nothing here.** The prerendered HTML already has one, so such
a wait is satisfied before the runtime exists and reports a clean boot it never observed. This waits for
the runtime's own `raskAfterMorph` hook and says `NEVER HYDRATED` rather than implying a verdict.

## What does the sidebar render? (`navlist.cs`)

```bash
dotnet run navlist.cs   http://127.0.0.1:PORT     # what the sidebar ACTUALLY renders, with hrefs
```

`navlist.cs` prints the sidebar's real link text and hrefs. Reach for it the moment a driver times out on
`:has-text('…')`: **the rows under "PWA" and "UI kit" are contributed by the HOST at boot**
(`ShowcaseNavEntry` in `Program.cs`), so they are not in the shell the parser sees — a probe that waits for
the first `.side-nav a.side-nav-link` and then reads the list finds only the guide links and times out on a
label that is genuinely not there yet. Wait for the specific `href`. A deep link is not an alternative
under `dotnet run`: `WasmAppHost` installs no SPA fallback, so `/docs/ui/actions` is a 404 until the app is
running.

## The operator console (`dashboard-driver.cs`)

The site does not mount `Rask.Dashboard`, and no app in the repo does since `samples/` was deleted. So
the console needs a throwaway app to live in — which is also the honest test, since a scaffolded app
is what a user actually mounts it in. **`ops-app.sh` builds and launches that app**, then prints the
exact driver line:

```bash
.agents/skills/run-rask/ops-app.sh                  # ~2 min (it packs the tree); PORT=5124 to move it
cd .agents/skills/run-rask
dotnet run dashboard-driver.cs http://localhost:5123 <token>   # ops-app.sh prints the token
lsof -ti :5123 | xargs kill                         # when done
```

`ops-app.sh` packs **this working tree** to a folder feed and restores the scaffold against that, which
is the only version of this that proves anything: a scaffold restored from nuget.org shoots the
*released* console, not your change — and today it does not even restore. See the console gotchas below
for the four traps that recipe walks into.

The console is behind a policy — the scaffold gates it on the **Admin** role, which only the FIRST
account gets — so the driver registers that account with the one-time first-run token, signs in, and
then shoots all six console pages at **1280 and 390** into `screenshots/` (gitignored). The console is
built mobile-first, and the two widths are genuinely different markup — columns collapse, the leader
rules disappear — so one width proves nothing about the other.

Drop the token argument to re-run against an app that already has the account.

Each shot is checked for two kinds of overflow, and the second is the one that matters:

- `PAGE-OVERFLOW` — the document is wider than the viewport.
- `TABLE-WIDE(n)` — a **table** is wider than its container. Tables carry their own `overflow-x` as a
  backstop, so a column that failed to collapse hides its content behind an internal scrollbar while the
  page-level check stays perfectly green. That is how a request id in a log scope shipped once.

Both must read `ok` on every mobile row.

The run ends with `12 screenshots in …`, and that line is a **count the driver verified**: every file is
checked for a plausible size as it is written, and the tally is asserted at the end. Anything short of
the full set throws. That guard exists because the driver spent a release shooting *nothing* — it waited
for the host app's sign-out control (`#logout-submit`), which the scaffold has never rendered on the page
you land on after signing in, so the wait burned its timeout **before the first screenshot** and the run
"finished" over an empty directory. It now waits on the console's own shell (`div.rask-ops` and its nav),
which is what it is here to look at and does not move when the scaffold's home page changes.

### Console gotchas

- **The scaffold cannot restore from nuget.org.** `rask new` pins the last published stable, and two of
  the packages it pins — `Rask.Query` and `Rask.Auth` at `0.20.0` — were never published, so a plain
  `dotnet run --project src/Rask.Cli -- new Shop` dies on `NU1103` (issue 1044). Even once that is fixed,
  the templates it writes track the tree, so they compile against API the release does not have.
  `ops-app.sh` is the supported path.
- **The global package folder beats every feed.** `~/.nuget/packages` already holds real packages at the
  pinned version, so a local feed alone is silently ignored and you screenshot the release. `ops-app.sh`
  gives the throwaway app its own `globalPackagesFolder` — outside the project directory, because inside
  it the project's own `**/*.css` glob sweeps the packages' content files into the scoped-CSS analyzer
  and the build fails on `RASK015`. That folder is **deleted whenever the feed is repacked**: the version
  is fixed at whatever `rask new` pins, so a second run writes the same `0.20.0` and NuGet, finding it
  already extracted, never reads the feed again — you would edit the console, re-run, and screenshot the
  build from before your change with every check green. `RASK_OPS_NO_PACK=1` keeps both, and is only safe
  while `src/` is untouched.
- **Packing needs the generators built in Release first.** `Rask.Api.csproj` checks for
  `Rask.Api.Generators.dll` on disk and fails the pack rather than shipping a package whose consumers get
  no generated code. `ops-app.sh` builds the three generator projects before packing.
- **Signing in is not a navigation.** A component handler runs on the WebSocket and a WebSocket cannot
  write a `Set-Cookie`, so Rask parks the sign-in and the browser redeems a one-shot ticket at
  `/_rask/auth/redeem`. The URL leaves `/login` *before* the cookie exists, so anything that waits on the
  URL races straight back to `/login`. The driver waits for that redeem response instead.

## Gotchas

- **`curl` sees a dead page.** The site only becomes a page once the WASM runtime boots. Any "does
  this render / does clicking work?" question must go through `driver.cs`, not curl.
- **A deep link 404s under `dotnet run`.** `WasmAppHost` serves files and installs no SPA fallback, so
  `http://localhost:5050/docs/todos` is a 404 — the route exists only inside the booted app. The
  driver therefore loads `/docs` and navigates through the sidebar, and so must you. The *published*
  bundle behaves differently: GitHub Pages answers an unknown path with `404.html`, which is the boot
  shell, and the app then routes on its own.
- **Every page under `dotnet run` logs one "Failed to load resource: 404"** for
  `/_framework/dotnet-browser-tools/hot-reload-settings.json`. That is the .NET 11 SDK's Debug hot-reload
  initializer asking whether `dotnet watch` is serving it (only watch answers that route; `rask dev` runs watch),
  not a page bug — the published bundle has no such module (#1349). A 404 is a site bug only when it
  reproduces on the published bundle, which `PageResourcesTests` checks. Under .NET 11 `WasmAppHost` also
  ignores `--urls` and picks its own port: read the `App url:` line in `/tmp/rask-site.log`.
- **First load is slow.** A cold boot downloads the whole runtime; the driver's timeouts are 60s for
  that reason. A "timed out waiting for the sidebar" almost always means the boot failed, not that it
  was slow — check `/tmp/rask-site.log` and the browser console.
- **`/counter` from the README is NOT a live route.** It's a doc snippet. Real routes come from the
  sidebar under `/docs`. Hitting a bogus path renders the app's own "Page not found" — don't mistake
  it for a working page.
- **Port 5050 is shared.** If `lsof -ti :5050` shows it busy, a *different* build may be answering
  your requests and your driver will silently test the wrong app. Launch on another port and pass it
  to the driver.
- **The driver is a file-based app, so two `#:property` lines are load-bearing.** `#:package
  Microsoft.Playwright` is deliberately **unversioned** — the repo enforces Central Package
  Management, which *forbids* a version on the reference and supplies it itself; adding `@1.61.0`
  fails with NU1008. And `JsonSerializerIsReflectionEnabledByDefault=true` is required because
  file-based apps disable reflection-based System.Text.Json by default, which Playwright's transport
  needs (without it: `Reflection-based serialization has been disabled`).

## Troubleshooting

- `error NU1008: … cannot define a value for Version: Microsoft.Playwright` → you added a version to
  the `#:package` directive; remove it (CPM owns the version — see Gotchas).
- `Reflection-based serialization has been disabled` on `Playwright.CreateAsync()` → the
  `#:property JsonSerializerIsReflectionEnabledByDefault=true` line is missing from `driver.cs`.
- Driver times out waiting for `.side-nav a.side-nav-link` → the app isn't up on the base URL's port,
  or the runtime failed to boot. Re-check step 1's `lsof` and step 2's `curl`, then load the URL in a
  real browser and read the console.
- `dotnet run --project …` exits immediately with an address-in-use bind error → 5050 is taken; pick
  another port or kill the holder with `lsof -ti :5050 | xargs kill`.
- `The console did not render at /_rask — landed on …` → either the account is not an administrator
  (only the first registration is; start from a fresh app via `ops-app.sh`), or the console's shell
  markup moved and `ConsoleShell`/`ConsoleNav` in `dashboard-driver.cs` need re-deriving from
  `DashboardLayout` (its `Ui.Sidebar` layout).
- `Sign-in never completed: no 200 from /_rask/auth/redeem …` → the message carries the auth page's own
  reason when there is one ("that email is already taken", "must be at least 8 characters").
- `A first-run token was passed but /register shows no #first-run-token field` → the app is already
  claimed; drop the token argument, or re-run `ops-app.sh` for a fresh app.
- `Expected 12 screenshots … but wrote N` / `Screenshot of … is missing or empty` → the run produced
  less than the full set. Do not read this as "the console is slow"; read it as the driver refusing to
  report a green run over an empty directory.
