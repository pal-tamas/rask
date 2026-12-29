# Deployment

> **In practice:** [Tutorial Ch 11](tutorial/11-deploy.md) · recipe [deploy and redeploy](recipes.md#deploy-and-redeploy) · [cheat sheet](cheatsheet.md).

Rask apps are ordinary .NET apps, so every standard .NET hosting path works — `dotnet publish`
behind a reverse proxy, Azure App Service, a systemd unit, or a container. This guide covers
**containers**, which the templates scaffold for you — and `rask deploy`, which ships one to a single
host for you.

## One-command deploy — `rask deploy`

If you just want your app live on a box you own, `rask deploy` does the whole thing — starting from a
VPS that has nothing on it but SSH:

```bash
rask deploy --host root@box --domain app.example.com
# → sets the box up (Docker, a deploy login, firewall, SSH hardening), builds the image here,
#   sends it to the box, and serves https://app.example.com with an auto-issued cert
```

It **builds the image on your machine** (or the CI runner) and **runs it on the host over SSH** — every step
on the box is `docker -H ssh://<host> …`, and there's no registry. The build is for the host's platform: the
deploy asks both Docker engines (`docker version`), and builds with `--platform linux/<the host's arch>` — an
arm64 Mac deploying to an amd64 VPS builds under emulation, slower but still off the box. The image then goes
over the same SSH connection, gzip-compressed and never written to a file on either end:

```bash
docker build --platform linux/amd64 -t app:current --label rask.release=v26.11.11.13.12.02 -f Dockerfile .
docker save app:current | gzip | docker -H ssh://<host> load    # then tagged :latest there; the copy here is removed
```

The box only loads and runs images, so a small VPS hosting several apps never runs out of memory because two
of them are building at once, and the build cache lives where the build runs. When this machine has no Linux
Docker engine (only the CLI, or Docker Desktop in Windows-container mode), or the host's platform can't be
read, the deploy says so in one line and builds on the host instead, as earlier versions always did
(`docker -H ssh://<host> build …`). It deploys the [scaffolded](#scaffolding-a-dockerfile) Dockerfile below
(override with `--dockerfile`).

A deploy (and a rollback) logs in **once**: it forwards the host's Docker socket over one SSH connection
(`ssh -N -L <private socket>:/var/run/docker.sock`) and sends every step through it, instead of paying an SSH
login — handshake, the box's PAM session, a `docker system dial-stdio` on the box — for each of its forty-odd
steps. The local socket lives in a directory only you can enter and is removed when the deploy ends. A box that
refuses socket forwarding, or whose daemon listens elsewhere, is deployed one connection per step as before,
said in one line with ssh's own reason; every check, lock and rollback runs the same either way. A stock
Ubuntu sshd forwards; one with `AllowTcpForwarding no` does not — sshd applies that to a socket forward too, not
only to TCP — so leave it (and `AllowStreamLocalForwarding`) at the default `yes` for the deploy user.

- **Automatic HTTPS.** With `--domain`, Rask runs a shared [Caddy](https://caddyserver.com) reverse
  proxy on the box that obtains and renews a Let's Encrypt certificate — a live HTTPS site with nothing
  else to configure. (Point the domain's DNS `A`/`AAAA` record at the host first so the cert can issue.)
  Every site it proxies also has `encode zstd gzip`: anything the app sends uncompressed goes out
  compressed, and a response the app already encoded passes through as it is.
- **Zero-downtime, health-gated.** Deploys are blue-green: the new container starts alongside the old,
  is waited on until its container is running **and answers an HTTP health check** (`GET /health` by
  default), then Caddy is reloaded to point at it and the route is **checked through the proxy** before
  the old one is removed. A container that fails to start — or that starts but fails its probe (bad
  config, a failed migration), or that the proxy does not actually reach — is taken out (kept, stopped, as `<app>-failed`, its log saved) and the previous
  version keeps serving. See [The shared proxy](#the-shared-proxy-one-file-per-app).
- **Migrations apply themselves.** The app applies its pending migrations as it starts, before it listens — so
  the health check cannot pass over an un-migrated database. A deploy runs them first as a step of its own (below),
  so the container it health-checks has nothing left to apply. One that fails stops the deploy, and the old version
  keeps serving. When a
  pipeline applies migrations instead, pass `--env Rask:Database:MigrateOnStart=false`. See
  [migrations apply themselves on start](data.md#migrations-apply-themselves-on-start).
- **Warm before healthy.** After its migrations and before it listens, a `RaskApp` does its first-use work: it builds
  each context's model, runs the session and sign-in reads Rask owns (they find nothing and write nothing, and run
  only once the database has its schema), seals a cookie for nobody and renders the sign-in page once, server-side.
  So the health check passes only after that, and the first person after a deploy does not pay for it. The start
  takes about as much longer as that work takes. A step that fails is logged at Warning and the start goes on. There
  is nothing to configure.
- **Migrations run as their own step, before the app starts.** Before it starts the new colour, the deploy asks the
  new image which migrations the database has not had (`dotnet App.dll rask db pending`, in a one-off container on
  the app's network and volume). When any is pending it runs them as a step of its own — a one-off `<app>-migrate`
  container of the new image (`rask db migrate`, same environment, volume and network), its output streamed into the
  deploy's with a line a minute while it runs, held to `"migrateTimeout"` in `.rask/deploy.json` (default `1h`) —
  and only once that has succeeded does the app start and its health check begin. The health window (a minute) is
  the app's start alone, never a migration: an app that migrates on start finds nothing left to apply.
- **A migration that rewrites the rows is stop-then-start, and the old version is kept.** One marked *exclusive* —
  Rask's one-time rewrite of a SQL Server app's Guid columns into
  [time order](data.md#guid-keys-sort-by-time-on-every-database) is one, an app's
  [int keys moved to Guid](data.md#moving-an-apps-int-keys-to-guid) another, and a migration of your own says so with
  `b.Exclusive("…")` — would make the old version misread every
  row it touched once it ran, so the deploy says so (`! Stopping app-blue: 20261130082536_RaskMomentsInUtc must run
  alone …`), **stops the old version and keeps it** as `<app>-held`, runs the migration step, then starts the new one;
  the app is down until the new version is healthy. When the step fails, the deploy asks the new image again: still
  pending means nothing committed, and the held version is started again under its own name — the app serves as it
  did. When it committed (or the image cannot say), or the new version fails after it, nothing is started on the
  rewritten rows and **nothing is deleted**: the held version and what failed stay on the box, stopped, and the
  deploy prints the recovery commands — forward (fix and deploy again: the migration is already applied), or back
  (only with the database restored from before it). **An image that cannot answer stops the deploy before anything
  is stopped or started** — a database the one-off cannot reach, an answer that never comes — and the old version
  keeps serving. An image whose Rask predates the question (it answers `Unknown command 'rask db pending'`, or starts
  its server instead) has no exclusive migration to run, and deploys as it did before; `rask deploy rollback` never
  asks the image it goes back to — and refuses to go back past a deploy that ran an exclusive migration (its container
  carries the migration as `rask.rewrote`) unless the database was restored from before it and you say so with
  `--accept-rewritten-data`. Do not run any other instance of the old version against the database while an
  exclusive migration applies.
- **Nothing is removed before what replaces it is healthy, and nothing that failed without its log.** A new version
  that does not come up has its whole log — both streams, in order, every value the deploy passed masked — saved on
  the box in the app's data volume (`/data/deploy-logs/<container>-<time>.log`), its last lines printed in the
  deploy's output, and is kept, stopped, as `<app>-failed` (`docker logs <app>-failed`) until the next one that fails.
  A `--port` deploy, which must stop the old container first, holds it the same way and starts it again when the new
  one fails its gate.
- **A deeper readiness probe**: `--ready-path /health/ready` (remembered as `"readyPath"`) is probed after the health
  path, before traffic moves — point it at an endpoint that opens the database. A new version that fails it is taken
  out like one that fails the health check, and what served before serves on.
- Apps scaffolded with `rask new` ship the `/health` endpoint; probe a
  different path with `--health-path <path>`, or skip the probe with `--no-health-check`.
  HTTP requests are zero-downtime; **live sessions re-establish**, because a session is a component tree
  and a DI scope inside *that* container and cannot hand over to the next one. The retiring container
  announces its shutdown first, so open pages show "Updating…" and reconnect to the new instance
  immediately instead of reporting a timeout — reloading only if the host that answers cannot rebuild the
  page, and then at their previous scroll position, with the fields the user had edited restored. See
  [Shutdown and redeploy](configuration.md#shutdown-and-redeploy).
- **Running jobs finish where they started.** Once traffic is on the new container the old one claims no new
  [job](jobs.md#shutdown), but the ones it is running run to the end — the deploy waits for it to exit, up to
  the app's `"stopTimeout"` in `.rask/deploy.json` (default `30m`; a longer `"waitForWork"` raises it), and prints
  what it is waiting for. See [the shutdown ladder](#the-shutdown-ladder).
- **Uninterruptible jobs are waited out first.** Before it stops or switches the running version — in domain and port
  mode alike, from a laptop or a CI runner — the deploy asks it `dotnet App.dll rask jobs busy` (a one-off container of
  the running container's own image, on the app's network and volume) and, while a job enqueued
  [`.Uninterruptible()`](jobs.md#work-a-deploy-must-not-cut-uninterruptible) runs, waits and says which. Past the wait
  (`--wait-for-work <minutes>`, `"waitForWork"` in `.rask/deploy.json`, default `30m`; `0` not to wait) it stops with
  nothing changed and exits 1 — the running version keeps serving; `--force` deploys over the work and names what it
  cuts. A version that cannot read its jobs is never taken for idle; one from before the command is deployed over as
  before. The wait comes before the new colour starts, so it holds no box lock: other apps' deploys go on. A
  `"waitForWork"` longer than `"stopTimeout"` is the stop's budget too — the running version claims jobs until it is
  stopped, so one claimed after the wait is given as long, never cut at the shorter `"stopTimeout"`.
- **Uninterruptible calls are waited out at the stop.** A call to a method marked
  [`[Uninterruptible]`](jobs.md#uninterruptible-work-in-a-call-uninterruptible) — a pump restart a button asks for —
  holds the old version's stop until it returns: its session, scope and services stay up, within the app's stop
  budget, and the deploy says what it waits for (`app-blue is finishing 1 call: PumpWork.Reset (12s)`). `rask jobs
  busy` does not list them: they live in the running process and last seconds; long work belongs in an
  `.Uninterruptible()` job.
- **Every deploy is a named release.** The deploy names the release by the UTC moment it starts —
  `v26.11.11.13.12.02` (`vYY.MM.DD.HH.mm.ss`) — sets it on the container as `Rask__Version`, and labels the
  image with it (`rask.release`), so `rask deploy rollback` brings the old name back with the old build. An app
  that maps [`MapRaskVersion()`](observability.md) answers it on `/version`. Name it yourself with
  `--env Rask:Version=<name>`; that one is never remembered as a required variable. See
  [Release names and `/version`](#release-names-and-version).
- **No step waits forever.** The build may run 45 minutes in all and go 15 minutes without printing a line;
  past either it is stopped, the deploy says which and shows the build's last line, and the previous version
  keeps serving. While a build is quiet the deploy says so once a minute
  (`… still building — 12m in, nothing printed for 3m (stops after 15m of silence)`). Every other docker call —
  a tag, a start, an inspect, the health probe, the proxy reload — has five minutes, and the old colour's
  `docker stop` has its `"stopTimeout"` on top. A call that runs out is killed with its ssh session, a new colour
  that was starting is taken back out, and the deploy fails naming the step (`` `docker inspect` did not finish
  within 5m``). A build that legitimately needs longer, or has a step silent that long by design, says so in
  `.rask/deploy.json`: `"buildTimeout": "1h30m"`, `"buildIdleTimeout": "30m"`.
- **Durable SQLite database.** Every deploy runs a fresh container, so the database can't live inside it.
  `rask deploy` mounts a per-app named volume and points the app at it (`Rask:ConnectionStrings:App` →
  `Data Source=/data/app.db`), so your data persists across redeploys; the old container is stopped
  gracefully (SIGTERM) before removal so in-flight writes are checkpointed first. The `rask new`
  Dockerfile prepares a writable `/data`; a custom Dockerfile needs the same
  (`RUN mkdir -p /data && chown $APP_UID:$APP_UID /data`). Pair it with `Rask.SQLite.Litestream` to also
  stream the database off the box for machine-loss recovery.
- **Several domains, one app.** `--domain example.com --domain www.example.com` (or
  `--domain example.com,www.example.com`) serves the same container on each, every one with its own
  certificate; the first is the primary, which emailed links use. `.rask/deploy.json` remembers them as
  `"domains": ["example.com", "www.example.com"]` — one stays `"domain"`, as before — so a bare
  `rask deploy` keeps all of them. A domain another app on the box already answers on is refused before
  the deploy starts anything.
- **Redirected names.** `--redirect <host>` (repeatable) is a name the proxy answers with a `308` to the app's
  primary domain, path and query kept — `308` also keeps the method and body, so a program still POSTing to an
  old address arrives intact. `--redirect '*.example.com'` sends every subdomain on, while the names you
  `--domain` (`example.com`, `www.example.com`) stay the app's: Caddy matches the most specific address first.
  Remembered as `"redirects": [...]` in `.rask/deploy.json`, and refused, like a domain, when another app on
  the box already serves or redirects the name.
- **Wildcards need a DNS provider.** Let's Encrypt issues a `*.` certificate only over the DNS-01 challenge,
  which writes a TXT record into the domain's zone. `--dns azure --dns-env-file azure-dns.env` (the file sets
  `AZURE_TENANT_ID`, `AZURE_CLIENT_ID`, `AZURE_CLIENT_SECRET`, `AZURE_SUBSCRIPTION_ID`,
  `AZURE_RESOURCE_GROUP_NAME` — a service principal that may edit just that zone) builds Caddy with the
  `caddy-dns/azure` module on the box (`rask-caddy:dns-azure`) and, once the new app answers, **replaces the
  shared proxy** with it: every site on the box is down for the seconds Caddy takes to start, so the CLI says
  so first. The data volume carries every certificate over. Only the blocks naming a wildcard prove over DNS;
  the rest stay on HTTP-01. The credentials go into the proxy container's environment and the Caddyfile names
  them as `{env.…}` placeholders — never into `.rask/deploy.json`, a label or the output. The proxy is
  labelled `rask.dns=azure`, so every later deploy (CI's, with no credentials) keeps it as it is; a wildcard
  on a box with no provider fails before anything starts.
- **Many apps, one box, deployed at once.** Each app is a separate `--domain` with its own file in the proxy.
  A deploy holds its **app's lock** for its whole length (two deploys of one app take turns), and the
  **box's lock** only for the seconds it switches the shared proxy or prunes — so two different apps, from two
  CI pipelines, deploy in parallel and neither disturbs the other. Nothing between them needs announcing.
- **No domain?** Omit `--domain` to publish the app on `--port` (default `8080`) and put your own
  reverse proxy / TLS in front — see the container sections below.
- **One box, and how far it goes.** [Scaling](scaling.md) has the measured numbers — sessions held and
  events served — plus where the wall actually is and what to do when you reach it.

**Prerequisites:** Docker locally — the CLI with its buildx plugin (the [build cache](#scaffolding-a-dockerfile) needs it), and an engine to build with (without one the host builds) — and a host you can `ssh` into non-interactively with a key.
`rask doctor` reports both, and a deploy whose docker has no buildx stops before it touches the host, naming
the fix (`brew install docker-buildx` on macOS, `apt-get install docker-buildx-plugin` on Debian/Ubuntu);
Podman's `docker` needs no plugin and is never asked.
That's it — **you never have to SSH in and prepare the box yourself**; see below. The host, domain, and
port are remembered in `.rask/deploy.json` for repeat deploys — a bare `rask deploy` re-ships. Secrets
are never stored there; pass them with `--env KEY=VALUE` (repeatable) or `--env-file <path>`. Use
`--dry-run` to print the exact docker commands without running anything. Full flag reference:
[`docs/cli.md`](cli.md#rask-deploy--ship-to-a-single-host-over-ssh).

### The first deploy to a bare box

Hand `rask deploy` a fresh VPS — root, an SSH key, nothing else — and it checks what the box has, shows
you exactly what it wants to change, and asks once:

```
'root@box' isn't ready to deploy to. Rask can set it up:

  • Install Docker
  • Start the Docker daemon
  • Create the 'deploy' login and give it Docker access
  • Enable the firewall (allow 22, 80, 443; deny everything else inbound)
  • Make Docker's published ports obey the firewall (allow 80, 443; deny every other container port)
  • Harden SSH (disable SSH password login and root login)

Set up root@box now? [Y/n]
```

Say yes and the box is ready; the deploy then runs normally. What it does:

- **Docker** — installed from Docker's own [get.docker.com](https://get.docker.com) script, then enabled.
- **A non-root login.** It creates `deploy` (change with `--deploy-user`, skip with `--no-deploy-user`),
  copies your `authorized_keys` to it, and adds it to the `docker` group. `.rask/deploy.json` is updated
  to `deploy@box`, so every later deploy uses it — including after root login is switched off.
- **A firewall.** `ufw` with the ports sshd actually listens on plus 80/443 (or your `--port`) allowed,
  everything else inbound denied — **including container ports**, which ufw does not cover on its own
  (see below).
- **SSH hardening.** Password login off, and root login off — but *only* once a working non-root login
  exists to replace it.

**Setup only ever happens to a box that can't already deploy.** Once Docker runs, `rask deploy` just
deploys — a host that's fine as it is (say, a least-privilege login with no sudo, behind a cloud
firewall rather than ufw) is checked and left alone, with no prompt and no nagging on every deploy. The
box is the source of truth, so re-running is a no-op. Pass `--setup-host` to prepare a host anyway —
that's the explicit way to add a firewall to a box that's already serving. Opt out per step with
`--no-firewall` / `--no-harden-ssh` / `--no-deploy-user`, or refuse to touch the host at all with
`--no-setup-host`.

**Nothing takes your access away until a new way in is proven.** The deploy login is tested with a fresh
connection before anything is hardened; if that fails, the firewall and SSH config are never touched.
The firewall and hardening themselves run behind a rollback timer armed *on the box* — if the CLI can't
get back in afterwards (or is killed), the host reverts both by itself after ~5 minutes. And when
something can't be done safely, it's skipped out loud rather than quietly: if sshd's real port can't be
read, the firewall is not enabled, because a firewall Rask can't prove is safe is worse than none.

> **On ufw and Docker.** Docker publishes a container port by writing its own iptables rules: a DNAT
> that is filtered through `FORWARD`, where ufw's `INPUT` rules never see it. On a stock box that makes
> `ufw deny` meaningless for anything `docker run -p` exposes — `ufw status` reports a port closed while
> the internet can reach it. Rask closes that gap as part of setting the firewall up, so the deny you
> were promised is the deny you get.
>
> It works through `DOCKER-USER`, the chain Docker consults before its own rules and never writes to
> itself. Rask points it at ufw's forward rules and then default-denies anything else being forwarded
> into a Docker bridge, allowing only what this deploy publishes. Three things worth knowing:
>
> - **The rules live in `/etc/ufw/after.rules`**, in a block fenced by `###RASK-DOCKER-BEGIN`/`-END`
>   that is rewritten whenever it goes stale and never touches the rest of the file. That file is where
>   they belong rather than a live `iptables` call, because raw chains do not survive a reboot.
> - **To open another container port, use plain ufw**: `sudo ufw route allow proto tcp from any to any
>   port 5432`. It has to be the port *inside* the container — Docker's DNAT has already rewritten the
>   destination by the time the firewall sees the packet, so a `-p 15432:5432` maps to `5432` here.
> - **Rask owns the `DOCKER-USER` chain** on a box it firewalls: the block replaces that chain's
>   contents so nothing can accept ahead of the default-deny. If you manage `DOCKER-USER` with another
>   tool, use `--no-firewall`.
>
> Only what's forwarded into a Docker bridge is denied, so a box that also routes for something else (a
> VPN, say) is unaffected — and containers can still reach out and reach each other.

### The shared proxy: one file per app

Every `--domain` app on a box sits behind one Caddy container, `rask-caddy`. Its config is split so that
no deploy can rewrite another app's routes:

```
/etc/caddy/Caddyfile            # global options (yours, if you add any), then: import /data/rask/sites/*.caddy
/data/rask/sites/billing.caddy    # billing's site block and redirects — written only by billing's deploys
/data/rask/sites/tracker.caddy    # tracker's — written only by tracker's deploys
```

`/data` is the `rask-caddy-data` volume, which also holds the certificates, so the app files survive the
proxy being replaced. A deploy copies its file in beside the live one and moves it over it, so Caddy never
reads half a file; a copy or move that fails fails the deploy, and the old file stays.

**The deploy lock.** Everything apps share — creating the `rask` network, creating or replacing the proxy,
writing a file, reloading Caddy, checking the route and retiring the old colour — happens while the deploy
holds the box's lock: a container named `rask-deploy-lock` (docker refuses a second container of one name,
so taking it is atomic; its label names who holds it). The build, the start and the health gate run outside
it, so two apps deploying at once build in parallel and only take turns for the switch, which takes seconds.
A deploy that finds the lock held says who holds it and waits. The lock removes itself after ten minutes, so
a deploy killed while holding it (a cancelled CI job, a dropped connection) cannot wedge the box; to free it
sooner, `docker -H ssh://<host> rm -f rask-deploy-lock`. The container listing used to route and to retire
is read again under the lock — never the one taken before the build.

**One app, one deploy at a time.** Two deploys of the *same* app (two CI runs, say) would pick the same new
colour, so each deploy and each `rask deploy rollback` also holds that app's own lock,
`rask-deploy-lock-<app>`, from before it moves the image tags until the old colour is retired. A second deploy
of the app says who holds it and waits — as long as a deploy may take (`"buildTimeout"` plus `"stopTimeout"`),
then it stops and prints the `rm -f` that frees it. Deploys of different apps never wait on each other's app
lock. The lock has no fixed lifetime: the deploy process holding it renews it every minute from the machine it
runs on — nothing on the box renews it — and it removes itself five minutes after the last renewal. A deploy that
fails, hits a deadline or is cancelled releases it on the way out; one that was killed outright (a cancelled CI
job) stops renewing it, and it is gone within five minutes.

**The check through the proxy.** `caddy reload` only proves the config parses. After it, the deploy asks
Caddy's admin API (`GET /config/`, from inside the proxy's network namespace) which upstream it runs for the
primary domain, and requires exactly the new colour (`<app>-<colour>:<port>`); then it fetches
`https://<domain><health path>` through the proxy by name, as a visitor's request arrives, and requires the
app to answer. Before the certificate is issued (DNS not pointed yet, or the ACME order still pending) the
TLS handshake cannot succeed, so the request goes one step in instead — the upstream, asked from the proxy's
network, must answer. Like every readiness wait (the container running, its `/health`, the reload) they are
asked at once and then every second, for up to 60 seconds — never a fixed pause before the first ask. Only then
is `Deployed.` printed; the old colour is retired after that line, finishing its running jobs within `stopTimeout`.

**What you see when it fails.** The deploy puts this app's file back as it was, reloads, removes the new
colour, and exits non-zero:

```
The proxy is not serving billing.example from billing-blue: its running config sends billing.example to billing-green:8080.
Put billing's routes back as they were — the previous version is still serving.
Removed billing-blue. The deploy failed; nothing that served before was changed.
```

If even putting the routes back fails, the new colour is **left running** (the proxy may still send
traffic to it) and the message names the file to check — deploy again once the cause is fixed.

**Moving an older box.** A box an older Rask deployed has one Caddyfile naming every app. The first deploy
of any app with this version moves it — under the lock, once: every other app gets its own file, routed
to the container that serves it *now* (the one the old Caddyfile names; with two colours of one app running
and neither named, the newest, with a warning), then the base Caddyfile is swapped for the import and
Caddy reloads. Nothing restarts and no app changes colour. If the reload or the check fails, the old
Caddyfile is put back. Global options you add above the `import` line are kept by later deploys. Every
machine that deploys to one box must use this version: an older `rask deploy` still rewrites the whole
Caddyfile, and the next new deploy moves the box again. The move writes a file only for an app that has none
yet; it never edits one that exists.

**Another app's file is never touched.** A deploy writes its own app's file and nothing else's — not even
when an app has no running container left (stopped by hand, or moved to a bare `--port`): its file stays,
and so do its names. A deploy that asks for a name another app's file still holds is refused before anything
starts, naming the file; if that app is gone for good, remove it:
`docker -H ssh://<host> exec rask-caddy rm /data/rask/sites/<app>.caddy`.

### The box's disk

Every deploy moves `<app>:current` to `<app>:previous` and loads (or builds) a new `:current`, so the image that
was `:previous` loses its last tag. It is left behind *dangling* — and on a box that builds, the build cache it
was made from stays with it. Nothing used to remove them: a box deploying two apps a few times a day filled a 368 GB disk.

**Once a deploy serves** — its health gate passed, and with `--domain` the check through the proxy too —
it cleans up, under the box's deploy lock (so never while another app's deploy is switching the proxy),
and says what it freed:

```bash
docker -H ssh://<host> image prune -f                          # dangling images only
docker -H ssh://<host> builder prune -af --reserved-space 20GB # build cache, least recently used first
```

```
Cleaning up old images and build cache on box…
  Reclaimed 1.2GB of old images and 14.6GB of build cache. Now 84.3 GB free of 395 GB on / (61.8 GB freed).
```

The last number is the disk's own (`df` before and after): with the containerd image store, `image prune`
counts only the image records it removes, not the layers it lets go.

`image prune` without `-a` removes only images no tag names and no container uses, so every app's `:current`,
`:latest` and `:previous` stay — `rask deploy rollback` always has its image. **Never run `image prune -a` on a
deploy box**: it deletes every `:previous`.

On `builder prune` it is the other way round: `-a` is **required, and safe**. `builder prune` acts on the build
cache only and never removes an image, tagged or not; without `-a` it skips every cache record an image shares,
which is nearly all of it. On a real box (BuildKit v0.34, containerd image store) `--keep-storage 20GB` alone left
221 GB, 199.7 GB of it shared, and `--filter until=72h` alone freed nothing; with `-a` the same cleanup freed
138.5 GB. The cache is trimmed to 20 GB, counting every record under `-a`, keeping what was used last — what the
next builds reuse — and BuildKit never removes cache a running build is using. A size bound rather than an age
filter, because an age filter does not bound a box that deploys often. (`--reserved-space` is what buildx v0.17+
calls `--keep-storage`; a docker client that doesn't know it is asked with the old name.) A deploy that fails
prunes nothing. If the lock stays busy for a minute the clean-up is skipped and the next deploy does it; a prune
that fails or stalls (each has four minutes, so both end inside the lock's ten-minute lease) is a warning, never
a failed deploy.

**Before it builds**, a deploy reads the free space where Docker keeps images (`docker info`'s root and
`/var/lib/containerd`, the tighter of the two) over SSH. Below 3 GiB it stops before anything moves — a full
disk also stops every app on the box from writing its database — and prints the two commands above; below
10 GiB (or a fifth of a smaller disk) it warns and goes on. `rask deploy status` shows the free space and what
`docker system df` says could be reclaimed (`--json`: a `disk` object with `mount`, `freeBytes`, `sizeBytes`,
`isLow`, `isTooLow`, `reclaimableImages` and `reclaimableBuildCache`).

**On demand**, `rask host clean` runs the same two prunes under the same lock — waiting while a deploy holds it,
and giving up after one lease — and says what it freed ([`rask host clean`](cli.md#rask-host-clean--give-the-box-its-disk-back)).
`rask deploy --no-prune` skips the clean-up for one deploy, say to keep a cache warm for the next few builds.

**The defaults are the app's to move**, in `.rask/deploy.json` (each absent until you write it; a deploy keeps
what you wrote):

```json
{
  "buildCacheKeep": "40GB",
  "minFreeDisk": "5GB",
  "warnFreeDisk": "20GB"
}
```

| Key | Default | What it does |
| --- | --- | --- |
| `buildCacheKeep` | `20GB` | The build cache the clean-up leaves — the `--reserved-space` it passes `docker builder prune`. |
| `minFreeDisk` | `3GiB` | Below this free, a deploy is refused before it builds. `0` turns the refusal off. |
| `warnFreeDisk` | 10 GiB, or a fifth of a smaller disk | Below this free, a deploy warns and goes on. Set, it replaces the fifth-of-the-disk rule; it must be at least `minFreeDisk`. |

Sizes are written the way docker reads `--reserved-space`: a number (decimals allowed) and an optional unit —
`B`, `KB`, `MB`, `GB`, `TB`, `PB` — where every unit is a power of 1024, with or without the `i` (`20GB` and
`20GiB` are the same 21,474,836,480 bytes), case and one space ignored. (The free-space lines the CLI prints
use docker's decimal display units, so `3GiB` reads there as `3.2 GB`.) A value that isn't a size — `"lots"`,
`"-3GB"` — or a `warnFreeDisk` below `minFreeDisk` stops `rask deploy` and `rask host clean` before they connect,
with a usage error (exit `2`) naming the key.

### Deploying from GitHub Actions

```bash
rask deploy --github-actions   # writes .github/workflows/deploy.yml and prints the secrets to add
```

The workflow runs the same `rask deploy` on main **once your CI has passed**: it triggers on `workflow_run` of
the repository's CI workflow (`ci.yml`, or the only other workflow that runs on push), for `main`, and its job
runs only for a successful run of a push — then checks out exactly the commit CI passed
(`github.event.workflow_run.head_sha`), not whatever `main` has moved on to. A repository with no CI workflow yet
gets a workflow that deploys every push to `main`, with a comment saying what to change once it has one. Manual
runs (`workflow_dispatch`) always work, and take an `action` input: `deploy` (the default) or `rollback`, which runs
`rask deploy rollback` with the deploy step's own flags — so keep every `--env` on that one `run:` line
(`rask deploy $RASK_ACTION --no-setup-host --env …`). The runner image is named (`ubuntu-26.04`) and the CLI it
installs is pinned to the version that wrote the file — installed with `dotnet tool update --global Rask.Cli
--allow-downgrade --version <pin>`, so a self-hosted runner that already holds a newer CLI moves to the pin (a
rollback to an older app's commit runs that commit's CLI); after you upgrade the CLI, your next `rask deploy` (or `rask deploy
--github-actions`) moves the pin up to it and says so — commit the change. It never moves the pin down, and it
changes nothing else in the file. One deploy of an app runs at a time (`concurrency`, never cancelled
half-way); different apps' pipelines deploy to the same box in parallel.

The image is built **on the runner** — GitHub's runners have Docker with buildx — for the box's platform, and
sent to the box compressed; the box never builds. Host, domain and port come from the committed
`.rask/deploy.json`, so only two secrets are needed. Give each repository a **deploy-only key** of its own —
the command prints these lines with your host and app filled in:

```bash
ssh-keygen -t ed25519 -N '' -C rask-deploy-shop -f ~/.ssh/rask-deploy-shop
ssh deploy@box.example.com "echo 'restrict,port-forwarding $(cat ~/.ssh/rask-deploy-shop.pub)' >> ~/.ssh/authorized_keys"
gh secret set RASK_SSH_PRIVATE_KEY < ~/.ssh/rask-deploy-shop
gh secret set RASK_SSH_KNOWN_HOSTS --body "$(ssh-keyscan box.example.com 2>/dev/null)"
```

`restrict` takes away everything a deploy doesn't use — a terminal, agent and X11 forwarding, the login's rc
file — and `port-forwarding` gives back the one thing it does: the forward of the host's Docker socket every
step goes over. The key logs in as the deploy user (the one `rask deploy --setup-host` made), so it can do what
a deploy does — that user is in the `docker` group, which on any Docker host is as good as root, so keep the
secret as you would a root key. Revoke it by deleting its line from `~/.ssh/authorized_keys` on the box; delete
the local copy once the secret is set. `RASK_SSH_KNOWN_HOSTS` pins the host's key, so the runner never trusts
an impostor.

Pass app secrets to the container by adding `--env "Key=${{ secrets.SOMETHING }}"` to the workflow's
deploy step. The generated workflow deploys with `--no-setup-host` on purpose: **set the box up once
from your own machine**, where you can see what's about to change — a host that isn't ready should fail
the job, not get reconfigured by CI.

> **App secrets** — passwords, API keys, SMTP logins — have their own page: **[Secrets](secrets.md)**.
> `.rask/deploy.json` records the *names* of the variables your app needs (never their values), and a
> deploy that doesn't supply one of them refuses rather than starting the app misconfigured.

### Caching the build's tools in CI

A Rask build runs a few native binaries it fetches itself — no Node, no global installs. Each is pinned,
**SHA-256-verified**, fetched once into a per-user cache and then reused **without touching the network**; a
first fetch that meets a release host answering 5xx or timing out is asked again (seven attempts, 90 seconds
of pauses) before it fails, and the failure names the cache path to seed.

| Tool | Fetched when | Cache (Linux · macOS) | Windows | Moved by |
|---|---|---|---|---|
| Tailwind CLI | every build of a Tailwind app | `~/.rask/tailwind` | `%LOCALAPPDATA%\rask\tailwind` | `RaskTailwindCacheRoot` |
| tsgo, esbuild | an app with scoped TypeScript | `~/.rask/typescript` | `%LOCALAPPDATA%\rask\typescript` | `RaskTypeScriptCacheRoot` |
| litestream | an app that references `Rask.SQLite.Litestream` itself ([details](sqlite.md#the-litestream-binary-is-fetched-for-you)) | `~/.rask/litestream` | `%USERPROFILE%\.rask\litestream` | `RaskLitestreamCacheRoot` |
| Chrome for Testing shell | an app that references `Rask.Pdf` | `~/.cache/rask` · `~/Library/Caches/Rask` | `%LOCALAPPDATA%\Rask\Cache` | `RaskPdfChromiumCache` |

A CI runner starts with an empty home, so without a cache every run is a first fetch — and a GitHub outage is
a red build. Keep the caches between runs; with GitHub Actions that is one step before the build:

```yaml
      - name: Cache Rask's build tools
        uses: actions/cache@v6
        with:
          path: |
            ~/.rask
            ~/.cache/rask
          # The pins move with the Rask package version, which lives in the project files.
          key: rask-tools-${{ runner.os }}-${{ runner.arch }}-${{ hashFiles('**/*.csproj', '**/Directory.Packages.props') }}
          restore-keys: |
            rask-tools-${{ runner.os }}-${{ runner.arch }}-
```

Every cache is keyed by version inside (`<root>/<version>/…`), so restoring an older one is safe: a new pin
is simply one more folder. A hit is trusted on the file being there (it was checked when it was fetched), so
save the cache only from your own builds — Actions already keeps a pull request from a fork out of it. Rask's
own CI does the same with one cache per tool, keyed on the files that pin it and saved from `main` only
(`.github/actions/setup` in the Rask repository).

The deploy workflow needs none of this: its image build keeps these tools (and the NuGet packages) in the
template Dockerfile's BuildKit cache mounts, and `rask deploy` carries those between runs itself — see
[The deploy's build cache](#the-deploys-build-cache).

### The deploy's build cache

A GitHub-hosted runner starts every job with an empty Docker. Without help, every deploy would download the NuGet
packages, the Tailwind CLI, tsgo and Rask.Pdf's Chrome shell again, pull and install the PDF browser's system
libraries again, and (for a WebAssembly app) install the `wasm-tools` workload again. So when `rask deploy` runs in
GitHub Actions (`GITHUB_ACTIONS=true`), it builds on a BuildKit of its own on the runner and keeps that build's cache
in `$RUNNER_TEMP/rask-build-cache/<app>`, which the generated workflow restores before the deploy and saves after it:

```yaml
      - name: Keep the build cache
        uses: actions/cache@v6
        with:
          path: ${{ runner.temp }}/rask-build-cache
          key: rask-build-${{ runner.os }}-${{ runner.arch }}-${{ hashFiles('**/*.csproj', '**/Directory.*.props', '**/global.json', '**/[Nn]u[Gg]et.[Cc]onfig', '**/Dockerfile') }}
          restore-keys: |
            rask-build-${{ runner.os }}-${{ runner.arch }}-
```

The cache has two halves, because BuildKit exports only one of them:

- **Layers** — `--cache-to type=local,mode=max`, every stage's layers (the `apt-get`, the workload install, the
  restore). A build reads the last one (`--cache-from`) and writes a fresh one, so it never grows past one build.
- **Cache mounts** — what a `RUN --mount=type=cache` holds is in no layer, and that is exactly where the
  Dockerfile keeps its downloads. `rask deploy` reads every cache mount id from your Dockerfile, copies the
  mounts out after the build (one folder per id) and back into the next runner's builder before its build.

So the Dockerfile stays as it is — a build on your machine still reuses its mounts across csproj edits — and a
second deploy downloads only what changed. The image is loaded into the runner's Docker (`--load`) and sent to the
box exactly as before.

What it saves is downloads and the layers before your sources, never the compile: `COPY . .` changes with every
commit, so `dotnet publish` runs in full on every deploy. And reading the cache back has a cost of its own — the
`actions/cache` restore, copying the mounts into the fresh builder, and importing the SDK image's layers under a
cached restore step (BuildKit keeps them in the layer cache, and reads them back no faster than a runner pulls
them from MCR). So the gain is what the build downloads or installs, not what it compiles. Measured on GitHub's
runners:

| App | First deploy's image build | The next one's |
| --- | --- | --- |
| Scaffolded server app with Rask.Pdf (Chrome shell, its `apt-get` layer) | 124–136 s | 74 s |
| A larger app without Rask.Pdf, a 64 s `dotnet publish` | 147 s | 129 s |

A hand-written Dockerfile keeps only what it mounts: a download outside a `RUN --mount=type=cache` lives in a layer
after your sources, so every deploy fetches it again. `rask deploy` says so in one line — `Not kept between deploys:
tsgo (/root/.rask/typescript)` — for NuGet's packages, the Tailwind CLI and tsgo; mount each on the publish step as
the template Dockerfile does (`--mount=type=cache,id=rask-typescript,target=/root/.rask/typescript`).

The key is everything that decides what the build downloads, so an entry is saved once and reused until a project
file, a package version or the Dockerfile changes; a new key starts from the newest older entry (`restore-keys`),
so even then only the change is downloaded. `rask deploy` fingerprints the same files (the Dockerfile and the
restore inputs in the build context) and keeps the fingerprint in the cache: a deploy whose cache was saved for
these same files reads it and writes nothing back — the workflow would not save it again anyway — which spares it
the half minute exporting the layers and copying the mounts out would take. Each repository has 10 GB of Actions
cache, and GitHub evicts an entry no run has used for 7 days (and the least recently used ones beyond the limit):
one app's entry is one build's cache — about 1.2 GB compressed for a scaffolded server app with Rask.Pdf (0.9 GB of
layers, 0.75 GB of NuGet packages, Tailwind and the Chrome shell). Each app keeps its own folder, so two apps
deployed from one repository never overwrite each other's. No token is handed to the build: the cache moves as
files through `actions/cache`, as any cache step does.

Nothing here can fail a deploy. A runner that cannot start a BuildKit container, a mount that cannot be copied in
or out, a cache that cannot be written — each is one line saying so, and the build is the plain one. An older
`deploy.yml` without the cache step still deploys; its runner just starts every time with nothing to reuse, so
delete it and run `rask deploy --github-actions` again to rewrite it.

## Release names and `/version`

Every `rask deploy` names its release by the UTC moment it starts, `vYY.MM.DD.HH.mm.ss` — `v26.11.11.13.12.02` —
and passes it to the container as `Rask__Version` (configuration key `Rask:Version`). The image carries it too, as
the label `rask.release`, so a `rask deploy rollback` (or the automatic one of a `--port` deploy) tells the restored
container its own, older name. Name a release yourself with `--env Rask:Version=<name>` (a git SHA, a tag); a
deploy that names none goes back to the moment. The key is never recorded in `.rask/deploy.json`'s required
variables, since every deploy names its own.

Map the endpoint that answers it, outside any `/api` group — an app that filters its API to known callers would
otherwise answer the deploy's probe with a `404`:

```csharp
app.MapEndpoints(e => e.MapRaskVersion());   // GET /version → {"version":"v26.11.11.13.12.02"}
```

`MapRaskVersion()` answers the first of: the configured `Rask:Version`; a `version.json` beside the app
(`AppContext.BaseDirectory`, written by a pipeline that names releases itself — the same shape the endpoint
answers, `{"version":"2026.11.11-build.42"}`; any other shape is ignored); the app's informational version
(MinVer's, from the git tag). It is anonymous and `Cache-Control: no-store`.

`/version` also makes a good **health path**: it answers without a database, a sign-in or a session, so
`rask deploy --health-path /version` gates the swap on the new container serving at all, and the response says
which release did.

## Migrations as a one-off step

A `RaskApp` applies its pending migrations as it starts, so most deploys need nothing else. A cutover that should
migrate **before** the new release serves — a long rewrite, several instances, a database the old release must stop
writing first — runs the published app as a one-off instead:

```bash
docker run --rm --env-file app.env my-app:v26.11.27 dotnet App.dll rask db migrate
```

`rask db migrate` builds the app's host and never starts it: no port is bound, no job, outbox or mail worker runs. It
applies every pending migration — Rask's own steps in them included, such as the [rewrite of a moment column to
UTC](data.md#dates-and-moments-what-each-database-keeps) — then the migrations' [data steps](data-writes.md#moving-data-in-c-with-bdata),
in the app's own zone and configuration, and exits:

| Exit code | Meaning |
|---|---|
| `0` | the database is up to date |
| `1` | a migration or a data step failed; the reason is on standard error. Each migration is its own transaction, so the database is at the last one that applied, and a run after the fix picks up there |
| `2` | the command line was wrong, or the app has the Data battery off |

A cutover is then: stop the old release (or put it in maintenance), run the one-off, check its exit code, start the new
release — whose own start finds nothing pending. With `c.MigrateOnStart = false` the one-off is the only way the
schema moves, which is what a release pipeline that migrates as a step of its own wants.

## Backups

Two different questions, two answers. **"Let me look at what production has"**, or "that migration was a
mistake, put last night's file back" — that is [`rask db backup` / `rask db restore`](cli.md#backup-and-restore):

```bash
rask db backup --remote                 # a consistent copy of the deployed database, pulled down
rask db restore last-good.db --remote   # stops the app (finishing its jobs), replaces it, starts it again
```

**"The server is gone"** is the rest of this section. `rask deploy` mounts a named volume so the database survives redeploys — but a volume is still **one copy
on one disk**. An app scaffolded by `rask new` is already wired for [Litestream](sqlite.md#continuous-backup-with-litestream),
which streams the write-ahead log to object storage; it stays inert until you point it somewhere:

```bash
rask deploy --env "Rask:Litestream:ReplicaUrl=s3://your-bucket/app" \
            --env "AWS_ACCESS_KEY_ID=…" --env "AWS_SECRET_ACCESS_KEY=…"
```

With that set, a fresh box restores the database from the replica on startup — which is what makes "one
server" a reasonable place to keep your only copy. Until it is, every deploy says so:

```
! No Litestream replica configured — this app's database exists only on this box's disk.
```

The replica URL is remembered by name like any other variable, so once set, a later deploy that forgets it
[fails rather than silently dropping it](secrets.md).

**On SQL Server** the app backs itself up instead: `Rask:Backups` schedules a full backup a day and the log every 15
minutes, sent off the box with a create-only SAS and a heartbeat, and `rask db backup|backups|restore [--at]|verify-backup
--remote` run inside the deployed app. And when a deploy brings migrations, it first takes a `pre-deploy` backup and
**rehearses** them on a throwaway copy of the database, migrating the real one only once they passed there. The server's
backup directory is mounted into the app with `"volumes"` in `.rask/deploy.json`. **On PostgreSQL** the box backs the
server up: `rask db backup --remote --setup --yes` turns the server's WAL archiving on and installs a cron schedule (a base
backup and a dump of each database nightly, the WAL sent every 5 minutes), and `rask db backup|backups|restore [--at]|
verify-backup --remote` run the CLI's own script on the box. A deploy that brings migrations protects them the same way
there: the box takes a checked `pre-deploy` dump, then the migrations are rehearsed on a fresh copy beside the database. A
box not set up for backups yet stops such a deploy, as a backup that fails does. See [Database backups](database-backups.md).

## What `rask deploy` sets on the container

Beyond your own `--env` values, every deployed container gets the settings below. Any of the environment
variables you set yourself — through `--env` or `--env-file`, spelled with `__` or `:`, in any case — replaces the
default: the default is then not passed at all, so your value wins however it reaches the container. The
`/data` volume stays mounted either way.



| Setting | Why |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT=Production` | Selects `appsettings.Production.json` and turns off the developer exception page. Your own `--env` wins if you set it. |
| `ASPNETCORE_SHUTDOWNTIMEOUTSECONDS=<stopTimeout − 5>` | The app's own shutdown budget (`HostOptions.ShutdownTimeout`), cut from the same `"stopTimeout"` the deploy waits for, so the app gives up before the `SIGKILL`. See [the shutdown ladder](#the-shutdown-ladder). |
| `Rask__ConnectionStrings__App=Data Source=/data/app.db` | Points the app at the mounted volume, so the database survives container replacement. Set your own (a SQL Server or PostgreSQL connection string) and it replaces this one. |
| `Rask__ConnectionStrings__Logs=Data Source=/data/logs.db` | Same volume, for [`Rask.Logging`](logging.md)'s own file. Ignored by an app that doesn't use it. |
| `Rask__Auth__PublicOrigin=https://<domain>` (with `--domain`; the first one when there are several) | Where confirm and reset emails point. Outside Development the app never takes it from a request's `Host` header, so without it those emails are not sent. On a bare `--port` deploy pass it yourself: `--env Rask:Auth:PublicOrigin=http://your-host:8080`. |
| `Rask__Version=v<yy.MM.dd.HH.mm.ss>` | The release name — the UTC moment the deploy started — which `MapRaskVersion()` answers on `/version`. A rollback restores the old image's own name. Your own `--env Rask:Version=…` replaces it. See [Release names](#release-names-and-version). |
| `--log-opt max-size=10m --log-opt max-file=3` | Docker's `json-file` logs are unbounded by default; on a one-box deploy a chatty app filling the disk takes down every other app sharing it. |
| `--security-opt no-new-privileges` | A compromised process can't gain rights through setuid binaries. Nothing a Rask app does needs to escalate. |
| `--restart unless-stopped` | The app comes back after a reboot or a daemon restart. |

> **Upgrade the `rask` CLI and the packages together.** Those two connection strings moved under `Rask`
> (they were `ConnectionStrings__App` and `ConnectionStrings__Logs`). A current CLI deploying an app on older
> packages sets names the app does not read, and an older CLI deploying a current app does the same the other
> way round — either way the database lands inside the container, and the next deploy deletes it. See
> [migrating from the old keys](configuration.md#raskapps-development-defaults).

The scaffolded app is set up to match. With `--domain` the deploy sets `Rask__BehindProxy=true`, so the app (`RaskApp`, or a host wired by hand with
`AddRask()`) honours forwarded headers from Caddy's container (`Request.Scheme` and the client IP are the visitor's, not the proxy's); a port-mode
container is reached directly and leaves them untrusted. It also reports live-session capacity and readiness on `/health` (so a host
that is refusing sessions with `503` — because it is full, or because it is draining — says so rather than
answering a bare "up"), and gives itself the shutdown budget the deploy names.

Within that budget the app closes admission, tells connected browsers it is going away, lets in-flight
HTTP requests and event handlers finish, closes each WebSocket with a proper `1001` handshake, finishes the
jobs it is running, and checkpoints SQLite.

### The shutdown ladder

One number decides it: the app's **stop budget**, `"stopTimeout"` in `.rask/deploy.json` — `"30m"`,
`"90s"`, `"1h30m"`, between 10s and 24h — or its `"waitForWork"` when that is longer: an app that says its
uninterruptible work may run 40 minutes gets a 40-minute stop, printed as such (`waited 1m of 40m`), and the app's own
budget follows. The first deploy writes the default `"stopTimeout"` there, so it is in plain sight:

```json
{
  "host": "deploy@box.example.com",
  "domain": "app.example.com",
  "stopTimeout": "30m"
}
```

Every rung is derived from it, so the deploy's wait and the app's own budget cannot drift apart. Hosted
services stop **concurrently**, so each pillar's own grace overlaps the others instead of queueing behind them:

| Rung | Budget | Set by |
| --- | --- | --- |
| `docker stop -t` before `SIGKILL` — the deploy waits this long | the longer of `stopTimeout` (30m) and `waitForWork` (30m) | `rask deploy`, from `.rask/deploy.json` |
| App `HostOptions.ShutdownTimeout` | that budget − 5s | `rask deploy`, as `ASPNETCORE_SHUTDOWNTIMEOUTSECONDS`; 15s when nothing names one (`AddRask`) |
| In-flight job | until the app's budget ends; **no new job is claimed** | `JobsOptions.ShutdownGracePeriod` (default `Timeout.InfiniteTimeSpan`) |
| In-flight [`[Uninterruptible]`](jobs.md#uninterruptible-work-in-a-call-uninterruptible) call | until the app's budget ends; the live-session drain starts after it | the method's `[Uninterruptible]` |
| Live-session drain | 5s | `RaskServerOptions.ShutdownDrainTimeout` |
| Litestream final WAL flush | 10s | `LitestreamOptions.ShutdownGracePeriod` |
| In-flight email send | 10s | `MailOptions.ShutdownGracePeriod` |
| In-flight outbox message | 5s | `OutboxOptions.ShutdownGracePeriod` |

**What a deploy does with it, step by step:**

1. The new container starts, passes its health check, and the proxy is switched to it under the box's lock.
   From here every request goes to the new container.
2. The box's lock is released — other apps' deploys never wait out this app's drain — and, after a 2s pause
   for the proxy's pooled connections, the old container gets `docker stop -t <stopTimeout>`: a `SIGTERM`.
3. The old container claims **no new job**, not even the next one of a batch it already holds. The job it is
   running keeps a live cancellation token, and its lease keeps being renewed, so the new container — already
   polling the same queue — never starts it a second time. Live sessions, HTTP, email, outbox and Litestream
   drain within their own rungs, as before.
4. While it waits the deploy says what for, every 30 seconds, from the line the app logs:

   ```
   Stopping app-blue: it claims no new job and finishes the jobs and uninterruptible calls it is running (up to 30m)…
     app-blue is finishing 1 job: AtPump (3m12s) — waited 3m20s of 30m
   ```

   The old container exits the moment its last job is done — the budget is a ceiling, not a sleep — and is
   removed.
5. If the budget runs out first, the app cancels the job's token 5 seconds before the end; whatever is still
   running when `docker stop` sends `SIGKILL` is cut, and the deploy says so in red, naming the job it was
   finishing. A cut job runs again from the start on the new container, under its usual retry rules (a
   redeploy does not count a failed attempt).

**The deploy holds the app's own lock through the wait**, so a second deploy of the same app waits — saying
which deploy it waits for — until the old container is gone; it gives up after 45 minutes plus the stop
budget, and names the lock to free if no deploy is running.

**A bare `--port` deploy keeps a short stop.** There is no proxy to switch, so the old container holds the port
until it exits, and a long drain would be a long outage. It is stopped within **20s** whatever `"stopTimeout"`
says (the app is handed 15s of it), and the deploy warns that a job it is still running is cut there and runs again
on the new container. Use `--domain` for an app whose jobs must be waited for.

**`rask db restore --remote` stops the app the same way** — within the same budget, saying what it waits for, and
saying loudly if it had to kill it — before it replaces the database, and starts it again after.

> **An app with no long jobs pays nothing** — its old container exits in seconds. An app whose job can run
> longer than 30 minutes raises `"stopTimeout"` (or `"waitForWork"`, for uninterruptible work); one that would rather cut its jobs short sets
> `JobsOptions.ShutdownGracePeriod` (see [jobs](jobs.md#shutdown)) or a smaller `"stopTimeout"`.

> **`ServicesStopConcurrently` is load-bearing, not a micro-optimisation.** Stopped one at a time — the
> .NET default — those inner graces *sum*, so whichever hosted service stops last gets none of its grace at
> all, decided by the order of your `AddRaskX` calls in `Program.cs`. Stopped concurrently they overlap.
> `AddRask` sets it alongside the timeout for exactly this reason.

`AddRask` keeps a budget the configuration names (`ASPNETCORE_SHUTDOWNTIMEOUTSECONDS` or the
`shutdownTimeoutSeconds` key) and only falls back to 15s when nothing does. To choose your own in code,
configure `HostOptions` **after** `AddRask`:

```csharp
builder.AddRask();
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = 45.Seconds);
```

These are budgets, not guarantees. Work that outlives its rung is cancelled: live sessions are aborted
(`rask.shutdown.sessions.abandoned`), and a job, outbox message or email is re-run from the top on the next
boot without counting a failed attempt (`rask.{jobs,outbox,mail}.interrupted`). Both are logged as warnings,
so a budget that is too short for your app says so rather than silently degrading.

One honest caveat of stopping concurrently: Litestream stops alongside a job that is still writing, so the
rows such a job writes after Litestream's final flush are replicated by the **new** container's replicator,
which shares the same volume and database file, rather than by the old one. The exposure is narrow: the
Docker volume survives redeploys, and Litestream only matters for losing the machine itself.

### Your users stay signed in across a deploy

The same volume holds the **Data Protection key ring**, at `/data/keys`. This matters more than it looks.
Those keys sign the auth cookie, and the default ring is written inside the container — so a deploy, which
replaces the container, would mint a fresh ring and invalidate every cookie already issued. Every signed-in
user would be silently signed out by every deploy, with nothing in the logs to say why.

**`AddRask` does this for you**, and there is nothing to write. When `/data` exists — which is exactly when
`rask deploy` has mounted the volume — the key ring is persisted to `/data/keys` and the application
discriminator is pinned to the application name. Both halves are load-bearing: the default discriminator is
derived from the content root, which differs between the build and runtime images, so a persisted ring alone
would still fail to unprotect.

On a plain `dotnet run` there is no `/data`, so Rask declines to choose and ASP.NET's per-user development
ring applies exactly as before. Two knobs, both rarely needed:

| Setting | Effect |
| --- | --- |
| `Rask:DataProtection:KeyPath` | Put the ring somewhere other than `/data/keys`. |
| `Rask:DataProtection:KeyPath` = `""` | Opt out entirely, and manage the ring yourself. |

To take it over completely, configure Data Protection **after** `AddRask` — options setups run in
registration order, so yours is the last writer and wins:

```csharp
builder.AddRask();
builder.Services.AddDataProtection()
    .PersistKeysToAzureBlobStorage(/* … */)
    .SetApplicationName("my-app");
```

If you're carrying an app that predates this and wrote the block by hand, you can delete it. An app that
never had it will sign everyone out once, when the persisted ring first replaces the ephemeral one, and
never again.

### The log store

[`Rask.Logging`](logging.md) keeps its own SQLite file rather than mapping onto your `DbContext`, so it needs
its own pointer onto the volume — which is what `Rask__ConnectionStrings__Logs` above is. Without it the log would
land in the container's writable layer and be destroyed by the very restart it exists to survive.

Two consequences worth knowing before an incident rather than during one:

- **It is not backed up.** `rask db backup` and Litestream cover `app.db`. `logs.db` is deliberately outside
  that — logs are expendable and high-churn, and including them would make every snapshot and every WAL
  replication more expensive. Copy the file yourself if you need it archived.
- **It shares the volume's disk.** Retention bounds it by age *and* row count (30 days / 100,000 entries by
  default), so it cannot grow without limit — but on a small box, size the volume with both databases in
  mind, and watch `rask.logs.dropped` to know whether the store is keeping up.

### Uploaded files

[`Rask.Storage`](file-storage.md) needs no variable from `rask deploy`: by default it keeps the files in the app's
own database, so they live and are backed up wherever the database is — `app.db` on the volume, or the database
server. Anything else is configuration, passed with `--env` like any other variable, and the secrets among it are
[remembered by name](secrets.md):

| Variable | Effect |
| --- | --- |
| `Rask__Storage__Provider` | `Database` (the default), `Disk`, `S3` or `Azure`. |
| `Rask__Storage__MaxFileSize` | The largest file accepted, in bytes (default 52428800, 50 MB). |
| `Rask__Storage__PublicBaseUrl` | An absolute `https` URL — a CDN or a public bucket domain — that public file links are built on. Unset, the app serves them itself. |
| `Rask__Storage__Prefix` | A key prefix, so one bucket can hold several apps or environments (`shop-prod/`). |
| `Rask__Storage__Disk__Root` | Where the disk provider writes; `/data/files` on the volume by default. |
| `Rask__Storage__S3__ServiceUrl`, `__Bucket`, `__Region`, `__AccessKeyId`, `__SecretAccessKey`, `__SessionToken`, `__UsePathStyle` | An S3-compatible store: AWS S3, Cloudflare R2, Backblaze B2, MinIO, DigitalOcean Spaces, or Google Cloud Storage with HMAC keys. |
| `Rask__Storage__Azure__ConnectionString`, `__Container` | Azure Blob Storage. |

```bash
rask deploy --env Rask:Storage:Provider=S3 \
            --env Rask:Storage:S3:ServiceUrl=https://<account-id>.r2.cloudflarestorage.com \
            --env Rask:Storage:S3:Bucket=shop-files --env Rask:Storage:S3:Region=auto \
            --env Rask:Storage:S3:AccessKeyId=… --env Rask:Storage:S3:SecretAccessKey=…
```

With `Rask__Storage__Provider=Disk` the files go to `/data/files` on the volume, so they survive a redeploy, and the
same two cautions as the log store apply, the first sharper here:

- **Only `rask db backup` takes them.** `rask db backup --remote` archives `/data/files` beside the database copy
  and `rask db restore --remote` puts both back, stopping the app while it does. Litestream and snapshots cover
  `app.db` alone, and the files' rows *are* in `app.db`, so a database recovered that way comes back pointing at
  uploads that no longer exist — the app logs a warning naming them. A custom `Rask__Storage__Disk__Root` outside
  `/data/files` is not archived.
- **They share the volume's disk.** `MaxFileSize` bounds one file, not the total, so size the volume for the
  uploads you expect alongside both databases.

## Scaffolding a Dockerfile

Every template drops a production-ready multi-stage `Dockerfile` (+ `.dockerignore`) into the generated
project:

```bash
rask new MyApp                                   # Kestrel app → aspnet:11.0 runtime image
rask new MyApp --template wasm                   # static WASM bundle → nginx:alpine
```

`--no-docker` leaves the container files out.

The Dockerfile references your project by name (the template renames `Company.RaskServer.dll` to
`MyApp.dll` when it scaffolds), so `docker build` works with no edits.

**Build cache.** The build stage keeps NuGet's packages, the Tailwind CLI and
[Rask.Pdf's browser](pdf.md#the-browser) in BuildKit cache mounts, and the runtime stage copies the app last, so a
redeploy after a code edit downloads and installs none of them again. That needs a builder with
cache mounts — Docker 23+ with the buildx plugin (Docker Desktop and get.docker.com install it; Homebrew's
`docker` needs `brew install docker-buildx`), or Podman 4+; a docker CLI without buildx, talking to a Docker
daemon, fails on `RUN --mount`. `docker builder prune` empties the cache.

## Server app (`--template server`)

A server-side Rask app is a Kestrel web server. The scaffolded Dockerfile builds on the .NET SDK
image and runs on `mcr.microsoft.com/dotnet/aspnet:11.0`, which already runs as a **non-root** user
and listens on **port 8080** (`ASPNETCORE_HTTP_PORTS=8080`).

```bash
docker build -t myapp .
docker run --rm -p 8080:8080 myapp
# open http://localhost:8080
```

**HTTPS behind a proxy.** The app calls `UseHttpsRedirection()`. Inside the container no HTTPS port
is configured, so the redirect **no-ops** — terminate TLS at your reverse proxy / ingress and forward
plain HTTP to `8080`. Rask renders and events flow over a WebSocket, so make sure your proxy forwards
the `Upgrade`/`Connection` headers (most do by default; for nginx set `proxy_set_header Upgrade` +
`Connection "upgrade"` and HTTP/1.1). A browser that cannot get a socket through
[falls back to plain HTTP](render-modes.md#when-websockets-are-blocked) on its own, over a long-lived
`GET /_rask/stream/{session}`. nginx needs nothing for it — it honours the `X-Accel-Buffering: no` header Rask
sends, and the 15-second heartbeat stays inside its default 60-second `proxy_read_timeout` — but a proxy that
ignores both must not buffer that path, and must not compress `text/event-stream`. Serve over HTTP/2 where you
can: a tab on the fallback holds one of HTTP/1.1's six connections per origin. To host under a sub-path, pass `app.MapRask<App>(pathBase:
"/myapp")` and route `/myapp/*` to the container; the page tells the browser runtime the prefix on its own
`<script>` tag, so no `<base href>` is needed ([details](routing.md#moving-an-existing-app-onto-rask-a-page-at-a-time)).

**Caching in front of the app.** Every page is `Cache-Control: no-store, no-cache, must-revalidate,
private`, because every page is [live](render-modes.md) and its document carries a session id that
belongs to one visit. A cache or CDN in front must not store pages; it can still cache the
content-addressed `/_rask/a/*` assets and `wwwroot` files, which are served with their own cache headers.
Public content that should be cached belongs somewhere that renders without a session — a
[prerendered WebAssembly site](prerendering.md), or a plain ASP.NET endpoint.

Several instances behind a load balancer need **sticky sessions**: a page's state lives in the memory of the
instance that rendered it, and its connection must reach that same instance — the socket, or on the HTTP
fallback the stream and every `POST` beside it.

## A client-plus-host solution

**No template scaffolds this shape.** What `rask dev` and `rask deploy` still do is *recognise* it, so a
solution built by hand keeps working. Three projects in one solution: `MyApp.Client` (the browser-WASM SPA),
`MyApp.Server` (the ASP.NET host that serves it), and `MyApp.Shared` (a class library both reference).

There is **no scaffolded Dockerfile for it**, because there is no scaffold. If you maintain such a
solution you own its Dockerfile; it needs the `wasm-tools` workload installed before publishing (the
Server host bakes in the browser client), and it runs `MyApp.Server` on the aspnet runtime image —
same port and TLS story as the server app above.

## Serving a WebAssembly app

A browser app whose `Program.cs` sits in `Client/`, inside the server's own project, is built into the server's
bundle, and the server's whole `Program.cs` is:

```csharp
RaskApp.Create(args).Serve();
```

`Serve()` is `Run<App>()` without a server-rendered root: every battery, the app's API endpoints,
the operator console at `/_rask`, and `MapRaskSpa()` last, answering every
other path. Every battery is always on, and configured as on any `RaskApp` —
`var app = RaskApp.Create(args); app.Configure(c => c.Mail.Configure(o => o.FromName = "Shop")); app.Serve();`. The PWA belongs to the
browser app (`host.UsePwa` in `Client/Program.cs`), so the server maps no manifest or service worker of its
own: a route for `rask-sw.js` would answer before the bundle's file.

`dotnet publish` copies the client's bundle into the host's `wwwroot`, where `MapRaskSpa` (from
`Rask.Spa.Hosting`) finds it with no arguments and applies what a Rask WebAssembly publish guarantees:

| Path | Cached for ever | A missing file |
|---|---|---|
| `/_rask/a/*` — scoped CSS and JavaScript, named by content hash | always | 404 |
| `/_framework/*` — the runtime and your assemblies | only when the SDK fingerprinted the name | 404 |
| anything else in `wwwroot` | never — it revalidates | the index document |

`index.html` is never cached, a request whose `Accept` asks for something other than HTML gets a 404
rather than the index document, and a precompressed `.br` or `.gz` sibling is served when the client
accepts it. Runtime files are served with `application/wasm` and `application/octet-stream`, and
`AddRaskSpaHost()` compresses both.

By hand — a host that is not a `RaskApp`, or a client in a project of its own — reference the client
project and map the API **before** the fallback, or the fallback answers the API call with HTML:

```xml
<ProjectReference Include="..\Shop.Client\Shop.Client.csproj"
                  ReferenceOutputAssembly="false"
                  SkipGetTargetFrameworkProperties="true"/>
```

```csharp
builder.Services.AddRaskSpaHost();

var app = builder.Build();
app.MapControllers();   // your API first
app.MapRaskSpa();
```

A host serves one client. `Rask:Spa:ImmutablePathPrefixes` adds cache-forever prefixes; the
`ExcludeFromFallback` and `OnPrepareResponse` delegates are set in code, on `MapRaskSpa(configure: …)`.
`rask dev` serves the client's build output rather than its publish, because a trimmed bundle turns hot
reload off in the browser.

## Standalone WASM SPA (`--template wasm`)

A standalone Rask SPA has **no ASP.NET host** — `dotnet publish` emits a static bundle "to serve from
any static-file host." The scaffolded Dockerfile publishes the bundle on the .NET SDK image, then
copies it into a tiny `nginx:alpine` image with a bundled `nginx.conf`:

```bash
docker build -t myapp .
docker run --rm -p 8080:8080 myapp
# open http://localhost:8080
```

The `nginx.conf` does four things that matter for a Rask WASM bundle:

- **Listens on `8080`, and serves `/health`** — the same container port and readiness endpoint as the
  server template and a client-plus-host solution, so [`rask deploy`](cli.md#rask-deploy--ship-to-a-single-host-over-ssh)
  can health-gate and proxy a static bundle exactly like any other Rask app.
- **SPA fallback** — `try_files $uri $uri/ /index.html;` so client-side routes resolve.
- **`application/wasm` MIME** — the browser refuses to streaming-compile the Mono runtime `.wasm`
  under any other type.
- **`gzip_static on;`** — serves the `*.gz` siblings the publish step bakes next to each asset. (Rask
  also bakes `*.br`, but the stock `nginx:alpine` has no brotli module; gzip is universally accepted,
  so this alone keeps transfers small. Swap in an nginx image with `ngx_brotli` and add
  `brotli_static on;` if you want brotli.)

Because it's just static files, you can equally serve the `wwwroot` publish output from any CDN or
object-storage static host instead of a container. For GitHub Pages / sub-path hosting, publish with
`/p:RaskPathBase=/my-repo` — see [Mobile & PWA → Deploying](pwa.md#deploying-github-pages--sub-paths).

### When the app doesn't start

A misconfigured static host is the commonest way a WASM bundle fails, and the symptom used to be the
worst possible one: the splash screen, spinning, for ever. Nothing in the console, nothing on the page.
A 404 on `_framework`, the wrong MIME type, and a genuinely slow connection all looked identical.

They no longer do. **A Rask app that cannot start replaces its splash screen with what went wrong** —
which step failed, and the exception, verbatim:

> **This app failed to start.**
> The .NET runtime could not be loaded. Check that the `_framework` assets are being served, with the
> correct `application/wasm` content type.

The full error is in the browser console too. The three failures worth recognising:

| What it says | What it usually means |
| --- | --- |
| The .NET runtime could not be loaded | `_framework` is 404ing, or `.wasm` is served as `application/octet-stream`. Check the two `nginx.conf` items above. |
| The Rask browser module could not be loaded | `rask.wasm.js` did not reach the client — usually a sub-path deploy without `/p:RaskPathBase`. |
| The app finished starting but never rendered | The app booted and returned without painting. Check that `Program.cs` **awaits** `host.Run<App>()`. |

The failure panel appears only before the app has mounted. Once it has, an uncaught error is handled by
the [root error boundary](lifecycle.md) instead, so a working page is never replaced by this one.
