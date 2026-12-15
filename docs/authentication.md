# Authentication in Rask

> **In practice:** [Tutorial Ch 3](tutorial/03-orders-and-auth.md) · recipe [require login on a page](recipes.md#require-login-on-a-page) · [cheat sheet](cheatsheet.md).

**Authentication is on by default.** A fresh app can register somebody, sign them in and sign them out
without a line of auth code. The account is your own `User` aggregate, each signed-in device is a session
row you can list and end, and the first account to register becomes the administrator. There is no ASP.NET
Core Identity underneath: Rask.Auth hashes passwords, issues links, throttles guessing and tracks sessions
itself, on standard .NET pieces (PBKDF2 or bcrypt, Data Protection, cookie authentication).

**The sign-in page is yours.** `/login` is a plain form in the app that calls the user's own `User.SignIn` — the
name (or address) and the password, the refusal under the form, and the way back to `?returnUrl=` — and `rask new`
writes it into `Features/Auth/LoginPage.cs`:

```csharp
public sealed class SignInModel
{
    public string Name { get; set; } = "";

    public string Password { get; set; } = "";
}

[AllowAnonymous, Guest, Route("/login")]
public sealed partial class LoginPage : Component
{
    private readonly SignInModel _model = new();
    private AuthError _error;

    // Appended by the route guard and the cookie challenge; only an address of this site is followed.
    [QueryParam]
    public string? ReturnUrl { get; set; }

    protected override Component? Render() =>
        Ui.Card.Class("mx-auto mt-24 w-full max-w-sm")[
            Ui.Heading.Level(1).Xl["PPTA"],
            _error is AuthError.None ? null : Ui.Callout.Danger.Role("alert").Id("login-error")[
                Ui.CalloutHeading["Wrong name or password."]],
            Form.Model(_model).OnSubmit(Submit).Class("flex flex-col gap-6")[
                Ui.Input.Bind(() => _model.Name).Id("email").Label("Name").Attributes(("autocomplete", "username")),
                Ui.Input.Bind(() => _model.Password).Id("password").Type(InputType.Password).Label("Password")
                    .Attributes(("autocomplete", "current-password")),
                Ui.Button.Primary.Type(Ui.ButtonType.Submit).Id("login-submit").Class("w-full")["Sign in"]
            ]
        ];

    private async Task Submit(SignInModel model)
    {
        var result = await User.SignIn(model.Name.Trim(), model.Password, returnUrl: ReturnUrl);
        _error = result.Error;
    }
}
```

Your own page at `/login` is what is shown — Rask serves none. The other pages — `/register`, `/logout`,
`/forgot-password`, `/reset-password`, `/confirm-email` and `/devices` — are written into `Features/Auth` by `rask new`
beside it, drawn with the [UI kit](ui-kit.md)'s components and compiled by the app's own Tailwind like every other page,
so restyling them is editing them. They are ordinary components written against the user's generated calls (`IAuth`'s
flows), so the flows themselves keep coming from `Rask.Auth`.

- **`User.SignIn(name, password, remember, returnUrl)`** is `IAuth.SignIn` with nothing injected, the same on the Server
  host and in WebAssembly. The throttle and the slowdown are the account store's own: once they stop further tries the
  result's `Error` is `AuthError.TooManyAttempts`. A wrong name and a wrong password are one `AuthError.InvalidCredentials`,
  so the page never tells anyone which accounts exist. `remember: true` keeps the session past the browser session;
  `User.SignInWithPasskey(remember, returnUrl)` signs in with a passkey (see [Passkeys](#passkeys)).
- **The way back is local only.** `?returnUrl=` — what the route guard and the cookie challenge append — is followed
  when it is an address of this site (`LocalUrl.Sanitize`); another site, `//host` or `/\host` lands on `/`.
- **The ids** `email`, `password`, `login-submit` and `login-error` are what `Rask.Testing.Playwright`'s sign-in drives.
- Claiming an unclaimed app with its first-run token stays on `/register`, the page that creates the first account.

The API is the same on every host. A component injects `IAuth` to move somebody between signed-out and
signed-in, and `IUserProvider` to read who that is — identical on the Server host and in WebAssembly.
Any other client reaches the same flows through `/api/auth`.

## One package

`Rask.Auth` is the whole battery: accounts and sessions, the `/api/auth` endpoints that Rask's own client and
the browser-side `Rask.Auth.Client` call, the cookie, bearer tokens, the account lifecycle, `IAuth` for
components and email bodies written as components. It takes the renderer (`Rask.Core`), so it runs on the
hosts that carry one — `Rask.Server` and `Rask.Wasm`. The wire contract (`/api/auth` paths, request and
response shapes, `AuthResult`) lives in `Rask.Wire`, which `Rask.Auth.Client` also takes.

A host that renders no Rask components and needs its own accounts API writes it as ordinary
[HTTP endpoints](http-endpoints.md) — the `Rask.Auth.Api` package was removed with Rask's own HTTP API layer.

```csharp
public sealed partial class SignIn : Component
{
    private async Task Submit(Credentials c) =>
        await User.SignIn(c.Email, c.Password, returnUrl: "/");
}

public sealed partial class Header(IUserProvider users) : Component
{
    protected override Component? Render() =>
        Authorize()
            .NotSignedIn[NavLink.Href(Routes.LoginPage())["Sign in"]]
            .Authorized(user => Span[$"Hi, {user.Identity?.Name}"]);
}
```

With nothing injected, your user does the same from any handler, render or request — the build generates the calls into
it: `await User.SignIn(c.Email, c.Password)`, `await User.Register(email, password)`, `await User.SignOut()`, and
`SignInWithPasskey`, `SendPasswordReset`, `ActInTenant` and the rest of `IAuth`'s flows. Outside any work in progress (a
constructor, a background thread) they throw and say to inject `IAuth` there instead. The static `Auth` keeps only what
an app *without* accounts calls — `Auth.SignIn(principal)`, `Auth.SignInWithToken(token)`, and its session-only
`Auth.SignOut()` — and refuses its sign-out and tenant calls in an app that has a `User`, pointing at `User.SignOut()`.

It is always registered, and quiet in an app that declares no `User : IUser`: no tables, no sign-in
endpoints or pages, and nothing said at start — declaring the user type is what turns accounts on, so there is no
`c.Auth.Off()` (a hand-wired host drops its `AddRaskAuth` line instead). Bringing your own store or an external provider
(Keycloak/OIDC, an existing users table) is still supported: the pages, the guards and the
`Authorize` component are written against `ClaimsPrincipal`, so they do not care where it came from.

**The session is a cookie unless you say otherwise.** Rask authenticates one kind of session in a
browser and `Rask.Auth` owns that scheme, so there is nothing to hold in `localStorage` and nothing to
choose. An external provider composes the ordinary ASP.NET way — it adds a *challenge* scheme beside
the cookie and signs in through it — which is what
[identity providers](authentication-providers.md) documents.

### Bearer tokens, for the callers a cookie cannot serve

A native client, a CLI or a service-to-service call has no cookie jar. `AuthOptions.Bearer` adds a JWT
scheme **beside** the cookie — never instead of it — so every page, form and redirect behaves exactly
as before, and only a caller sending `Authorization: Bearer …` takes the new path.

```jsonc
// appsettings.json
{
  "Rask": {
    "Auth": {
      "Bearer": true,
      "BearerLifetime": "01:00:00"
    }
  }
}
```

```bash
# The signing key never goes in that file.
dotnet user-secrets set "Rask:Auth:BearerSigningKey" "<at least 32 bytes>"   # development
rask deploy --env "Rask:Auth:BearerSigningKey=…"                           # deployed
```

The battery reads `Rask:Auth` itself. A callback — `app.Configure(c => c.Auth.Configure(o => …))`, or
`AddRaskAuth<AppDbContext>(o => …)` on a hand-wired host — runs after the section and wins.

Ask for a token by sending `X-Rask-Auth-Mode: bearer` alongside the usual `X-Rask-Auth` header on
`POST /api/auth/login`. The answer is a `BearerSession` — the token, its type, its remaining seconds and
the same user `/me` describes. The token is in the **body only**: never a cookie, never a response
header, so nothing stores it on the caller's behalf.

Three things about this are decisions rather than defaults, and each is deliberate:

- **The key comes from configuration and nowhere else.** A key generated at startup does not survive a
  restart and is not shared between instances, so every token would die on deploy and nothing would work
  behind two replicas. It must be at least 32 bytes; keep it in user-secrets, the environment or a
  secret store.
- **A missing or unusable key refuses to start**, outside Development. An operator who believes they
  enabled bearer, and whose app quietly did not, is the more expensive failure — the same reasoning that
  makes `MailOptions.From` throw. In Development it warns and leaves the app on cookies, so a first run
  needs no configuration.
- **There is no refresh token.** Refresh needs a revocation story, revocation needs storage, and that is
  a much larger feature than this one. A short access token is honest about what it is: when it expires,
  the caller signs in again.

**Keep browsers on the cookie.** A token in `localStorage` is readable by any script that gets onto the
page, which is precisely what the cookie path avoids — `HttpOnly`, `Secure`, and never visible to
JavaScript. Bearer is for clients that are not a browser.

An app that would rather bring its own JWT setup should **leave `Bearer` off** and call
`AddAuthentication().AddJwtBearer(…)` itself: with the option off, `AddRaskAuth` registers nothing
bearer-related and does not touch your scheme. Turning it on means the opposite — Rask owns the bearer
scheme'''s settings and configures them last, exactly as it owns the cookie'''s — so the two are a
choice between, not a layering.

### Keeping a legacy login contract

A partner integration that already signs in somewhere else — `POST /api/auth` with a user name and a password,
answered with the token as plain text — keeps that contract while Rask does the work. `IBearerSignIn` checks the
password exactly as `POST /api/auth/login` does and issues the bearer token:

```csharp
// Before: the app checked the hash itself, throttled by hand and minted its own JWT with its own key.
app.MapPost("/api/auth", async (PartnerLogin body, AuthService auth) =>
    await auth.Login(body.Username, body.Password) is { } user
        ? Results.Text(JwtTokenGenerator.Generate(user))
        : Results.Unauthorized());

// After: the same URL and the same answer; the password check, the throttle and the token are Rask's.
app.MapPost("/api/auth", async (PartnerLogin body, HttpContext http, IBearerSignIn bearer) =>
    await bearer.SignIn(body.Username, body.Password, AuthClient.Of(http)) is { Token: { } token }
        ? Results.Text(token)
        : Results.Unauthorized());

record PartnerLogin(string Username, string Password);
```

The partner then sends `Authorization: Bearer <token>` to the endpoints it calls, and an endpoint that takes tokens
alone says so: `.RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme })`.
It needs `AuthOptions.Bearer` on and a `BearerSigningKey` — the old key's value can move into
`Rask__Auth__BearerSigningKey`, though a token signed before the switch carries none of Rask's claims and is refused.

- **The same checks as the login endpoint.** Throttled per name and client (`AuthClient.Of(http)` is the client the
  login endpoint counts — an address, or an IPv6 /64), an unknown name costs a password check anyway, a carried-over
  bcrypt hash is renewed, and a disabled or unconfirmed account is refused. `BearerIssue.Result` says which, as an
  `AuthResult`; `Token` and `ExpiresAt` are set only on a success.
- **A session row, which the token names.** Signing the user out everywhere, a password reset or removing the account
  ends the token on its next request, as it does a cookie.
- **The session lasts `BearerLifetime`, not `ExpireTimeSpan`** — or until `ExpireDailyAt`, when that comes first —
  and using the token does not extend it. A partner that
  signs in every few minutes leaves rows that expire with their tokens and are swept a day later, not one per sign-in
  living a fortnight.
- **Bearer off is a thrown `InvalidOperationException`** naming the two settings, not a token nothing could check.

## On this page

- [Your `User`](#your-user)
- [Sessions and devices](#sessions-and-devices)
- [What ties a live page to its user](#what-ties-a-live-page-to-its-user)
- [Passwords and throttling](#passwords-and-throttling)
- [Passwords and tokens outside sign-in](#passwords-and-tokens-outside-sign-in)
- [Passkeys](#passkeys)
- [Concepts](#concepts)
- [The first account is the administrator](#the-first-account-is-the-administrator)
- [Accounts and tenants](#accounts-and-tenants)
- [An administrator manages accounts](#an-administrator-manages-accounts)
- [Confirming an address, and resetting a password](#confirming-an-address-and-resetting-a-password)
- [Configuration](#configuration)
- [Declarative gating — the `Authorize` component](#declarative-gating)
- [`[Authorize]` on an event handler](#authorize-on-an-event-handler)
- [A page the user may not open](#a-page-the-user-may-not-open)
- [A page only for guests — `[Guest]`](#a-page-only-for-guests)
- [Cookie authentication](authentication-cookie.md) — cookie login/session on Server and WASM.
- [Keycloak / OpenID Connect](authentication-providers.md#keycloak--openid-connect)
- [Other OIDC providers — Auth0, AWS Cognito, Duende IdentityServer](authentication-providers.md#other-oidc-providers)
- [Hardening reference](authentication-hardening.md#hardening-reference)
- [Security checklist](authentication-hardening.md#security-checklist)
- [Decision table](#decision-table)

---

## Your `User`

Rask ships no user class. Your app declares one — `rask new` writes it into `Features/Shared/User.cs` — and
that is the account:

```csharp
public sealed partial class User : Aggregate<UserId>, IUser
{
    // None until the person gives one: an account an administrator invites is made without it.
    public UserDisplayName? DisplayName { get; private set; }

    public void Rename(string displayName) => DisplayName = UserDisplayName.CreateOptional(displayName, nameof(DisplayName));
}

// The name a user is shown by. Its rules are checked wherever one is made — the register form asks the same.
public sealed partial record UserDisplayName(string Value) : Text(Value, MaxLength: MaxLength, Required: false)
{
    public const int MaxLength = 100;
}
```

**It says `IUser`, so the build generates what a sign-in needs into it** — that is why it is `partial`
([RASK240](diagnostics.md#rask240) and its quick-fix say so otherwise): `Email` (stored trimmed and lower-cased,
unique — within a tenant, when the app [has tenants](#accounts-and-tenants)), `EmailConfirmedAt`, `PasswordChangedAt`,
`Roles` with `IsInRole` / `GrantRole` / `RevokeRole`, and `Password` — a `PasswordHash` your code can neither make nor
read: it has no public constructor or factory, its hash text is internal, and `ToString()`, the debugger and JSON say
`"••••"`. The credentials have private setters and change only through Rask.Auth (`IAuth.Register`, `ResetPassword`,
`ConfirmEmail`, `Accounts`). The columns are the ones the former `Authenticatable` base class had — the hash still in
`PasswordHash` — so a users table made under it needs no migration. Add the columns your app needs, then
`rask db add AddUserColumns` — the app applies it when it starts.

**It is keyed by a [typed id](domain.md#strongly-typed-ids) over a `Guid`**, as every other aggregate is by default —
generated, since nothing declares `UserId`:
`User.Id` is a `UserId`, and so are `User.Current?.Id` and `Current.UseUser(id)`. Rask carries the signed-in user as the
`Guid` the id holds — the `NameIdentifier` claim (its text, as `UserId.ToString()` writes it), a session's and a
passkey's `UserId`, the events, `Accounts.Remove(user.Id.Value)` — and stores the id as that `Guid`, so moving a users
table from `Aggregate<Guid>` to `Aggregate<UserId>` changes no column. On SQLite, where a `Guid`
is text, a typed id is [written lower-case](domain.md#choosing-the-key-a-typed-id-over-a-guid) and EF Core's own `Guid`
upper-case: lower-case the users' `Id` once (`UPDATE users SET id = lower(id)`) unless the column compares without
regard to case. `Aggregate<Guid>` and `Aggregate<string>` work too, and so does a number — see
[A users table numbered by the store](#a-users-table-numbered-by-the-store).

**It is an [aggregate](data.md) like any other.** The generated part declares `CreatedAt` and `UpdatedAt` and opens `Delete`,
so a `User` has the reads, the writes, a `Version` and domain events. In place of the [mapped Create and
Update](domain.md#create-and-update-from-a-draft) it gets [account entries](#an-administrator-manages-accounts) —
`User.Create(name, password, …)`, `User.Update(id, version, name, password, …)`, `User.Delete(id)` — that Rask.Auth
runs, its own columns as further parameters; a profile form a person fills in for themselves is a step of your own on
`User` — `Rename(…)` — never with the credentials on it. Deleting a user removes the row, so
the account frees its address for the person to sign up again; `Session` below is no different:

```csharp
var id = User.Current!.Id;   // a UserId; User.Current (UserRead?) is null when nobody is signed in
await User.Update(id, u => u.Rename(name));
await User.Update(id, u => u.GrantRole(new Role("editor")));   // or Role.Admin / Role.User
```

Other aggregates refer to a user by that id rather than holding one, so it is never mistaken for another id
(a bare `Guid` there is [RASK130](diagnostics.md#rask130)):

```csharp
public BelongsTo<User>? Owner { get; private set; }   // User.Current!.Id
```

**Set your own columns while registering.** `User.Register` takes a lambda that runs on the new user
before it is saved, in the same insert; the scaffolded register page uses it for the display name:

```csharp
await User.Register(model.Email, model.Password, user => user.Rename(model.DisplayName), ReturnUrl);
```

**Give it claims of its own.** The principal carries the id, the name, the address, the roles, the session and
the tenant. Anything else your pages or policies read off the signed-in user, the user says itself:

```csharp
public sealed partial class User : Aggregate<UserId>, IUser
{
    public int LegacyId { get; private set; }

    private IEnumerable<Claim> Claims() =>
        [new("legacy_id", LegacyId.ToString(CultureInfo.InvariantCulture))];
}
```

They are on the principal a sign-in issues, in a bearer token, and on a session each time it is loaded again —
so a live page still has them after a reconnect, and a change to the row reaches a signed-in user within half
a minute. A claim the account issues itself is not yours to give: returning a role, the id or the tenant
throws, naming it. Roles go through `GrantRole`.

**Nothing has to name it.** A source generator finds the one aggregate saying `IUser` in your project, so
`AddRaskAuth<AppDbContext>()` and `modelBuilder.AddRaskAuth()` take no user type argument. Two user types is
[RASK074](diagnostics.md#rask074). Declare none and you have no accounts, and auth is not wired. An app that
would rather be explicit can be: `AddRaskAuth<AppDbContext, User, UserId>()` and `modelBuilder.AddRaskAuth<User, UserId>()`.

### A users table numbered by the store

A users table older than Rask is often keyed by an `int` or a `long` the database numbers. Keep it: an account may be
`Aggregate<int>`, `Aggregate<long>`, or a typed id over either (`UserId(int Value)`, `UserId(long Value)`).

```csharp
public sealed partial class User : Aggregate<int>, IUser, IBelongsTo<Tenant>
{
    public int? TenantId { get; private set; }   // null for an administrator of no tenant
}
```

- **The store numbers a new account.** Registering, `Accounts.Create` and `User.Create` leave the key at zero and the
  identity column gives it; `UserRegistered` is raised once the row is saved, so it carries the number.
- **The claim is the number.** `NameIdentifier` is `"42"`, as the users table has it; `User.Current?.Id` is the `int`,
  and a reset or confirmation link names the account by its number. Inside the framework the user is carried as the
  `Guid` that holds the number, the way a [numbered tenant](multi-tenancy.md) is (`42` is
  `00000000-0000-0000-0000-00000000002a`).
- **`auth_sessions.UserId` and `auth_passkeys.UserId` are the key's own type** — an `int` (or `bigint`) column holding
  the number — so a hand-run query joins them to the users table. A `Guid`-keyed app keeps its `Guid` columns; nothing
  in its schema changes.
- **Hashes carry over.** A `PasswordHash` column of bcrypt (`$2a$`/`$2b$`/`$2y$`) or Identity V3 hashes signs in as it
  stands and is renewed to the configured hasher on the first sign-in that proves the password.
- **`Session.Where(s => s.UserId == …)`** still compares with the carried `Guid` (`AccountKeys.Of(id)`); a device page
  that reads the user from `ClaimsPrincipal.UserId()` sees `null` for a numbered account — read `User.Current?.Id`.

### Signing in by user name, on a table keyed by text

An app moving onto Rask often has a users table already: keyed by a Guid kept as text, people signing in with a user
name, passwords hashed with bcrypt. Key the user by `string` and mark the name `[SignInName]`:

```csharp
// Before: the app's own User, and its own sign-in, sessions, cookie and throttle beside it.
public sealed partial class User : Aggregate<string>
{
    public static Task<User> Create(CreateRequest r) => Create<User>(r);
    public new void Delete() => base.Delete();

    public Username Username { get; private set; }
    public string Password { get; private set; } = "";   // bcrypt
}

// After: Rask.Auth's accounts, keyed by the same text, signing in by the same name.
public sealed record Username(string Value);

public sealed partial class User : Aggregate<string>, IUser
{
    [SignInName] public Username Username { get; private set; }
}

await User.SignIn(username, password);
```

- **The key** is a `string` holding a `Guid`, written as `Guid.ToString()` writes it (lower-case, with hyphens) — or,
  as for a new app, a typed id over a `Guid`, or a [number](#a-users-table-numbered-by-the-store). Rask carries the
  signed-in user as that Guid — a session's `UserId`, the claims, the events. Any other key (a typed id over text)
  stops the host starting; a row whose text is not a Guid cannot sign in.
- **`[SignInName]`** goes on a `string` or on a value object holding one string (read and written through its
  column's own mapping). It is unique within a tenant, as an address is, and compared as stored after trimming, so the
  column's collation decides whether `Admin` and `admin` are one name. Without it the account signs in with `Email`;
  a user with nothing marked signs in by address, so an existing app changes nothing.
- **No address, so no mail.** A name account's `Email` is empty. A reset link, a confirmation link and passkeys need
  an address to tie to, so they answer `NotAllowed` with the reason, for every name alike; `RequireConfirmedEmail`
  stops the host starting. A wrong password and an unknown name are the same `InvalidCredentials`, at the same cost,
  and the [throttle](#passwords-and-throttling) counts per name and client just as it counts per address.
- **The hashes keep working.** Every format is read — bcrypt `$2a$`/`$2b$`/`$2y$` included — and moved to the
  configured one at the user's next sign-in. Map the old column onto the hash in the user's own `Configure`:
  `builder.Property<PasswordHash>("Password").HasColumnName("password");`.
- **The schema changes**: the user gains Rask.Auth's columns (`Email`, `EmailConfirmedAt`, `PasswordChangedAt`,
  `Roles`, `TenantId`, `TenantKey`, the stamps) and the `auth_sessions` / `auth_passkeys` tables. Make the step
  with `rask db add AddRaskAuth` and look it over before it runs.
- **Sessions start fresh.** Rask does not take over an old session table or cookie: on the day you switch, everyone
  signs in once more, and the old tables can go in a later migration.

## Sessions and devices

**Each signed-in device is a row.** Signing in starts a `Session` (the user, the address and browser it came from,
when it was last seen, when it expires, whether it is remembered) and the cookie carries only that session's id,
sealed. Every request loads the session and rebuilds the user's claims from it, so a role granted or removed shows
up without signing in again. Signing out ends the row — it sets `ExpiresAt` to now and the row stays until the prune, so
the device list can still say "signed out yesterday". `Session`'s own
[`b.Prune(…)`](data-writes.md#pruning-old-rows) removes the rows of sessions that ended or expired more than a day ago,
once an hour (`Prune:Session`; `Rask:Jobs:Prune:Session:Keep` moves the day), a batch at a time.

```csharp
var devices = await Session.Where(s => s.UserId == me)
                                .OrderByDescending(s => s.LastSeenAt);

await User.SignOutOtherDevices();   // every session but this one
await User.SignOutEverywhere();     // this one too
```

The scaffolded `/devices` page lists them and has the button. An ended session stops working on that device's
**next request** — and on a live page, at its **next event**: the Server host asks about a page's session before
every handler and every navigation (`ISessionRevalidator`), so a page left open for hours goes to the sign-in page
at its next action rather than staying signed in until its socket reconnects. The row is read each time and
nothing is cached between two reads, on any replica — see
[what ties a live page to its user](#what-ties-a-live-page-to-its-user).

**Remember me** makes the cookie outlive the browser; without it the cookie is a session cookie. The session lasts
`ExpireTimeSpan` (14 days) from its last use either way, sliding while it is in use. Bearer tokens carry the session
too, so ending it ends the token.

### Everybody signed out at a time of day

`ExpireDailyAt` ends every session at a wall-clock time in `Clock.Zone` — the app's zone (`"TimeZone"` under `Rask`):

```json
"Rask": { "TimeZone": "Europe/Budapest", "Auth": { "ExpireDailyAt": "00:00" } }
```

A session then ends after `ExpireTimeSpan`, or at the next such moment, whichever is first, and activity never slides
it past that moment: signed in at 23:50, it is over at 00:00. The cookie's own expiry says the same, and so does every
bearer token Rask.Auth issues — `IBearerSignIn`'s `ExpiresAt`, and the login endpoint's `exp` and `expires_in` — whose
session row ends with it. A live page past it is sent to the sign-in page at its next event or reconnect, as any
expired session is; nothing pushes it out on the stroke of midnight. Rows from before the setting was turned on are
brought under it on their next use.

On the days the clock changes, a time the clock skips (spring forward) takes effect when the clock jumps past it, and a
time it shows twice (fall back) takes effect the first time. Midnight is neither in Europe.

## What ties a live page to its user

A page on the Server host is a session that outlives the request that opened it. An app that renders a page per
request gets "who is this, now?" from the cookie on every request. A socket carries the cookie once. So Rask asks
again where a request would have: **every event of a live page acts for the user as they are at that moment** —
their rights, their tenant — or does not act at all.

**Who it belongs to.** The session's user is `HttpContext.User` of the page's `GET`, and that is all Rask knows
about them. Every later connection — the socket, the HTTP fallback's stream and each of its posts, an upload, a
download — must carry the same user (the same `ClaimTypes.NameIdentifier`, or `ClaimTypes.Name` when there is
none) or is answered as if the session did not exist. A signed-in user with neither claim owns nothing and is
refused every time. A session opened by nobody is driven by whoever holds its id, signed in or not. One whose
user was signed out is its former user's or nobody's: another signed-in user is refused.

**What is asked, and when.** Register an `ISessionRevalidator` and Rask asks it who the session's user is now:

| When | What happens |
|---|---|
| a connection attaches (a socket's `hello`, a reconnect, an HTTP stream), and a post of the HTTP fallback brings another principal | asked about the principal the connection carries **before** the session is given it: the session only ever holds the answer, and nothing rendered or dispatched sees what the cookie merely claims. Given to it at once, or [behind the handler that is running](#what-ties-a-live-page-to-its-user) |
| before every handler (an event, a submit, a `files` event) and before every navigation | asked, with no interval in which an event is taken on trust. The events of one frame — what one task of the browser produced — ask once between them, and again when the frame has run for more than a second |
| before a call a page's script makes into the server (`DotNet.invokeMethodAsync`, a `dotNetInvoke` frame) | asked unless something asked within the last second, and not made at all for a session whose sign-in ended |
| before a render the server starts itself (a timer, a followed service, a data change) | asked unless something asked within the last **second**. This second is the one time bound there is, and it is here because such a render is not a reader's action: a page that repaints twenty times a second would otherwise read the user's row twenty times a second |

**A token's own expiry is honoured, revalidator or not.** A principal that carries an `exp` claim (RFC 7519 —
a JWT bearer token's, or one an app's own sign-in put in its cookie) has ended once that moment has passed by the
app's `TimeProvider`, give or take five minutes of clock skew — the five ASP.NET's JWT validation allows, so a page
never signs out a reader the next request would still let in. At each of the moments above the session compares the
expiry it worked out as it took the principal with the clock: no allocation, no lookup. A lapsed one is treated as a
revalidator's `null`: the handler, navigation or script call does not run, and the page [goes to the sign-in
page](#when-the-user-is-gone); a connection that attaches with one is given nobody. The earliest `exp` of the
principal's identities counts; a principal without one is never ended by the clock.

The answer to a call the server made into the page (`jsResult`) is an answer, not an act, and is taken as it
comes. An upload and a download are requests of their own, checked against the principal that request carries.

**A handler finishes as the user it started as.** A credential that arrives while a handler of that page runs —
a reconnect, a post of the HTTP fallback — is asked about at once and adopted when what runs has finished, ahead
of every event read after it. So a handler reads and writes as one user in one tenant from its first line to its
last, and nothing is rendered for the new principal before the session has adopted it; the handler's own render
is still the old one's. The connection itself is attached without waiting — the handler may be waiting for that
very connection, for the answer to a call into the page's script. When two arrive during one handler the later
is the one adopted, and one that was let in against a user the session no longer holds by then is dropped. With
nothing running the session adopts it as the connection attaches.

It is handed the principal the session holds and answers one of three ways:

| It returns | The session |
|---|---|
| the same principal — the instance it was handed, or one with the same claims | goes on. Handing the instance back costs the host nothing: no allocation, no comparison |
| a principal with other claims — a role removed, another tenant | takes it. The event runs under it, and the **whole page renders again**, so an `Authorize` gate, a route's guard and anything that reads `IUserProvider.Current` as it renders show the truth |
| `null` — or a principal for **somebody else** | has no user any more, and [goes to the sign-in page](#when-the-user-is-gone). A session never changes hands through a revalidator; an answer that names another user is logged once as a warning |

One that throws refuses the event: nothing runs, the failure is logged on `Rask.Live`, and the reader's next
action asks again. A connection that cannot be asked about is closed with nothing adopted from it, and the tab's
reconnect asks again. One whose client went away while it was asked — its token cancelled — ends as that
cancellation, logs nothing, and attaches nothing, whatever it threw: EF over SQL Server reports a cancelled query as
an `InvalidOperationException`, which is not a failure. An answer that arrives after the session has taken another principal — a connection
attached meanwhile — is about somebody it no longer acts for, and changes nothing.

**A sliding sign-in is kept alive by its user, not by its page.** `Rask.Auth` moves a session's expiry when a
request or a reader's action resumes it. A question asked for a render the server started itself reads the row
and moves nothing, so a page with a clock on it, left open in an empty room, expires when its sign-in does.

**A token issued again is taken quietly.** When the browser's credential is replaced by one that says the same
— a refreshed token with a later `exp` — the session holds the new one from the next connection, post or
[question the tab asks](#when-the-browsers-cookie-changes), and tells nobody: nothing changed. So a revalidator
that reads `exp`, like the one below, reads the new date, and a user whose token was refreshed in time is not
signed out when the first one lapses.

What counts as "other claims": every claim except the ones a token carries about itself — `exp`, `iat`, `nbf`,
`jti`, `auth_time`, `nonce`, `at_hash`, `c_hash`. A token issued again for the same user with the same rights
changes nothing; a flipped flag, another tenant or another sign-in's id does.

`Rask.Auth` registers a revalidator that reads the session's row and its user's — every time, with nothing
cached between two reads, so `SignOutEverywhere()`, a removed role or a deleted user is what the next event on
every replica sees. A host with its own sign-in registers its own:

```csharp
builder.Services.AddSingleton<ISessionRevalidator, TokenRevalidator>();

internal sealed class TokenRevalidator(IAccounts accounts, TimeProvider clock) : ISessionRevalidator
{
    public async ValueTask<ClaimsPrincipal?> Revalidate(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        // The token the socket was opened with has lapsed: a request would have been refused by now.
        if (!long.TryParse(principal.FindFirstValue("exp"), out var expires)
            || DateTimeOffset.FromUnixTimeSeconds(expires) <= clock.GetUtcNow())
        {
            return null;
        }

        var account = await accounts.Find(principal.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken);
        if (account is not { Active: true })
        {
            return null;
        }

        // Unchanged: hand back what was handed in. Changed: the principal as the store has it now.
        return account.IsAdmin == principal.HasClaim("isAdmin", "true") ? principal : account.ToPrincipal(principal);
    }
}
```

It runs on the event's own path, so it costs what you make it cost: one indexed read is the usual price, and the
same one a request through the app's authentication would pay. An app that signs users in and registers none is
told so once as it starts, as a warning on `Rask.Live`: its open pages cannot learn that a sign-in ended.

**No remount.** Taking another principal renders the page; it mounts nothing. A component keeps what it holds
— a field half typed, a list it loaded, a flag it worked out in `OnMount`. So read `IUserProvider.Current` where
the decision is made — in the handler that saves, in `Render` — and gate a page with `[Authorize]`, a policy or
`Authorize`, which Rask re-evaluates, rather than with a check in `OnMount`. What the session's
[queries](query.md) had read for the user before is dropped and read again.

**The tenant is the user's current one too.** A tenant read from the principal's `rask:tenant` claim follows the
principal. One named by an `AddRaskTenant` resolver is asked again at each event, and as the page's address moves
— see [the resolver](multi-tenancy.md#from-the-request-a-resolver). A tab opened before its user chose another
tenant works in the chosen one from its next action. A row the page still holds from before does not come along:
it [belongs to the tenant it was loaded in](multi-tenancy.md#writes-stamp-it-and-it-never-moves), and saving it
in the new one is refused — load it again.

**A tenant chosen with your own sign-in is not yours to revalidate.** With
[`MapRaskTenantChoice`](multi-tenancy.md#with-your-own-sign-in) and `o.Cookie(…)` (or `o.SignIn`), Rask puts the
chosen tenant back on whatever principal your revalidator answers, and swaps it when another tab of the same sign-in
chose again. A revalidator that rebuilds the principal from the store need not compare tenants, and must not treat
the `rask:tenant` claim as out of date.

### When the browser's cookie changes

A revalidator sees what your store knows. It cannot see what only the browser holds: that another tab signed
out, or that some page of the site — yours, or an older application in the same host — issued the token again
with another tenant in it. An open socket never sees that cookie.

So the tab asks. A request under the app's path base, `/_rask/auth/who` (the session in its `Rask-Session` header,
never in the URL), is authenticated like any
other — your own cookie-reading event runs for it — and answers only whether the principal it carries is the one
the tab's connection opened with. No claim is in the answer, a session that does not exist and one that is not
the caller's answer alike, it is refused cross-site and `no-store`. When the answer names another principal, the
tab drops its connection and opens it again **before it sends anything**, so the upgrade carries the cookie as it
is now:

| The new cookie names | The tab |
|---|---|
| the same user, with other claims | goes on, under them: the session adopts the principal — once a handler still running has finished — the page renders again, and what the reader typed or pressed meanwhile is sent afterwards |
| another user | loads the page again, as them |
| nobody | [goes to the sign-in page](#when-the-user-is-gone) |

It asks when the tab becomes the reader's again — it turns visible, its window takes the focus, it comes back
from the back/forward cache — and when another tab of the browser says the credential changed, which a tab does
after a sign-in or a sign-out through Rask and after finding a change itself (a tab that was told does not tell
on, so tabs do not wake each other in a circle; one that asks too often is told to ask later, holds what it has
to send, and asks again). A reader can only start something
in a tab they are looking at, and "changed it over there, came back here" always passes through one of those.
What they cannot see is bounded: an answer is trusted for **30 seconds** in the window that has the focus and
**2 seconds** in one that does not, and the first thing sent after that waits for a new one. Those are the longest
a reader's action can run under a cookie the browser has since replaced, and only when it was replaced without
the window ever losing the focus — a script in another frame, say.

**A slow answer is no answer — and nothing waits it out on the old connection.** What the page sends waits for the
answer for one second of the page's own time — time a tab starved of CPU could not run is not counted. When the
answer has not come by then, or the question fails outright — the page is offline, the request is refused or cut
off, the server answers with an error or keeps saying "later" — the tab opens its connection again, exactly as for
an answer that names another principal, but without telling the other tabs. What the reader pressed meanwhile
leaves only on the new connection, whose upgrade carries the cookie as it is **now**, never on the one opened for
the user before: it runs for that user when the browser still carries them, and when it carries another user or
nobody it is dropped with the page, which loads again as them or goes to the sign-in page, just as when the answer
is in time. The reader presses again. An answer that arrives after that is not acted on. The cost is that a loaded
host makes its signed-in tabs reconnect once as they are come back to; a tab that had nobody's page has no one to
act for by mistake, so it lets what waited go on the connection it has, and still acts on the answer when it comes.

Nothing in your app takes part in this. A cookie set by a plain endpoint of your own is found the same way as
one set by `auth.SignIn(…)`; going through Rask's sign-in only makes the other tabs ask a moment sooner. The
HTTP fallback needs none of it: each post carries the cookie, and the session adopts the principal it brings.

### When the user is gone

One behaviour on every page, guarded or not. A session that **had** a user and has none any more — the
revalidator answered `null`, the cookie expired, they signed out elsewhere — goes to the sign-in page with the
way back: `/login?returnUrl=…`, the address the route guard has always used. No message is shown; the page says
what is needed. An open page is navigated there in place. A tab whose connection was refused loads its page again
and is redirected there by that request: the tab marks the reload with a cookie that lasts thirty seconds and
names the app it is for — `__Host-rask-ended` over https, which a browser takes from this host alone, so a
neighbouring subdomain cannot plant it — and the server believes it once, for an anonymous request to that app,
and removes it.

The sign-in page need not be the app's. With a page of its own at `/login` the app shows it in place — at
`/uj/login` under `MapRask<App>(pathBase: "/uj")` — and the way back is the page's address inside the app
(`returnUrl=%2Fdestinations…`). Without one, Rask goes where the host's authentication says its sign-in page is:
the `LoginPath` of the default challenge scheme, when that is a cookie scheme (`.AddCookie(o => o.LoginPath =
"/login")`). Its router has nothing there to show, so the page is *loaded* from there instead of navigated in
place, the reloading tab is redirected there just the same, and the way back is the page's full address under the
scheme's `ReturnUrlParameter`: `/login?ReturnUrl=%2Fuj%2Fdestinations%3Fpage%3D2`, which the host's sign-in can send
the reader back to as it is. A host that signs in with a JWT bearer token read from a cookie has no scheme that names a
login page — it says where it is with `RaskServerOptions.SignInPath` (`Rask:Server:SignInPath`), the case of an old
front end that serves `/login` beside the mounted app:

```csharp
builder.Services.AddRask(configureServer: o => o.SignInPath = "/login");
```

The way back there is `/login?returnUrl=%2Fuj%2Fdestinations%3Fpage%3D2`. The order is fixed: the app's own page at
`/login` first, then the cookie scheme's `LoginPath` — which wins over `SignInPath` when both are set — then
`SignInPath`. An app with none of them has nowhere to send them: Rask cannot know who serves an address
outside its routes, so it does not guess — the open page is drawn again for nobody under its own guard, and the
reloading tab is served the page it asked for.

A visitor who never signed in is not part of this: nothing is asked about them, and a public page goes on
serving them.

The way back is written once, never wrapped. When the page challenged is the sign-in page itself — a layout that
guards `/login`, a cookie the scheme keeps refusing — the challenge carries the way back that page already had, not
`/login?returnUrl=%2Flogin%3FreturnUrl%3D…` escaped once more each time round, which would grow until the server
answers `431 Request Header Fields Too Large`. A way back longer than `LocalUrl.MaxLength` (2048 characters) is `/`.

### In WebAssembly

A WebAssembly tab has no socket whose cookie can be stale — every request it makes carries the cookie as it is now,
and your server decides each one. What can be stale is the page: it read its user once, at boot, from
`IUserProvider`. So it asks again, at the same moments and within the same bounds as a Server tab — as it becomes
the reader's again (visible, focused, back from the back/forward cache), when another tab says the credential
changed, and before the first event after 30 seconds in the focused window (2 seconds in another) — by calling the
provider's `Refresh()` (`AddRaskAuthClient()`'s reads `/api/auth/me`). What the reader does meanwhile waits for the
answer, one second at most:

| The provider now reads | The tab |
|---|---|
| the same user with the same rights | goes on; what waited is sent |
| another user | draws the page for them, under its route guard; what waited for the user before is dropped |
| nobody, where there was somebody | goes to the sign-in page with the way back, `/login?returnUrl=…`, from any page, with no message; what waited is dropped, and the service worker's offline cache is emptied as a sign-out here empties it |

A `401` from the page's own origin — Rask's own API, or any endpoint of your server, called through the host's
`HttpClient` — makes a tab that had a user ask at once, so a cookie that lapsed is found at the call it refused. The
`401` still reaches the caller; the render its handler ends with is already the sign-in page. A `401` to a tab that had
nobody — a wrong password on the sign-in form — asks nothing, and one from another origin is not about this app's
user. No answer — offline, a server error — is no change: the provider keeps the user it has (`HttpUserProvider` reads
anonymous only when its first read fails). An app with no page at `/login` has nowhere to send the reader, and draws
the page for nobody under its own guard. Nothing in your app takes part; an app that registers an `HttpClient` of its
own keeps the questions on return and on a pause, and decides itself what its `401`s mean.

### On a host you wire yourself

All of it rests on one thing: `HttpContext.User` must be the user on the page's `GET`, on the socket's upgrade
*and* on `/_rask/auth/who`, which is the same pipeline — `UseAuthentication()` with a default scheme, or a
middleware that sets `HttpContext.User`, ahead of `MapRask`. A user the app works out some other way — its own
scoped service filled from the request, a second scheme authenticated by hand inside a page — is one Rask never
sees: the session then belongs to nobody, and its id is the only thing guarding it.

A page's own connections are requests like any other, and they have to be signed in the same way as the page.
`MapRask<App>(pathBase: "/app")` puts them under that prefix as ordinary route patterns — it does not move
anything into `Request.PathBase`, so `Request.Path` is the whole address:

| Request | Path under `pathBase: "/app"` |
|---|---|
| The socket | `/app/rask/ws` |
| The HTTP fallback | `/app/_rask/stream`, `/app/_rask/send`, `/app/_rask/leave` (the session in the `Rask-Session` header) |
| Files | `/app/_rask/upload` (the session in the `Rask-Session` header), `/app/_rask/download/{token}` |
| The sign-in relay, and the question a tab asks | `/app/_rask/auth/redeem`, `/app/_rask/auth/who` (the session in the `Rask-Session` header) |

So a token read from a cookie is read for the prefix, not for "a page":

```csharp
options.Events = new JwtBearerEvents
{
    OnMessageReceived = context =>
    {
        if (context.Request.Path.StartsWithSegments("/app") && context.Request.Cookies.TryGetValue("token", out var token))
        {
            context.Token = token;
        }

        return Task.CompletedTask;
    },
};
```

and the cookie's `Path` is that prefix or wider. An event that reads the cookie only for a `GET` of a page, or a
cookie scoped to the page's own address, signs the page in and leaves its socket anonymous: the session is its
user's, the socket is nobody's, and the socket is refused and the tab reloads. A principal also needs a
`ClaimTypes.NameIdentifier` (or `ClaimTypes.Name`) on those requests, not only on the page's.

### Your own token, in a session cookie

A sign-in page checks the password inside a live handler, and a handler runs on the socket, which cannot write a
`Set-Cookie`. `Auth.SignIn(principal)` hands a principal to a scheme that signs principals in — a cookie scheme. An
app whose scheme reads **its own token** from a cookie instead — `AddJwtBearer` with an `OnMessageReceived` like the
one above, or a handler that looks a session row up — hands Rask the token:

```csharp
builder.Services.AddRaskCookieSession(o => o.Name = "token");   // the cookie your scheme reads

[Route("/login")]
public sealed partial class LoginPage(Accounts accounts) : Component
{
    [QueryParam] public string? ReturnUrl { get; set; }

    private async Task Submit(Credentials c)
    {
        if (await accounts.Check(c.Name, c.Password) is { } token)   // your check, your token
        {
            await Auth.SignInWithToken(token, ReturnUrl);
        }
    }
}
```

Before, each app wrote this hand-over itself: a ticket table, an endpoint that set the cookie, a check that the next
address was local, and its own idea of how long a ticket lives. Now the handler's call is the whole of it. Rask hands
the browser a ticket, the page redeems it with its own `fetch`, the answer writes the token into the cookie, and the
browser loads `ReturnUrl` under it — the page the guard sent the reader from, since a guard's redirect to `/login`
carries it as `?returnUrl=`. `Auth.SignOut()` clears the cookie the same way: an app with no `IAuth` signs out through
the session alone, and its scheme is asked to sign out too only when it can.

`Rask:CookieSession` holds the knobs: `Name` (`rask.session` by default), `Domain` (unset: this host only) and
`Lifetime` (unset: the cookie ends with the browser — set it to the token's own life, `7.Days`). The rest are
decisions, each the conservative one:

| Decision | Why |
|---|---|
| The ticket is **single use** and lives **30 seconds** | it is taken on the first redeem — refused, expired or redeemed, it is gone — and the browser redeems it at once |
| The ticket is bound to the **live session** that asked for it | a ticket read off another tab's frame is refused |
| The token is **never in an address** or on the socket | the browser carries a random ticket; only the redeem's answer carries the token, in `Set-Cookie` |
| The redeem is a **same-origin `POST`** | another site's `Origin`/`Referer` is refused, and so is any `Sec-Fetch-Site` but `same-origin`, before the ticket is looked at — a forged attempt does not burn it |
| The answer is **`no-store`** | no cache, shared or the browser's, keeps a credential |
| The cookie is **`HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`** | no script reads it, it never crosses plain HTTP, another site's request carries it only on a link followed here, and the page's socket and its `/_rask` calls carry it as the page does — none of these are knobs |
| `ReturnUrl` is **local or `/`** | `LocalUrl.Sanitize`: another origin, `//host`, a backslash, a control character or more than `LocalUrl.MaxLength` (2048) characters becomes `/`; it never escapes or unescapes, so sanitizing twice is sanitizing once |
| The page **loads again** under the cookie | Rask cannot know the token's user before your scheme reads it, so the old live session is left, never reattached to someone it did not expect |

The browser host has no `SignInWithToken`: a WebAssembly app posts the credentials to its server, whose answer sets the
cookie.

## Passwords and throttling

**Passwords are hashed with PBKDF2-SHA256 at 600,000 iterations** by default, from the base class library. Choose
bcrypt instead with one option — the format other frameworks write, so hashes imported from them keep working:

```csharp
app.Configure(c => c.Auth.Configure(o =>
{
    o.PasswordHashing = PasswordHashing.Bcrypt;
    o.BcryptWorkFactor = 12;
}));
```

Changing it is safe on a live app: every format is read — Rask's PBKDF2, bcrypt (`$2a$`, `$2b$`, `$2y$`) and ASP.NET
Core Identity's V3 hashes — and a user's hash moves to the configured one the next time they sign in. bcrypt uses
only the first 72 bytes of a password, so with bcrypt on a longer one is refused rather than silently cut.

**Hashes an app brings with it keep working.** A `$2a$`/`$2b$` hash written by BCrypt.Net-Next or BCrypt-Core — at any
cost, of a password with accents (`árvíztűrő`) or of one longer than 72 bytes — signs in with exactly the password its
owner types today, and is renewed to PBKDF2 on that sign-in. Both libraries hash the UTF-8 bytes and read only the first
72, so until the renewal a password past 72 bytes also matches anything that starts the same; afterwards the whole
password counts. Copy the hashes into your `User`'s password column as they are: nobody has to reset anything.

**Guessing is throttled, never locked out.** After `SignInAttemptsPerMinute` (5) failed sign-ins for one address from
one client, that client is told to wait a minute (`AuthError.TooManyAttempts`, HTTP 429). The account is not locked:
somebody typing your address five times cannot keep *you* out. Registration and reset requests are throttled the
same way. Guesses sent in parallel do not get extra tries: a sign-in counts against the limit from the moment it starts,
so the sixth of six simultaneous wrong passwords is refused like the sixth of six in a row. Two more counts sit beside
it. One client — an address, or an IPv6 /64 — gets 30 failed sign-ins a minute over **every** account, so a list of
accounts tried from one place is held while an office behind one address is not. And one account, from anywhere, slows
down after 5 failures in 15 minutes: each next attempt waits 1 s, 2 s, 4 s… up to 30 s before its password is checked.
It only waits — the right password still gets in, and clears the count — so guessing spread over many clients is slowed
without anybody being able to lock the owner out. The counts live in memory, per process, and each holds at most
10 000 keys: past that the stalest are let go of, so a spray of addresses costs the process no more than that. Behind a proxy, run `UseForwardedHeaders` so the client address is the visitor's rather than the proxy's.

An unknown address costs a password check anyway, a reset request answers the same for every address — at once, the lookup and the email done in the background — and "confirm
your email" is only said after the right password — so signing in and recovering an account tell nobody which
addresses have one.

**Registering does, unless `RequireConfirmedEmail` is on.** By default a new account is signed in on the spot, so a
taken address has to answer differently: `AuthError.DuplicateAccount`, "an account with that email already exists".
That is the friendlier form and the throttle slows a list being walked through it, but it does not stop one. With
`Rask:Auth:RequireConfirmedEmail` on, a taken address answers exactly as a new one does — "confirm your email" —
the owner gets a "you already have an account" mail (`AlreadyRegisteredSubject`, body from `IAuthEmailBodies`)
with a link to sign in, and registration attempts are throttled per address and client, taken or not. Turn it on
where who has an account is itself sensitive; it needs a working mailer and `PublicOrigin`.

That makes one request say nothing; it does not make an address unknowable. Somebody who registers an
address and then signs in with the password they just chose is told "confirm your email" if the
registration created the account and "wrong email or password" if it already existed. Each such probe
costs a real account and a confirmation mail to the address, and is throttled per address — a list
cannot be walked quietly — but an app for which even that is too much should not offer open
registration at all.

## Passwords and tokens outside sign-in

An app that keeps a token on an aggregate of its own — a PIN, an API key, an invitation link — holds `SecretToken` from
Rask.Auth (in every Rask.Server app), the way Rails holds `has_secure_token`. It is never shown: `ToString()`, the
debugger and JSON say `"••••"`, a log line `logger.LogInformation("{Hash}", token)` writes the mask, and no generated
form has a field for one.

**A password belongs to the account.** `PasswordHash` is the `Password` the build generates into your `User`, and it is
sealed: no public constructor or factory, the hash text internal, `ToString()`, the debugger and JSON `"••••"`. Your code
cannot make one, check one or read its hash — Rask.Auth hashes with its own hasher (Rask's PBKDF2, bcrypt
`$2a$`/`$2b$`/`$2y$` and Identity V3 read; new hashes under `o.PasswordHashing`), checks on sign-in in constant time and
renews an outdated hash on the sign-in that proves the password. An app with a users table of its own moves it onto
Rask.Auth: key it as it is keyed, say `IUser`, and mark the name people sign in with
[`[SignInName]`](#signing-in-by-user-name-on-a-table-keyed-by-text); a column of bcrypt hashes named `PasswordHash` is
read as it stands.

**`SecretToken` — a token handed out once, kept as its hash.** `Create` draws it from `RandomNumberGenerator` (32 bytes
by default, at least 16) and returns it as base64url text — 43 characters, safe in a URL or a header — beside the value
to store: the SHA-256 of that text as 64 lowercase hex characters. Hex rather than base64 because a case-insensitive
collation (SQL Server's default) would otherwise compare two hashes that differ only in case as equal. `Of` hashes a
presented token the same way, and the lookup translates to an equality of the column:

```csharp
public sealed class ApiKey : Aggregate<Guid>
{
    public string Label { get; private set; } = "";
    public SecretToken Token { get; private set; }

    public static (ApiKey Key, string Token) Issue(string label)
    {
        var (token, stored) = SecretToken.Create();
        return (new ApiKey { Label = label, Token = stored }, token);   // hand `token` out once
    }
}

var key = await ApiKey.Where(k => k.Token == SecretToken.Of(presented)).FirstOrDefault();
```

It is a fixed-length, non-Unicode column of 64 characters (`char(64)` on SQL Server). A database dump, a backup or a
log of the SQL parameters holds only hashes; the token itself exists in the one response that handed it out. Unsalted
SHA-256 is right for a token and wrong for a password: 128 bits or more of randomness leave nothing to guess, and the
same token must hash the same way to be found. Equality is constant-time; the read face keeps it, so it can be looked up.

It is mapped by `RaskDbContext` with nothing to write. A context of your own registers the converter in
`ConfigureConventions`: `configurationBuilder.Properties<SecretToken>().HaveConversion<SecretTokenConverter>()`.

A column that kept tokens as plain text becomes one in a migration: the schema step makes it a `SecretToken`, and a
data step hashes what the rows still hold — `b.Data(() => Secrets.Hash((ApiKey k) => k.Token))`. A row that already
holds a hash is left, so a second run writes nothing ([secrets](secrets.md#secrets-the-app-stores)).

## Passkeys

**A passkey is another way in, not a replacement for the password.** A signed-in person adds one on `/devices`;
`/login` then offers "Sign in with a passkey" (`User.SignInWithPasskey(remember, returnUrl)`), with no email and no password typed. Everything else is unchanged:
the sign-in starts the same `Session` row, shows up on the same device list, and the account keeps its password.

```csharp
await User.AddPasskey("MacBook");                          // signed in; runs the browser ceremony
await User.SignInWithPasskey(remember: true, returnUrl);   // discoverable — nothing is typed
await User.RemovePasskey(passkeyId);

var keys = await Passkey.Where(p => p.UserId == me);   // list them like sessions
```

**Call these from a click handler.** Browsers only show the passkey dialog for a real gesture. A dismissed dialog
comes back as `AuthError.PasskeyRejected`, never an exception, so the page renders a message.

It is on by default and needs no configuration in development: with no origin configured, a ceremony is held to the
relying party id — its host must be that domain or a subdomain of it — which is the binding that protects the account
whatever port the app is served on. In production behind a proxy, or on more than one subdomain, say where the app is,
and the list becomes exact:

```csharp
app.Configure(c => c.Auth.Configure(o =>
{
    o.PasskeyRelyingPartyId = "example.com";              // a bare domain — no scheme, no port
    o.PasskeyOrigins.Add("https://app.example.com");      // one per origin you serve
}));
```

> **Changing `PasskeyRelyingPartyId` invalidates every passkey already registered.** A passkey is bound to that
> domain and cannot be used on another — which is exactly what makes it unphishable. Set it to the parent domain
> (`example.com`) if one passkey should work across subdomains.

**What the server checks.** Rask verifies WebAuthn itself, on the base class library — `System.Formats.Cbor` for the
CBOR and `ECDsa`/`RSA` for the signature, with no FIDO library. Every ceremony must present the challenge this
server issued (sealed, five minutes, good once), come from an allowed origin, hash to the right relying party, and
report that the user was **present and verified** — so a passkey is two factors: the device, and the biometric or
PIN that unlocked it. ES256 and RS256 keys are accepted and nothing else. The authenticator's signature counter is
checked for clones, except where it stays at zero, which is what a synced passkey reports.

Attestation is `none`: Rask does not verify which *model* of authenticator a person owns, because a site that
forces particular hardware is a site people cannot sign in to from the device they have.

Failures are throttled per client and answer `InvalidCredentials`, exactly as a wrong password does — which of the
checks failed is written only to the log, at debug level.

**Turning them off** hides the button and refuses the endpoints. Passkeys already added stay in the table and work
again the moment it is turned back on:

```csharp
app.Configure(c => c.Auth.Configure(o => o.Passkeys = false));
```

## Concepts

| Piece | What it is |
|---|---|
| `Passkey` | One registered credential: the account, the credential id, the public key, what the person called it, and when it was last used. Rask adds and removes them; read them like sessions. |
| `IAuth` | The flows: `Register` / `SignIn` / `SignOut`, `SignOutOtherDevices` / `SignOutEverywhere`, `AddPasskey` / `SignInWithPasskey` / `RemovePasskey`, `ActInTenant` / `LeaveTenant`, plus `SendPasswordReset` / `ResetPassword` / `ConfirmEmail`. The same injected type on every host, or the static `Auth` facade with nothing injected (`await Auth.SignIn(email, password)`) — the server implementation validates against the account store and drives the handshake below; the browser one posts to `/api/auth`. |
| `IUserProvider` | Scoped source of the current `ClaimsPrincipal` (`Current`), a `Changed` event, `EnsureLoaded`/`Refresh`, and `IsLoading`. Server: `SessionUserProvider` (seeded from `HttpContext.User`). WASM: `HttpUserProvider`, from `AddRaskAuthClient()`. |
| Injecting `IUserProvider` | Inject it via the constructor and read `.Current` — the never-null `ClaimsPrincipal` for the active render scope. Gate in `Render()` on `provider.Current.Identity?.IsAuthenticated` / `provider.Current.IsInRole(...)`. |
| `Current` (Rask.Data) | The signed-in user with nothing injected — `User.Current`, the user's own row (its read face, `UserRead`), which `IUser` gives your `User` with no line of its own, and its `Id` (your user's own number in an app whose users are [numbered](data.md#an-app-whose-users-are-numbered)); `Current.Principal`, `Current.Claim("department")` (the first such claim's value, or `null`) and `Current.IsInRole(Role.Admin)` (`false` when nobody is signed in) — answered the same on the first GET and inside a live event, from the principal the session revalidated for it — for code with no constructor to inject into, like a `Product.Create(…)` factory. Set for a live session, every HTTP request and a background job (which runs for the user who enqueued it). See [data.md](data.md#the-current-user--current). |
| `Authorize(…)` gate | Headless declarative gate — `Authorize()`, `Authorize(Roles.Admin)`, `Authorize(product, nameof(Product.Mark))` — with `Authorized` / `NotSignedIn` / `Forbidden` / `Checking` slots (see below). |
| `user.IsAuthorized(…)` | The same question in code: `await user.IsAuthorized(Roles.Admin)`, `await user.IsAuthorized(product, nameof(Product.Mark))`, `await user.IsAuthorized<Supplier>(nameof(Supplier.Create))` — `Task<bool>`, the rule the gate and the write ask. |
| `ClaimsPrincipal.UserId()` / `SessionId()` | The signed-in user's id (to load the row: `User.Where(u => u.Id == id)`) and the session's id (to mark "this device"). |
| `IAuthSignIn` | Event-handler-only `SignIn(principal, returnUrl, scheme, persistent)` / `SignInWithToken(token, returnUrl)` / `SignOut(returnUrl, scheme)`. Server drives the cookie handshake; WASM signs out via `/auth/logout`. |
| `[Authorize]` / `[AllowAnonymous]` | Route-level gating evaluated by `RouteAuthorizationGuard` → redirect to the auth scheme's `LoginPath` (401); a signed-in user it refuses gets [the forbidden sentence in the layout](#a-page-the-user-may-not-open) (403). |

## The first account is the administrator

The first account to register gets the `admin` role; every one after it gets `user`. That removes the
worst step in self-hosting — "it is deployed, now how do I make an admin?" — with no seeding migration
and no create-admin command. `/_rask`, the operator console, is gated on that role.

It is a single-winner guarantee rather than a race: one row with a constant primary key records the
claim, so two registrations arriving together cannot both take it, on any database provider.

Because an app with an empty user table and an open registration page is a land-grab, the **first**
registration — and only the first — needs a one-time token. It is generated while the instance is
unclaimed and written to the startup log:

```text
warn: Rask.Auth[1]
      This Rask app has no accounts yet. The first registration claims it and becomes the
      administrator, and needs this one-time token: 8f2c…  Claim it at /register.
```

**An app that already has accounts is claimed**, with or without the claim's row — one whose users came before
Rask.Auth (moved over with their rows, never registered) issues no token, and nobody who registers there becomes the
administrator; with registration closed nobody registers at all. The administrator is whoever holds the `admin` role
already.

Every registration after that is an ordinary open one. Both behaviours are options:
`c.Auth.Configure(o => o.FirstUserIsAdmin = false)` and `o.RequireFirstRunToken = false` — or
`Rask:Auth:FirstUserIsAdmin` and `Rask:Auth:RequireFirstRunToken` in configuration. To make the token
predictable rather than reading it from the log, set `Rask:Auth:FirstRunToken` (in the environment,
`Rask__Auth__FirstRunToken`).

### Closed registration

An app whose accounts an administrator hands out closes sign-up in one line:

```csharp
// Before: the app had to unmap /api/auth/register itself, or anybody could register once the first account existed.
// After:
app.Configure(c => c.Auth.Configure(o => o.Registration = Registration.Closed));   // or Rask:Auth:Registration=Closed
```

- **`POST /api/auth/register` is not mapped**, so it answers exactly what any unknown path does — nothing says a
  sign-up exists here and is shut. A WebAssembly client's `IAuth.Register` reads that as `AuthError.NotAllowed`.
- **`IAuth.Register` answers `AuthError.NotAllowed`** before it looks at the name or the password, and makes no
  account. [`Accounts.Create`](#an-administrator-manages-accounts) keeps working: that is how accounts are made now.
- **The first-run claim still works, once.** An instance with no accounts yet is claimed through `IAuth.Register` with
  its first-run token — the scaffolded `/register` page on the Server host — so a fresh deployment is never left
  without an administrator. From then on every registration is refused. With `FirstUserIsAdmin` off there is no claim,
  and nobody registers at all.

**The Server cookie handshake.** A WebSocket can't write a `Set-Cookie`, so sign-in is a four-step relay:
`IAuthSignIn.SignIn(principal)` (in an event handler) → the framework issues a single-use,
session-bound ticket → the browser `POST`s it to `/_rask/auth/redeem` → the endpoint calls
`HttpContext.SignInAsync` (sets the cookie) → the WS reconnects and re-seeds `SessionUserProvider` from the
now-authenticated `HttpContext.User`. You never touch this directly — just call `SignIn`.

## Accounts and tenants

In an app with [multi-tenancy](multi-tenancy.md), the tenant is an outcome of signing in: the user row says
which tenant it belongs to, sign-in puts that on the principal as the `rask:tenant` claim, and every
tenant-scoped read filters by it with nothing passed. A restored session carries the claim too, so a
reconnect comes back in the same tenant.

**The user says which tenant it belongs to as any table does**, with `IBelongsTo<Tenant>` naming the app's tenant
aggregate — and declares the column to read and set it, in the tenant's own key:

```csharp
public sealed partial class Tenant : Aggregate<TenantId>, ITenant { … }

public sealed partial class User : Aggregate<UserId>, IUser, IBelongsTo<Tenant>
{
    public TenantId? TenantId { get; private set; }           // none for an administrator

    public void JoinTenant(TenantId tenant) => TenantId = tenant;
}

await User.Register(model.Email, model.Password, user => user.JoinTenant(invite.Tenant), ReturnUrl);
```

That is the one place the tenant lives: `TenantId` is a foreign key to the tenant's table (a migration adds it), it
is optional, and the principal carries the `Guid` it holds. Without `IBelongsTo<…>` the column is a `Guid?` — the
one an app with no tenant aggregate declares as `public Guid? TenantId { get; private set; }` to set it.

The accounts table carries a tenant without being partitioned by one: an administrator belongs to no tenant, and
sign-in finds an account before it knows its tenant, so Rask.Auth's own reads and writes span tenants. The user's
**read face** follows the tenant in flight like every table of the tenant: `User.OrderBy(…)` / `User.Where(…)` inside
a partner lists that partner's users, `Tenant.Across()` lists everyone (the administrators of no tenant included),
and `Tenant.None()` lists the users of no tenant — where a table of the tenant refuses. `UserRead.TenantId` reads the
column when `User` declares it. A new account joins the tenant in flight. That shapes three rules:

- **An address is unique within a tenant**, not across all of them, so the same person can hold an account at
  two companies. With no tenants in play every account has none and the address is simply unique. The index
  folds a missing tenant to one value, so it means the same on SQLite, PostgreSQL and SQL Server.
- **Sign-in refuses an address two tenants hold.** Sign-in has to find the user before it can know their
  tenant, so the lookup spans tenants — and with the address in two of them there is no right answer to guess.
  It is refused, logged as an error for the operator to resolve, and answered as ordinary invalid credentials,
  so the response says nothing about which addresses exist.
- **An administrator carries no tenant claim**, so a tenant-scoped read throws until they say which tenant
  they are acting in. `await User.ActInTenant(partnerId)` says it for the whole sign-in: the choice is kept on
  the session row, so the next request, a reconnect and the user's other live pages carry it as the claim, and
  signing out drops it — see [acting in a tenant](multi-tenancy.md#acting-in-a-tenant). Only a user of no
  tenant who holds `AuthOptions.ActInTenantRole` (`admin`) may; `null` turns it off. A tenant the app's `ITenant`
  aggregate has no row for is refused (`AuthError.NotAllowed`, `400` from the endpoint). `Tenant.Use(id)` scopes
  one piece of work instead, and reading across every tenant is a deliberate `Tenant.Across()`.

**An archived tenant** (its `ITenant` aggregate declares an [`ArchivedAt`](domain.md#archiving-archivedat)) cannot be signed
in to: its users get `AuthError.AccountArchived` ("A fiók archiválva."), and a live session of theirs is signed out at its
next request. An administrator can still act in it, read-only —
[an archived tenant](multi-tenancy.md#an-archived-tenant).

## An administrator manages accounts

`IAuth.Register` signs the new account in, which is right for somebody signing up and wrong for an administrator
adding a colleague. An admin page creates, changes and removes accounts with the user's own **account entries** — the
build generates them onto the `User` that says `IUser`, as it generates every aggregate's entries, with the app's own
columns as further parameters:

```csharp
// Before: the app called Rask.Auth by hand — three calls, three results to check, and no field to show them under.
var result = UserId is { } id
    ? await Accounts.Rename(id.Value, Name)
    : await Accounts.Create<User>(Name, Password, u => u.Rename(FullName));   // AuthError.DuplicateAccount, WeakPassword
if (result.Succeeded && UserId is { } changed)
{
    await Accounts.SetPassword(changed.Value, Password);
}

// After: an entry like any other — its [Authorize] asked, refusals typed and under the parameter they are about.
private Task Save() => UserId is { } id
    ? User.Update(id, Version, Name, Password, FullName)   // blank Password keeps it; a save since Version is refused
    : User.Create(Name, Password, FullName);

private Task Remove() => User.Delete(UserId!.Value);       // with their sessions and passkeys
```

| Entry | What it does |
|---|---|
| `User.Create(name, password, …own)` | an account in the tenant in flight, holding `Role.User`, its own columns set before the one save; hands back the saved `User` |
| `User.Update(id, version, name, password, …own)` | one transaction: the own columns at the version read (refused as `Stale` when it moved), then the name when it changed, then the password unless it is `null` or blank. Without `version` it changes the user as it now stands |
| `User.Delete(id)` | the account, its sessions and its passkeys, in one transaction |

- **Refusals are typed, under the parameter they are about**, as every entry's are — so a form shows each under its
  field: a name another account holds or that is no name (or no address) an `UnprocessableContent` under `Name`, a
  password too short (`MinimumPasswordLength`) or too long for bcrypt one under `Password`, an account it may not reach
  a `NotFound`, a write the rules refuse a `Forbidden`. The sentences are the strings catalog's
  (`RaskString.AccountNameTaken`, `AccountPasswordTooShort`, … — Hungarian built in).
- **Who may is the user's `[Authorize]`** — on the class, or on `Creating()` / `Updating()` / `Deleting()` — asked
  first, as for any aggregate; on top of it the account must be managed by an administrator (below).
- **The sign-in name and the tenant are no parameters of their own.** `name` is the address, or the property marked
  `[SignInName]`; the tenant is the one in flight. Every other stored member of `User` is a parameter, in the order and
  with the defaults the [draft mapping](domain.md#create-and-update-from-a-draft) gives them. A user that writes its own
  `Create` or `Update` keeps it and gets no account entry of that name; one with a member named `name`, `password`,
  `id` or `version` gets no Create or Update (rename the member).
- **The users page gets the editor every aggregate gets.** `User.Editor(saved: …, deleted: …)[f => …]` over the list
  opens at `/users/new` and `/users/{id}/edit` (routing.md), its fields one shared model, `UserInput`: `Name` (what it
  signs in with, labelled as the `[SignInName]` member's `[Display]`, started from it on an edit), `Password` (empty on
  an edit; left empty, the password stays) and each own member. It saves through `User.Create` / `User.Update` and
  deletes through `User.Delete`, so each refusal shows under its field. `Form.For(User.Create)` and
  `Form.For(User.Update, id)` are there too.

  ```csharp
  User.Editor(saved: _ => Toast.Success("Saved."))[f => Div[
      Ui.Input.Bind(() => f.Name).Label("Username"),
      Ui.Input.Bind(() => f.Password).Type(InputType.Password).Label("Password")
  ]]
  ```
- **Inside `Tenant.None()`** `User.Create` makes an account of no tenant — an administrator; grant it the role with
  `GrantRole`.
- **Roles are not a parameter.** `User.Update(id, u => u.GrantRole(Role.Admin))` and `RevokeRole` change them, as
  before.

`Accounts` — the static — and the injectable `IAccounts` remain for code outside an entry (a hosted service injects
`IAccounts`); the entries run through them, so the rules below hold for both:

- **Nobody is signed in or out but the account it is about.** `Create` makes an account holding
  `Role.User` and signs nobody in. `SetPassword` needs no old password, and ends **every** session of that
  account in the same save, so whoever held it signs in again with the new one; the acting administrator stays
  signed in. A blank or `null` password changes nothing, so an edit form's empty field means "keep it".
- **The same rules as registering.** A name is trimmed (an address lower-cased too) and refused while any account
  holds it — in any tenant, because [sign-in](#accounts-and-tenants) finds an account before it knows its tenant.
  The password meets `MinimumPasswordLength` and the hasher's policy. Refusals are an `AuthResult`, never a throw.
  An address is sent the link that confirms it, on `Create` and on a `Rename` that changes it — and a renamed address
  is unconfirmed until that link is used.
- **The tenant in flight, and never an administrator.** A new account belongs to the tenant the administrator
  [acts in](multi-tenancy.md#acting-in-a-tenant) (`Tenant.Current`), or to none in an app without tenants. `Rename`,
  `SetPassword` and `Remove` reach only that tenant's accounts: another tenant's, an administrator's and an id
  nobody has are all a `KeyNotFoundException`, and nothing changes. An id is the `Guid` the account's key holds:
  `user.Id.Value` for a `UserId`, the key itself for a `Guid`, the `Guid` its text spells for a `string` — or, for a
  numbered account, its number as text (`Accounts.Remove("42")`).
- **`Remove` is one transaction.** The account, its sessions and its passkeys go in one save. Inside a
  `Db.Transaction` it joins it, and is rolled back with the rest of the work.
- **The API checks too.** Every call reads the signed-in user's row and refuses one without the `admin` role with a
  `Forbidden` (namespace `Rask`) — on top of the page's `[Authorize]`, so a page that lost its attribute still hands
  the accounts to nobody. Outside any work (a hosted service, a timer) the static has no user to ask; a job enqueued
  by an administrator runs as them, and may.

---

## Confirming an address, and resetting a password

Both flows ship on, and both go out through [the mail battery](mail.md) — the same queue the rest of
the app's email uses, so a confirmation survives a restart between "the account exists" and "the email
went out". There is nothing to register: `Rask.Auth` asks for `IMail` when it needs to send.

**Registering sends a confirmation link.** Every time, whether or not confirmation is required, so an
app that starts requiring it later finds its existing accounts already confirmed instead of locking all
of them out at once.

**Confirmation does not block sign-in by default.** Turn it on in one line:

```csharp
app.Configure(c => c.Auth.Configure(o => o.RequireConfirmedEmail = true));
```

It is off by default because a freshly scaffolded app has no SMTP configured. With the gate on, the
first registration would succeed and then be unable to sign in — including yours — and the email needed
to fix it is the one that cannot be sent. In development the mail battery writes each message to
`./mail-pickup` as an `.eml`, so the link is there to open even with no mail server anywhere.

Three scaffolded pages, yours to edit like `/register`:

| Route | What it does |
|---|---|
| `/forgot-password` | Takes an address and emails a link. Answers the same way whether or not that address has an account, so it cannot be used to find out which addresses are registered. |
| `/reset-password` | Where the emailed link lands, carrying `?userId=&token=`. Sets the new password, and ends every session for that account. |
| `/confirm-email` | Where a confirmation link lands. Confirms behind a button, never on arrival: mail scanners and link previewers fetch a link first, and would spend it. |

A completed reset also confirms the address: holding that token proves the same thing the confirmation
link proves. Without it, an account created before `RequireConfirmedEmail` was switched on could reset
its password and still not get in.

The reset **ends every session for the account** — its rows are deleted — so if the reason for the reset was
that somebody else had the password, their next request, and their open page's next handler, finds nobody signed
in rather than staying signed in until a cookie expires.

**The links are signed and single-use.** A token is sealed with Data Protection — the keys the cookie is sealed
with — and fingerprints the state it may change: the password hash for a reset, the address and its confirmation
for a confirm. Using it changes that state, so the same link does not work twice, and a password changed any other
way kills every reset link already sent. Nothing is stored.

**A reset takes back every way in.** Besides ending every session, a completed reset removes every passkey on the
account — one added by whoever registered the address first, or knew the old password, would otherwise still sign
them in. For the same reason a passkey can only be added once the address is confirmed; before that the attempt
answers `AuthError.EmailNotConfirmed`. With `RequireConfirmedEmail` on, registering creates the account but signs
nobody in until the emailed link is followed.

**Set `PublicOrigin` in production.** An emailed link has to be absolute, and Rask builds it from `PublicOrigin`
(`Rask:Auth:PublicOrigin`). Only in Development does it fall back to the current request's origin: anywhere else the
request's `Host` header is whatever the sender typed, and a reset link built from it would mail the victim a working
token on the attacker's domain. So in production, with `PublicOrigin` unset, no confirm or reset email is sent and
the log says why. `rask deploy --domain` sets it to `https://<domain>` for you.

```csharp
app.Configure(c => c.Auth.Configure(o =>
{
    o.PublicOrigin = "https://app.example.com";   // required outside Development
    o.RequireConfirmedEmail = true;
    o.TokenLifetime = 1.Hour;      // what the email promises AND what the token honours
}));
```

---

## Configuration

Session and account policy live on `AuthOptions`, reached through the battery. Roles, policies and any
additional OIDC scheme are still configured through ASP.NET's own primitives.

```csharp
app.Configure(c => c.Auth.Configure(o =>
{
    o.MinimumPasswordLength = 12;
    o.SignInAttemptsPerMinute = 5;
    o.PasswordHashing = PasswordHashing.Bcrypt;
    o.ExpireTimeSpan = 14.Days;
    o.ExpireDailyAt = new TimeOnly(0, 0); // everybody signed out at midnight in Clock.Zone
}));
```

**The battery owns the cookie scheme.** `AddRaskAuth` registers it whatever the app did, makes it the
default, and applies the `AuthOptions` values above it — so an app that also wrote
`AddAuthentication().AddCookie(...)` starts normally and gets Rask's settings rather than a
"Scheme already exists" crash on its first request. For a cookie knob `AuthOptions` does not carry,
configure the same named options *after* `AddRaskAuth`:

```csharp
builder.Services.Configure<CookieAuthenticationOptions>(
    CookieAuthenticationDefaults.AuthenticationScheme, o => o.Cookie.Domain = ".example.com");
```

A few framework defaults are fixed (not configurable knobs):

| Behaviour | Value |
|---|---|
| Initial HTTP GET challenge | the cookie scheme's `LoginPath` (`AuthOptions.LoginPath`) |
| Client-side route-guard redirect (an in-app nav to a protected route, nobody signed in) | `/login` — name your login route `/login` to match |
| A signed-in user the route forbids | stays on the address: [the page says so inside its layout](#a-page-the-user-may-not-open), answered 403 |
| Sign-in/out redeem ticket lifetime | 30 seconds, single use, bound to the live session |
| [Session cookie](#your-own-token-in-a-session-cookie) flags | `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/` |

The first row's path is an `AuthOptions` value, shown here with the others at their defaults. `AccessDeniedPath`
is where the cookie scheme sends a forbidden request to an endpoint that is not a Rask page (a controller, a
minimal API); a Rask page answers that request itself, in its layout:

```csharp
app.Configure(c => c.Auth.Configure(o =>
{
    o.LoginPath = "/login";          // ← where unauthenticated users are challenged (HTTP GET)
    o.AccessDeniedPath = "/forbidden";  // ← a forbidden non-page endpoint
    o.CookieName = "rask.auth";      // Secure + HttpOnly + SameSite=Lax are not knobs
}));
```

---

## Declarative gating

The headless `Authorize(…)` gate shows its content to the user its rule admits — no markup of its own — off the
current user (`IUserProvider`). The rule is one of three:

```csharp
Authorize()[ AccountMenu ]                                   // anyone signed in
Authorize(Roles.Admin)[ AdminPanel ]                         // a roles string, comma-separated: any one admits
Authorize(product, nameof(Product.Mark))[ MarkButton ]       // what the aggregate's own write asks, of this product
Authorize<Supplier>(nameof(Supplier.Create))[ NewSupplier ]  // the same, with no instance (a create)
```

The last two read the write's own `[Authorize]` — on the aggregate or on its method — so the button shows exactly
when the write would run: hiding and refusing cannot disagree. A resource policy is asked about `product`. A name the
aggregate has no write for throws `ArgumentException` listing the writes it has.

Every outcome is a step; an omitted one renders nothing:

```csharp
Authorize(Roles.Admin)
    .Authorized(user => Div.Class("panel")[ $"Welcome, {user.Identity!.Name}" ])  // or the content in [ … ]
    .NotSignedIn[A.Href("/login")[ "Please sign in" ]]                            // anonymous, refused
    .Forbidden[P[ "Admins only." ]]                                                // signed in, refused
    .Checking[Spinner]                                                             // the user or a policy is resolving
```

- **`Authorized`** is `Func<ClaimsPrincipal, Component>` — it receives the signed-in principal and re-runs
  whenever the gate re-renders (i.e. on `IUserProvider.Changed`), so user-dependent markup stays fresh
  on its own. For static content that ignores the user, use the indexer: `Authorize(Roles.Admin)[ content ]`.
- **`NotAuthorized(…)`** answers both refusals at once, where `NotSignedIn` / `Forbidden` is not given.
- Roles and the sign-in are answered synchronously → no flicker.
- A **policy** — the write's own, or one added with `.Policy("over-18")` — resolves via `IAuthorizationService`
  in the background; the `Checking` slot shows until it lands, and it is asked again when the user changes.
- **`Checking`** also covers the WASM bootstrap window: while a provider's `EnsureLoaded`/`Refresh`
  is in flight (`IUserProvider.IsLoading == true`), the slot bridges the anonymous→authenticated flash.

The same question in code is `await user.IsAuthorized(…)` on any `ClaimsPrincipal`, with the same three overloads
(`Current.IsAuthorized(…)` in Rask.Data asks it of the user in flight).

Use `Authorize` for *content* gating; use `[Authorize]` on a page for *route* gating; inject `IUserProvider`
and read `.Current` directly when you need imperative logic.

The imperative form, live — gate in `Render()` on the current user (sign in / out to flip the branch):

<!-- demo:auth-user-gate -->

And the declarative `Authorize(…)` gate, live — sign in as *user* or *admin* to switch between the
`NotSignedIn`, `Forbidden` and `Authorized` slots:

<!-- demo:auth-authorize -->

---

## `[Authorize]` on an event handler

Put ASP.NET's own `[Authorize]` on the component method an event runs. Someone who does not meet it is told
so in a toast, the method does not run, and nothing on the page changes:

```csharp
Ui.Button.Danger.OnClick(Remove)["Remove"]

[Authorize(Roles = "admin")]
private async Task Remove() => await Tank.Remove(TankId);
```

- **The rule belongs to the method, however it is reached.** A method group (`.OnClick(Remove)`) is checked
  when the event arrives; a call inside a lambda (`.OnClick(() => Remove(row.Id))`) and every other direct
  call in your project is checked by an interceptor the build writes. A call the build cannot intercept — a
  generic method, a call through `base` — is [RASK109](diagnostics.md#rask109).
- **Checked at the event, against the session's principal** — the live session asks who it is on every
  event, so a role taken away a moment ago is already gone. A handler id posted by hand runs the same check:
  the browser never decides.
- **What the person sees** is the catalog's `HandlerForbidden` sentence (*You do not have permission to do
  that.*, Hungarian *Ehhez nincs jogosultsága.*) in an error toast. A form's submit handler says the same and
  saves nothing.
- **What is logged** is one Information line naming the method — `TanksPage.Remove was refused: the signed-in
  user does not meet its [Authorize].` — and nothing of the person.
- `[Authorize]` bare asks for a signed-in user, `Roles = "a,b"` for any of them, `Policy = "…"` for a policy;
  several attributes must all pass, and `[AllowAnonymous]` on the method lifts it. A method that returns no
  `Task` is checked without waiting, so give it a `Task` if its policy answers asynchronously.

Hide what the person cannot use with [the `Authorize` component](#declarative-gating); the attribute is what
makes it safe.

## A page the user may not open

A page whose `[Authorize]` refuses a **signed-in** user is not left: the address stays, the layouts above it
render as usual, and its outlet says *You do not have permission to view this page.* (`PageForbidden`) — on
the first request (answered 403), on an in-app navigation, and on a page whose role was taken away while it
was open. The layouts' own buttons keep working. Someone **not signed in** is still sent to sign in, as before.
With the UI kit on, the sentence is `Ui.Forbidden` — Flux's danger callout, an alert — and a page that decides for
itself who may see it draws the same in place of its content, with the same words in a refused save's toast:

```csharp
protected override Component? Render() => !Allowed ? Ui.Forbidden : Ui.Table[…];

Toast.Error(RaskStrings.Get(RaskString.PageForbidden, "You do not have permission to view this page."));
```

```csharp
[Route("/admin")] [Authorize] public sealed partial class AdminLayout : Component { … Outlet … }

[Route("users")] [ParentRoute(typeof(AdminLayout))] [Authorize(Roles = "admin")]
public sealed partial class UsersPage : Component { … }   // a signed-in non-admin: AdminLayout around the sentence
```

The sentence stands in for the first page of the chain that refuses the user, so a layout that itself refuses
them is replaced too.

## A page only for guests

The pages for getting in — sign in, register, forgotten password, reset password — are no use to someone who
is already in. Mark them `[Guest]`, and a **signed-in** reader is sent on instead, before the page is built:

```csharp
[AllowAnonymous]
[Guest]                                    // signed in already: to "/"
[Route("/login")]
public sealed partial class LoginPage : Component { … }

[Guest(Then = "/app")]                     // or to a page of your choosing
[Route("/register")]
public sealed partial class RegisterPage : AuthPage { … }
```

- **Never shown.** It is asked where `[Authorize]` is: the first request is answered with a real `302` to
  `Then`, and a link, Back or `Go()` in an open session lands on `Then` in place of the page, replacing its
  address — Back does not return to the sign-in page. On the Server host and in WebAssembly alike.
- **The same reader `[Authorize]` sees**: the request's user on a first request, the session's user as last
  revalidated in an open one — so a sign-in that has ended is a guest again and sees the page.
- **`Then` is a page of this app**, written from its root as `Go.To` takes one (`"/"` by default, Laravel's
  `HOME`); under a path base it is that app's page. Anything that could lead off the site — another site, a
  scheme, `//host` — throws `InvalidOperationException` naming the page, the rule of `LocalUrl.Sanitize`.
- **On a layout** it covers every page under it; a page's own `[Guest(Then = …)]` says where instead.
- Keep `[AllowAnonymous]` beside it where a fallback policy asks every page for a user: `[Guest]` says who is
  sent away, not who is let in.

`rask new` writes it on the sign-in, registration, forgotten-password and reset-password pages, as
Laravel Breeze's `guest` middleware covers them; the email-confirmation, sign-out and devices pages stay open
to a signed-in reader.

---

## Identity providers & production hardening

The provider integrations and the hardening reference now live in focused companion pages:

- **[Identity providers](authentication-providers.md)** — Keycloak / OpenID Connect, Auth0, AWS Cognito, and
  Duende IdentityServer.
- **[Production hardening](authentication-hardening.md)** — the hardening reference, running behind a reverse
  proxy, Content-Security-Policy, and the security checklist.


## Decision table

| Question | Choose |
|---|---|
| Server (WS) app, simplest + safest | **Cookie + Server** |
| WASM SPA talking to your own ASP.NET API, simplest + safest | **Cookie + WASM** |
| Static-file WASM SPA against an API on another origin | **Cookie + WASM**, with the API setting the cookie for its own origin — CORS with credentials, `SameSite=None; Secure` |
| Your own accounts, sessions you can list and end | **Rask.Auth** (on by default) |
| An existing ASP.NET Core Identity database | **Rask.Auth** reads its V3 password hashes: copy the rows into `User` and each rehashes on first sign-in |
| Central SSO / social login / corporate IdP | **OIDC** (+ cookie) — Keycloak, Auth0, AWS Cognito, Duende IdentityServer |

See the [`Authorize`](#declarative-gating) component and [Configuration](#configuration) for how each of
these gates content and is configured.
