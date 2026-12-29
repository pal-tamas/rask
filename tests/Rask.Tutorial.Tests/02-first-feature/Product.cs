/*
<page title="Ch 2 · First feature" group="Tutorial" order="3"
      search="Tutorial: a CRUD page in C# with EF Core and SQLite" files="Product ProductsPage ProductCreate ProductUpdate ProductTests" />

You build a products catalog: a list, a form to add a product and one to change it, stored in SQLite and proved by tests.
Every later feature has the same four parts: the aggregate, its pages, its tests, a migration.

## The aggregate

What a product is, and what may happen to it, is one class. Its properties are value objects: a name, a price and a stock
level that each say their own rule. The form's `maxlength`, `min` and `step`, the column's length and the message under the
field all come from that line.
*/

namespace Shop.Features.Products;

public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);

public sealed partial record UnitPrice(decimal Value) : Number(Value, Min: 0, Max: 1_000_000, Scale: 2);

public sealed partial record StockLevel(long Value) : Integer(Value, Min: 0);

/*
The aggregate changes through its own methods. A public one is an entry of the app: `Product.Update(id, version, …)` loads the
product, runs the method and saves it in one transaction. `Conflict.When` refuses, and the reader reads its sentence.
*/

public sealed partial class Product : Aggregate<ProductId>
{
    // What a discontinued product's refusal says: no class of its own, its sentence is all it carries.
    public const string KeepsItsPrice = "A discontinued product keeps its last price.";

    public new void Delete() => base.Delete();

    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public ProductName Name { get; private set; }

    public UnitPrice Price { get; private set; }

    public StockLevel Stock { get; private set; }

    public bool Discontinued { get; private set; }

    public Attachment? Photo { get; private set; }

    public static Task<Product> Create(ProductName name, UnitPrice price, StockLevel stock) =>
        Create<Product>(() => new Product { Name = name, Price = price, Stock = stock });

    public void Update(ProductName name, UnitPrice price, StockLevel stock)
    {
        Conflict.When(Discontinued && price != Price, KeepsItsPrice);
        (Name, Price, Stock) = (name, price, stock);
    }

    public void Discontinue() => Discontinued = true;

    public void Picture(Attachment photo) => Photo = photo;
}

/*
You write no id type, no table and no registration. The build makes `ProductId`, the requests the forms fill in
(`Product.CreateRequest`, `Product.UpdateRequest`) and the reads (`Product.Where(…)`, `Product.OrderBy(…)`, `Product.Count()`).
A setter is private: a public one is an error, [RASK084](https://rask.sh/docs/guides/diagnostics/#rask084).
[Aggregates and value objects](https://rask.sh/docs/guides/domain/) has the rest.
*/
