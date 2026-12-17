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
    : Aggregate<ProductId>, IHasTimestamps, IVersioned, IDeletable
{
    // A refusal says its sentence, with its HTTP kind (409).
    public const string KeepsItsPrice =
        "A discontinued product keeps its price.";

    public ProductName Name { get; private set; }
    public UnitPrice Price { get; private set; }
    public bool Discontinued { get; private set; }

    // The factory: Product.Create(…) saves what it makes.
    private static Product Create(ProductName n, UnitPrice p) =>
        new() { Name = n, Price = p };

    public void Reprice(UnitPrice price)
    {
        Conflict.When(Discontinued, KeepsItsPrice);
        Price = price;
    }

    public void Discontinue() => Discontinued = true;
}
