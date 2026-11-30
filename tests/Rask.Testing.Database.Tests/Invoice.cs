namespace Rask.Testing.Database.Tests;

/// <summary>An invoice: a decimal to order by, and a customer's name to order and find as Hungarian does.</summary>
public sealed class Invoice : Aggregate<Guid>
{
    private Invoice() { } // EF materialization

    public string Customer { get; private set; } = "";

    public decimal Total { get; private set; }

    public static Invoice For(string customer, decimal total) => new() { Id = Guid.NewGuid(), Customer = customer, Total = total };
}
