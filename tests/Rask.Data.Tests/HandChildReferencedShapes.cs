using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes.ChildReferenced;

namespace Rask.Data.Tests.Shapes.HandChildReferenced;

// Shapes.ChildReferenced's bake as an app wrote it by hand, under the same name in a namespace of its own: the table, the
// key and the constraint are named after it.

/// <summary>The bake as an app wrote it by hand: the tray's typed id, and the relationship configured beside it.</summary>
public sealed class Bake
{
    public Guid Id { get; set; }

    public decimal Kilos { get; set; }

    public OvenTrayId? TrayId { get; set; }

    // The version an aggregate has, written by hand: its column is not what moves.
    public RowVersion Version { get; set; } = new(1);
}

/// <summary>The hand-written model: the bake's tray id with the relationship TA writes for its pistol.</summary>
public sealed class HandChildReferencedContext(DbContextOptions<HandChildReferencedContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Oven>();
        modelBuilder.Entity<Bake>().HasOne<OvenTray>().WithMany().HasForeignKey(b => b.TrayId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.ApplyRaskConventions();
    }
}
