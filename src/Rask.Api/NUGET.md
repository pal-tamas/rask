# Rask.Api

HTTP APIs for a Rask app, written as **classes**: one address, one operation, the inputs as properties.

```csharp
[Route("/external/api/orders/{Id}/lines")]
[Authorize]
public sealed class AddLine(AppDb db) : Api
{
    public int Id { get; set; }              // from the route
    public string Text { get; set; } = "";   // from the JSON body
    public int Quantity { get; set; }

    public Task<OrderLine> Create() => db.Orders.Get(Id).Add(Text, Quantity);   // POST → 201
}
```

`Query()` answers `GET` and HTTP `QUERY` (200), `Create()` `POST` (201), `Post()` `POST` as an action (200, 204 when
it returns nothing), `Update()` `PUT` (200/204), `Delete()` `DELETE` (204). `[Produces("text/plain", "application/json")]`
on an operation returning `string` picks the content type by `Accept`, as MVC does; an app's own
`IProblemDetailsWriter` writes the refusals it can; JSON is written with ASP.NET's `JsonOptions` encoder (by default
every letter as itself). `[QueryParam]` properties come from the query string. A value of the wrong type answers 422 naming
the field; a thrown `Conflict`, `NotFound`, `Forbidden` or `UnprocessableContent` answers 409, 404, 403 or 422 as a
problem document. The classes are found at compile time — no reflection, no registration:

```csharp
RaskApp.Create(args).Run<App>();   // every Api class is mapped
```

## Who may call

The address decides. **`/external/api/…`** answers anyone, and the class's `[Authorize]` decides who is served (an
outside class without `[Authorize]` or `[AllowAnonymous]` is a warning). `[External]` makes one class at an inside
address reachable from outside too — the one explicit exception, for an address a program already calls. **Every other API** answers only the app's
own page — a same-origin request echoing the page cookie in the `rask-page` header, which Rask's script and
WebAssembly client send by themselves — and 404 to everyone else. There is no IP rule: a spoofed
`X-Forwarded-For: 127.0.0.1` opens nothing.

An unmatched path under an API root answers an RFC 9457 404 instead of the app's page with a 200.

## OpenAPI and the client

The outside classes are described at `/external/api/openapi.json` (OpenAPI 3.1, written at compile time).
`Rask.Api.Client` generates an `ApiClient` with one method per class — `await api.AddLine(7, "bread", 2)` — that
sends a query too long for an address as HTTP `QUERY`, and throws a refusal back as the same kind.

Controllers (`ApiOptions.Controllers`) and raw minimal APIs (`<RaskMinimalApis>true</RaskMinimalApis>`) are opt-ins.

Documentation: <https://rask.sh>
