using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests.Shapes.Declared;

/// <summary>The rack of Shapes.Listed, its shelves the partial <see cref="HasMany{TChild}" /> Rask completes.</summary>
public sealed partial class Rack
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public partial HasMany<Shelf> Shelves { get; }

    public void Stock(params Shelf[] shelves) => Shelves.Add(shelves);

    public bool Strip(Shelf shelf) => Shelves.Remove(shelf);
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
