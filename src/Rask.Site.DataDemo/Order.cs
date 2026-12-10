using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;
using Rask.Values;

namespace Rask.Site.DataDemo;

/// <summary>Where an order is: placed, then shipped — after which nothing about it changes.</summary>
public enum OrderStatus
{
    /// <summary>Taken, and still open to change.</summary>
    Placed,

    /// <summary>Gone out: closed to every change.</summary>
    Shipped,
}

/// <summary>
///     The tutorial's order, as small as it gets: an aggregate with a lifecycle, so not <c>IUpdatable</c> — every change
///     is a verb of its own. Its lines are written through <see cref="AddLine" />, <see cref="ChangeLine" /> and
///     <see cref="RemoveLine" />, which the form of its other operations (<c>Form.For(Order.ChangeCustomer, id)</c>)
///     edits as rows, all in one save.
/// </summary>
public sealed class Order : Aggregate<Guid>, IHasTimestamps, IVersioned
{
    /// <summary>What a shipped order says to any change.</summary>
    public const string Closed = "This order has already shipped.";

    /// <summary>What a line of no items is told, under its own row.</summary>
    public const string Nothing = "A line holds at least one.";

    /// <summary>Who it is for.</summary>
    [MaxLength(80)]
    public string Customer { get; private set; } = "";

    /// <summary>Placed or shipped.</summary>
    public OrderStatus Status { get; private set; }

    /// <summary>What it holds, in the order the lines were added.</summary>
    public HasMany<OrderLine> Lines { get; } = [];

    /// <summary>The lines keep their order: each line's place is stored, and they load back in it.</summary>
    /// <param name="order">The order's builder.</param>
    public static void Configure(EntityTypeBuilder<Order> order) => order.InOrder(o => o.Lines);

    /// <summary>Gives the order to someone else.</summary>
    /// <param name="customer">Who it is for now.</param>
    public void ChangeCustomer(string customer)
    {
        Open();
        Customer = customer;
    }

    /// <summary>Adds a line.</summary>
    /// <param name="product">What.</param>
    /// <param name="quantity">How many.</param>
    public void AddLine(string product, int quantity)
    {
        Open();
        Lines.Add(OrderLine.For(product, Counted(quantity)));
    }

    /// <summary>Changes how many a line holds.</summary>
    /// <param name="line">The line.</param>
    /// <param name="quantity">How many now.</param>
    public void ChangeLine(Guid line, int quantity)
    {
        Open();
        Lines.Single(l => l.Id == line).Count(Counted(quantity));
    }

    /// <summary>Takes a line away.</summary>
    /// <param name="line">The line.</param>
    public void RemoveLine(Guid line)
    {
        Open();
        Lines.RemoveAll(l => l.Id == line);
    }

    /// <summary>Sends it: nothing about it changes after this.</summary>
    public void Ship()
    {
        Open();
        Status = OrderStatus.Shipped;
    }

    /// <summary>An order keeps at least one line, however its lines were changed.</summary>
#pragma warning disable S1144 // found by convention: every save asks it
    protected override async IAsyncEnumerable<Problem> Rules()
    {
        if (Lines.Count == 0)
        {
            yield return Problem.Whole("An order has at least one line.");
        }
    }
#pragma warning restore S1144

    /// <summary>
    ///     The demo's one order, seeded with the schema through its generated <c>Order.New(customer)</c>, given its lines
    ///     before its first save.
    /// </summary>
#pragma warning disable S1144 // reached by its generated Order.New(…) through an [UnsafeAccessor], which Sonar does not see
    private static Order Create(string customer) => new() { Customer = customer };
#pragma warning restore S1144

    private static int Counted(int quantity) => quantity < 1 ? throw new NoneOfIt() : quantity;

    // Once it has shipped, nothing about the order changes: every verb asks this first.
    private void Open()
    {
        if (Status != OrderStatus.Placed)
        {
            throw new AlreadyShipped();
        }
    }
}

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

/// <summary>Any change to an order that has shipped.</summary>
public sealed class AlreadyShipped : Conflict
{
    /// <inheritdoc />
    public override string Sentence => Order.Closed;
}

/// <summary>A line of no items, refused by the verb that was handed it — and told under that line's row.</summary>
public sealed class NoneOfIt : Conflict
{
    /// <inheritdoc />
    public override string Sentence => Order.Nothing;
}
