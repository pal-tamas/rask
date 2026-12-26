using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.Shapes.TenantIndexed;

/// <summary>A tenant's aggregate whose configuration names no index: Rask gives it the one over its tenant.</summary>
public sealed class Corncrib : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Corncrib() { }

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";
}

/// <summary>A tenant's aggregate with a unique rule that leads with its tenant: that index serves the filter already.</summary>
public sealed class Tannery : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    public const string NameTaken = "A tannery of that name is there already.";

    private Tannery() { }

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public static void Configure(EntityTypeBuilder<Tannery> builder) =>
        builder.HasIndex(tannery => new { tannery.TenantId, tannery.Name }).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, NameTaken);
}

/// <summary>The corncrib's table as an older release mapped it, with no index at all.</summary>
public sealed class CorncribRow
{
    public Guid Id { get; set; }

    public Guid? TenantId { get; set; }

    public string Name { get; set; } = "";

    // The version the aggregate already had: the migration adds the index alone.
    public int Version { get; set; } = 1;
}

/// <summary>The tannery's table as an older release mapped it, its unique index as it is today.</summary>
public sealed class TanneryRow
{
    public Guid Id { get; set; }

    public Guid? TenantId { get; set; }

    public string Name { get; set; } = "";

    // The version the aggregate already had: the migration adds the index alone.
    public int Version { get; set; } = 1;
}

/// <summary>The app's context, which writes no tenant index: the corncrib and the tannery, by Rask's conventions.</summary>
public class YardContext(DbContextOptions options) : DbContext(options), ITenantScoped
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Corncrib>();
        modelBuilder.Entity<Tannery>(Tannery.Configure);
        Configure(modelBuilder);
        modelBuilder.ApplyRaskConventions(this);
    }

    /// <summary>What the app's context says beyond the entities' own configuration.</summary>
    protected virtual void Configure(ModelBuilder modelBuilder)
    {
        // Nothing: the app this context stands for leaves every index to its entities and to Rask.
    }
}

/// <summary>The same app as TA writes it today: the corncrib's tenant index by hand.</summary>
public sealed class HandIndexedYardContext(DbContextOptions options) : YardContext(options)
{
    protected override void Configure(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Corncrib>().HasIndex(corncrib => corncrib.TenantId);
}

/// <summary>The same app with its own name for an index, stated after Rask's conventions.</summary>
public sealed class NamedYardContext(DbContextOptions options) : YardContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder).ConstraintNames(YardNames.Index);
}

/// <summary>The same app with its own name for an index, stated before Rask's conventions.</summary>
public sealed class NamesFirstYardContext(DbContextOptions options) : YardContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder.ConstraintNames(YardNames.Index));
}

/// <summary>The tables as a release before the tenant index mapped them: the database an app has today.</summary>
public sealed class BeforeTenantIndexYardContext(DbContextOptions options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CorncribRow>().ToTable("corncribs");
        modelBuilder.Entity<TanneryRow>(tannery =>
        {
            tannery.ToTable("tanneries");
            tannery.HasIndex(row => new { row.TenantId, row.Name }).IsUnique();
        });
    }
}

/// <summary>An app's rule for an index's name, as TA's is: the table, the columns, <c>_idx</c>.</summary>
public static class YardNames
{
    public static string? Index(Constraint constraint)
    {
        ArgumentNullException.ThrowIfNull(constraint);
        return constraint.Kind == ConstraintKind.Index ? $"{constraint.Table}_{constraint.Joined}_idx" : null;
    }
}
