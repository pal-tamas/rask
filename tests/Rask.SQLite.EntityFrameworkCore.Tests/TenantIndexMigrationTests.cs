using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Rask.Data;

namespace Rask.SQLite.EntityFrameworkCore.Tests;

/// <summary>A firm's aggregate that names no index: Rask indexes it by its tenant.</summary>
public sealed class Chandlery : Aggregate<Guid>, IBelongsTo<Firm>
{
    private Chandlery() { }

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";
}

/// <summary>The chandlery's table as a release before the tenant index mapped it.</summary>
public sealed class ChandleryRow
{
    public Guid Id { get; set; }

    public Guid? TenantId { get; set; }

    public string Name { get; set; } = "";

    // The version the aggregate already had: the migration adds the index alone.
    public int Version { get; set; } = 1;
}

/// <summary>The app's context today.</summary>
public sealed class ChandleriesContext(DbContextOptions<ChandleriesContext> options) : DbContext(options), ITenantScoped
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Chandlery>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>The same table, as the database an app has today holds it.</summary>
public sealed class ChandleryRowsContext(DbContextOptions<ChandleryRowsContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<ChandleryRow>().ToTable("chandleries");
}

/// <summary>
///     The migration that brings a tenant's aggregate its index over <c>TenantId</c> adds it only where the database has
///     none of that name: it is Rask's to make, like the tenant's key, so a database that has it already is migrated.
/// </summary>
public sealed class TenantIndexMigrationTests : IAsyncLifetime
{
    private readonly SqliteConnection _keeper = new($"Data Source=rask-tenant-index-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _keeper.OpenAsync(Ct);
        await using var command = _keeper.CreateCommand();
        command.CommandText = "CREATE TABLE chandleries (id TEXT PRIMARY KEY, tenant_id TEXT, name TEXT NOT NULL, version INTEGER NOT NULL DEFAULT 1); " +
                              "CREATE INDEX ix_chandleries_tenant_id ON chandleries (tenant_id);";
        await command.ExecuteNonQueryAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _keeper.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task The_tenant_index_a_migration_adds_to_a_table_already_there_is_added_only_if_missing()
    {
        await using var before = Open<ChandleryRowsContext>(static o => new ChandleryRowsContext(o));
        await using var today = Open<ChandleriesContext>(static o => new ChandleriesContext(o));

        var operations = today.GetService<IMigrationsModelDiffer>().GetDifferences(
            before.GetService<IDesignTimeModel>().Model.GetRelationalModel(),
            today.GetService<IDesignTimeModel>().Model.GetRelationalModel());
        var created = Assert.IsType<CreateIndexOperation>(Assert.Single(operations));
        var sql = string.Concat(today.GetService<IMigrationsSqlGenerator>().Generate([created], today.Model).Select(static c => c.CommandText));
        await today.Database.ExecuteSqlRawAsync(sql, Ct);

        Assert.Equal("ix_chandleries_tenant_id", created.Name);
        Assert.Equal(["tenant_id"], created.Columns);
        Assert.True(created["Rask:IfMissing"] is true);
        Assert.StartsWith("CREATE INDEX IF NOT EXISTS \"ix_chandleries_tenant_id\"", sql, StringComparison.Ordinal);
    }

    private TContext Open<TContext>(Func<DbContextOptions<TContext>, TContext> create)
        where TContext : DbContext =>
        create(new DbContextOptionsBuilder<TContext>().UseRaskSqliteAt(_keeper.ConnectionString).Options);
}
