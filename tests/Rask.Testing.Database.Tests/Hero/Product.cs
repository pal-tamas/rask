// The rask.sh hero's first file, compiled here. Rask.Site's HeroCode shows everything after the namespace line, and
// Rask.Site.Tests' HeroCodeSourceTests fails when the two differ — so edit this file, then copy it into HeroCode.
namespace Rask.Testing.Database.Tests.Hero;

// A value object carries its rule; a typed id is one line.
public readonly partial record struct ProductId(Guid Value);
public sealed partial record ProductName(string Value)
    : Text(Value, MaxLength: 200);
public sealed partial record UnitPrice(decimal Value)
    : Number(Value, Min: 0, Scale: 2);

// The aggregate is the table, and each method is one write.
public sealed class Product
    : Aggregate<ProductId>, IHasTimestamps, IVersioned
{
    public Timestamp CreatedAt { get; }  // stamped by Rask
    public ProductName Name { get; private set; }
    public UnitPrice Price { get; private set; }
    public bool Discontinued { get; private set; }

    // The factory: Product.Create(…) saves what it makes.
    public static Task<Product> Create(ProductName n, UnitPrice p) =>
        Create<Product>(() => new Product { Name = n, Price = p });

    public void Reprice(UnitPrice price)
    {
        if (Discontinued) throw new KeepsItsPrice();
        Price = price;
    }

    public void Discontinue() => Discontinued = true;

    // It may be deleted: Product.Delete(id, version).
    public new void Delete() => base.Delete();
}

// A refusal is a type: its sentence, and its HTTP kind (409).
public sealed class KeepsItsPrice : Conflict
{
    public override string Sentence =>
        "A discontinued product keeps its price.";
}
