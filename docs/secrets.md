# Secrets

Every app needs values it can't commit — a database password, an SMTP login, an API key. This page is the
whole story for a Rask app: where they live, how they reach the server, and what Rask deliberately does
*not* do with them.

> **The short version.** Put them in a `.env.production` file that git ignores, deploy with
> `rask deploy --env-file .env.production`, and read them through `IConfiguration`. Rask remembers the
> *names* of the variables your app needs and refuses to deploy without them.

> **A secret the app stores** — a partner's API key a user types in, kept on a row — is a different thing: declare it
> `record PartnerKey(string Value) : Secret` and hold it on the aggregate: it is stored encrypted with the host's key
> ring, never shown and never sent to a browser. See [Secrets the app stores](#secrets-the-app-stores) and
> [Passwords and secrets in the data model](domain.md#passwords-and-secrets-password-and-secret).

## Reading a secret in your app

Secrets arrive as environment variables, which ASP.NET Core's configuration system already reads. Nothing
Rask-specific is involved:

```csharp
// A nested key uses a double underscore in the variable name:
//   Stripe__ApiKey  →  Configuration["Stripe:ApiKey"]
var stripeKey = builder.Configuration["Stripe:ApiKey"];
```

Environment variables override anything in `appsettings.json`, which is why the same key can hold a
harmless default in the committed file and the real value in production.

Rask's own settings need no reading at all. Every one lives under `Rask` and is read by the registration
that owns it, so `Rask__Auth__BearerSigningKey` in the environment reaches `AuthOptions.BearerSigningKey`
with no code — see [Configuration](configuration.md#every-section) for every section.

## Getting them onto the server

```bash
rask deploy --env "Rask:Mail:Smtp:Password=…" --env "Stripe__ApiKey=…"   # one-offs
rask deploy --env-file .env.production                          # a file of KEY=VALUE lines
```

`--env-file` takes the format you'd expect — `KEY=VALUE` per line, `#` comments and blank lines ignored.
**Add it to `.gitignore`.** Rask reads it on *your* machine and hands the values to Docker over the SSH
connection; the file itself never leaves your laptop.

Values are passed to `docker run` through a file rather than as `-e KEY=VALUE` arguments, so they don't
appear in your machine's process table where any other local user could read them with `ps`.

## Rask remembers the names, never the values

`.rask/deploy.json` is **committed** — it's how CI knows which host to deploy to — so no secret value is
ever written to it. What *is* recorded is the list of variable names the app was last deployed with:

```jsonc
{
  "host": "deploy@box.example.com",
  "domain": "app.example.com",
  "envKeys": ["Rask__Mail__Smtp__Password", "Stripe__ApiKey"]   // names only
}
```

That exists to prevent one specific, nasty failure. Without it, a bare `rask deploy` — or the CI workflow,
which passes no `--env` of its own — would start your app *without* its database password. The app boots,
answers its health check, takes traffic, and is quietly misconfigured. So a deploy that doesn't supply a
remembered variable **fails**:

```
This app was last deployed with Rask__Mail__Smtp__Password, which isn't set now.

Deploying without it would start the app misconfigured, so this is a refusal rather than a warning.
  • pass it again:      rask deploy --env Rask:Mail:Smtp:Password=…
  • or from a file:     rask deploy --env-file .env.production
  • deploying from CI?  add it to the deploy step in .github/workflows/deploy.yml
  • no longer needed?   remove it from "envKeys" in .rask/deploy.json
```

## Deploying from CI

`rask deploy --github-actions` writes a workflow that needs two repository secrets of its own (an SSH key
and the host's fingerprint). Your **app's** secrets are separate — add them to the deploy step:

```yaml
- name: Deploy
  env:
    SMTP_PASSWORD: ${{ secrets.SMTP_PASSWORD }}
  run: rask deploy --no-setup-host --env "Rask:Mail:Smtp:Password=$SMTP_PASSWORD"
```

If that job starts failing after you deploy a new variable from your own machine, that's the check above
doing its job: add the same `--env` to the workflow.

## What Rask doesn't do

Being explicit, because "secret management" means a lot of different things:

- **No secret store.** Values live in your `.env.production` (or your CI's secret store) and become plain
  environment variables on the container. There's no vault, no encryption at rest, and no rotation.
- **No protection from anyone with Docker access on the box.** `docker inspect` shows a container's
  environment. Anyone in the host's `docker` group is effectively root there anyway — which is why
  [`rask deploy`](deployment.md) creates a dedicated deploy login rather than sharing one.
- **No masking of what your app prints.** If your app logs its own configuration, it logs its secrets.
  Rask masks the values *it* passed when it dumps a failed container's logs, but it can only mask what it
  knows.

For a single-operator product this is usually the right amount of machinery. If you outgrow it, the
environment-variable interface is the standard one — any secret store that can populate env vars at deploy
time drops in without changing your app.

## Secrets the app stores

A key a person types into the app, or one the app hands a partner, lives in the database, not in the environment.
Three values cover it, and the choice between them is a security decision:

| | `Secret` | `Password` | `SecretToken` (Rask.Auth) |
|---|---|---|---|
| For | a key the app **sends on** (a partner's API key) | a password a **person** chooses | a token the app **hands out and checks** |
| Stored as | ASP.NET Core Data Protection ciphertext | a salted, slow hash (PBKDF2) | SHA-256 of the token, 64 hex characters |
| Read back | `key.Reveal()`, in the one place it is used | never: `password.Matches(typed)` | never: compared with `SecretToken.Of(presented)` |
| Found by | never in a query ([RASK168](diagnostics.md#rask168)): every write is a new ciphertext | never | `Where(k => k.Token == SecretToken.Of(presented))` |

None is ever printed or logged (`••••` everywhere), sent to a browser, or prefilled into a form; a `Secret` is written to
JSON as `"••••"` and never read from it. Nothing here is home-made cryptography: the ciphertext is Data Protection's, the
hashes .NET's, and every comparison of a secret's bytes constant-time.

**The key ring.** A Rask server keeps its Data Protection keys on its volume (`rask deploy` persists them). Data
Protection makes a new key every 90 days and keeps the old ones, so a rotation needs nothing: what an old key wrote still
opens, and the next write uses the new key.

- **Back the ring up with the database.** A ciphertext opens only with the key that wrote it: a restored database
  without its ring has secrets nobody can read — the partners' keys must then be typed in again.
- **Revoking a key** (a leaked ring): first make a new key and wait until the ring writes with it — Data Protection
  keeps writing under the old default for a while, so every instance has the new key before it is used — then move
  every secret to that key with a data step, `b.Data(() => Secrets.Reencrypt((Partner p) => p.ApiKey))`, and only then revoke — a ciphertext under a
  revoked key no longer opens. A row that does not open stops the step before it writes anything.
- **A column that held plain text** is moved in the migration that makes it a secret:
  `b.Data(() => Secrets.Encrypt((Partner p) => p.ApiKey))` encrypts each row that does not open yet, so a second run
  writes nothing, in the data step's transaction. A column of plain tokens that becomes a `SecretToken` is hashed the
  same way, `b.Data(() => Secrets.Hash((ApiKey k) => k.Token))`: a row that already holds 64 lowercase hex characters
  is taken for a hash and left (a token of that very shape cannot be told from its hash), and a token longer than the
  64-character column does not fit it once the schema step has run. A secret inside a JSON column, or on a table keyed
  by several columns, is moved by a data step of the app's own. Rehearse it on a copy of production first.

## See also

- [Deployment](deployment.md) — what else `rask deploy` sets on the container.
- [Configuration](configuration.md) — the non-secret half.
- [The `rask` CLI](cli.md#rask-deploy--ship-to-a-single-host-over-ssh) — every deploy option.
