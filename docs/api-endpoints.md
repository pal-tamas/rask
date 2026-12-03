# HTTP APIs (`Rask.Api`)

Sometimes you need a real HTTP API — a mobile client, a partner integration, a webhook receiver, or
just `curl`. [CQRS remote dispatch](cqrs.md) deliberately gives you none of that: its whole pitch is
that there is *no* `/api/*` endpoint to write, and its route is a framework-internal path carrying a
CLR type name. That is the right answer when the only caller is your own browser code, and the wrong
one when the caller is somebody else.

So write the endpoint the ordinary ASP.NET way. Rask hosts it properly: controllers are mapped, an unmatched
request under the API prefix answers a problem document, and the request body is validated like every other
input of the app.

- [Hosting](#hosting) — `AddRaskApi()` / `MapRaskApi()`, and the 404 that was missing
- [Securing an endpoint](#securing-an-endpoint) — `[Authorize]`, enforced as in any ASP.NET app
- [Minimal APIs](#minimal-apis) — `MapGet`/`MapPost` inside `MapEndpoints`
- [Validation](#validation) — `[Required]` and your `AbstractValidator<T>`, async rules included

---

## Hosting

There is nothing to wire. Like every other battery, referencing the framework is what turns this on —
write a controller and it answers:

```csharp
var app = RaskApp.Create(args);
app.Run<App>();
```

Nothing about the endpoint itself is Rask-specific either:

```csharp
[ApiController]
[Route("api/posts")]
public sealed class PostsController(AppDb db) : ControllerBase
{
    [HttpGet("{id:int}")]
    public async Task<ActionResult<Post>> Get(int id) =>
        await db.Posts.Get(id) is { } post ? post : NotFound();
}
```

### Order is not what makes this work

It is worth being blunt about this, because Rask's own docs used to say the opposite. Endpoint routing
matches on **precedence**, never on registration order, and every route you write is more specific than
Rask's `/{**path}` catch-all. Your endpoints answer from either side of `MapRask`. `MapEndpoints` is a
readable place to put them, not a fix for a bug.

What order *cannot* fix — and what `MapRaskApi()` does — is a request under your API prefix that
matches **nothing**. Without a guard it reaches the catch-all and renders the app, so a mistyped or
deleted route answers `200` with a web page and the caller's JSON parse fails a long way from the
cause. `MapRaskApi()` answers `404` with an RFC 9457 problem document under `ApiOptions.Prefix`
(default `/api`) and leaves every other path alone.

That guard is an ordinary endpoint rather than a fallback, deliberately: a fallback sits at
`int.MaxValue` and would lose to the catch-all, while at the same order `/api/{**rest}` outranks
`/{**path}` — and loses in turn to every real route beneath it.

```csharp
app.Configure(c =>
{
    c.Api.Configure(o =>
    {
        o.Prefix = "/services";        // where this app's endpoints live
        o.NotFound = false;            // answer for unmatched paths yourself
        o.Controllers = false;         // minimal APIs only; never discover a controller
    });
});
```

An app assembled by hand, without `RaskApp`, calls `AddRaskApi()` and `MapRaskApi()`
itself. `MapRaskApi()` returns the endpoint group, so rate limiting, CORS or output caching attach to
the whole API in one line: `app.MapEndpoints(e => e.MapRaskApi().RequireRateLimiting("api"));`

### What gets registered

`AddMvcCore().AddDataAnnotations()`, not `AddControllers()`. An API controller needs the core —
routing, model binding, the JSON formatters, the `[ApiController]` conventions — while `AddControllers`
layers on the API explorer, CORS services and formatter mappings: machinery for OpenAPI documents,
cross-origin policies and `.json`-style URL suffixes that an app gets whether it asks or not.

DataAnnotations is the one addition, because dropping it changes **behaviour** rather than weight: a
`[Required]` on a request body silently stops being enforced, and an endpoint that quietly accepts what
it used to reject is worse than a heavier registration. (Checked by
`A_required_member_is_still_enforced_by_the_lean_registration`, which goes red without it.) An app that
wants CORS or an OpenAPI document adds `AddCors()` or `AddApiExplorer()` — a line it would have written
anyway.

---

## Securing an endpoint

`[Authorize]` works the way it does in any ASP.NET app — on the controller, on the action, with a policy
or roles, and `[AllowAnonymous]` to open one route on an otherwise protected controller:

```csharp
[ApiController]
[Route("api/orders")]
[Authorize]
public sealed class OrdersController(AppDb db) : ControllerBase
{
    [HttpGet("{id:int}")]
    public Task<ActionResult<Order>> Get(int id) => ...;

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "admin")]
    public Task Cancel(int id) => ...;
}
```

Nothing about it is Rask-specific, and the lean registration does not weaken it: enforcement is asserted
over real HTTP in `AuthorizeTests` — 401 anonymous, 403 for a role the caller lacks, 200 for one they
hold — because an `[Authorize]` that silently stopped being enforced would still *look* like protection
in the source.

Your app still calls `AddAuthentication`/`AddAuthorization` and `UseAuthentication`/`UseAuthorization`;
the [accounts battery](authentication.md) registers them, so a scaffolded app already has them. Their
absence fails loudly at startup rather than quietly per request.

Unlike CQRS remote dispatch, none of this is re-implemented: there, two shared endpoints cannot carry
per-message metadata, so `Rask.Cqrs.Server` reads `[Authorize]` off the handler at compile time and
enforces it imperatively. An API controller *is* its own endpoint, so ASP.NET's own authorization
applies and Rask stays out of the way.

**The caller is also ambient.** In a Rask app with its data layer on, every HTTP request — a controller, a
minimal API endpoint, a CQRS endpoint — runs with its signed-in user reachable from
[`Current`](data.md#the-current-user--current): `Current.UserId` is the caller's id, and a
[tenant-scoped](multi-tenancy.md) read filters to the caller's tenant with nothing passed to it. It is set after
authentication, from `HttpContext.User`, so an action and the static factory it calls agree on who is asking —
the factory has no `User` property to read. `ControllerBase.User` is still there, and says the same.

### Failures

On the server, an endpoint or an action that throws needs no handler of the app's own: outside Development it
answers an RFC 9457 problem — a 500 that carries only a `reference` to the `Rask.Errors` log line, a
`RefusedException` a 400 whose `detail` is its message, and the app's own exceptions whatever
`server.Answer<T>(status)` says. See [a request that is not a page](lifecycle.md#a-request-that-is-not-a-page).

---

## Minimal APIs

Read from the `MapGet`/`MapPost`/… invocations themselves, with no attribute and no registration:

```csharp
app.MapEndpoints(e =>
{
    e.MapGet("/api/widgets/{id:int}", async (int id, AppDb db) =>
        await db.Widgets.Get(id) is { } w ? TypedResults.Ok(w) : Results.NotFound());

    e.MapPost("/api/widgets", (Widget body, AppDb db) => db.Add(body));
});
```

They are ordinary ASP.NET endpoints: `MapEndpoints` is where Rask hands you the route builder, so the
[validation](#validation) convention reaches them with nothing declared.

---

## Validation

An endpoint is validated like everything else in a Rask app, with nothing declared: the body's
DataAnnotations attributes, then the `AbstractValidator<T>` written for its type (when the app references
`Rask.Validation.FluentValidation`) — including
`MustAsync` rules, which neither `ModelState` nor `Validator.TryValidateObject` can run.

```csharp
public sealed class NewOrder
{
    [Required] public string? Reference { get; set; }
    [Range(1, 100)] public int Quantity { get; set; }
}
```

A failure answers `400` `application/problem+json` with an `errors` object keyed by field, under the
stable `type` documented at [a rejected request](validation.md#a-rejected-request) — the same document a
rejected CQRS dispatch sends, so a client handles either.

Controllers are covered wherever they live. A minimal API is covered when it is mapped through
`app.MapEndpoints(e => …)`; one mapped straight onto the built `WebApplication` asks for the convention
by name with `.RequireRaskValidation()`, because ASP.NET has no global endpoint filter.

Full detail — the off switch and what it leaves to ASP.NET — is in
[validation.md](validation.md#http-endpoints).

---

See also: [CQRS](cqrs.md) for when the only caller is your own browser code and no HTTP surface needs to
exist, [HTTP & files](http-and-files.md) for calling APIs you did not write, and
[Authentication](authentication.md) for securing endpoints with `[Authorize]`.
