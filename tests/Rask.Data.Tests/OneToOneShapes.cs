using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes.Referenced;

namespace Rask.Data.Tests.Shapes.OneToOne;

/// <summary>The same cab holding its excavator as a <c>References</c>.</summary>
public sealed class Cab : Aggregate<Guid>
{
    private Cab() { } // EF materialization

    public References<Excavator>? Excavator { get; private set; }
}

/// <summary>The <c>References</c> model: the reference's unique index is what made the hand-written one one-to-one.</summary>
public sealed class OneToOneContext(DbContextOptions<OneToOneContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Quarry>();
        modelBuilder.Entity<Excavator>();
        modelBuilder.Entity<Cab>().HasIndex(c => c.Excavator).IsUnique();
        modelBuilder.ApplyRaskConventions();
    }
}
