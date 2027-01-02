using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes.Referenced;

namespace Rask.Data.Tests.Shapes.HandOneToOne;

/// <summary>A cab fitted to one excavator at most, written by hand as EF Core's one-to-one.</summary>
public sealed class Cab
{
    public Guid Id { get; set; }

    public ExcavatorId? ExcavatorId { get; set; }

    // The version an aggregate has, written by hand: its column is not what moves.
    public RowVersion Version { get; set; } = new(1);
}

/// <summary>The hand-written model: <c>HasOne&lt;Excavator&gt;().WithOne().HasForeignKey&lt;Cab&gt;(…)</c>.</summary>
public sealed class HandOneToOneContext(DbContextOptions<HandOneToOneContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HandReferenced.Quarry>();
        modelBuilder.Entity<HandReferenced.Excavator>();
        modelBuilder.Entity<Cab>().HasOne<HandReferenced.Excavator>().WithOne().HasForeignKey<Cab>(c => c.ExcavatorId);
        modelBuilder.ApplyRaskConventions();
    }
}
