using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Data.Tests.Shapes;
using Rask.Data.Tests.Shapes.Referenced;

namespace Rask.Data.Tests;

/// <summary>
///     A <c>References</c> is configured through the reference, never by a string: its column name, its indexes and its
///     relationship's delete land on the column it is mapped to, whether written before <c>ApplyRaskConventions</c> or after.
/// </summary>
public sealed class ReferencesConfigurationTests
{
    private const string Sqlite = "Data Source=:memory:";

    [Fact]
    public void A_column_name_and_indexes_written_over_the_reference_land_on_its_column()
    {
        using var context = new ConfiguredQuarryContext(OptionsLayout.LikeAddDbContext<ConfiguredQuarryContext>().UseSqlite(Sqlite).Options);

        var dig = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(Dig))!;
        var table = StoreObjectIdentifier.Table(dig.GetTableName()!, dig.GetSchema());

        Assert.Null(dig.FindProperty(nameof(Dig.DumpedAt)));
        Assert.Null(dig.FindProperty(nameof(Dig.Excavator)));
        Assert.Equal("dumpedAt", dig.FindProperty("DumpedAtId")!.GetColumnName(table));
        Assert.Contains(dig.GetIndexes(), static i => i.IsUnique && i.Properties.Select(static p => p.Name).SequenceEqual(["Tonnes", "ExcavatorId"]));
        Assert.Contains(dig.GetIndexes(), static i => i.Properties.Select(static p => p.Name).SequenceEqual(["DumpedAtId"]));
    }

    [Fact]
    public void Reference_states_the_relationships_delete_and_Rask_leaves_the_rest_refusing()
    {
        using var context = new ConfiguredQuarryContext(OptionsLayout.LikeAddDbContext<ConfiguredQuarryContext>().UseSqlite(Sqlite).Options);

        var dig = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(Dig))!;
        var deletes = dig.GetForeignKeys().ToDictionary(static k => k.Properties.Single().Name, static k => k.DeleteBehavior);

        Assert.Equal(DeleteBehavior.Restrict, deletes["ExcavatorId"]);
        Assert.Equal(DeleteBehavior.NoAction, deletes["DumpedAtId"]);
    }

    [Fact]
    public void A_context_that_never_maps_its_references_is_refused_with_the_line_that_does()
    {
        using var context = new UnmappedQuarryContext(OptionsLayout.LikeAddDbContext<UnmappedQuarryContext>().UseSqlite(Sqlite).Options);

        var refusal = Assert.Throws<InvalidOperationException>(() => context.GetService<IDesignTimeModel>().Model);

        Assert.Contains("ApplyRaskConventions()", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("'Excavator.Quarry' is a References", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>The quarry's model, its dig's references configured through themselves on both sides of the conventions.</summary>
    private sealed class ConfiguredQuarryContext(DbContextOptions<ConfiguredQuarryContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Quarry>();
            modelBuilder.Entity<Excavator>();
            var dig = modelBuilder.Entity<Dig>();
            dig.Property(d => d.DumpedAt).HasColumnName("dumpedAt");
            dig.HasIndex(d => new { d.Tonnes, d.Excavator }).IsUnique();
            modelBuilder.ApplyRaskConventions();
            dig.Reference(d => d.Excavator).OnDelete(DeleteBehavior.Restrict);
            dig.HasIndex(d => d.DumpedAt);
        }
    }

    /// <summary>A model with Rask's conventions and never <c>ApplyRaskConventions</c>.</summary>
    private sealed class UnmappedQuarryContext(DbContextOptions<UnmappedQuarryContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Quarry>();
            modelBuilder.Entity<Excavator>();
        }
    }
}
