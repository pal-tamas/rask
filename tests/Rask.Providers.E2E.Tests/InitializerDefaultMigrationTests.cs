using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>A granary: 10000 tonnes unless a row says otherwise, opened when the database writes it.</summary>
public sealed class Granary : Aggregate<Guid>
{
    private Granary() { } // EF materialization

    public string Name { get; private set; } = "";

    public int Capacity { get; private set; } = 10000;

    public DateTimeOffset OpenedAt { get; private set; } = Clock.Now;

    public static Granary Named(string name) => new() { Name = name };
}

/// <summary>The app before: the granaries with no capacity, and (but on SQLite) no opening time.</summary>
public sealed class GranaryBeforeContext(DbContextOptions<GranaryBeforeContext> options) : DbContext(options)
{
    public const string Schema = "rask_initializer_default";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var granary = GranaryTables.Map(modelBuilder, Database.IsSqlite());
        granary.Ignore(g => g.Capacity);

        // SQLite adds no column whose default is an expression: its clock's column is there from the start.
        if (!Database.IsSqlite())
        {
            granary.Ignore(g => g.OpenedAt);
        }
    }
}

/// <summary>The app after: the columns its initializers default.</summary>
public sealed class GranaryAfterContext(DbContextOptions<GranaryAfterContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => GranaryTables.Map(modelBuilder, Database.IsSqlite());
}

internal static class GranaryTables
{
    internal static Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Granary> Map(ModelBuilder modelBuilder, bool sqlite)
    {
        modelBuilder.HasDefaultSchema(sqlite ? null : GranaryBeforeContext.Schema);
        var granary = modelBuilder.Entity<Granary>();
        granary.ToTable("granaries");
        modelBuilder.ApplyRaskConventions();
        return granary;
    }
}

/// <summary>
///     A column an initializer defaults, added to a table that has rows, fills them with the default on every provider:
///     the constant, and the database's clock where the provider adds such a column.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class InitializerDefaultMigrationTests(ProviderLeg leg) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (leg.Available)
        {
            await using var db = Before();
            await leg.Recreate(db);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (leg.Available)
        {
            await using var db = Before();
            await leg.Drop(db);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task The_rows_a_migration_finds_take_the_initializer_s_default()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        var before = DateTimeOffset.UtcNow.AddMinutes(-5);
        await using (var db = Before())
        {
            db.Add(Granary.Named("north"));
            await db.SaveChangesAsync(Ct);
        }

        await MigrateAsync();

        await using var after = After();
        var read = await after.Set<Granary>().AsNoTracking().SingleAsync(Ct);
        Assert.Equal(10000, read.Capacity);
        if (!after.Database.IsSqlite())
        {
            Assert.InRange(read.OpenedAt, before, DateTimeOffset.UtcNow.AddMinutes(5));
        }
    }

    private async Task MigrateAsync()
    {
        await using var before = Before();
        await using var after = After();
        var operations = after.GetService<IMigrationsModelDiffer>().GetDifferences(Model(before), Model(after));
        var commands = after.GetService<IMigrationsSqlGenerator>().Generate(operations, after.GetService<IDesignTimeModel>().Model);
        await after.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, after.GetService<IRelationalConnection>(), Ct);
    }

    private static IRelationalModel Model(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private GranaryBeforeContext Before() => leg.Open<GranaryBeforeContext>(static o => new GranaryBeforeContext(o));

    private GranaryAfterContext After() => leg.Open<GranaryAfterContext>(static o => new GranaryAfterContext(o));
}

public sealed class SqliteInitializerDefaultMigrationTests() : InitializerDefaultMigrationTests(ProviderLeg.Sqlite("initializer-default"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerInitializerDefaultMigrationTests() : InitializerDefaultMigrationTests(ProviderLeg.SqlServer("rask_e2e_initializer_default"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresInitializerDefaultMigrationTests() : InitializerDefaultMigrationTests(ProviderLeg.Postgres(GranaryBeforeContext.Schema));
