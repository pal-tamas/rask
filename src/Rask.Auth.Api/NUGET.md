# Rask.Auth.Api

Accounts as **JSON endpoints**, for an ASP.NET Core app that renders no [Rask](https://rask.sh)
components — a plain ASP.NET app or API where something else owns the UI.

Register, sign in, sign out, `/me`, email confirmation and password reset, all at `/api/auth`, on the app's own
`User` aggregate: PBKDF2 or bcrypt password hashing, a session row per signed-in device that signing out elsewhere
or a password reset ends at once (and, with `ExpireDailyAt`, every day at a set time), throttling rather than lockout, and passkeys beside the password. The first account to register becomes the
administrator.

```csharp
builder.Services.AddRaskAuth<AppDbContext>();
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapRaskAuth();          // POST /register, /login, /logout — GET /me — plus the recovery flows
```

Map the tables in `OnModelCreating` and create the schema:

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddRaskAuth();
```

```bash
rask db add AddAuth && rask db update
```

Declare the user type once, anywhere in the app — `partial`, saying `IUser`: the generator finds it and generates the
account into it (`Email`, a sealed `PasswordHash Password` app code can neither make nor read, `EmailConfirmedAt`,
`PasswordChangedAt`, `Roles`), and adding a column is adding a property:

```csharp
public readonly partial record struct UserId(Guid Value);

public sealed partial class User : Aggregate<UserId>, IUser
{
    public string DisplayName { get; private set; } = "";
}
```

Its tenant is its own column, typed by the tenant it names — `User : Aggregate<UserId>, IUser, IBelongsTo<Tenant>` with
`public TenantId? TenantId { get; private set; }` — optional; sign-in spans tenants, while `User.Where(…)` reads the
tenant in flight's users (`Tenant.Across()` everyone, `Tenant.None()` those of no tenant).

A users table keyed by text, whose people sign in by user name, keeps both — and its bcrypt hashes:

```csharp
public sealed partial class User : Aggregate<string>, IUser
{
    [SignInName] public Username Username { get; private set; }
}
```

An administrator manages the accounts of the tenant they work in — signing nobody in, and refused to anybody whose
row lacks the `admin` role:

```csharp
await Accounts.Create(name, password);
await Accounts.SetPassword(id, password);   // ends that user's sessions; blank leaves it
await Accounts.Remove(id);                  // with their sessions and passkeys
```

A token on an aggregate of the app's own is kept as its hash, and never shown — `ToString`, JSON and a log line say
`"••••"`:

```csharp
var (token, stored) = SecretToken.Create();                 // hand `token` out once, keep `stored` (its SHA-256)
var key = await ApiKey.Where(k => k.Token == SecretToken.Of(presented)).FirstOrDefault();
```

## Which package

| | |
| --- | --- |
| **Rask.Auth.Api** | This one. The front end owns sign-in; the host answers `/api/auth`. No components, no renderer, no `Rask.Core`. |
| **Rask.Auth** | The app *is* a Rask app. Everything here, plus a host-neutral `IAuth` for components; `rask new` writes the sign-in pages into the app. |
| **Rask.Auth.Client** | The same flows called from a WebAssembly client. |

Reference one of the first two, never both: `Rask.Auth` already contains this package.

## Why it is separate

`Rask` — the core, with the renderer — is a dependency of the hosts that render components
(`Rask.Server`, `Rask.Wasm`) and of nothing else, so a host that renders nothing ships no copy of it.
A battery that needed Core could therefore not run on such a host at all: the assembly is simply
absent and the app aborts before `Main`.

This package is the accounts battery with that dependency removed. It talks to the wire contract in
`Rask.Wire` — the `/api/auth` paths, the request and response shapes, `AuthResult` — which the
browser-side `Rask.Auth.Client` also takes, so both halves agree without either one carrying the
renderer.

## Bearer tokens

Cookies are the default and the right answer for anything running in a page. A non-browser caller
opts in:

```csharp
builder.Services.AddRaskAuth<AppDbContext>(o =>
{
    o.Bearer = true;
    o.BearerSigningKey = key;   // from configuration: Rask__Auth__BearerSigningKey, at least 32 bytes
});
```

Then send `X-Rask-Auth-Mode: bearer` alongside `X-Rask-Auth` and a sign-in answers with a token in
the body — never a cookie, never a header, so nothing stores it on the caller's behalf.

An app with a login contract of its own keeps it and lets Rask issue the token, with the login
endpoint's throttling and hash renewal:

```csharp
app.MapPost("/api/auth", async (PartnerLogin body, HttpContext http, IBearerSignIn bearer) =>
    await bearer.SignIn(body.Username, body.Password, AuthClient.Of(http)) is { Token: { } token }
        ? Results.Text(token)
        : Results.Unauthorized());
```

## Email

Confirmation and reset links go out through the app's own mail queue (`Rask.Mail`), so they survive a
restart between "the account exists" and "the email went out". An app with no mail battery is told it
cannot send a reset link rather than silently queueing one nowhere.

---

Part of [Rask](https://rask.sh). Full documentation: <https://rask.sh/docs/guides/authentication>.
