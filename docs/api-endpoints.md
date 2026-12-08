# HTTP APIs (`Rask.Api` / `Rask.Api.Client`)

Sometimes you need a real HTTP API — a mobile client, a partner integration, a webhook receiver, or
just `curl`. [CQRS remote dispatch](cqrs.md) deliberately gives you none of that: its whole pitch is
that there is *no* `/api/*` endpoint to write. That is the right answer when the only caller is your own
browser code, and the wrong one when the caller is somebody else.

An API in Rask is a class: one address, one operation, its inputs as properties. Rask finds it at compile
time, maps it, describes it in an OpenAPI document and generates a typed client for it.

- [An Api class](#an-api-class) — `[Route]`, `: Api`, one of `Query`/`Create`/`Post`/`Update`/`Delete`
- [Answers](#answers) — `[Produces]` for text, the JSON encoder, the app's own problem writer
- [Who may call](#who-may-call) — `/external/api/…` for anyone, every other API for the app's own page only
- [Refusals](#refusals) — `Conflict` 409, `NotFound` 404, `Forbidden` 403, `UnprocessableContent` 422
- [HTTP QUERY](#http-query) — a query too long for an address, and the proxy in front
- [OpenAPI](#openapi) — `/external/api/openapi.json`
- [The typed client](#the-typed-client) — one method per Api class, named after it
- [Controllers and raw minimal APIs](#controllers-and-raw-minimal-apis) — off until the app turns them on
- [Validation](#validation) — `[Required]` and your `AbstractValidator<T>`, on a controller
- [What gets a client method](#what-gets-a-client-method) — and what is reported instead

---

## An Api class

```csharp
[Route("/external/api/eszaf/fueling-fates")]
[Authorize]
public sealed class FuelingFates(AppDb db) : Api
{
    [QueryParam] public IReadOnlyList<int> Ids { get; set; } = [];

    public Task<IReadOnlyList<FuelingFate>> Query() => db.Fuelings.FatesOf(Ids);
}
```

```csharp
[Route("/external/api/orders/{Id}/lines")]
[Authorize]
public sealed class AddLine(AppDb db) : Api
{
    public int Id { get; set; }              // {Id} in the route
    public string Text { get; set; } = "";   // the JSON body
    public int Quantity { get; set; }        // the JSON body

    public Task<OrderLine> Create() => db.Orders.Get(Id).Add(Text, Quantity);
}
```

The class has **one** public operation, named for what it does, and the name is the HTTP method:

| Operation | Answers | Success |
|---|---|---|
| `Query()` | `GET`, and HTTP `QUERY` with the inputs in the body | 200 |
| `Create()` | `POST` | 201 |
| `Post()` | `POST`, an action rather than a creation | 200, 204 when it returns nothing |
| `Update()` | `PUT` | 200, 204 when it returns nothing |
| `Delete()` | `DELETE` | 204 |

It takes no parameters (a `CancellationToken` at most) and returns a value, `Task<T>`, `ValueTask<T>`, or
nothing. Two operations, or none, is [RASK280](diagnostics.md#rask280).

**Inputs are properties.** A property named like a `{token}` in the route comes from the address. A
`[QueryParam]` property comes from the query string (`?ids=1&ids=2` for a list). Every other public settable
property of a `Create`, `Post` or `Update` is a member of the JSON body. A property that is none of these is
[RASK284](diagnostics.md#rask284). A value of the wrong type — `"many"` for an `int`, `seven` for an `{Id}` —
answers **422** with an `errors` object naming the property, before the operation runs.

Services come in through the constructor, as everywhere else. The caller's user and tenant come from its sign-in
or token, through [`Current`](data.md#the-current-user--current): a tenant is never an input.

The route is `Rask.Core.Routing.RouteAttribute` or ASP.NET's own; it must have an `api` segment
([RASK281](diagnostics.md#rask281)), and two classes on one address and method are
[RASK283](diagnostics.md#rask283). The class's attributes are its endpoint's metadata, so `[Authorize]`,
`[AllowAnonymous]`, `[EnableRateLimiting]` and friends work as on a controller.

There is nothing to wire: `RaskApp` (and `AddRaskSpaHost`/`MapRaskSpa`) map every Api class of the app. An app
assembled by hand calls `AddRaskApi()` and `MapRaskApi()`.

---

## Answers

An Api class answers as an ASP.NET endpoint would, so a caller written against one keeps working.

**`[Produces]` on a string.** An operation returning `string` answers a JSON string (`"token"`). ASP.NET's own
`[Produces("text/plain", "application/json")]` on it lets the caller choose by `Accept`, as MVC's
`StringOutputFormatter` does: `text/plain` gets the raw text (`token`), `application/json` preferred gets the JSON
string, and a request naming nothing it can have — no `Accept`, `*/*`, `application/xml` — gets `text/plain`. The
generated client asks for JSON, and reads an operation that produces only `text/plain` as its text. Any other content
type, `text/plain` on an answer that is not a string, or `[Produces]` on an operation that answers nothing is
[RASK286](diagnostics.md#rask286).

**JSON is written with the app's encoder.** Answers and problem documents take the `JavaScriptEncoder` of ASP.NET's
`JsonOptions`, the one minimal APIs use:

```csharp
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Encoder = JavaScriptEncoder.Default);
```

Without one, Rask writes every letter as itself — `{"name":"Kovács Árpád"}`, not `Kov\u00E1cs` — and still escapes
`<`, `>`, `&`, `'` and `"`, so an answer pasted into a page cannot close a tag
(`UnicodeRanges.All`, with `<`, `>`, `&`, `'`, `"`, `` ` `` and `+` forbidden by name — `UnicodeRanges.All` alone lets them through).

**The app's own problem writer.** A refusal, a value of the wrong type and the 404/405 guard are offered first to the
app's own `IProblemDetailsWriter`s, in the order it registered them; the first whose `CanWrite` says yes writes the
answer — its own status and body if it likes. An app that replaced ASP.NET's `IProblemDetailsService` is asked through
it. ASP.NET's built-in writers are not asked, so without a writer of the app's own the answer is Rask's problem
document (see [Refusals](#refusals)).

```csharp
// A caller written years ago expects 400 and a sentence for a wrong password.
public sealed class LegacySignInAnswer : IProblemDetailsWriter
{
    public bool CanWrite(ProblemDetailsContext context) => context.Exception is WrongPassword;

    public ValueTask WriteAsync(ProblemDetailsContext context)
    {
        context.HttpContext.Response.StatusCode = 400;
        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        return new(context.HttpContext.Response.WriteAsync("bad credentials"));
    }
}
```

`context.ProblemDetails` holds what Rask would have written — `Type`, `Status`, `Detail`, and `Errors` (an
`HttpValidationProblemDetails`) for a 422; `context.Exception` is the refusal, or null for the guard's 404/405.

---

## Who may call

The address decides, before routing:

- **`/external/api/…` is outside.** Anyone reaches it; the class's own `[Authorize]` decides who is answered.
  An outside class with neither `[Authorize]` nor `[AllowAnonymous]` is [RASK282](diagnostics.md#rask282) —
  say which one you meant.
- **`[External]` on a class is the one explicit exception**: the class answers anyone although its route is not
  under `/external/` — for an address a program outside already calls and cannot change. Its `[Authorize]` decides
  as above, and RASK282 asks the same of it. Only that class opens: an inside endpoint routing prefers at the same
  address (a literal `/api/things/special` beside `[External] /api/things/{Id}`) still answers outsiders 404.

  ```csharp
  [Route("/api/auth"), External, AllowAnonymous]
  public sealed class SignIn(IAuthService auth) : Api
  {
      public string Name { get; set; } = "";
      public string Password { get; set; } = "";

      [Produces("text/plain", "application/json")]
      public Task<string> Post() => auth.LoginAsync(Name, Password);   // 200, the token
  }
  ```
- **Every other API (any path with an `api` segment) is inside.** It answers the app's own page and nobody
  else: everyone else gets **404**, the same answer as an address that does not exist.

"The app's own page" is what a page this host served has and another caller does not. A page response hands
the browser a `rask-page` cookie (`__Host-rask-page` over HTTPS; `SameSite=Strict`), and a request to an inside
API must echo its value in the `rask-page` header, come from the app's origin (`Origin`/`Referer`) and not be
cross-site (`Sec-Fetch-Site`). Only script on the app's origin can read the cookie, so the echo is what another
site cannot forge. Rask's clients send it themselves: `rask.js` adds it to every same-origin `fetch` to an inside
API, and the WebAssembly host's `HttpClient` to every request. Your page's own `fetch("/api/…")` needs nothing.

There is **no IP rule**. Behind a proxy every caller is the proxy, and `X-Forwarded-For` is whatever the caller
wrote: a loopback exception would open the inside API to anyone who sends `X-Forwarded-For: 127.0.0.1`
(`CallerTests.A_caller_claiming_to_be_the_server_itself_is_still_turned_away`).

`HttpContext.IsRaskApi()` and `HttpContext.IsExternalApi()` say what an address is, for middleware of the app's
own (`IsExternalApi()` sees `[External]` once routing has chosen the endpoint).

**Signing in from outside.** The accounts battery's `/api/auth/*` is inside: it is the page's sign-in. With
[bearer sign-in](authentication.md) on, `POST /external/api/auth` takes the same credentials and answers the
bearer token, for a program; there is no logout or refresh outside — a token ends when it expires.

**Not found is a problem document.** A request under an API root that matches nothing answers `404`
`application/problem+json` rather than reaching the app's catch-all and rendering a page with a 200
(`ApiOptions.NotFound`, on by default). A method a real route does not answer — a `POST` to a GET-only
route — is `405` with `Allow` naming the ones it does.

---

## Refusals

An operation refuses by throwing the refusal, as an aggregate does, and the caller gets an RFC 9457 problem
document with the sentence as `detail`:

| Thrown | Status |
|---|---|
| `Conflict` | 409 |
| `NotFound` (also `Find(id)` / `First()` over nothing) | 404 |
| `Forbidden` | 403 |
| `UnprocessableContent` | 422, with `errors` by field |

The generated client throws the same kind back — `SaidConflict`, `RowMissing`, `SaidForbidden`, `FieldsRefused`
(all `Rask.Wire`, deriving from `Conflict`, `NotFound`, `Forbidden`, `UnprocessableContent`), and `NotAdmitted` for
a 401 — so `catch (Conflict refused)` reads the same on either side of the wire.

---

## HTTP QUERY

A `Query()` answers `GET` and the HTTP `QUERY` method ([RFC 10008](https://www.rfc-editor.org/rfc/rfc10008)): a
safe, idempotent read whose inputs travel in the body. The generated client sends `GET` while the address fits
(`ApiCall.MaxAddress`, 2000 characters) and `QUERY` with the `[QueryParam]` inputs as a JSON body when it does
not. There is no `POST` fallback.

**The proxy in front must pass `QUERY`.** Caddy, which `rask deploy` writes, passes every method unchanged. A
proxy, firewall or CDN with a method allow-list needs `QUERY` added, or a long query fails there rather than in
the app.

---

## OpenAPI

Every external Api class (under `/external/` or `[External]`) is described in an OpenAPI 3.1 document, written at compile time and served at
`/external/api/openapi.json`: paths, parameters, the body, the success and refusal responses, the schemas and
the bearer security scheme. The `operationId` is the class name. Inside APIs are not described; they have one
caller, and it is generated from the same source.

---

## The typed client

`Rask.Api.Client` generates one `ApiClient` per app, with one method per Api class: the class name, the inputs in
declaration order, then a `CancellationToken`:

```csharp
host.Services.AddRaskApiClient();
```

```csharp
public sealed class Fates(ApiClient api) : Component
{
    private IReadOnlyList<FuelingFate> _fates = [];

    protected override async Task OnMount() => _fates = await api.FuelingFates([1, 2, 3]);
}
```

The URL, the method, the request shape and the response shape are stated once, on the class. Rename the route
and the call still compiles and still reaches it; change an input and the call site stops compiling.

The codecs are the reflection-free ones the CQRS codecs use, so a shape means the same thing on either, and the
client publishes clean under the WASM/AOT trimmer.

> **The shapes that cross the wire live in `Shared/`.** A request or response type declared anywhere else
> on the server side is invisible to the browser app, so the generated client returns a type it cannot
> compile — and you meet it as `CS0246` inside generated code you never wrote. Same rule as a CQRS
> message record: the **handler** is server-only, the **shape** is shared.

### Securing an endpoint

`[Authorize]` works the way it does in any ASP.NET app — on the controller, on the action, with a policy
or roles, and `[AllowAnonymous]` to open one route on an otherwise protected controller:

```csharp
[ApiController]
[Route("external/api/orders")]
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

On the client side, attach the token with `ApiClientOptions.ConfigureRequest` — it receives the
request rather than the `HttpClient`, so a token is scoped to the call instead of becoming ambient state
shared by everything that resolves the same client.

None of this is re-implemented: an API controller *is* its own endpoint, so ASP.NET's own authorization
applies and Rask stays out of the way.

**The caller is also ambient.** In a Rask app with its data layer on, every HTTP request — a controller, a
minimal API endpoint, a CQRS endpoint — runs with its signed-in user reachable from
[`Current`](data.md#the-current-user--current): `User.Current?.Id` is the caller's id, and a
[tenant-scoped](multi-tenancy.md) read filters to the caller's tenant with nothing passed to it. It is set after
authentication, from `HttpContext.User`, so an action and the static factory it calls agree on who is asking —
the factory has no `User` property to read. `ControllerBase.User` is still there, and says the same.

### Failures

A call that does not succeed throws `ApiException`. `StatusCode` is `null` when the request never
reached a server at all — DNS, TLS, a dropped connection, a timeout — with the cause in
`InnerException`. A status means the server answered and said no. Those need different handling, and an
exception that blurred them would make "is it down, or am I wrong?" unanswerable:

```csharp
catch (ApiException ex) when (ex.StatusCode is null) { /* offline: queue it */ }
catch (NotFound)                                      { /* gone: show empty  */ }
catch (ApiException ex) when (ex.Errors is { } fields) { /* rejected: show them */ }
```

A refusal arrives as its own type instead (see [Refusals](#refusals)); a 422 as `FieldsRefused`, whose
`Failures` name the fields. `Errors` is populated for a controller's [validation rejection](#validation), keyed by field with the empty key
holding rules about the request as a whole — the same map `RemoteDispatchException.Errors` carries. It
is the one failure whose text is safe to show: a validation message was authored for whoever sent the
request, which is why it crosses the wire when handler exception text does not.

On the server, an endpoint or an action that throws needs no handler of the app's own: outside Development it
answers an RFC 9457 problem — a 500 that carries only a `reference` to the `Rask.Errors` log line, a
`Conflict` a 409, an `UnprocessableContent` a 422 with `errors`, a `Forbidden` a 403 (401 signed out), and a
`NotFound` (`Find(id)` or `First()` over nothing) a 404 — each with its sentence as `detail`. A POST that sends the
browser on answers `Response.SeeOther(url)` (namespace `Rask.Server`). See [a request that is not a page](lifecycle.md#a-request-that-is-not-a-page).

`ApiClientOptions.ConfigureRequest` is the hook for a bearer token or a tenant header. It receives
the *request* rather than the `HttpClient`, deliberately: a token on the client is ambient state shared
by everything that resolves it, while a token here is scoped to the call being made.

---

## Controllers and raw minimal APIs

An app's API is its Api classes. Two other forms stay available, each behind an explicit opt-in, and both
follow the same address rule — under `/external/api` for anyone, any other API for the app's own page:

- **Controllers**: `c.Api.Configure(o => o.Controllers = true)` (or `Rask:Api:Controllers`). ASP.NET discovers
  the app's `[ApiController]` classes, and the client gets one class per controller (`PostsController` →
  `PostsClient`).
- **Raw minimal APIs** (`MapGet`, `MapPost`, …): `<RaskMinimalApis>true</RaskMinimalApis>` in the project.
  Without it each call is [RASK285](diagnostics.md#rask285): an endpoint Rask does not see has no client, no
  OpenAPI entry and no compile-time checks. A raw minimal API gets no client method.

```csharp
app.Configure(c => c.Api.Configure(o =>
{
    o.Controllers = true;   // discover [ApiController] classes
    o.NotFound = false;     // answer unmatched API paths yourself
}));
```

What `AddRaskApi()` registers for controllers is `AddMvcCore().AddDataAnnotations()`, not `AddControllers()`:
the API explorer, CORS services and formatter mappings are machinery an app adds when it wants it. DataAnnotations
stays because dropping it changes **behaviour**: a `[Required]` on a request body would silently stop being
enforced.

---

## Validation

A controller is validated like everything else in a Rask app, with nothing declared: the body's
DataAnnotations attributes, then the `AbstractValidator<T>` written for its type — including
`MustAsync` rules, which neither `ModelState` nor `Validator.TryValidateObject` can run.

```csharp
public sealed class NewOrder
{
    [Required] public string? Reference { get; set; }
    [Range(1, 100)] public int Quantity { get; set; }
}
```

A failure answers `422` `application/problem+json` with an `errors` object keyed by field, under the
stable `type` documented at [a rejected request](validation.md#a-rejected-request) — the same document a
rejected CQRS dispatch sends, so a client handles either. The generated client surfaces it as
`ApiException.Errors`.

Controllers are covered wherever they live. A raw minimal API is covered when it is mapped through
`app.MapEndpoints(e => …)`; one mapped straight onto the built `WebApplication` asks for the convention
by name with `.RequireRaskValidation()`, because ASP.NET has no global endpoint filter.

An Api class's inputs are checked as they are read (a value of the wrong type is 422 naming the property); its
rules belong to the aggregate it calls, which refuses with `UnprocessableContent` or `Conflict`.

Full detail — the off switch, what it leaves to ASP.NET, and the client side — is in
[validation.md](validation.md#http-endpoints).

---

## What gets a client method

Everything whose shape can be written as one, and a diagnostic naming the reason for everything else.
A method silently missing from a client reads as a broken generator, so nothing is skipped in silence.

| Written on the server | In the client |
|---|---|
| `ActionResult<Post>`, `Task<Post>`, `Post` | `Task<Post>` |
| `Task`, `void`, `NoContent` | `Task` |
| `Ok<Post>`, `Results<Ok<Post>, NotFound>` | `Task<Post>` |
| `IActionResult` + `[ProducesResponseType(typeof(Post), 200)]` | `Task<Post>` |
| `IActionResult` alone | nothing — [RASK068](diagnostics.md#rask068), naming `[ProducesResponseType]` |

A controller is one ASP.NET serves as an API controller: `[ApiController]` on it, on a base controller, or on
the assembly (`[assembly: ApiController]`); its client has the actions it inherits from base controllers too, and an
abstract base gets none of its own. An action's route is its verb attribute's template, or the action's own
`[Route]` when the verb attribute has none (`[HttpGet, Route("{id}")]`) — the first one, when it carries several,
which [RASK125](diagnostics.md#rask125) says. The Api classes' `ApiClient` lands in the
project's root namespace.

Parameters follow ASP.NET's own `[ApiController]` binding rules: a name matching a route token binds
from the route, a simple type from the query, and the one complex type left is the body. `[FromRoute]`,
`[FromQuery]`, `[FromBody]` and `[FromHeader]` say so explicitly. A route token the caller may leave out
(`{page?}`) drops its segment when the argument is null; a record bound `[FromQuery]` is
[RASK068](diagnostics.md#rask068) — take its members as separate parameters.

Anything the caller does not supply is **not** a client parameter — `[FromServices]`, `HttpContext`,
`CancellationToken`, `ClaimsPrincipal`, `IFormFile`. An injected service is recognised without
`[FromServices]` too: a parameter only reaches the client's signature if its type is one the wire can
carry, and an interface or abstract type is exactly the shape of something that comes from the
container.

Two things worth knowing because they are easy to get wrong by hand:

- **Optional parameters keep the server's default.** An `int page = 1` generates `page = 1`, not
  `page = default` — which would send `page=0` whenever a caller omitted it and quietly override the
  server's own default with a zero that type-checks everywhere.
- **The client asks for JSON.** An action returning `string` otherwise answers `text/plain`, because
  ASP.NET's `StringOutputFormatter` wins content negotiation, and `return "ok"` would arrive as `ok`
  rather than `"ok"`.

Diagnostics: [RASK067](diagnostics.md#rask067) (no wire encoding), [RASK068](diagnostics.md#rask068)
(endpoint skipped, with the reason), [RASK069](diagnostics.md#rask069) (two endpoints claiming one
client method), [RASK280](diagnostics.md#rask280)–[RASK286](diagnostics.md#rask286) (Api classes and raw
minimal APIs).

---

See also: [CQRS](cqrs.md) for when the only caller is your own browser code and no HTTP surface needs to
exist, [HTTP & files](http-and-files.md) for calling APIs you did not write, and
[Authentication](authentication.md) for securing endpoints with `[Authorize]`.
