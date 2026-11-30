using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests.Shapes.Declared;

/// <summary>The rack of Shapes.Listed, its shelves the one way to declare a <see cref="HasMany{TChild}" />: <c>= []</c>.</summary>
public sealed class Rack
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public HasMany<Shelf> Shelves { get; } = [];

    public void Stock(params Shelf[] shelves) => Shelves.Add(shelves);

    public bool Strip(Shelf shelf) => Shelves.Remove(shelf);
}

/// <summary>A rack that comes with its shelves: a collection expression its own declaration starts them with.</summary>
public sealed class StockedRack
{
    public HasMany<Shelf> Shelves { get; } = [new Shelf { Slots = 3 }, new Shelf { Slots = 1 }];
}

/// <summary>A rack's shelf.</summary>
public sealed class Shelf : IEntity
{
    public Guid Id { get; set; }

    public int Slots { get; set; }
}

/// <summary>The rack and its shelves under Rask's conventions.</summary>
public sealed class DeclaredRackContext(DbContextOptions<DeclaredRackContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Rack>();
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>The same, the shelves kept in the order the rack gives them.</summary>
public sealed class OrderedDeclaredRackContext(DbContextOptions<OrderedDeclaredRackContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var rack = modelBuilder.Entity<Rack>();
        modelBuilder.ApplyRaskConventions();
        rack.InOrder(r => r.Shelves);
    }
}
