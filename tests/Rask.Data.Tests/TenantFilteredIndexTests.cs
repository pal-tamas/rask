using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Data.Tests;

/// <summary>A tenant's aggregate whose only index over its tenant is a filtered one: it serves a part of the rows only.</summary>
public sealed class TfSilo : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private TfSilo() { }

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public bool Open { get; private set; }

    public static void Configure(EntityTypeBuilder<TfSilo> builder) =>
        builder.HasIndex(silo => silo.TenantId).HasFilter("open = 1").HasDatabaseName("ix_silos_open");
}

/// <summary>A tenant's aggregate with a filtered tenant index and an unfiltered composite one led by the tenant.</summary>
public sealed class TfMill : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private TfMill() { }

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public bool Open { get; private set; }

    public static void Configure(EntityTypeBuilder<TfMill> builder)
    {
        builder.HasIndex(mill => mill.TenantId).HasFilter("open = 1").HasDatabaseName("ix_mills_open");
        builder.HasIndex(mill => new { mill.TenantId, mill.Name });
    }
}

/// <summary>A tenant's aggregate with an alternate key that starts with the tenant.</summary>
public sealed class TfPress : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private TfPress() { }

    public Guid? TenantId { get; private set; }

    public string Code { get; private set; } = "";

    public static void Configure(EntityTypeBuilder<TfPress> builder) =>
        builder.HasAlternateKey(press => new { press.TenantId, press.Code });
}

/// <summary>The app's context: a silo, a mill and a press, by Rask's conventions.</summary>
public sealed class TfGranaryContext(DbContextOptions options) : DbContext(options), ITenantScoped
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TfSilo>(TfSilo.Configure);
        modelBuilder.Entity<TfMill>(TfMill.Configure);
        modelBuilder.Entity<TfPress>(TfPress.Configure);
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>A tenant's aggregate whose filtered tenant index is left unnamed.</summary>
public sealed class TfBarn : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private TfBarn() { }

    public Guid? TenantId { get; private set; }

    public bool Open { get; private set; }
}

/// <summary>The app's context with an unnamed filtered tenant index.</summary>
public sealed class TfUnnamedGranaryContext(DbContextOptions options) : DbContext(options), ITenantScoped
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TfBarn>().HasIndex(barn => barn.TenantId).HasFilter("open = 1");
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>The silo's table as a release before the tenant index mapped it, with its filtered index only.</summary>
public sealed class TfSiloRow
{
    public Guid Id { get; set; }

    public Guid? TenantId { get; set; }

    public string Name { get; set; } = "";

    public bool Open { get; set; }
}

/// <summary>The database an app has today: the silo's table with only its filtered tenant index.</summary>
public sealed class TfBeforeSiloIndexContext(DbContextOptions options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<TfSiloRow>(row =>
        {
            row.ToTable("tf_silos");
            row.HasIndex(r => r.TenantId).HasFilter("open = 1").HasDatabaseName("ix_tf_silos_tenant_id_open");
        });
}

/// <summary>An index that serves a part of a tenant's rows is no index over the tenant: only an unfiltered one counts.</summary>
public sealed class TenantFilteredIndexTests
{
    private const string Sqlite = "Data Source=:memory:";
    private const string OfflineSqlServer = "Server=localhost;Database=rask;User Id=sa;Password=x;TrustServerCertificate=true";

    [Fact]
    public void A_filtered_index_over_the_tenant_leaves_the_aggregate_its_full_tenant_index()
    {
        using var granary = On<TfGranaryContext>(static o => new TfGranaryContext(o), sqlServer: false);

        var indexes = IndexesOf<TfSilo>(granary);

        Assert.Equal(2, indexes.Count);
        var full = Assert.Single(indexes, static i => i.GetFilter() is null);
        Assert.Equal([Columns.TenantId], full.Properties.Select(static p => p.Name));
        Assert.Single(indexes, static i => i.GetFilter() is not null);
    }

    [Fact]
    public void An_unfiltered_composite_index_led_by_the_tenant_means_no_extra_index()
    {
        using var granary = On<TfGranaryContext>(static o => new TfGranaryContext(o), sqlServer: false);

        var indexes = IndexesOf<TfMill>(granary);

        Assert.Equal(2, indexes.Count);
        Assert.DoesNotContain(indexes, static i => i.GetFilter() is null && i.Properties.Count == 1);
    }

    [Fact]
    public void A_key_led_by_the_tenant_means_no_extra_index()
    {
        using var granary = On<TfGranaryContext>(static o => new TfGranaryContext(o), sqlServer: false);

        Assert.Empty(IndexesOf<TfPress>(granary));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_app_with_a_filtered_tenant_index_sees_one_create_index_for_the_full_one(bool sqlServer)
    {
        using var before = On<TfBeforeSiloIndexContext>(static o => new TfBeforeSiloIndexContext(o), sqlServer);
        using var granary = On<TfGranaryContext>(static o => new TfGranaryContext(o), sqlServer);

        var operations = Differences(before, granary).OfType<CreateIndexOperation>()
            .Where(static i => i.Table == "tf_silos" && i.Filter is null).ToList();

        var created = Assert.Single(operations);
        Assert.Equal(["tenant_id"], created.Columns);
        Assert.Equal("ix_tf_silos_tenant_id", created.Name);
        Assert.False(created.IsUnique);
    }

    [Fact]
    public void An_unnamed_filtered_tenant_index_and_the_full_one_get_two_distinct_names()
    {
        using var granary = On<TfUnnamedGranaryContext>(static o => new TfUnnamedGranaryContext(o), sqlServer: false);

        var names = IndexesOf<TfBarn>(granary).Select(static i => i.GetDatabaseName()).ToList();

        Assert.Equal(2, names.Count);
        Assert.Equal(2, names.Distinct().Count());
        Assert.Contains("ix_tf_barns_tenant_id", names);
        Assert.Contains("ix_tf_barns_tenant_id_filtered", names);
    }

    private static TContext On<TContext>(Func<DbContextOptions<TContext>, TContext> create, bool sqlServer)
        where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>().EnableServiceProviderCaching();
        return create((sqlServer ? options.UseSqlServer(OfflineSqlServer) : options.UseSqlite(Sqlite)).Options);
    }

    private static List<IIndex> IndexesOf<TEntity>(DbContext context) =>
        [.. context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(TEntity))!.GetIndexes()];

    private static List<MigrationOperation> Differences(DbContext from, DbContext to) =>
        [.. to.GetService<IMigrationsModelDiffer>().GetDifferences(
            from.GetService<IDesignTimeModel>().Model.GetRelationalModel(),
            to.GetService<IDesignTimeModel>().Model.GetRelationalModel())];
}
