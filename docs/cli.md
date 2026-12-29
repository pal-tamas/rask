# The `rask` CLI

`Rask.Cli` is a [.NET tool](https://learn.microsoft.com/dotnet/core/tools/global-tools) that gives
Rask a short, task-focused command line on top of the .NET SDK. It generates, or shells out to `dotnet`,
for almost everything it does — its package references are SQLite, which `rask db backup` needs to take
a consistent copy of a live database, and Spectre.Console, which draws its help, tables and wizard — and it
never gets in the way of the tools you already use.

> **In a hurry?** The [cheat sheet](cheatsheet.md) lists every command on one page, and the
> [recipes](recipes.md) answer "how do I do X?" with the command and the wiring line.

## Install

```bash
curl -sSL https://rask.sh/rask.sh | sh
```

That puts a `rask` command on your `PATH`, along with the .NET SDK and the dependencies the CLI
shells out to. Re-run it to upgrade. On a machine that already has the .NET 11 SDK,
`dotnet tool install -g Rask.Cli` installs just the tool, and `dotnet tool update -g Rask.Cli`
upgrades it. Options, install locations and uninstall: [Installing Rask](installation.md).

> `rask` is a thin, Rask-aware layer over the .NET SDK: it owns scaffolding end to end (`rask new`),
> and shells out to `dotnet` for the rest — `rask dev` wraps `dotnet watch`, `rask db`
> wraps `dotnet ef`.

## Getting help

`rask <command> --help` (or `-h`) prints that command's full reference — its arguments, an aligned
table of every option with a one-line description, and copy-pasteable examples:

```bash
rask                       # on a terminal: the new-project wizard. Piped: the command list.
rask --help                # the command list, always
rask new --help            # arguments, options, and examples for `new`
rask deploy --help
```

Help (and other output) is colorized when `rask` is writing to a terminal, and falls back to plain
text when the output is piped or when the [`NO_COLOR`](https://no-color.org) environment variable is
set — so `rask info | cat` and CI logs stay clean. Long descriptions wrap to the terminal's width;
piped output is never reflowed, so a line you grep for stays on one line.

## Short names mean one thing

A short flag means the same option on every command that has it, so muscle memory carries between
them:

| short | option |
| --- | --- |
| `-h` | `--help` (reserved CLI-wide; no command may claim it) |
| `-p` | `--project` |
| `-o` | `--output` |
| `-n` | `--name` (`rask new`) |
| `-t` | `--template` |
| `-s` | `--startup-project` (`rask db`) |
| `-c` | `--context` (`rask db`) |
| `-d` | `--domain` (`rask deploy`) |
| `-e` | `--env` (`rask deploy`) |
| `-f` | `--follow` |
| `-y` | `--yes` |

A few options have no short name on purpose, because the letter belongs to something else: `rask dev
--open` (`-o` is `--output`).

`--force` means *overwrite files* (`rask new`). Skipping a destructive confirmation is
`--yes` (`rask db drop`, `rask db restore`) — a different word, because it is a different power.

A test enforces all of this, so a new option cannot quietly reuse a letter.

## `--dry-run` and `--json`

**`--dry-run` lists what would happen and changes nothing**, in the same shape everywhere: one
`[dry-run] would …` line per action. It is on `new`, `dev`, `db` and `deploy`.

```bash
rask db drop --dry-run        # the exact `dotnet ef` command, without the database going anywhere
rask dev --dry-run            # the `dotnet watch` command line and the environment it sets
rask new Shop --dry-run                                        # the files it would write
```

`new` and `dev` print the same plan as a document with `--dry-run --json`:

```bash
rask new Shop --dry-run --json | jq -r '.files[]'      # template, name, directory, files
rask dev --dry-run --json | jq '.environment'          # command, arguments, workingDirectory, environment
```

There `--json` belongs to the dry run: without `--dry-run` it is a usage error (exit `2`), because neither
command has a document to print once it actually scaffolds or starts the app.

A dry run never prompts — it does nothing, so there is nothing to consent to.

**`--json` prints a document and nothing else**, so it pipes into `jq` without filtering banners out:

```bash
rask info --json
rask deploy status --json
rask db list --json
```

Errors still go to stderr and the exit code still distinguishes `2` (you typed something wrong) from
`1` (what you asked for failed), so a script never has to parse prose to find out what happened. Fields
that have no value are **absent** rather than carrying a human placeholder — `rask info --json` on a
machine with no SDK simply has no `dotnetSdk` key, where the human report prints `not found`.

## `rask new` — scaffold a project

```bash
rask                                 # the wizard, from a blank slate
rask new                             # the same wizard
rask new MyApp                       # everything: a server app with the whole stack wired
rask new Tiny --no-data --no-docker  # no database, no Dockerfile: every other battery stays on
rask new Shop --no-tests             # no Shop.Tests project beside the app
rask new Spa --template wasm         # an installable browser-WASM PWA
rask new Pad -t wasm --no-pwa        # the same browser app, not installable
```

**Batteries are included.** `rask new MyApp` gives you everything the template carries as standard — a
SQLite database, CQRS, background jobs, transactional email, a cache, a transactional outbox, file
storage for uploads, scheduled backups, a durable log store, the operator dashboard, an installable PWA with Web Push, a Dockerfile,
and the localization machinery. Not a sample page to delete: the wiring, ready for your first feature.

**Every server battery is always on**, so `rask new` has no flag to leave one out: the only choices are
`--no-data`, `--no-docker` and `--no-tests` (and `--no-pwa` for the browser app of a `wasm`
project). A battery whose external piece is not configured — an SMTP server, a bucket's keys, a VAPID pair —
stays inert instead of failing the start, and the dashboard's System page lists it as **not configured**.
Each one is configured in one place, under `Rask` in `appsettings.json` (or in code, in `app.Configure`):

**One thing is left to you**, because it changes what the app *is* rather than what it can do:
**where the UI runs** — that is the **template**, not a flag. `server` renders pages live; `wasm` runs them in the browser as a
WebAssembly app with no backend at all. It used to be a `--wasm` flag on `server`, which asked the same question twice — once as a project
type and again as a yes/no afterwards.

```csharp
var app = RaskApp.Create(args);

// Every battery is on, and every setting lives in appsettings.json under "Rask" (docs/configuration.md).
app.Configure(c => c.Mail.Configure(o => o.FromName = "Shop"));

app.Run<App>();
```

`--no-data` is the one off-switch a scaffold writes: `app.Configure(c => c.Data.Off());`, which takes every battery
that keeps its rows in the database with it. Turning the database back on is deleting that line.

Run `rask` (or `rask new`) with no project name and — on a terminal — it walks you through a short
wizard: the project name and an arrow-key **project type** picker. That is all it asks — styling is not
a choice (below), an app with a database has accounts, and every server battery is always on — leaving out
the database is `--no-data` on the command line. It prints a summary of what you are getting,
then scaffolds exactly as if you'd passed the flags; pressing enter through it gives you the same project
a bare `rask new` does.

The wizard **fills gaps rather than re-asking**: anything already on the command line is kept and its
question skipped, so `rask new --template wasm --no-pwa` asks only for the name. Piped or in a script (no terminal), a missing name is a
plain error instead, and bare `rask` prints the command list — so automation stays predictable.

Every project also gets a `.gitignore`, an `.editorconfig`, a `.slnx` solution and a `global.json`, and
is initialized as a git repository with one commit — `--no-git` skips that, and it is skipped
automatically inside an existing repository.

Every project starts strict: its `Directory.Build.props` says `<RaskStrict>errors</RaskStrict>`, so the app and its
tests build with nullable on, the .NET analyzers, the `.editorconfig`'s style rules and RASK116 (a test named as a
sentence), every warning an error. Write `warnings` there to see the list without failing the build
([strict mode](code-analysis.md#strict-mode-for-your-app-raskstrict)).

A `server` or `wasm` app also gets a test project, `<Name>.Tests/`, listed in the `.slnx` beside the app,
with one passing test — so `dotnet test` is green before you have written anything. `--no-tests` leaves
it out.

**`global.json` decides which SDK compiles the app**, and it names the .NET 11 band:

```json
{
  "sdk": {
    "version": "11.0.100",
    "rollForward": "latestFeature"
  }
}
```

Without it the SDK picks the newest one installed. On a machine that also carries the next major in
preview, that means a `net11.0` app is compiled by a `12.0.x` release candidate — it builds, tells you
so once per build (`NETSDK1057`), and quietly hands two people on the same repository different
compilers. `latestFeature` takes the newest SDK **within** the band and never crosses a major, so you
get `11.0.200` if you have it and the next patch when you install one.

The version is the band's first **released** SDK, `11.0.100`, so every later feature band and patch
satisfies it and no release candidate does: a candidate sorts *below* the release it is a candidate for,
and roll-forward only ever goes up. That is deliberate. The .NET 11 release candidates carry the
WebAssembly debug proxy that [CVE-2026-102870](https://www.cve.org/CVERecord?id=CVE-2026-102870) was fixed
in, and a Debug build of a browser app starts that proxy. On a machine with only a candidate, install the
released SDK; [`rask doctor`](#rask-doctor--check-before-you-hit-it) says so, and the
[installer](installation.md) installs it beside the candidate.

The trade is that a machine with **only** a newer major fails outright instead of building on it. Run
[`rask doctor`](#rask-doctor--check-before-you-hit-it) if a scaffold will not restore: it reads this
file and names it, rather than reporting a machine with no .NET on it — which is what a pin nothing
satisfies looks like from the outside, since `dotnet --version` is the thing that fails. Delete the
file if you would rather track whatever SDK is newest.

**Styling is not a choice: every project is Tailwind and the [UI kit](ui-kit.md).** The compiler ships
inside the host package, so the build compiles `Styles/app.css` into `wwwroot/css/app.css` by scanning
the project's own source (see [Tailwind](tailwind.md)), and the classes the kit's components write
arrive with `Rask.Ui` — so a C# project gets the whole component vocabulary with **no npm and no
`node_modules`**. There is no
config file and no property that turns it off. `--bootstrap` and `--tailwind` are gone, and both are
*refused* rather than ignored, because a flag the CLI accepts and then disregards is the most expensive
kind to discover.

**Every C# template draws the same starter page**, with the [UI kit](ui-kit.md)'s Flux components and
plain Tailwind around them — a `Ui.Header` with the `Ui.Brand`, a `Ui.Heading`, a `Ui.Card` holding the
next steps and a primary `Ui.Button`, and a footer — so a project looks the same whether it runs on the
server or in WebAssembly.
The sign-in pages `rask new` writes into `Features/Auth/` are drawn with the kit too — a `Ui.Card` of
`Ui.Input`s, a `Ui.Checkbox`, a primary `Ui.Button` and a `Ui.Callout` for what went wrong — and an app
with a database links sign-in from the starter's header.

The CLI writes the project's files itself, pins the `Rask.*` package references, and runs `dotnet
restore` so the output builds immediately.

A new project has **wiring, not sample code** — there is still nothing to delete before you start — and
everything it scaffolds follows the vertical-slice layout the guides build on: feature code under
`Features/<Name>/`, cross-cutting code under `Features/Shared/`.

```
MyApp/
  MyApp.csproj
  Program.cs                      RaskApp.Create(args).Run<App>() — every battery on
  Dockerfile  .dockerignore       a production image
  appsettings.json                every Rask setting, under "Rask"; logging levels
  appsettings.Production.json     overrides applied when deployed
  Features/
    Shared/App.cs                 the root component every page renders through
    Shared/User.cs                the account type
    Shared/ErrorPage.cs           what a visitor sees when something outside a component throws
    Home/HomePage.cs              a [Route("/")] welcome page that teaches the CLI
    Auth/                         sign-in, registration, sign-out, password reset — your pages to restyle
  Migrations/                     the first migration, which the app applies when it starts
  Resources/Strings.en.json       the text of the UI, compiled into typed members
  wwwroot/                        icon.svg, offline.html (the manifest is served at /rask/manifest.webmanifest)
  Properties/launchSettings.json
  MyApp.slnx                      the app and its tests, for `dotnet test` and your IDE
  MyApp.Tests/
    MyApp.Tests.csproj            references the app, Rask.Testing (+ .Data on server) and xUnit v3
    Features/Home/HomePageTests.cs  renders the home page and checks its greeting
```

The shell lives in `Features/Shared/`; the welcome page is its own `Features/Home/` slice. The account
flows come from [the auth battery](authentication.md); the pages in `Features/Auth/` that drive them —
routed at `/login`, `/register`, `/logout` and so on — are yours. There is no database context to write:
`RaskAppDbContext` maps every aggregate you declare and every battery's tables. Add
pages and components to taste — the [tutorial](tutorial/00-overview.md) shows the shapes.

### It runs before you touch it

`rask new` doesn't stop at writing files. After the restore it **creates the first migration** for
you, and a `RaskApp` [applies its pending migrations when it starts](data.md#migrations-apply-themselves-on-start),
so:

```bash
rask new Shop && cd Shop && rask dev
```

serves the app — there is no `rask db update` step. The migration is not a convenience: the
database-backed batteries keep their state in tables that only a migration creates, and the app can only
apply one that exists.

It reuses `rask db` to do it, so your project ends up in exactly the state `rask db add Init` leaves it
in — including installing the EF Core tools on first use. `--no-restore` skips the migration along with
the restore, and if it can't complete, `rask new` says so and prints the command to run rather than
failing: the files on disk are correct either way.

| Option | Meaning |
|--------|---------|
| `<name>` (or `--name`) | The project name. Required. |
| `--template`, `-t` | `server` (default) or `wasm`. |
| `--no-data` | Leave out the SQLite database (`c.Data.Off()`): no `RaskAppDbContext`, no WAL + `busy_timeout` connection, and no **continuous backup** ([Litestream](sqlite.md#continuous-backup-with-litestream) — otherwise inert until you set `Rask:Litestream:ReplicaUrl`, so turning it on is one env var at deploy time: `rask deploy --env "Rask:Litestream:ReplicaUrl=s3://bucket/app"`). Takes every battery that keeps its rows in the database with it — jobs, mail, cache, storage, the outbox, snapshots and the dashboard — and with them the accounts. The log store stays: it keeps a file of its own. |
| `--no-pwa` | `wasm` only: leave the browser app's web app manifest, service worker and icon out (`host.UsePwa` in its `Program.cs`). A server's PWA is one of its batteries, so `server` has no such flag. |
| `--no-docker` | Leave out the production `Dockerfile` and `.dockerignore`. |
| `--time-zone` | The app's wall-clock zone, an IANA id (`--time-zone Europe/London`), written as `"TimeZone"` in `appsettings.json`. Without it the new app names `America/New_York`: its first language, `en`, is the US's, which keeps several zones ([the app home region](localization.md#the-app-home-region)). A Windows id or an unknown zone is refused. |
| `--no-tests` | Leave out the `<Name>.Tests` project — on `server` and `wasm`, the templates that scaffold one. It references the app and [`Rask.Testing`](testing.md) and carries one passing test, `Home_page_greets_the_visitor`, so `dotnet test` works before you have written anything. |
| `--output`, `-o` | Target directory (defaults to a folder named after the project). |
| `--dry-run` | Print the files that would be created and write nothing (skips the restore, the build and the migration). |
| `--json` | With `--dry-run`: print that plan as JSON — `template`, `name`, `directory`, `files` — and nothing else. |
| `--force` | Scaffold into a directory that already contains files, overwriting on collision. Without it, any existing file the template would overwrite stops the command. |
| `--no-git` | Don't initialize a git repository (one is created with an initial commit by default). |
| `--no-restore` | Skip `dotnet restore` (for offline use), and with it the build and the first migration — there is nothing to build against. Without it, a restore failure is reported as a failure: the files are written, but the project won't build until it succeeds. |

The batteries wire a feature up; they don't scaffold sample pages for you to delete.

**The battery flags are gone.** `--no-mail`, `--no-cache`, `--no-storage`, `--no-push`, `--no-snapshots`,
`--no-logs`, `--no-ops`, `--no-cqrs` and, on `server`, `--no-pwa` switched a battery that is always on now; the
positive `--data`, `--mail`, `--all-batteries` and the rest turned on something that is already on. A flag the CLI
accepted and then disregarded would be the most expensive kind to discover, so each is rejected, with the answer:

```console
$ rask new Shop --no-mail
--no-mail is gone: every server battery is always on, and one whose external piece is not configured (an SMTP server, a bucket's keys, a VAPID pair) stays inert and the dashboard's System page says so. Configure it under Rask:Mail in appsettings.json, or with c.Mail in Program.cs's app.Configure.

$ rask new Shop --data
--data is on by default now, so there is nothing to turn on. Pass --no-data to leave it out.

$ rask new Shop --all-batteries
--all-batteries is gone: every server battery is always on now, and one whose external piece is not configured stays inert. The only one a project can leave out is the database: --no-data.
```

**Background jobs have no flag at all**: they come with the database, so every app that has one has them, and
`--jobs` / `--no-jobs` are rejected the same way, pointing at `--no-data` for an app without either.

Every server app also gets `Features/Shared/ErrorPage.cs` and `app.UseExceptionHandler("/error")` outside
Development. `ErrorBoundary` already catches anything thrown *inside* a component tree; this covers
everything outside it, which would otherwise be a bare 500 with an empty body. The page renders through
your app shell and shows a **correlation id and nothing else** — the exception goes to `ILogger`, where you
match it by that id. Locally the handler stays off, because the developer exception page is strictly more
useful than a page designed to reveal nothing.

### Which template supports which flag

A template gets every battery in its column, and nothing outside it. The only rows with a flag are the
database (`--no-data`), the browser app's PWA (`--no-pwa`, `wasm`), Docker and tests; every other
server battery is always on.

| Battery | `server` | `wasm` |
| --- | :-: | :-: |
| database, CQRS | ✅ | — |
| jobs, mail, cache, storage, outbox, snapshots, logs | ✅ | — |
| ops *(the operator dashboard)* | ✅ | — |
| PWA *(the server's, a battery)* | ✅ | — |
| PWA *(the browser app's, `--no-pwa`)* | — | ✅ |
| Web Push | ✅ | — |
| Docker | ✅ | ✅ |
| tests *(the `<Name>.Tests` project)* | ✅ | ✅ |
| localization *(in `appsettings.json`, not a flag)* | ✅ | —² |

² Languages are configured, never chosen on the command line — there is no `--culture` and no
`--no-localization`. Every C# template starts with English in `Rask:Cultures` — `appsettings.json` on
`server`, `wwwroot/appsettings.json` on `wasm` — and an English `Resources/Strings.en.json`.

In the browser a language other than English is not free: culture data is roughly **a megabyte of extra
download** — on the WASM showcase a published trimmed bundle goes from 3.28 MB to 4.33 MB brotli (+32%). So
the build ships it only when the list names one, and adding `"hu"` is the whole edit.
See [localization](localization.md#wasm-and-icu).

The wizard only offers what the chosen template supports, so an interactive run cannot assemble a
combination that is then rejected. On the command line, turning off something a template never had is a
usage error that names both halves:

```console
$ rask new X --template wasm --no-data
Template 'wasm' has nothing to change for: --no-data. It supports: docker, pwa, tests.
```

The database-backed batteries need an ASP.NET host to put a database in, which `server`
is — a pure browser-WASM app has none.

Turning the database off takes its dependents with it, so you never end up with a battery whose database isn't there:

```bash
rask new Shop --no-data     # …and no jobs, mail, cache, storage, outbox, snapshots, dashboard or accounts
```

On `server`, the order they are wired in — load-bearing rather than stylistic, like the Litestream restore
before anything opens the database, or authentication before `MapRask` — lives in `RaskApp`, not in your
`Program.cs`, and is pinned by tests rather than left to chance.

Turning off a battery a template doesn't have (for example `--no-data` on `wasm`) fails fast with the
list of what that template *does* support, rather than passing an unknown option through.

## Writing code — by hand, from the guides

`rask` scaffolds a **project**; it does not scaffold code inside one. There is no `rask generate`.

Pages, components, CRUD slices, background jobs, emails and cached accessors are all ordinary C# you
write yourself, and every one of them is documented as code you can copy:

| What you want | Where the code is |
| --- | --- |
| A routed page, a reusable component | [Composition](composition.md), [Routing](routing.md) |
| A CRUD slice — entity, commands, queries, pages | [Tutorial ch.2](tutorial/02-first-feature.md), [Rask.Data](data.md), [CQRS](cqrs.md) |
| A background job | [Tutorial ch.4](tutorial/04-background-jobs.md), [Jobs](jobs.md) |
| A transactional email | [Tutorial ch.5](tutorial/05-email.md), [Mail](mail.md) |
| A cached read | [Tutorial ch.6](tutorial/06-cache.md), [Cache](cache.md) |
| Domain events through the outbox | [Tutorial ch.7](tutorial/07-outbox-events.md), [Outbox](outbox.md) |

The [tutorial](tutorial/00-overview.md) builds all of it in order, one chapter per pillar, so a snippet
that needs its surroundings has them by the time you reach it.

> **Why no generator?** Scaffolded code is read far more often than it is written, and a generator's
> output has to be understood line by line the first time you meet it anyway. Teaching the same code in
> the guides means there is one version of it — the one you can read, adapt, and keep — instead of a
> generated one plus a document describing it, drifting apart.

### When you get it wrong

A rejected command line always names what was wrong, what is allowed, and what to run next — and,
where there's an obvious candidate, what you probably meant:

```console
$ rask deplyo
Unknown command 'deplyo'. Did you mean 'deploy'?

$ rask new Shop --template srever
Option '--template' does not accept 'srever'. Did you mean 'server'? Choose one of: server, wasm.
Usage: rask new <name> [options]
Run 'rask new --help' for details.

$ rask db
Specify a 'rask db' action: add, remove, list, update, drop, backup, restore.
```

`-h` is `--help` for every command, so no option has `-h` as a short name (`rask deploy --host`
has no short form). Anything after `--` is your app's, so `rask dev -- --help` passes it through.

### Exit codes

| Code | Meaning |
| --- | --- |
| `0` | Success. |
| `1` | The command ran and what you asked for failed — a build error, an unreachable host, a refused deploy. |
| `2` | The command line was wrong — an unknown command, option, action, or value; a missing value; options that contradict each other. |
| `130` | Interrupted with Ctrl+C. |

The `1` / `2` split is what lets a script tell a broken invocation from a broken deploy. The line
between them is where the bad input came from: anything decidable from the arguments alone is `2`,
while a value that could have come from `.rask/deploy.json` — or from the state of the disk, the
network, or the host — is `1`.

## `rask dev` — run with hot reload

```bash
rask dev                             # find the project, run it, open https://<name>.test
rask dev --no-open                   # …without the browser
rask dev --open                      # open a browser even on a plain localhost run
rask dev --project src/MyApp/MyApp.csproj
rask dev --urls http://localhost:5005
rask dev -- --my-app-flag            # everything after -- goes to the app
```

`rask dev` runs `dotnet watch run`, so editing a component's `Render()` (or a scoped `.css` / `.ts`) and
saving re-renders the open page live — see [what hot-reloads](#what-hot-reloads) below.

It finds the project for you: in a **client-plus-host** solution it picks the `.Server` host (the client is
built into it).

It also sets up the environment the loop needs: `ASPNETCORE_ENVIRONMENT=Development` when you have not
set an environment yourself, and `HotReloadAutoRestart` so an edit hot reload *can't* apply restarts the
app instead of stopping at an interactive prompt. Pass `--no-restart` to be asked instead.

### `https://<name>.test`

An app called `AppName` is served on **`https://appname.test`** — a real name, real HTTPS, no port.
Nothing to install and nothing to configure: the name comes from the project, and `rask dev` sets the
machine up the first time you run it. macOS, Windows and Linux.

**`rask dev` opens it for you.** Not behind `--open`: that flag is opt-in on a plain localhost run
because the URL there is a guess out of a launch profile, while the `.test` name is one the command just
configured the machine for and issued a certificate covering. `--no-open` still stops it. The one case
it stands down is a `launchSettings.json` whose profile sets `"launchBrowser": true` — `dotnet watch`
honours that itself and no environment variable suppresses it, so opening as well would give you two
tabs every run. The scaffolded templates set it to `false` for exactly this reason; an older project
that still has it `true` opens the profile's `https://localhost:PORT` instead, and `rask dev` says so.

The first run asks for permission once, showing exactly what it will change:

```text
To serve this app on https://appname.test, Rask needs permission once to:
  • trust 'Rask Local Development CA' as a local certificate authority (System keychain)
  • add '127.0.0.1 appname.test' to /etc/hosts
  • redirect port 443 to this app (pf anchor 'com.apple/rask')

Set that up now? [Y/n]
```

Say no and it serves on localhost as it always did. **Every later run is silent** — the plan is
recomputed from the machine each time and comes back empty, so the password belongs to first-time setup
rather than to starting an app. The certificate authority is trusted **once, ever**: every other project
you run afterwards gets its own `.test` name with no prompt at all.

**The authority can sign for `.test` and loopback, and nothing else.** A root in the system trust store is
believed by every browser on the machine, and its key sits under `~/.rask`. So the certificate carries a
critical name constraint — `.test`, `localhost`, `127.0.0.1`, `::1` — and cannot mint a subordinate
authority: a copied key yields certificates for your own dev names and for no real site. An authority
created before this was added is replaced the next time `rask dev` runs: one more prompt, naming the
replacement, after which the old root is taken back out of the keychain (macOS) or certificate store
(Windows); on Linux trusting the new one overwrites it.

`.test` is not a stylistic choice. [RFC 6761 §6.2](https://www.rfc-editor.org/rfc/rfc6761#section-6.2)
reserves it for exactly this and guarantees it is never delegated in the real DNS root, so a dev name
can never collide with a site you actually need to reach. The two obvious alternatives are traps:
`.local` belongs to multicast DNS and on macOS is answered by `mDNSResponder` rather than `/etc/hosts`,
and `.dev` is a real gTLD on the HSTS preload list — which is what forced Valet off it when Chrome began
force-upgrading every `.dev` to HTTPS.

It is **HTTPS only**. No plaintext listener is bound, so the live WebSocket is `wss://`, a `Secure`
cookie behaves in development the way it will in production, and there is nothing on the machine serving
the app unencrypted. `dotnet dev-certs https` cannot provide this — it has no hostname option of any
kind and only ever mints `CN=localhost` — so Rask issues the certificate itself from its own local
authority, using .NET's X.509 stack rather than an installed `openssl` or `mkcert`.

The certificate covers the name, `*.appname.test` beneath it, and **the loopback names too** —
`localhost`, `127.0.0.1` and `::1`. Kestrel binds loopback, so those reach the very same app, and a
certificate that covered only the name turned every other way in — an older scaffold's launch profile, a
bookmark, an IDE's run button, `--no-host` — into a name-mismatch interstitial on a page that *is* your
app. A certificate issued before this covered the name alone, so `rask dev` re-mints it on the next run.

Everything it stores lives in `~/.rask/certs`, with private keys readable only by you.

#### What each platform actually does

The three steps are the same everywhere; what carries them out is not. The port is the one that
surprises people — **only macOS needs a redirect at all**, because it alone reserves ports below 1024
from an ordinary process.

| | macOS | Windows | Linux |
| --- | --- | --- | --- |
| **Trust** | System keychain, via `security add-trusted-cert` | `CurrentUser\Root`, through .NET's own API — no admin, just Windows' consent dialog | The distribution's CA anchors (`update-ca-certificates`, `update-ca-trust`, or `trust extract-compat`), plus NSS for Chrome and Firefox |
| **Hosts file** | `/etc/hosts` via `sudo install` | `System32\drivers\etc\hosts` via a UAC-elevated copy | `/etc/hosts` via `sudo install` |
| **Port 443** | Kestrel on 5001, pf anchor redirects 443 → 5001 | **Nothing.** Kestrel binds 443 directly | One sysctl (`net.ipv4.ip_unprivileged_port_start`), then Kestrel binds 443 |
| **Elevation** | `sudo`, primed once up front | UAC, on the hosts step only | `sudo`, primed once up front |

On **Linux**, port 443 is opened with a sysctl rather than a firewall rule on purpose: `nftables` and
`iptables` are actively managed by docker, ufw and firewalld, and injecting a redirect into them is far
likelier to collide with something you depend on. The trade-off is that the sysctl is machine-wide —
any unprivileged process may then bind 443 and up — which is why the prompt names it explicitly. It
resets on reboot.

Linux also needs `certutil` (from `libnss3-tools`) for **Chrome and Firefox**, which consult NSS
databases rather than the system anchors. Without it the system trust still works — curl, `wget` and
.NET are fine — and `rask dev` tells you what to install.

> **Firefox on macOS and Windows.** It keeps its own certificate store and never reads the operating
> system's, so it will warn on `appname.test` there until you add the CA to it by hand (Settings →
> Privacy & Security → View Certificates → Authorities → Import `~/.rask/certs/rask-local-ca.pem`).
> On Linux `certutil` handles it for you.

**To undo it:** delete the `# >>> rask dev >>>` block from your hosts file, and remove **Rask Local
Development CA** from Keychain Access (macOS), `certmgr.msc` → Trusted Root Certification Authorities
(Windows), or the anchor directory plus `certutil -D` (Linux). The macOS pf anchor and the Linux sysctl
both reset on reboot; Windows leaves nothing behind but the two above.

**When it stays on localhost.** It never fails a dev loop over a URL — any step that does not work falls
back to `http://localhost:5000` with a note. It is also skipped by design when:

| Situation | Why |
| --- | --- |
| `--no-host`, or `RASK_DEV_NO_HOST` is set | You asked for localhost. |
| `--urls` was passed | You named the addresses to listen on; serving somewhere else would be the opposite of helpful. |
| Not macOS, Windows or Linux | There is no implementation of the three steps for that platform. |
| No terminal (CI, a piped run) | The prompt would have nobody to answer it. |

> **One app at a time gets port 443.** Only one process can hold it, and on macOS the pf redirect points
> at whichever `rask dev` is currently running (pf matches on address and port — it cannot see a
> hostname, let alone a TLS SNI). Two dev servers at once is the case this cannot serve on any platform.

| Flag | What it does |
| --- | --- |
| `--project`, `-p` | Project to run. Accepts a `.csproj` or a directory. |
| `--urls` | URLs to listen on (sets `ASPNETCORE_URLS`). |
| `--launch-profile` | launchSettings profile to use. |
| `--open` | Open a browser once the app answers. Implied when the app is on its `.test` name. Skipped if the launch profile already opens one. |
| `--no-open` | Never open a browser. |
| `--no-hot-reload` | Keep watching, but restart on change instead of applying live. |
| `--no-restart` | Ask before restarting on an edit hot reload can't apply. |
| `--once` | Run once without watching (a plain `dotnet run`). |
| `--no-banner` | Suppress the startup banner. |
| `--no-host` | Serve on localhost instead of this project's `https://<name>.test` address. |
| `--dry-run` | Print the `dotnet` command that would run, where, and the environment it sets — and start nothing. |
| `--json` | With `--dry-run`: print that plan as JSON — `command`, `arguments`, `workingDirectory`, `environment` — and nothing else. |

> **Changed in this release.** `--no-hot-reload` used to mean "a plain `dotnet run`" — it stopped watching
> altogether, and cleared `DOTNET_WATCH`, which is what the framework keys its own dev-time behaviour off.
> It now means what it says: keep watching, restart instead of applying edits live. Use **`--once`** for
> the old behaviour.

### What hot-reloads

C# Hot Reload applies new IL to the running process; Rask then refreshes what the generators registered
at startup and repaints every open session. Some edits the runtime cannot apply at all — those are *rude
edits*, and `rask dev` restarts the app for you and the browser reloads itself.

| Edit | What happens |
| --- | --- |
| A component's `Render()`, or anything it calls | ✅ Applied live; the page repaints in place. |
| A scoped `.css` / `.ts` sibling | ✅ Applied live; the bundle URL changes and the `<link>` is swapped. |
| Deleting a scoped `.css` | ✅ The rules disappear from the page. |
| A `[Route]` template | ✅ The route table is rebuilt. |
| A CQRS command/query/event handler body | ✅ The next dispatch runs the new code. |
| A job type's or durable handler's body | ✅ Applied live. |
| **Adding or removing a type** — a new component, page, handler, job | ⚠️ Rude edit → the app restarts, and the browser reloads itself. |
| **Changing a signature** — a new required prop, a changed method signature | ⚠️ Rude edit → restart. |
| Renaming a job type | ✅ Applied. The old name stops resolving too. |

One thing it does not cover:

- **A rude edit is not announced.** `dotnet watch` restarts the process, so nothing in Rask observes the
  edit; what you see is the app coming back and the page reloading.

**The database is not a source edit.** `dotnet watch` reacts to any file that appears in the project
folder, not only to what the project compiles, and SQLite writes `app.db-wal` and `app.db-shm` beside the
database every time the app starts. Rask adds SQLite's `-wal`, `-shm` and `-journal` files (for `.db`,
`.sqlite` and `.sqlite3`) to `DefaultItemExcludes`, the list the watcher skips, so the app's own writes
never set off another project load. The database file itself stays an ordinary project item.

**WASM is covered** — a client-plus-host app hot-reloads under `rask dev` like a Server one. To make that
possible the host serves the client's *build* output for the session rather than its published bundle:
the published bundle is trimmed, and trimming disables the runtime's metadata-update support outright,
so no applied edit could ever reach the page. It also drops the nested `dotnet publish` from the inner
loop, which is most of the wait. `--no-hot-reload` and `--once` keep the published bundle.

In Development you get a small "Hot reload applied" pill in the corner when an edit lands, so a save that
changed nothing visible is distinguishable from one that didn't apply. It is never present in production,
and it looks and behaves the same on both transports — Server and WASM share one implementation.

### When the build fails

A save that doesn't compile takes the app down — and until now the browser reported that as a *network*
problem: "Reconnecting…", then "Still trying to reconnect…" and a **Retry now** button that could never
succeed. It is a compile problem, and it now says so:

```
┌───────────────────────────────────────────────────────────┐
│ Build failed                              Stack   Dismiss │
├───────────────────────────────────────────────────────────┤
│ 2 build errors                                            │
│ Features/Products/ProductPage.cs(31,13): error CS0103:    │
│ The name 'titel' does not exist in the current context    │
└───────────────────────────────────────────────────────────┘
```

Fix the file and it disappears on its own — the reconnect keeps running underneath the panel, so the app
comes back the moment it compiles. No reload, no clicking anything.

**How it reaches the browser.** Nothing in the app can report this, because the app is what died. So
`rask dev` reads `dotnet watch`'s output as it passes it through to your terminal, and serves what it
learned from a small read-only endpoint on `127.0.0.1` that it owns for as long as the session lasts. Its
URL is stamped onto every page the app serves (`data-rask-dev-status` on `<body>`), which is what lets the
browser still ask after the server that sent it has gone. Development only: production HTML never carries
the attribute, so there is nothing to poll and nothing to leak. If the endpoint can't be bound, `rask dev`
runs exactly as before — the browser just falls back to the reconnect overlay.

**One panel, drawn in C#.** The panel is rendered on the .NET side by one renderer that `rask dev`'s endpoint
and the app's own faults share (`DevErrorPanel`): the heading, the message, the stack with its source links,
every string HTML-encoded. The browser only places it, counts repeats and wires **Stack** and **Dismiss**. The endpoint answers
`{"state":"failed","count":2,"html":"…"}` (`ok` or `building` with no `html`): the errors' text travels only inside
the panel.

### When your code throws

An unhandled exception from an event handler shows the same style of panel —
**over** the running app, which stays mounted, scrolled where it was, with your form input intact. That is
the state that produced the bug, so it is the state worth keeping. Dismiss the panel and keep clicking; it
counts repeats, so a handler throwing on every click is visible as such.

A fault during *render*, or in a *lifecycle hook*, replaces the page, in development as in production:
re-rendering the subtree that just threw would only throw again, and a component whose load threw would sit on
its placeholder for good. In development that page names the exception, with its stack and source. In
production every such fault gets the styled error page (a first response
answers `500`), and nothing of the exception reaches the browser — no type, no message, no stack: the page
carries a reference, and the Error log line carries the same one beside the exception.

> **If nothing ever applies, suspect the path.** `dotnet watch` produces an empty hot-reload delta —
> silently, reporting success at every step — when the project path traverses a symlink. `rask dev`
> resolves the path for you, so this only bites if you drive `dotnet watch` yourself; run it against the
> resolved path (on macOS, `/private/var/…` rather than `/var/…`) and edits apply again.

### Debugging in VS Code

Every template ships a `.vscode/` folder. For one with an ASP.NET host, **F5** in VS Code runs the app under the C#
debugger (the `wasm` template debugs in the browser — [below](#code-that-runs-in-the-browser)): breakpoints hit from the first line of `Program.cs`, and a handler or async lifecycle hook that
throws stops the debugger at the fault instead of only showing the panel above. It needs the
[C# Dev Kit](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.csdevkit) extension, which the
folder recommends.

**Edits need a restart under the debugger** (Ctrl+Shift+F5). The runtime refuses to apply a hot-reload update
to a process a debugger is attached to, so `dotnet watch` and a debugger cannot share one — and C# Dev Kit's
own debug hot reload reports itself unavailable for this launch, so a saved edit does not reach the running
app. Use F5 to find a bug and `rask dev` to work on the fix: that is the loop that applies edits live.

What F5 does:

| Step | What happens |
| --- | --- |
| Build | `dotnet build --property:RaskDevSession=true` — the same dev-session switch `rask dev` passes. |
| Launch | The C# debugger runs `bin/Debug/net11.0/<App>.dll` with the launch profile's settings and Just My Code on. |
| Address | `https://<name>.test` when an earlier `rask dev` already set that name up on this machine (with `:5001` on macOS, where the pf redirect cannot be checked without root); the launch profile's localhost otherwise. F5 never prompts and never changes the machine. |
| Browser | The app prints `Rask dev: open <url>` once it is listening, and VS Code opens it. |

None of that runs outside Development, or for a build that was not a dev session — a plain `dotnet run`
behaves exactly as it always has.

**Where the debugger stops on a throw.** With Just My Code on (the default, and set in `launch.json`) and
**User-Unhandled Exceptions** ticked in the Breakpoints view, it stops once, on the line that threw. A handler's
exception leaves your code for Rask's, which the debugger reports as user-unhandled by itself. An async
lifecycle hook's exception reaches Rask through its faulted task instead, where no debugger would notice it, so
Rask asks the debugger to stop there (`Debugger.BreakForUserUnhandledException`); the stack it shows still names
your throw line.

**Stack frames open the file.** In development, every frame of the panel's stack and every compiler error that
names a file on your machine is a `vscode://` link to that line.

**Editor settings.** The folder's `settings.json` is committed too, so everyone who clones the app gets it:

| Setting | What you get |
| --- | --- |
| File nesting | A component's paired files (`Counter.css`, `Counter.ts`) fold under `Counter.cs` in the explorer. Every template. |
| Tailwind completion | Class completion and hover inside `Div.Class("…")`, from the [Tailwind CSS IntelliSense](https://marketplace.visualstudio.com/items?itemName=bradlc.vscode-tailwindcss) extension the folder then also recommends. Only the templates that compile Tailwind (`server`, `wasm`). |

Your own preferences belong in your VS Code *User* settings, which a workspace `settings.json` does not replace.

**Recommended extensions.** `extensions.json` is written from what the scaffold holds, and VS Code offers to
install the list when the folder opens:

| Extension | Recommended to |
| --- | --- |
| [C# Dev Kit](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.csdevkit), [EditorConfig](https://marketplace.visualstudio.com/items?itemName=EditorConfig.EditorConfig), [Error Lens](https://marketplace.visualstudio.com/items?itemName=usernamehw.errorlens) | Every template. |
| [Tailwind CSS IntelliSense](https://marketplace.visualstudio.com/items?itemName=bradlc.vscode-tailwindcss) | `server`, `wasm` — the templates that compile Tailwind. |

**An existing project** gets the same setup by copying `.vscode/` from a fresh `rask new` app of the same
template and replacing the project name in `launch.json` and `tasks.json`. Add these lines to `.gitignore`, so
the four files are committed and the rest of `.vscode/` stays yours:

```gitignore
/.vscode/*
!/.vscode/launch.json
!/.vscode/tasks.json
!/.vscode/extensions.json
!/.vscode/settings.json
```

#### Code that runs in the browser

C# compiled to WebAssembly and a component's scoped `.ts` run in the browser, where the C# debugger cannot
reach. F5 debugs them there instead: VS Code's built-in JavaScript debugger launches Chrome with an `inspectUri`
through the **WebAssembly debug proxy** at `/_framework/debug`, which turns WebAssembly frames back into C#.
Breakpoints then hit in `.cs` and `.ts` files alike.

| Template | What F5 does |
| --- | --- |
| `wasm` | Starts the dev server in the background (`dotnet run --urls http://localhost:5210`, whose SDK dev server maps the proxy), then opens the app in a debugged browser. |

- **The proxy comes from the WebAssembly SDK** (`BrowserDebugHost.dll`, beside its dev server). The client's build
  records where it is, next to its build manifest, and `MapRaskSpa` starts it on the first debugger that asks. It
  listens on 127.0.0.1 and refuses a `?browser=` that is not a DevTools socket on this machine.
- **Scoped `.ts` is debuggable as `.ts`.** A Debug build emits source maps for it, and the scoped-script bundle is
  served with an index map beside it, so a breakpoint in `Counter.ts` binds where the browser runs it. A Release
  build emits none.
- **Chrome by default.** Change `"type": "chrome"` to `"msedge"` in `launch.json` to debug in Edge.
- **Code before the debugger attaches is not stopped in** — the first lines of `Program.Main`. Reload the page once
  the session is up to stop there.

## `rask db` — migrations, and getting the database in and out

```bash
rask db add InitialCreate            # create a migration for the current model
rask db list                         # list migrations and which are applied
rask db update                       # apply pending migrations now (the app also does it when it starts) — also `rask db migrate`
rask db update 20240101_Init         # migrate up/down to a specific migration
rask db remove                       # undo the last (unapplied) migration
rask db drop --yes                 # drop the database (a dev reset)
rask db backup                       # a consistent copy of the local database
rask db backup --remote -o backups/  # ...of the deployed one, pulled down
rask db restore backups/app-20260805-081500.db --remote
rask db restore --remote --at 2026-12-03T09:15:00Z   # SQL Server, PostgreSQL: from its backups, to a moment
```

A friendly wrapper over `dotnet ef` for the everyday migration lifecycle, meant to pair with what
your feature code needs. It finds the project for you (the single `.csproj` at or above the
current directory, or — at a client-plus-host solution's root — its `.Server` project, as `rask dev` does;
override with `--project`), and if the EF Core tools aren't installed it installs
`dotnet-ef` globally the first time you run it.

| Action | Wraps | Notes |
| --- | --- | --- |
| `add <Name>` | `dotnet ef migrations add` | `--output <dir>` sets the migrations folder |
| `remove` | `dotnet ef migrations remove` | undo the last migration |
| `list` | `dotnet ef migrations list` | show migrations and applied state |
| `update [<target>]` | `dotnet ef database update` | apply pending, or migrate to a named point. A `RaskApp` applies pending migrations itself on start, so this is for rolling back, for a hand-wired host, and for an app that [turned that off](data.md#migrations-apply-themselves-on-start). A whole update of a `RaskApp` whose migrations declare a [data step](data-writes.md#moving-data-in-c-with-bdata) then runs `dotnet run --no-build -- rask db migrate`, so the app runs the steps in C# |
| `drop` | `dotnet ef database drop` | drops the database; prompts unless `--yes` |
| `backup` | — | a consistent copy; `--output/-o` a file or directory, `--remote` for the deployed one |
| `restore <file>` | — | replaces the database with a copy; prompts unless `--yes`. On SQL Server and PostgreSQL: `restore --remote [--at <time>]` restores from the backups to a moment, beside the database, checks it and swaps it in, keeping the one it replaced |
| `backups` | — | `--remote` only, SQL Server: the backups at the app's destination ([Database backups](database-backups.md)) |
| `verify-backup` | — | `--remote` only, SQL Server: restores the newest backup into a throwaway database, checks it, drops it |

Shared options: `--project/-p` (the project owning the `DbContext`), `--startup-project/-s` (the app
that configures it; defaults to `--project`), and `--context/-c` (when the app has more than one
`DbContext`). Anything after `--` is forwarded to `dotnet ef` verbatim (e.g. `rask db update -- --verbose`).

It hands EF no provider and no connection string of its own — the app's configuration says both — so plain
`dotnet ef migrations add Name` does exactly what `rask db add Name` does. See
[Migrations with plain `dotnet ef`](data.md#migrations-with-plain-dotnet-ef).

The EF Core tools need the startup project to reference `Microsoft.EntityFrameworkCore.Design`, and
`rask db` adds it for you (via `dotnet add package`) if it's missing, at the EF Core version Rask itself is
built against, so the app never restores two EFs. A project from `rask new` with the database already
references it in its csproj, at that same version. `backup` and
`restore` need none of that: they copy a database rather than migrate one, so they never install
`dotnet-ef`.

`dotnet App.dll rask db migrate` is the same from a published app, with no SDK on the machine: it applies the
pending migrations as the app's start would, then their data steps, and exits — the release step for an app that
turned `MigrateOnStart` off.

### Backup and restore

On **SQL Server**, `--remote` runs the app's own backup commands inside its running container instead of copying a
file — the backups go to the app's `Rask:Backups:Destination`, and a restore, a listing and `verify-backup` read them
back with `RASK_BACKUP_READ_SAS` from your environment. On **PostgreSQL** the box takes the backups instead (the WAL
is the whole server's): `--remote` runs the CLI's own `pg-backup.sh` as root on the box, the tools inside the server's
container, and `rask db backup --remote --setup [--yes]` sets the box up once. `rask db restore --remote [--at <time>]`
replays the box's newest base backup through the archived WAL in a throwaway server, to the moment, and swaps the app's
database in as on SQL Server. See [Database backups](database-backups.md).
The rest of this section is SQLite's.

```bash
rask db backup                                  # ./<app>-20260805-081500.db
rask db backup --output backups/                # into a directory, same generated name
rask db backup --output nightly.db              # a name you choose
rask db backup --remote                         # the deployed database, pulled down
rask db restore nightly.db                      # replace the local database
rask db restore nightly.db --remote --yes     # ...and the deployed one, unattended
```

**A file copy of a live SQLite database is not a backup.** With WAL on — and every Rask app has it, it is
one of the [production pragmas](sqlite.md) — committed transactions live in the `-wal` sidecar until a
checkpoint, so the `.db` file on its own is torn or stale. Both paths go through SQLite instead: locally
via the Online Backup API, remotely via `VACUUM INTO`. Either way what lands is a single self-contained
file with the WAL already folded in, taken while the app keeps serving. Locally, the database is the file
named by `Rask:ConnectionStrings:App` in the project's `appsettings.json` (comments and trailing commas are
fine — it reads the file as JSONC).

The remote path needs **nothing installed on the host**. It runs the copy inside a throwaway container
mounted on the app's data volume — the same shape the deploy's readiness probe uses — and brings the
result down over the existing `docker -H ssh://…` connection. The host does need to be able to pull
`alpine`, which it already does for every deploy. Host and app name come from `.rask/deploy.json`, so a
repeat backup is a bare `rask db backup --remote`; override with `--host` and `--app`.

**Uploaded files go with the database.** On the default provider they are rows in it. When the app keeps
[stored files](file-storage.md) on disk (`Rask:Storage:Provider` `Disk`), `backup` archives them beside the copy — `nightly.db` comes with `nightly.files.tgz` — and `restore` puts both back when it
finds the archive next to the file you name. The archive is taken after the database copy, so every row in it has
its bytes; locally the files are the disk root the app would use (`Rask:Storage:Disk:Root`, else `storage/`), and
remotely they are `/data/files` on the volume, when it has one. A restore unpacks the archive before it touches the database, so a
corrupt archive stops it with nothing replaced. With no archive beside it, the files are left as they are, and
`restore` names any rows that now point at bytes that aren't there.

**Restore replaces a database, so it behaves like `rask db drop`**: it asks first, takes `--yes` to skip
the prompt, and refuses outright when there's no terminal to ask on rather than guessing. A remote restore
also **stops the app first and starts it again afterwards** — within the app's `"stopTimeout"`, finishing the
jobs it is running and saying what it waits for, as a deploy does — because replacing the file under a live writer
leaves the running process holding the database it thinks it has, and its next checkpoint writes that
belief back over the restored one. If it can't stop the app, it refuses. The stale `-wal`/`-shm` sidecars
go with the old file for the same reason: left behind, SQLite replays them over the restored database.

> Backups are a copy at a moment; [Litestream](sqlite.md#continuous-backup-with-litestream) is continuous
> replication for when the box dies. They answer different questions — "let me look at what production
> has" and "the server is gone" — and an app that matters wants both.

### `rask db rehearse` — a release's migrations, rehearsed on a copy of production

```bash
rask db rehearse --pending     # the migrations production has not applied (and, on Actions, the step output `migrations`)
rask db rehearse               # rehearse them on a fresh copy of production, on the box
```

For an app on a database server (SQL Server or PostgreSQL, docs/database-backups.md). Run it in the release's checkout,
before the deploy: a migration that left no app running (an exclusive one, a slow data step) is found on a copy, not on
production. In order, each step one ssh call that runs the CLI's own `rehearse.sh` (SQL Server) or `rehearse-postgres.sh`
(PostgreSQL) as root on the box:

1. **pending** — which of the release's migrations (every `[Migration("…")]` of its `*.Designer.cs`) production's
   `__EFMigrationsHistory` lacks. The only read of production besides the backup.
2. **build** — the release's image, built on the box as a deploy builds it (`docker -H ssh://… build`).
3. **restore** — a `COPY_ONLY` backup of production restored as `<db>_rehearsal_<run>_<attempt>` (the nightly fulls and
   the log chain are not disturbed), the backup file removed; refused when the disk lacks three times the database's
   size or a file would land on production's. Every outbox message production had queued is **held** in the copy, so
   none runs there; a stale copy an earlier killed run left is dropped first.
4. **snapshot** — every table's exact row count, the history, the newest row's moment and every check, kept on the box.
5. **start** — the image started against the copy with `rehearsal.env` (no pump, no outside service), its own log
   store, the run's own signing key (`signingKeyEnv`) and `Rask__Version=rehearsal-<copy>`; it migrates the copy as it
   starts, as in production. Waits up to 30 minutes for `/version`, then prints the whole log.
6. **verify** — every migration in the copy's history; Rask's own keys (`Job.Id`, `OutboxMessage.Id`) are
   `uniqueidentifier`; no `*rask_rebuild*` table left; the outbox messages the data steps enqueued for the
   `awaitOutbox` handlers processed (≤ 15 min); every table's count unchanged except Rask's host tables (`Job`,
   `OutboxMessage`, `RecurringJobState`, `LoginSession`, `CacheEntry`, the histories), `moving`, the tables a pending
   migration declares (dropped ones too), an empty table dropped and a new table that comes empty; every check's answer as its rule says; the newest row's moment not
   moved and not ahead of the clock.
7. **again** — the pending data steps whose migration says `// Rehearsal: runs again` run a second time (their history
   rows taken out, the app restarted): every count and every check must stay what step 6 saw.
8. **query** — `/version`, `/login`, and the `query` GET through the app with a bearer minted in the copy.
9. **cleanup** — always, whatever failed: the container, the image, the copy, the backup files and the snapshots.

Only results leave the box — counts, types, minutes, statuses, never a row. A failed step stops the rest and exits
`1`; a setting that is not plainly a name, a path or a status is refused (exit `2`) before anything connects.

**On PostgreSQL.** The release's own migrations say the provider: a `*.Designer.cs` that builds its model with Npgsql's
extensions is PostgreSQL's. The running app then says where production's database is (`rask db where` in its container:
the server's container and the database's name). Without a running app, `rehearsal.server` and `rehearsal.database` say
it. The steps, their order, their report and their exit codes are SQL Server's. These things differ:

- **restore**: a fresh `pg_dump` of production piped into `pg_restore`, inside the server's container (its own tools, its
  socket, no password). It goes into a new database with production's owner, encoding and locale, and every object is
  the app's role's. pg_dump reads one snapshot and blocks no write. A copy is refused unless the disk holds three times
  the database's size. The copy keeps when it was made in its comment, which `rask ci sweep` reads.
- **Host tables**: Rask's in `public`, under Rask's names (`public.jobs`, `public.outbox_messages`, …) or the names an
  app kept (`public.Job`, …), and the two histories.
- **Settings**: `moving`, `newest.table` and the `// Rehearsal: rows change in` lines name tables as `public.name`.
  `newest.timeZone` may be an IANA name (`Europe/Budapest`); a Windows one is converted.
- **The app's checks and query** are PostgreSQL SQL. A `key` query reads the bearer's hash as `:'TokenHash'` (psql),
  not `$(TokenHash)`.
- **home** defaults to `/srv/postgres/<name>`, where the app's `connection-string` is kept, and **server** to the
  container the app names.

A release whose migrations are PostgreSQL's while production still runs on SQL Server is a cutover. It is refused here
(exit 1): a cutover is rehearsed by its own runbook.

**In the migration's source** (the `.cs` beside its `.Designer.cs`), one line each:

```csharp
// Rehearsal: rows change in dbo.Chip dbo.Fueling   — this data step changes those tables' counts on purpose
// Rehearsal: rows change in dbo.RefreshToken        — or drops a table that has rows
// Rehearsal: runs again                             — run it twice: the second run must change nothing
```

**The app's checks** — `.rask/rehearsal/checks/<name>.sql`, each one query whose answer (blanks removed, sorted) is
kept before, after and again. Its first line may give the rule: `-- rehearsal: same` (the default — no migration may
change it), `-- rehearsal: same or 0|0` (or it becomes that), `-- rehearsal: show` (printed before → after, held on
the rerun). For instance a stock figure per tank, or whom each fueling is matched to.

**`.rask/deploy.json`**, all optional:

```json
"rehearsal": {
  "migrations": "Tracker/Migrations",
  "env": { "Tracker__PumpsAllowed": "", "TZ": "Europe/Budapest" },
  "signingKeyEnv": "Jwt__Key",
  "awaitOutbox": ["%Rematch%"],
  "moving": ["dbo.Session"],
  "newest": { "table": "dbo.Transaction", "column": "dateTime", "timeZone": "Central Europe Standard Time" },
  "query": { "path": "/external/api/fuelings?company={result}&from={from}&to={to}", "sql": ".rask/rehearsal/query.sql",
             "token": "key", "keyPrefix": "tracker_", "expect": [200, 204] }
}
```

`database`, `server` and `home` default to the app's name, `mssql-<name>` and `/srv/mssql/<name>` (the box keeps the
server's `sa.env`, the app's `connection-string` and `backup/` there); `memory`/`cpus` to `3g`/`4`. The query's SQL runs
in the copy first: with `"token": "key"` it stores `$(TokenHash)` (sha256 of the bearer) as an API key and answers the
`{result}` of the path; with `"jwt"` it answers the token's claims as one JSON object, which the CLI signs (HS256) with
the run's key; `{from}`/`{to}` are 31 days ago and tomorrow.

| Option | Purpose |
| --- | --- |
| `--pending` | Only ask which migrations production lacks: one line, and `migrations=` in `$GITHUB_OUTPUT`. |
| `--run <run[-attempt]>` | Name the copy (default `GITHUB_RUN_ID`-`GITHUB_RUN_ATTEMPT`, else this second). |
| `--host <user@host>` | The box (default: the one `.rask/deploy.json` remembers). |
| `--dry-run` | Say what would run, connect to nothing. |

A workflow job (one rehearsal at a time on a box: give it a `concurrency` group):

```yaml
      - name: Rehearse the migrations on a copy of production
        run: rask db rehearse
```

## `rask deploy` — ship to a single host over SSH

```bash
rask deploy --host root@box --domain app.example.com      # bare VPS → live HTTPS site (sets the box up first)
rask deploy --host deploy@box --port 8080                 # no domain: publish a port, bring your own TLS
rask deploy                                               # redeploy: host/domain remembered
rask deploy --github-actions                              # write a workflow that deploys main once CI passes
rask deploy --dry-run --host deploy@box --domain app.example.com   # print the docker commands, run nothing
```

One command builds your app's Docker image **here** — for the box's platform (`--platform linux/<its arch>`) —
sends it to the box (`docker save | gzip | docker -H ssh://<host> load`, compressed, no registry) and runs it
there. Every step on the box is `docker -H ssh://<host> …`, and the box never builds, so several apps on one
small VPS can deploy at once without running it out of memory. With no Linux Docker engine on this machine the
image is built on the box instead, said in one line. Each deploy is a named release, the UTC moment it starts
(`v26.11.11.13.12.02`), set on the container as `Rask__Version` — what `MapRaskVersion()` answers on `/version`
([release names](deployment.md#release-names-and-version)). It deploys the `Dockerfile` that `rask new`
scaffolds (point at another with `--dockerfile`).

**Handed a box that isn't ready, it sets it up** — installs Docker, creates a non-root `deploy` login
with your keys, configures a firewall (one that covers Docker's published ports, which ufw does not
reach on its own), and hardens SSH — after showing you the list and asking once. So
a fresh VPS goes live without you opening an SSH session. It's idempotent (a ready box is left alone,
with no prompt), and nothing that could lock you out happens until a fresh connection has proved the new
login works — with a rollback timer on the box as the backstop. See
[deployment.md](deployment.md#the-first-deploy-to-a-bare-box) for the full story.

**With `--domain`** Rask runs a shared [Caddy](https://caddyserver.com) reverse proxy on the box that
fetches an automatic Let's Encrypt certificate, so you get a live HTTPS site with nothing else to
configure. Deploys are **zero-downtime**: the new container starts alongside the old one (blue-green),
is waited on until its container is running **and answers an HTTP health check** (`GET /health` by
default — the endpoint `rask new` scaffolds), then Caddy is reloaded to point at it and the route is
checked through the proxy before the old one is removed. If the new container fails to start, fails its
health probe, or isn't what the proxy serves after the reload, the previous version keeps serving. Probe a different path with `--health-path`, or skip the probe with `--no-health-check`.
HTTP requests are zero-downtime; **live sessions re-establish**, because a session lives in the container
being replaced and cannot hand over. The retiring container announces its shutdown first, so open pages
show "Updating…" and reload onto the new one at their previous scroll position, with whatever the user
had typed put back — see
[the shutdown ladder](deployment.md#the-shutdown-ladder).

**Running jobs finish on the container that started them.** Once traffic has moved, the old container claims no
new job but runs the ones it has to the end; the deploy waits for it — up to `"stopTimeout"` in
`.rask/deploy.json` (`"30m"` by default, written there on the first deploy) — and prints what it is still
finishing (`app-blue is finishing 1 job: AtPump (3m12s) — waited 3m20s of 30m`). A container still busy when the
budget runs out is killed, and the deploy says so in red. A second deploy of the same app waits for it. A bare
`--port` deploy has no proxy to switch, so it keeps a 20s stop and warns that running jobs need `--domain`.

**Multiple apps share one box.** Each app has its own file in the proxy (`/data/rask/sites/<app>.caddy`),
and a deploy writes only its own, under a box-wide deploy lock — deploying a second app (a different
`--domain`), even in the same minute, leaves the first untouched. See
[the shared proxy](deployment.md#the-shared-proxy-one-file-per-app). **One app can answer on several domains**: repeat `--domain` (or give
`--domain example.com,www.example.com`) and each gets its own certificate, all routed to the same
container. The first is the primary — the address emailed links use — and every one of them is
remembered (as `"domains": [...]` in `.rask/deploy.json`; a single one stays `"domain"`). A domain another
app on the box already serves is refused before anything starts. Without `--domain`, the app is published on `--port` (default `8080`) and
you put your own TLS/reverse proxy in front (there's no zero-downtime swap on a single published port).
That downtime is inherent to publishing one port; *staying* down is not. If the new container fails to
start or fails its health check, port mode brings `:previous` back automatically — the last image that
passed the same gate — and still exits non-zero, so a bad image costs you a blip rather than an outage.
Use `rask deploy rollback` to undo a deploy that *did* come up healthy.

**Your database survives redeploys.** Each deploy runs a fresh container, so `rask deploy` mounts a
per-app named volume and points the app at it (`Rask:ConnectionStrings:App` → `Data Source=/data/app.db`) — the
SQLite database persists across container replacements. The old container keeps serving for a moment after
the proxy switches (so a request already in flight to it isn't cut), then is stopped gracefully (SIGTERM →
its Litestream flush + WAL checkpoint) before removal. The `rask new` Dockerfile prepares a
writable `/data`; a custom Dockerfile needs `RUN mkdir -p /data && chown $APP_UID:$APP_UID /data`. Add
[`Rask.SQLite.Litestream`](sqlite.md#continuous-backup-with-litestream) to also stream it off the box.

| Option | Purpose |
| --- | --- |
| `--host <user@host>` | SSH target. Required on the first deploy, then remembered in `.rask/deploy.json`. |
| `--domain <host>` | Front the app with auto-HTTPS Caddy. Repeat it, or comma-separate the hosts, to serve one app on several domains (`--domain example.com --domain www.example.com`); the first is the primary. Omit to publish `--port` directly. |
| `--redirect <host>` | A name the proxy redirects (`308`, path and query kept) to the primary domain — `'*.example.com'` for every subdomain. Repeatable; remembered as `"redirects"`. Needs `--domain`. |
| `--dns <provider>` | Prove certificates over DNS (DNS-01), which a `*.` host needs: `azure`. Builds `rask-caddy:dns-azure` on the box and replaces the shared proxy with it once (a few seconds of downtime for every site); later deploys keep it. Not remembered — the proxy carries it. |
| `--dns-env-file <path>` | The provider's credentials as `KEY=VALUE` lines (for `azure`: `AZURE_TENANT_ID`, `AZURE_CLIENT_ID`, `AZURE_CLIENT_SECRET`, `AZURE_SUBSCRIPTION_ID`, `AZURE_RESOURCE_GROUP_NAME`), needed when the proxy is given the provider. Never stored or printed. |
| `--port <n>` | Host port when there's no domain (default `8080`). |
| `--container-port <n>` | The port your app listens on **inside** the container — what the proxy is pointed at and what the readiness probe hits (default `8080`, which every `rask new` Dockerfile uses). Only needed for a hand-written Dockerfile that exposes something else. Remembered in `.rask/deploy.json`, and recorded on the container so a host running apps on different ports keeps each one's routing correct. |
| `--app <name>` | Image/container name (default: the project name). The same flag names the app for `rask db --remote`. |
| `--project <path>` · `--dockerfile <path>` | The build context / Dockerfile, if not the current project. |
| `--env KEY=VALUE` · `--env-file <path>` | Runtime environment for the app container (repeat `--env`). |
| `--health-path <path>` | The path the readiness probe hits before switching traffic (default `/health`). Remembered in `.rask/deploy.json`. |
| `--ready-path <path>` | A deeper readiness path probed after the health path before traffic moves — e.g. `/health/ready` opening the database. A new version that fails it is rolled back. Remembered in `.rask/deploy.json`. |
| `--no-health-check` | Gate only on the container running (skip the HTTP probe) — for apps without a health endpoint. Remembered. |
| `--wait-for-work <minutes>` | How long to wait for the running version's [uninterruptible jobs](jobs.md#work-a-deploy-must-not-cut-uninterruptible) to end before stopping or switching it (default 30; `1h`, `90s` work too; `0` asks once). Past it the deploy changes nothing and exits 1. Remembered as `"waitForWork"`. |
| `--force` | Deploy even while uninterruptible jobs run — they are cut, and named. Not remembered. |
| `--no-prune` | Skip this deploy's clean-up of old images and build cache (not remembered). `rask host clean` runs it when you choose. |
| `--github-actions` | Write `.github/workflows/deploy.yml` (deploy main once CI passes) and print how to make its deploy-only key and set the secrets. Touches no host. |
| `--dry-run` | Print the exact docker commands without running them. |

### After it's live — `status`, `logs`, `rollback`

```bash
rask deploy status            # what's running on the box (every app, not just this one)
rask deploy logs             # the live container's last 100 lines
rask deploy logs --follow    # ...and stream new ones
rask deploy rollback         # put the previous image back, health-gated
```

These read the same `rask.*` container labels a deploy writes, so they describe the box **as it actually
is** rather than as `.rask/deploy.json` remembers it. They need a host (from the config or `--host`) and
nothing else — no Dockerfile, no build.

`status` lists every Rask-managed app sharing the box, with its URL or published port, its blue/green
colour, and how long it has been up — and tells you whether a rollback is currently possible, how much
disk the box has free, and what `docker system df` says could be reclaimed.

Every deploy that serves then removes the images earlier deploys left untagged (`docker image prune -f`,
never `-a`, so `:previous` stays) and trims the build cache to 20 GB (`docker builder prune -af`, where `-a` removes no image), under the box's deploy lock; a box with
under 3 GiB free is refused before the build. `--no-prune` skips the clean-up for one deploy, and
`"buildCacheKeep"`, `"minFreeDisk"` and `"warnFreeDisk"` in `.rask/deploy.json` move the defaults. See
[The box's disk](deployment.md#the-boxs-disk). `rask deploy status --json` carries the same disk line as a
`disk` object (`mount`, `freeBytes`, `sizeBytes`, `isLow`, `isTooLow`, `reclaimableImages`,
`reclaimableBuildCache`; absent when the box would not say).

`rollback` exists for the failure the blue-green swap can't catch. That swap protects you from a release
that *fails* — one that won't start, or won't answer its health check. It can do nothing about a release
that starts, answers, and is simply **wrong**. Each deploy therefore moves the image it replaces to
`<app>:previous` before building, and `rask deploy rollback` starts that image back up through the same
gates a deploy uses (running → healthy → under the deploy lock: reload the proxy → check through it → retire the old container). It then swaps the
two tags, so running it again undoes the rollback rather than repeating it.

**A rollback past a migration that rewrote the rows is refused.** A deploy that ran an exclusive migration (one that
rewrites what the rows hold, such as `RaskMomentsInUtc`) labels its container with it (`rask.rewrote`), and
`rask deploy rollback` reads that label first: `<app>:previous` predates the rewrite and would misread the rows, so it
stops before anything moves, names the migration, and points at the way back that keeps the data whole — restore the
backup taken before that deploy (`rask db restore <file> --remote`), then `rask deploy rollback --accept-rewritten-data`.
The flag alone rolls back over the rewritten rows.

| Option | Applies to | Purpose |
| --- | --- | --- |
| `--tail <n\|all>` | `logs` | Lines to show (default `100`). |
| `--follow` | `logs` | Stream new lines until interrupted. |
| `--accept-rewritten-data` | `rollback` | Roll back even though the serving version's deploy rewrote the rows. |

Options that describe *what to deploy* (`--domain`, `--container-port`, `--dockerfile`, `--dry-run`, `--no-prune`, …)
are rejected on these verbs rather than silently ignored — they operate on what is already deployed.

Host setup options — these only matter the first time you deploy to a box:

| Option | Purpose |
| --- | --- |
| `--setup-host` | Prepare the host without asking. Needed when there's no terminal to confirm on. |
| `--no-setup-host` | Never change the host; fail with instructions instead. What the generated CI workflow uses. |
| `--deploy-user <name>` | The non-root login to create and deploy as when given a root host (default: `deploy`). |
| `--no-deploy-user` | Keep deploying as the `--host` login instead of creating a non-root one. |
| `--no-firewall` | Don't configure `ufw` on the host, and don't put Docker's published ports behind it. |
| `--no-harden-ssh` | Don't disable SSH password login and root login on the host. |

**Prerequisites.** The [Docker CLI](https://docs.docker.com/get-docker/) installed locally (it's the
client for every remote `docker` call, even though nothing builds on your machine), and key-based SSH
to the host so `ssh user@box` works non-interactively. **The host needs nothing else** — Docker and the
rest are installed for you on the first deploy. Point your domain's DNS `A`/`AAAA` record at the host
before the first `--domain` deploy so the certificate can be issued. `.rask/deploy.json` remembers the
host/domain/port for repeat deploys but **never stores secrets** — pass those via `--env`/`--env-file`
each time.

**Deploying from CI.** `rask deploy --github-actions` writes a workflow that runs this same command on
`main` once the repository's CI workflow has passed on it (`workflow_run`; every push to `main` when there is no
CI workflow yet), building on the runner — with the build cache the workflow keeps between runs, so a deploy
downloads only what changed ([The deploy's build cache](deployment.md#the-deploys-build-cache)) — and prints how to make a **deploy-only key** for the repository
(`restrict,port-forwarding` in the box's `authorized_keys`) and the two `gh secret set` lines it needs (that key
and the host's fingerprint) — see [Deploying from GitHub Actions](deployment.md#deploying-from-github-actions).
Everything else comes from the committed `.rask/deploy.json`. It deploys with
`--no-setup-host`: prepare the box once from your own machine, so CI never reconfigures a host.

## `rask host clean` — give the box its disk back

```bash
rask host clean                          # the box in .rask/deploy.json
rask host clean --host deploy@box        # any box
rask host clean --dry-run                # print the docker commands, run nothing
```

Runs, on demand, the clean-up every deploy that serves runs after itself — `docker image prune -f` (dangling
images only; never `-a`, which would delete every `:previous` rollback image) and
`docker builder prune -af --reserved-space <buildCacheKeep>` (20 GB unless `.rask/deploy.json` says otherwise) —
and says what it freed:

```
Cleaning up old images and build cache on box…
  Reclaimed 1.2GB of old images and 14.6GB of build cache. Now 84.3 GB free of 395 GB on / (61.8 GB freed).
```

It takes the **same box lock as a deploy**, so it never prunes while a deploy is switching the shared proxy:
when a deploy holds it, it says who and waits (`Another deploy is using this box's shared proxy or disk (…) —
waiting for it…`), and gives up after one lease (ten minutes), naming the holder, with exit code `1` and
nothing pruned. A prune that fails is exit `1` with the commands to run by hand. A missing host, a host that
isn't `user@host`, or an unreadable size in `.rask/deploy.json` is a usage error (exit `2`) before it connects.

| Option | Purpose |
| --- | --- |
| `--host <user@host>` | The box to clean (default: the one `.rask/deploy.json` remembers). |
| `--dry-run` | Print the docker commands without running them. |

## `rask ci` — CI housekeeping on the app's box

```bash
rask ci sweep                                        # weekly: stale rehearsals, dangling images, old build cache, old artifacts
rask ci disk check                                   # daily: over 80% warns and raises the issue "VPS disk almost full"
rask ci disk guard --sweep                           # first step of a job: over 70% clear, over 85% fail
rask ci coverage check TestResults Shop.Tests/coverage.baseline
rask ci coverage raise 46581178757 Shop.Tests/coverage.baseline
```

For an app whose workflows run on its box's own runners. Each is one step, configured by `.rask/deploy.json` (`host`,
`name`, `rehearsal.database/server/home`); GitHub is reached with the job's token (`GH_TOKEN` or `GITHUB_TOKEN`).

- **`sweep`** runs the CLI's `ci-sweep.sh` as root on the box: the rehearsal copies, containers, images and files a
  killed `rask db rehearse` left once six hours old, dangling images (`docker image prune -f`, never `-a`), and the
  build cache older than `--cache-age` (default `168h`); `df -h /` and `docker system df` before and after, also in the
  job summary. Then the repository's artifacts and Actions caches older than `--keep-days` (default 7). Never touched:
  production's containers, databases, volumes and backups, or any tagged image. Needs `actions: write`.
- **`disk check`** reads the runner's `/` (the box's): over 80% a warning, and the open issue "VPS disk almost full"
  gets a comment (or is opened) with `df -h /`. Needs `issues: write`.
- **`disk guard`** — over 70% it clears this runner's own temp files an hour old and, with `--sweep` (a job holding the
  deploy key), runs the box's sweep with `72h`; still over 85% the job fails before it fills the disk production runs
  on, and the issue says so.
- **`coverage check <results> <baseline>`** merges every `coverage.cobertura.xml` under `<results>` with the app's
  `reportgenerator` tool (HTML, job summary and one Cobertura in `<results>/coverage`), and fails when line or branch
  coverage is under the baseline's floor — two lines, `line=NN.N` and `branch=NN.N`. **`coverage raise <run-id>
  <baseline>`** takes that run's `coverage` artifact (`gh run download`) and raises the floor to it, never lowers it:
  commit the file it changes.

| Option | Purpose |
| --- | --- |
| `--host <user@host>` | The box (default: the one `.rask/deploy.json` remembers). |
| `--cache-age <hours>` | Build cache older than this goes (`sweep`; default `168h`). |
| `--keep-days <days>` | Artifacts and caches older than this go (`sweep`; default 7). |
| `--sweep` | `disk guard`: also sweep the box over ssh when it is over 70%. |

## `rask doctor` — check before you hit it

```bash
rask doctor                 # what's here, what's missing, and what only some commands need
rask doctor --render auto   # and what in this app keeps its pages from running in that render mode
rask doctor --json          # the same verdict, for CI
```

Every probe it runs already existed, each reachable only from the command that needed it — so the way
to find out whether your machine could run something was to run it and see where it stopped, halfway
through, having already done some of the work.

```
  ok    rask                0.20.1
  ok    os                  Darwin 25.6.0 Darwin Kernel Version 25.6.0…
  ok    dotnet sdk          10.0.302
  ok    dotnet-ef           installed
  warn  wasm-tools          not installed
                            Every browser-WASM build needs it — the wasm template,
                            and `dotnet publish` of it. Without it the build
                            fails with NETSDK1147, which reads like a broken machine rather
                            than a missing install. Fix: dotnet workload install wasm-tools
  ok    git                 git version 2.50.1
  ok    ssh                 OpenSSH_9.8p1, LibreSSL 3.3.6
  ok    docker              Docker version 27.3.1, build ce12230
  warn  docker buildx       not installed
                            `rask deploy` needs it: this docker CLI has no buildx plugin, so
                            `docker build` falls back to the legacy builder — and the
                            scaffolded Dockerfile's `RUN --mount=type=cache` steps fail there.
                            Install it: brew install docker-buildx, then add the
                            cliPluginsExtraDirs line its caveat prints to ~/.docker/config.json
  ok    project             /src/Shop
  ok    rask dev            Shop (Server)
  ok    rask packages       0.20.1
  fail  .rask/deploy.json   isn't valid JSON: 'o' is an invalid start of a property name…
                            Until it parses, its remembered settings are silently ignored.
```

**Everything the CLI shells out to, not three things.** It used to probe `dotnet`, `dotnet-ef` and
Docker; the `wasm-tools` workload, `git` and `ssh` were each discovered by failure instead
([#883](https://github.com/pal-tamas/rask/issues/883)). The workload was the worst of them: nothing
checked for it anywhere, and a missing one surfaces as `NETSDK1147`, which reads like a broken machine
rather than a missing install.

**The SDK row compares a version, rather than echoing one.** A .NET 9 box used to show a green
`dotnet sdk` row and then fail at the first build, because the row printed whatever string the tool
returned.

**Docker is asked for buildx too.** Every scaffolded Dockerfile keeps its package caches in
`RUN --mount=type=cache` steps, which only BuildKit reads; a docker CLI without the buildx plugin
(Homebrew's `docker` formula is one) falls back to the legacy builder and fails there. The row appears only
when docker does, names the install command for the platform (`brew install docker-buildx`,
`apt-get install docker-buildx-plugin`, or Docker's page), and is green for Podman's `docker` shim, which
builds with Buildah. `rask deploy` checks the same thing before it touches the host — see
[Deployment](deployment.md#scaffolding-a-dockerfile).

**Warnings aren't failures.** Docker missing is fatal to `rask deploy` and irrelevant to everyone else,
so only a genuinely broken thing sets the exit code (`1`); a machine that can start every command exits
`0`. Every row added above is a warning for the same reason — `dotnet` is the one dependency fatal to
everything, because every command shells out to it.

**It is read-only.** It reports; it never installs or fixes. A doctor that quietly installed the tooling
it found missing would be doing the thing you ran it to avoid.

**`--render <mode>` asks whether the app is ready for a [render mode](render-modes.md#render-modes)** — `server`,
`wasm` or `auto`. It builds the project once with `-p:RaskRender=<mode>`, which turns the readiness rules
([RASK331–RASK336](render-modes.md#getting-an-app-ready), and RASK260) into errors, and lists each finding as a failing
row with its `file:line`; the project file is not touched. No finding is one green row. A build that fails for
another reason is a warning naming its first error, since the rules could not be read.

```
  fail  RASK331             Features/Pumps/PumpsPage.cs:20: 'contexts' hands this component a IDbContextFactory<TrackerDomain> — …
  fail  RASK335             Features/Pumps/PumpsPage.Admin.cs:62: The lambda runs on the server and takes 'answered' (Func<string, bool>) along — …
```

One thing it exists to catch: a corrupt `.rask/deploy.json` used to be swallowed — the loader falls
back to defaults, so a typo'd file looked exactly like no file, and the remembered host vanished with
nothing said. It now says so in passing, and `doctor` reports it as a failure.

## `rask info` — environment report

```bash
rask info
```

```text
  Rask CLI         0.17.0
  .NET SDK         10.0.201
  OS               macOS 26.5.1
```

A quick check when diagnosing a machine: the tool version, the .NET SDK version, and the OS.
`rask --version` prints just the tool version.

## `rask completion` — shell completion

```bash
rask completion bash >> ~/.bashrc
rask completion zsh  > "${fpath[1]}/_rask"
rask completion fish > ~/.config/fish/completions/rask.fish
```

Prints a completion script for `bash`, `zsh`, or `fish`. It's generated from the live command list and
each command's option schema, so it always matches the installed CLI — completing command names and
their `--options`. Re-run it after upgrading `rask` to pick up new commands and flags.

## Roadmap

The CLI is the front door to the whole Rask stack — from `rask new` through `rask db` to `rask deploy`,
the whole lifecycle lives here. See the [development workflow](development-workflow.md) for how the
framework is built.
