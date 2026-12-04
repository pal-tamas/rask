using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Providers.E2E.Tests;

/// <summary>A freight firm: the tenant, keyed by a Guid, so a sharing table can refer to it.</summary>
public sealed class Freighter : Aggregate<Guid>
{
    private Freighter() { } // EF materialization

    public string Name { get; private set; } = "";
}

/// <summary>A lane every freight firm may run: one row, shared by the firms that use it.</summary>
public sealed class SharedLane : Aggregate<Guid>, ISharedBy<Freighter>
{
    private SharedLane() { } // EF materialization

    public string Code { get; private set; } = "";
}

/// <summary>A firm's run of a shared lane.</summary>
public sealed class LaneRun : Aggregate<Guid>, IBelongsTo<Freighter>
{
    private LaneRun() { } // EF materialization

    public Guid? TenantId { get; private set; }

    public BelongsTo<SharedLane> Lane { get; private set; }
}

/// <summary>The lanes' model as Rask names it now: the sharing table named by the app's rule, as every table is.</summary>
public sealed class LanesContext(DbContextOptions<LanesContext> options) : DbContext(options), ITenantScoped
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => SharingTableShapeTests.Map(modelBuilder, this);
}

/// <summary>The lanes' model as an app that already has its sharing table made it: the table named after its entity type.</summary>
public sealed class PascalSharedLanesContext(DbContextOptions<PascalSharedLanesContext> options) : DbContext(options), ITenantScoped
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        SharingTableShapeTests.Map(modelBuilder, this);
        modelBuilder.SharedTypeEntity<Dictionary<string, object>>("SharedLaneSharing").ToTable("SharedLaneSharing");
    }
}

/// <summary>
///     An <see cref="ISharedBy{TTenant}" /> aggregate's sharing table on every provider: named as every other table is
///     (<c>shared_lane_sharings (tenant_id, shared_lane_id)</c>), with a foreign key to the shared row and one to the
///     tenant, and an index for each; and the migration an app that already has it gets is renames, nothing dropped.
/// </summary>
/// <remarks>Proved without a server: the differ compares two models, and a model needs a provider but no connection.</remarks>
public sealed class SharingTableShapeTests
{
    private const string OfflineSqlServer = "Server=(local);Database=rask_model_only;Trusted_Connection=True";
    private const string OfflinePostgres = "Host=localhost;Database=rask_model_only";

    private static readonly Type[] Renames =
        [typeof(RenameTableOperation), typeof(RenameColumnOperation), typeof(RenameIndexOperation), typeof(SqlOperation)];

    internal static void Map(ModelBuilder modelBuilder, DbContext context)
    {
        modelBuilder.Entity<Freighter>();
        modelBuilder.Entity<SharedLane>();
        modelBuilder.Entity<LaneRun>();
        modelBuilder.ApplyRaskConventions(context);
    }

    [Theory]
    [InlineData("sqlite")]
    [InlineData("sqlserver")]
    [InlineData("postgres")]
    public void The_sharing_table_is_named_as_every_table_is_with_a_key_to_the_shared_row_and_to_the_tenant(string provider)
    {
        using var db = Open<LanesContext>(provider, static o => new LanesContext(o));

        var operations = Differences(null, db);
        var create = Assert.Single(operations.OfType<CreateTableOperation>(), static c => c.Name == "shared_lane_sharings");

        Assert.Equal(["tenant_id", "shared_lane_id"], create.Columns.Select(static c => c.Name));
        Assert.Equal("pk_shared_lane_sharings", create.PrimaryKey!.Name);
        Assert.Equal(["tenant_id", "shared_lane_id"], create.PrimaryKey.Columns);

        var lane = Assert.Single(Keys(operations, create), static k => k.PrincipalTable == "shared_lanes");
        Assert.Equal("fk_shared_lane_sharings_shared_lane_id", lane.Name);
        Assert.Equal(["shared_lane_id"], lane.Columns);
        Assert.Equal(ReferentialAction.Cascade, lane.OnDelete);

        var tenant = Assert.Single(Keys(operations, create), static k => k.PrincipalTable == "freighters");
        Assert.Equal("fk_shared_lane_sharings_tenant_id", tenant.Name);
        Assert.Equal(["tenant_id"], tenant.Columns);
        Assert.Equal(["id"], tenant.PrincipalColumns!);
        Assert.Equal(ReferentialAction.NoAction, tenant.OnDelete);

        // The shared row's key has an index of its own; the tenant's leads the primary key, which is its index.
        var index = Assert.Single(operations.OfType<CreateIndexOperation>(), static i => i.Table == "shared_lane_sharings");
        Assert.Equal("ix_shared_lane_sharings_shared_lane_id", index.Name);
        Assert.Equal(["shared_lane_id"], index.Columns);
    }

    [Fact]
    public void On_sqlite_an_app_that_has_its_sharing_table_renames_it_and_keeps_its_keys()
    {
        using var before = Open<PascalSharedLanesContext>("sqlite", static o => new PascalSharedLanesContext(o));
        using var now = Open<LanesContext>("sqlite", static o => new LanesContext(o));

        var operations = Differences(before, now);

        Assert.All(operations, static o => Assert.Contains(o.GetType(), Renames));
        Assert.Contains(operations, static o => o is RenameTableOperation { Name: "SharedLaneSharing", NewName: "shared_lane_sharings" });
    }

    [Theory]
    [InlineData("sqlserver")]
    [InlineData("postgres")]
    public void On_a_server_an_app_that_has_its_sharing_table_renames_it_and_renames_its_keys_in_place(string provider)
    {
        using var before = Open<PascalSharedLanesContext>(provider, static o => new PascalSharedLanesContext(o));
        using var now = Open<LanesContext>(provider, static o => new LanesContext(o));

        var operations = Differences(before, now);
        var sql = string.Join('\n', operations.OfType<SqlOperation>().Select(static s => s.Sql));

        Assert.All(operations, static o => Assert.Contains(o.GetType(), Renames));
        Assert.Contains(operations, static o => o is RenameTableOperation { Name: "SharedLaneSharing", NewName: "shared_lane_sharings" });
        Assert.Contains(operations, static o => o is RenameIndexOperation
        {
            Name: "ix_SharedLaneSharing_shared_lane_id", NewName: "ix_shared_lane_sharings_shared_lane_id",
        });
        Assert.Contains("pk_shared_lane_sharings", sql, StringComparison.Ordinal);
        Assert.Contains("fk_shared_lane_sharings_shared_lane_id", sql, StringComparison.Ordinal);
        Assert.Contains("fk_shared_lane_sharings_tenant_id", sql, StringComparison.Ordinal);
    }

    // The foreign keys of a table the migration creates: inside its CREATE TABLE, and added after it on a server.
    private static List<AddForeignKeyOperation> Keys(IReadOnlyList<MigrationOperation> operations, CreateTableOperation create) =>
        [.. create.ForeignKeys, .. operations.OfType<AddForeignKeyOperation>().Where(k => k.Table == create.Name)];

    private static TContext Open<TContext>(string provider, Func<DbContextOptions<TContext>, TContext> create)
        where TContext : DbContext
    {
        // The freight firm is the app's tenant, as the generated registration of the aggregate that says ITenant names it.
        CurrentRows.Use(new CurrentRow<FreighterRead, Guid>(
            CurrentRowKind.Tenant, typeof(Freighter), static key => row => row.Id == key, static row => row.Id));

        var options = new DbContextOptionsBuilder<TContext>();
        if (provider == "sqlite")
        {
            _ = options.UseRaskSqliteAt("Data Source=:memory:");
        }
        else if (provider == "sqlserver")
        {
            _ = options.UseRaskSqlServerAt(OfflineSqlServer);
        }
        else
        {
            _ = options.UseRaskPostgresAt(OfflinePostgres);
        }

        return create(options.Options);
    }

    private static List<MigrationOperation> Differences(DbContext? from, DbContext to) =>
        [.. to.GetService<IMigrationsModelDiffer>().GetDifferences(
            from?.GetService<IDesignTimeModel>().Model.GetRelationalModel(),
            to.GetService<IDesignTimeModel>().Model.GetRelationalModel())];
}
