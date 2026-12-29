# Authentication in Rask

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
— see [the resolver](multi-tenancy.md). A tab opened before its user chose another
tenant works in the chosen one from its next action. A row the page still holds from before does not come along:
it [belongs to the tenant it was loaded in](multi-tenancy.md), and saving it
in the new one is refused — load it again.

**A tenant chosen with your own sign-in is not yours to revalidate.** With
[`MapRaskTenantChoice`](multi-tenancy.md) and `o.Cookie(…)` (or `o.SignIn`), Rask puts the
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
way back: `/login?returnUrl=…`, or wherever the app says its sign-in page is. No message is shown; the page says
what is needed. An open page is navigated there in place. A tab whose connection was refused loads its page again
and is redirected there by that request: the tab marks the reload with a cookie that lasts thirty seconds and
names the app it is for — `__Host-rask-ended` over https, which a browser takes from this host alone, so a
neighbouring subdomain cannot plant it — and the server believes it once, for an anonymous request to that app,
and removes it.

The sign-in page need not be the app's. With a page of its own at `Rask:Auth:LoginPath` (`/login` unless set) the app
shows it in place — at `/uj/login` under `MapRask<App>(pathBase: "/uj")` — and the way back is the page's address
inside the app (`returnUrl=%2Fdestinations…`). Without one, Rask goes where the host's authentication says its sign-in page is:
the `LoginPath` of the default challenge scheme, when that is a cookie scheme (`.AddCookie(o => o.LoginPath =
"/login")`). Its router has nothing there to show, so the page is *loaded* from there instead of navigated in
place, the reloading tab is redirected there just the same, and the way back is the page's full address under the
scheme's `ReturnUrlParameter`: `/login?ReturnUrl=%2Fuj%2Fdestinations%3Fpage%3D2`, which the host's sign-in can send
the reader back to as it is. A host that signs in with a JWT bearer token read from a cookie has no scheme that names a
login page — it says where it is with `RaskServerOptions.SignInPath` (`Rask:Server:SignInPath`), the case of an old
front end that serves `/login` beside the mounted app:

```csharp
builder.AddRask(configureServer: o => o.SignInPath = "/login");
```

The way back there is `/login?returnUrl=%2Fuj%2Fdestinations%3Fpage%3D2`. The order is fixed: the app's own sign-in
page first, then the cookie scheme's `LoginPath` — which wins over `SignInPath` when both are set — then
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
Rask.Auth (in every Rask.Server app). It is never shown: `ToString()`, the
debugger and JSON say `"••••"`, a log line `logger.LogInformation("{Hash}", token)` writes the mask, and no generated
form has a field for one.

**A password belongs to the account.** `PasswordHash` is the `Password` the build generates into your `User`, and it is
sealed: no public constructor or factory, the hash text internal, `ToString()`, the debugger and JSON `"••••"`. Your code
cannot make one, check one or read its hash — Rask.Auth hashes with its own hasher (Rask's PBKDF2, bcrypt
`$2a$`/`$2b$`/`$2y$` and Identity V3 read; new hashes under `o.PasswordHashing`), checks on sign-in in constant time and
renews an outdated hash on the sign-in that proves the password. An app with a users table of its own moves it onto
Rask.Auth: key it as it is keyed, say `IUser`, and mark the name people sign in with
[`[SignInName]`](authentication.md); a column of bcrypt hashes named `PasswordHash` is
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
| A protected page, nobody signed in: a first request, or a navigation in an open page | the cookie scheme's `LoginPath` (`Rask:Auth:LoginPath`), with the way back in `returnUrl`; a WebAssembly app says it in `AddRaskAuthClient(o => o.LoginPath = …)` |
| A signed-in user the route forbids | stays on the address: [the page says so inside its layout](authorization.md), answered 403 |
| Sign-in/out redeem ticket lifetime | 30 seconds, single use, bound to the live session |
| [Session cookie](#your-own-token-in-a-session-cookie) flags | `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/` |

The first row's path is an `AuthOptions` value, shown here with the others at their defaults. `AccessDeniedPath`
is where the cookie scheme sends a forbidden request to an endpoint that is not a Rask page (a controller, a
minimal API); a Rask page answers that request itself, in its layout:

```csharp
app.Configure(c => c.Auth.Configure(o =>
{
    o.LoginPath = "/login";          // ← where a reader nobody signed in is sent
    o.AccessDeniedPath = "/forbidden";  // ← a forbidden non-page endpoint
    o.CookieName = "rask.auth";      // Secure + HttpOnly + SameSite=Lax are not knobs
}));
```

---

## Try it

Sign in as *user* or *admin* and the page shows another part:

<!-- demo:auth-user-gate -->

<!-- demo:auth-authorize -->

## Identity providers & production hardening

The provider integrations and the hardening reference now live in focused companion pages:

- **[Identity providers](authentication-providers.md)** — Keycloak / OpenID Connect, Auth0, AWS Cognito, and
  Duende IdentityServer.
- **[Production hardening](authentication-hardening.md)** — the hardening reference, running behind a reverse
  proxy, Content-Security-Policy, and the security checklist.
