using System.ComponentModel.DataAnnotations;
using Rask.Data;

namespace Rask.Site.DataDemo;

/// <summary>One line of an <see cref="Order" />: a child, saved with it.</summary>
public sealed class OrderLine : Entity<Guid>
{
    /// <summary>What.</summary>
    [MaxLength(80)]
    public string Product { get; private set; } = "";

    /// <summary>How many.</summary>
    public int Quantity { get; private set; }

    internal static OrderLine For(string product, int quantity) => new() { Product = product, Quantity = quantity };

    internal void Count(int quantity) => Quantity = quantity;
}
