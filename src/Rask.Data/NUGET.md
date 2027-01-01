<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Data

A .NET data layer for Entity Framework Core apps where you declare DDD aggregates and nothing else: no DbContext class, no DbSet property, no IEntityTypeConfiguration, no registration, and no IDbContextFactory injected to read a row. An aggregate declares what its table carries, all opt-in — audit stamps (a declared `Moment CreatedAt { get; }`), archiving (a declared `Moment? ArchivedAt`), multi-tenancy (`IBelongsTo<Tenant>`) — and always has a Version concurrency token and domain events; a source generator builds the EF model from every one it finds, so nothing is reflected and a trimmed publish cannot drop a table. Value objects need no marker and map as EF complex types. Reads go through a generated read face (`Product.Where(...)`, `Product.Search(text)`, `Product.AsQueryable()`) via C# 14 static extension members, always untracked, each on its own short-lived context. The generator also writes a nullable form model, `ProductModel`, for an aggregate that names `Model`, with its defaults, `ToModel()` and validation attributes; the generated writes (Product.Create(model), Product.Update(id, model), Product.Delete(id)) take it, with an optional lambda for values the form does not carry and an optional DbContext to join; anything richer is plain EF Core through an injected context. Strongly-typed ids get a generated value converter, mapping rules live in a static Configure on the type, and interceptors drive audit stamps, opt-in archiving, multi-tenancy (the tenant read from the signed-in user), optimistic concurrency and after-commit domain-event publication through Rask's events. `Current.UserId` answers who is signed in from code with nothing injected. Ranked full-text search is declared with `HasFullTextSearch` and read with `Product.Search(text)`, on SQLite, PostgreSQL and in the browser. A class that does not derive from Entity stays ordinary EF Core.

An aggregate is a thing of your business with everything it holds: loaded, changed and saved as one. Each of its public methods is a write the app can call.

```csharp
public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
public sealed partial record UnitPrice(decimal Value) : Number(Value, Min: 0, Scale: 2);

public sealed partial class Product : Aggregate<ProductId>
{
    public ProductName Name { get; private set; }
    public UnitPrice Price { get; private set; }
    public bool Discontinued { get; private set; }

    public static Task<Product> Create(ProductName name, UnitPrice price) =>
        Create<Product>(() => new Product { Name = name, Price = price });

    public void Reprice(UnitPrice price)
    {
        Conflict.When(Discontinued, "A discontinued product keeps its last price.");
        Price = price;
    }

    public void Discontinue() => Discontinued = true;
}
```

Anywhere in the app:

```csharp
var product = await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m));
await Product.Reprice(product, UnitPrice.Create(12.50m));

var cheap = await Product.Where(p => p.Price.Value < 10).OrderBy(p => p.Name);
```

And a form over one of its methods:

```csharp
[Route("/products/{Id}/price")]
public sealed partial class ProductPrice : Component
{
    public ProductId Id { get; set; }

    private Query<Product.RepriceRequest> Model => Query(() => Product.RepriceRequest.Of(Id));

    protected override Component? Render() =>
        Form.Model(Model).OnSubmit(r => Product.Reprice(Id, r))[r => [
            Ui.Field.Bind(() => r.Price),
            Ui.Button.Submit["Save"]
        ]];
}
```

You write no id type, no table, no service and no registration. The build makes, beside the class:

| Call | What it does |
|---|---|
| `Product.Create(…)` | makes one, saves it, hands it back with its id |
| `Product.Reprice(id, version, …)` | loads it, runs the method, saves it, in one transaction |
| `Product.Reprice(product, …)` | the same, for the version of the one you have read |
| `Product.Reprice(id, …)` | the same with no version said: from a page the one it shows, in a job the latest |
| `Product.Where(…)`, `OrderBy`, `Count` | reads rows, with no behaviour and nothing to save |
| `Product.Find(id, version)` | the aggregate itself, for several steps and one `Save()` |
| `Product.RepriceRequest` | what a form over `Reprice` fills in |

## Where a rule goes

| The rule | Where it is written |
|---|---|
| one value: a length, a range | its value object: `Number(Value, Min: 0)` |
| one step: a discontinued product keeps its price | the method: `Conflict.When(…)` |
| every save: two values that must agree | `protected override IAsyncEnumerable<Problem> Saving()` |
| may it go | `protected override IAsyncEnumerable<Problem> Deleting()` |
| a name taken | its value object, [unique in the database](https://rask.sh/docs/tables/#what-needs-no-line) |
| who may | `[Authorize(Roles = "admin")]` on the class or on the method |

A form asks every one of them as its fields are left, so no page repeats a rule.

## What the class opens

An aggregate cannot be deleted until it says so: `public new void Delete() => base.Delete();`. Declare `public Moment CreatedAt { get; }` or `UpdatedAt` and Rask fills it in. Every aggregate has a `Version`: a save over a newer one is refused, and the reader is told.

## Another aggregate

One write changes one aggregate. What follows elsewhere follows from an event: `Raise` it in the method, and the other aggregate hears it after the save, in its own transaction. [Events](https://rask.sh/docs/outbox/) has the rest.

A step also runs as a check, while a form is filled in and when somebody else saved first. So it changes its own aggregate and calls nothing outside: no mail, no HTTP, no other aggregate's save.

## The common mistake

`product.Reprice(price)` on an aggregate you have found changes the one in your hand and stores nothing. Call `await product.Save()` after the last step, or `Product.Reprice(product, price)`, which does all of it.

More guides of this package:

- [Reading data](https://rask.sh/docs/data/)
- [Parts of an aggregate](https://rask.sh/docs/children/)
- [References](https://rask.sh/docs/references/)
- [References to many](https://rask.sh/docs/many-references/)
- [Transactions and locks](https://rask.sh/docs/transactions/)
- [Many rows at once](https://rask.sh/docs/data-writes/)
- [Ids](https://rask.sh/docs/ids/)
- [Tables, indexes and names](https://rask.sh/docs/tables/)
- [Multi-tenancy](https://rask.sh/docs/multi-tenancy/)
- [An existing database](https://rask.sh/docs/existing-database/)
- [Full-text search](https://rask.sh/docs/full-text-search/)
- [Accounts and signing in](https://rask.sh/docs/authentication/)
- [Forms over an aggregate](https://rask.sh/docs/requests/)
- [Testing an aggregate](https://rask.sh/docs/testing-data/)

## Install

```sh
dotnet add package Rask.Data
```

The whole guide: https://rask.sh/docs/domain/
