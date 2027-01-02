using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Rask.Data.Tests.Shapes.Referenced;

namespace Rask.Data.Tests;

/// <summary>
///     A <c>BelongsTo</c>'s column is indexed — by EF Core's foreign-key index convention, or by Rask when the app removed
///     that convention, as an app does — and gets no second index when an index the app wrote already leads with it.
/// </summary>
public sealed class BelongsToIndexTests
{
    private const string Sqlite = "Data Source=:memory:";

    [Fact]
    public void Each_reference_s_column_is_indexed_under_EF_Core_s_conventions()
    {
        using var context = new ReferencedQuarryContext(OptionsLayout.LikeAddDbContext<ReferencedQuarryContext>().UseSqlite(Sqlite).Options);

        var model = context.GetService<IDesignTimeModel>().Model;

        Assert.Equal([["QuarryId"]], LedBy(model, typeof(Excavator), "QuarryId"));
        Assert.Equal([["ExcavatorId"]], LedBy(model, typeof(Dig), "ExcavatorId"));
        Assert.Equal([["DumpedAtId"]], LedBy(model, typeof(Dig), "DumpedAtId"));
    }

    [Fact]
    public void Each_reference_s_column_is_indexed_when_the_app_removed_EF_Core_s_foreign_key_index_convention()
    {
        using var context = new OwnIndexesQuarryContext(OptionsLayout.LikeAddDbContext<OwnIndexesQuarryContext>().UseSqlite(Sqlite).Options);

        var model = context.GetService<IDesignTimeModel>().Model;

        Assert.Equal([["QuarryId"]], LedBy(model, typeof(Excavator), "QuarryId"));
        Assert.Equal([["ExcavatorId"]], LedBy(model, typeof(Dig), "ExcavatorId"));
        Assert.Equal([["DumpedAtId"]], LedBy(model, typeof(Dig), "DumpedAtId"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_reference_a_composite_or_unique_index_already_leads_gets_no_second_index(bool keepsEfCoreConvention)
    {
        using DbContext context = keepsEfCoreConvention
            ? new LedQuarryContext(OptionsLayout.LikeAddDbContext<LedQuarryContext>().UseSqlite(Sqlite).Options)
            : new LedOwnIndexesQuarryContext(OptionsLayout.LikeAddDbContext<LedOwnIndexesQuarryContext>().UseSqlite(Sqlite).Options);

        var model = context.GetService<IDesignTimeModel>().Model;
        var dumpedAt = model.FindEntityType(typeof(Dig))!.GetIndexes().Where(static i => string.Equals(i.Properties[0].Name, "DumpedAtId", StringComparison.Ordinal)).ToList();

        Assert.Equal([["ExcavatorId", "Tonnes"]], LedBy(model, typeof(Dig), "ExcavatorId"));
        Assert.True(Assert.Single(dumpedAt).IsUnique);
        Assert.Equal(["DumpedAtId"], dumpedAt[0].Properties.Select(static p => p.Name));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_index_the_app_writes_over_the_reference_is_the_one_index_its_column_has(bool keepsEfCoreConvention)
    {
        using DbContext context = keepsEfCoreConvention
            ? new WrittenQuarryContext(OptionsLayout.LikeAddDbContext<WrittenQuarryContext>().UseSqlite(Sqlite).Options)
            : new WrittenOwnIndexesQuarryContext(OptionsLayout.LikeAddDbContext<WrittenOwnIndexesQuarryContext>().UseSqlite(Sqlite).Options);

        var model = context.GetService<IDesignTimeModel>().Model;

        Assert.Equal([["ExcavatorId"]], LedBy(model, typeof(Dig), "ExcavatorId"));
        Assert.Equal([["DumpedAtId"]], LedBy(model, typeof(Dig), "DumpedAtId"));
    }

    // The column lists of the entity's indexes that start with the column.
    private static List<string[]> LedBy(IModel model, Type entity, string column) =>
        [.. model.FindEntityType(entity)!.GetIndexes()
            .Where(i => string.Equals(i.Properties[0].Name, column, StringComparison.Ordinal))
            .Select(static i => i.Properties.Select(static p => p.Name).ToArray())];

    private static void Lead(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Quarry>();
        modelBuilder.Entity<Excavator>();
        var dig = modelBuilder.Entity<Dig>();
        modelBuilder.ApplyRaskConventions();
        dig.HasIndex(d => new { d.Excavator, d.Tonnes });
        dig.HasIndex(d => d.DumpedAt).IsUnique();
    }

    private static void Write(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Quarry>();
        modelBuilder.Entity<Excavator>();
        var dig = modelBuilder.Entity<Dig>();
        modelBuilder.ApplyRaskConventions();
        dig.HasIndex(d => d.Excavator);
        dig.HasIndex(d => d.DumpedAt);
    }

    private static void WithoutForeignKeyIndexes(ModelConfigurationBuilder configurationBuilder)
    {
        ModelRegistry.ApplyConventions(configurationBuilder);
        configurationBuilder.Conventions.Remove(typeof(ForeignKeyIndexConvention));
    }

    /// <summary>The dig's excavator led by a composite index, its dump by a unique one; EF Core's conventions kept.</summary>
    private sealed class LedQuarryContext(DbContextOptions<LedQuarryContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder) => Lead(modelBuilder);
    }

    /// <summary>As <see cref="LedQuarryContext" />, EF Core's foreign-key index convention removed.</summary>
    private sealed class LedOwnIndexesQuarryContext(DbContextOptions<LedOwnIndexesQuarryContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            WithoutForeignKeyIndexes(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder) => Lead(modelBuilder);
    }

    /// <summary>Each of the dig's references indexed by a line of the app's own; EF Core's conventions kept.</summary>
    private sealed class WrittenQuarryContext(DbContextOptions<WrittenQuarryContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder) => Write(modelBuilder);
    }

    /// <summary>As <see cref="WrittenQuarryContext" />, EF Core's foreign-key index convention removed: an app's own lines.</summary>
    private sealed class WrittenOwnIndexesQuarryContext(DbContextOptions<WrittenOwnIndexesQuarryContext> options) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            WithoutForeignKeyIndexes(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder) => Write(modelBuilder);
    }
}
