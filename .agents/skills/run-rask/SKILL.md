---
name: run-rask
description: Build, launch, and drive the Rask site (src/Rask.Site) — the documentation of rask.sh at /docs and /ui; the home page at / is an app of its own (src/Rask.Site.Home), which the site's publish joins. Use to run/start/launch the app, take a screenshot, or confirm a UI change works in the real running app (not just tests). Drives it headlessly with a committed C# Playwright driver — pure .NET, no Node. Also drives the built-in operator console (Rask.Dashboard at /_rask) at desktop and phone widths, out of a throwaway scaffolded app that ops-app.sh builds against the working tree.
---

# Run the Rask site

`src/Rask.Site` is the framework's showcase and its published front door: the landing page at `/`,
the guides and every live demo at `/docs`. It is **browser-WASM** — the browser downloads
`dotnet.wasm` plus the assemblies, boots the Mono runtime, and renders and handles events locally via
JSImport/JSExport. There is no server and no WebSocket. It's the app to launch when you want to *see*
a change.

**`curl` is useless here.** It sees the boot shell and nothing else, and the framework assets are
fingerprinted and resolved through the page's import map, so `/_framework/dotnet.js` even **404s on a
direct GET**. The app only exists once a real browser boots the runtime. The committed driver
`.agents/skills/run-rask/driver.cs` does that with the repo's existing **Microsoft.Playwright** (.NET)
dependency — the same version the E2E suite uses, browsers already in the `ms-playwright` cache. It's
a .NET 11 *file-based app*: **no Node, no npm, no csproj** — just `dotnet run driver.cs`.

All paths below are relative to the repo root (the unit). Run everything from there unless told
otherwise.

## Prerequisites

- **.NET 11 SDK** — that's the whole toolchain; the driver pulls `Microsoft.Playwright` via NuGet
  (version comes from `Directory.Packages.props`, so the `#:package` directive is intentionally
  unversioned — Central Package Management supplies it).
- **Playwright browsers** — already present in `~/Library/Caches/ms-playwright` (installed for the
  E2E suite). If missing, the driver errors with a "browser not found" message; build the E2E project
  once, then `scripts/playwright.sh install chromium`. That wrapper drives the CLI bundled with
  `Microsoft.Playwright`, so it needs no PowerShell and always installs the browser revisions the
  pinned binding expects — unlike `npx playwright install`.
- **No `wasm-tools` workload needed**: the default build uses the Mono **interpreter**. AOT is opt-in
  via `-p:RaskWasmAot=true`, which this skill does not use.

## Build

```bash
dotnet build src/Rask.Site -c Debug -m:1
```

Serially (`-m:1`): the WASM asset pipeline races under parallel builds. Clean build = 0 warnings.

## Run (agent path)

1. **Launch it in the background** (check the port is free first):

   ```bash
   lsof -ti :5050 && echo "BUSY — see Gotchas" || echo "free"
   dotnet run --project src/Rask.Site -c Debug --no-build \
     -- --urls http://localhost:5050 > /tmp/rask-site.log 2>&1 &
   ```

2. **Wait for it** — the shell only, which is all a static host serves:

   ```bash
   for i in $(seq 1 30); do curl -sf http://localhost:5050/ -o /dev/null && { echo "UP (${i}s)"; break; }; sleep 1; done
   ```

   Do **not** read anything into the HTML this returns. It is the boot shell; the page does not exist
   until the runtime mounts.

3. **Drive it with the C# Playwright driver.** Run it **from the skill directory** so screenshots land
   in `./screenshots/`:

   ```bash
   cd .agents/skills/run-rask
   dotnet run driver.cs all          # screenshots landing/todos/routing + toggles a todo client-side
   ```

   Screenshots land in `.agents/skills/run-rask/screenshots/`. **Open one** (e.g.
   `todos-toggled.png` shows the flipped checkbox) to confirm the render is real.

   Driver commands: `shots` (screenshots only, the default), `todos` (interactive proof only), `all`.
   Point it at another port with a second arg: `dotnet run driver.cs all http://localhost:5051`.

4. **Stop it** when done:

   ```bash
   lsof -ti :5050 | xargs kill
   ```

## Run (human path)

```bash
dotnet run --project src/Rask.Site
```

Open the printed URL in a browser. Useless for automation — it blocks the terminal and opens nothing
headlessly. Ctrl-C to stop.

## More in `reference.md`
Read the section you need from `reference.md` beside this file:
- Both widths, every surface (`survey.cs`)
- One route, in detail (`navprobe.cs`)
- Theme + hydration probes (`themeprobe.cs`, `hydrateprobe.cs`)
- What does the sidebar render? (`navlist.cs`)
- The operator console (`dashboard-driver.cs`)
- Gotchas
- Troubleshooting
