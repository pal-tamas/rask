# HTTP endpoints

Rask has no HTTP layer of its own. An endpoint a partner, a mobile app, a webhook or a script calls is an ordinary
ASP.NET Core **minimal API** or **MVC controller**, written and mapped the way the ASP.NET docs show. Rask does not
look at its address, does not gate it and does not generate a client for it.

## A minimal API

```csharp
var app = RaskApp.Create(args)
    .MapEndpoints(e =>
    {
        var orders = e.MapGroup("/api/orders").RequireAuthorization();

        orders.MapGet("/", async () => await Order.Where(o => o.Open).OrderBy(o => o.Number).Select(o => new { o.Id, o.Number }));
        orders.MapPost("/", async (NewOrder body) =>
        {
            var order = await Order.Create(body.Customer);   // the entry saves it, with the tenant and the rules
            return TypedResults.Created($"/api/orders/{order.Id}", new { order.Id });
        });
    })
    .Build<App>();
```

`MapEndpoints` maps into a group that runs Rask's validation (below). A body with rules across its members says them
itself — `public sealed class NewOrder : IRules { … public async IAsyncEnumerable<Problem> Rules() { … } }` — and a
value object in it that refuses what was sent answers 422 under its field, `{"errors":{"Quantity":["Enter 1 or more."]}}`,
before the handler runs ([a model's own rules](validation.md#a-models-own-rules-irules),
[a value refused as the body is read](validation.md#a-value-refused-as-the-body-is-read)). A host wired by hand maps on the built
`WebApplication` itself and adds `.RequireRaskValidation()` to the group it wants validated.

## A controller

```csharp
builder.Services.AddControllers();          // in RaskApp.Create(args, b => b.Services.AddControllers())
app.MapControllers();                       // or .MapEndpoints(e => e.MapControllers())

[ApiController, Route("api/invoices"), Authorize]
public sealed class InvoicesController : ControllerBase
{
    [HttpGet("{id:int}")]
    public async Task<Invoice> Get(int id) => await Invoice.Find(id);   // none: NotFound → 404 problem
}
```

## What Rask gives inside them

| | |
|---|---|
| **The tenant** | The signed-in user's tenant (their cookie session's `rask:tenant`, or the app's `AddRaskTenant` resolver) is the tenant in flight: `Order.Where(…)` reads that tenant's rows, a saved row is stamped with it. `Tenant.Use(id)` / `Tenant.Across()` work as anywhere. |
| **Data** | Reads (`Order.Where(…)`, `Find`, `First`), writes (`Order.Create(…)`, `Save()`, `Db.Transaction(…)`) — the same calls a page makes, with the aggregate's `[Authorize]` and rules. |
| **Refusals → problems** | A thrown `NotFound` answers **404**, `Conflict` **409**, `Forbidden` **403** (**401** when nobody is signed in), `UnprocessableContent` **422** with `errors` by field — an RFC 9457 `application/problem+json` document. Any other exception is a **500** problem with only an error reference. The app's own `IProblemDetailsWriter`s are asked first, in registration order (or its own `IProblemDetailsService`), so a legacy answer shape stays possible. |
| **Validation** | A body's value objects refuse a bad value as it is read; then its DataAnnotations, its own [`IRules.Rules()`](validation.md#a-models-own-rules-irules) and its discovered `AbstractValidator<T>` — async rules included — run on both seams. Every one refuses with the 422 in [validation](validation.md#a-rejected-request), each sentence under `errors.<Field>`. |

Rask gates, claims and 404s none of the app's addresses: who may call an endpoint is its own `[Authorize]` or
`RequireAuthorization()`. Rask's own inside endpoints (`/api/auth/…`, the tenant choice) answer only the app's own
page; that check is on those endpoints alone, never on an app's route.

## Testing

Call the endpoint over HTTP from the app's test host, as a client would: [testing](testing.md).
